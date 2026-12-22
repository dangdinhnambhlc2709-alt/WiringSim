using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using WiringSim.Models;
using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using WiringSim.UI.Dialogs;
using WiringSim.UI.Services;

namespace WiringSim.UI.Controls;

/// <summary>
/// Phần kết xuất &amp; biên tập đồ thị mạch Ladder 2D trực giao chuẩn Siemens TIA Portal (Schema v2.0):
/// - Dùng trực tiếp LadderNetworkGraph + LadderGraphEditorService + LadderGraphLayoutEngine.
/// - Khung Network tràn 100% chiều rộng, thanh nguồn trái liền mạch, tự động đánh số, sửa tiêu đề + Comment tại chỗ.
/// - Khối hàm hộp đứng nhiều chân (RS, SR, TON/TOF/TP/TONR, CTU/CTD/CTUD, ADD/SUB/MUL/DIV, MOVE, CMP...) với chân Boolean nối nhánh trực tiếp và chân tham số cam.
/// - Mở nhánh song song giữa mạch &amp; nút mũi tên đóng nhánh màu xanh (Ảnh 5 &amp; 6), đổi nhanh tiếp điểm tại chỗ --||-- / --|/|-- / --|P|-- / --|N|-- (Ảnh 7).
/// - Online Monitoring: dây xanh lá liền nét (RLO=1) / xanh dương đứt nét (RLO=0) + thẻ giá trị thời gian thực (T#0MS, 0) phía trên địa chỉ Tag (Ảnh 2 &amp; 4).
/// - Chuyển đổi tức thời giao diện Sáng (Light Theme chuẩn TIA Portal) và Tối (Dark Theme).
/// </summary>
public partial class PlcLadderEditorControl
{
    private sealed record TiaPalette(
        bool IsLight,
        string OuterBg,
        string HeaderBg,
        string HeaderFg,
        string CommentBg,
        string CommentBorder,
        string CanvasBg,
        string CanvasBorder,
        string WireOffline,
        string WireOnlineTrue,
        string WireOnlineFalse,
        string BoxFill,
        string BoxHeaderFill,
        string BoxBorderOffline,
        string BoxText,
        string PinLabelText,
        string ParamStubHex,
        string AddrTeal,
        string SymbolFg,
        string LiteralBlue,
        string LiveBadgeBg,
        string LiveBadgeFg,
        string SelectionBlue);

    private LadderGraphNode? _selectedGraphNode;
    private string? _selectedConnectionId;
    private (string NodeId, string PinName, LadderPinVisualSide Side)? _selectedPinTarget;
    private (int NetIndex, string TailNodeId, string TailPin)? _closingBranchSource;

    private LadderGraphNode? _clipboardGraphNode;
    private LadderGraphNode? _autoTargetGraphNode;
    private string _autoTargetGraphPin = "__OPERAND__";
    private LadderGraphNode? _emptyBoxTargetGraphNode;
    private readonly Dictionary<string, FrameworkElement> _renderedPinVisuals = new(StringComparer.OrdinalIgnoreCase);

    // Trạng thái In-Place Overlay trực tiếp trên Canvas (Contact Switcher Ảnh 7 & Ô nhập tham số PT/PV tại chỗ)
    private string? _inPlaceSwitcherNodeId;
    private (string NodeId, string PinName)? _inPlaceParamEditorTarget;
    private Popup? _inPlaceContactSwitcherPopup;
    private string? _inPlaceSwitcherPopupNodeId;
    private Window? _closeBranchEscWindow;

    // Brush tĩnh đóng băng dùng lại tại chỗ (tránh tra cứu / cấp phát trong UpdateGraphSelectionInPlace & overlay)
    private static readonly SolidColorBrush GraphInlineSelLightBrush = CreateBrush("#182563EB");
    private static readonly SolidColorBrush GraphInlineSelDarkBrush = CreateBrush("#2238BDF8");
    private static readonly SolidColorBrush GraphParamSelLightBrush = CreateBrush("#242563EB");
    private static readonly SolidColorBrush GraphParamSelDarkBrush = CreateBrush("#3338BDF8");
    private static readonly SolidColorBrush GraphClosingCyanBrush = CreateBrush("#22D3EE");
    private static readonly SolidColorBrush GraphHitTransparentBrush = CreateBrush("#01000000");
    private static readonly SolidColorBrush GraphClosingBorderBrush = CreateBrush("#0284C7");
    private static readonly SolidColorBrush GraphClosingDotBorderBrush = CreateBrush("#0369A1");
    private static readonly SolidColorBrush GraphPinIdleBorderBrush = CreateBrush("#94A3B8");
    private static readonly SolidColorBrush GraphCloseArrowActiveBgBrush = CreateBrush("#1D4ED8");
    private static readonly SolidColorBrush GraphCloseArrowIdleBgBrush = CreateBrush("#2563EB");
    private static readonly SolidColorBrush GraphCloseArrowActiveBorderBrush = CreateBrush("#FACC15");
    private static readonly SolidColorBrush GraphCloseArrowIdleBorderBrush = CreateBrush("#1E40AF");

    // Bộ nhớ đệm bố cục theo (StructureVersion, widthBucket) & tham chiếu phần tử vẽ để cập nhật chọn tại chỗ (không dựng lại Visual Tree)
    private sealed record CachedGraphLayout(int StructureVersion, int WidthBucket, LadderNetworkLayout Layout);
    private sealed record GraphWireVisual(int NetIdx, string ConnectionId, Polyline Poly, Rectangle CursorBox);
    private sealed record GraphInlineVisual(LadderGraphNode Node, Border SelBox, Line LeftStub, Line? RightStub, Button? SwitchBtn);
    private sealed record GraphBoxVisual(LadderGraphNode Node, Rectangle BoxRect);
    private sealed record GraphBoolPinVisual(int NetIdx, string NodeId, string PinName, double AnchorX, double AnchorY, bool HasWire, Border Dot);
    private sealed record GraphParamPinVisual(string NodeId, string PinName, Border Wrap);
    private sealed record GraphCloseArrowVisual(int NetIdx, string TailNodeId, Border ArrowHandle);
    private sealed record GraphInlineCloseTargetSlot(int NetIdx, Canvas Canvas, LadderNetwork Net, double X, double Y, string NodeId, string OutPin);

    // Trạng thái phiên kéo thả tự do từ nút mũi tên » để đóng nhánh (Zero-GC trong lúc di chuyển chuột 60-120 FPS)
    private const double DragCloseThresholdPx = 4.0;
    private const double DragCloseHitRadiusPx = 12.0;
    private readonly List<CloseTarget> _dragCloseTargets = new(32);
    private readonly SimPoint[] _dragPreviewPoints4 = new SimPoint[4];
    private DragCloseSession? _dragCloseSession;

    private sealed class DragCloseSession
    {
        public required int NetIdx { get; init; }
        public required LadderNetwork Net { get; init; }
        public required LadderNetworkGraph Graph { get; init; }
        public required LadderNetworkLayout Layout { get; init; }
        public required Canvas Canvas { get; init; }
        public required TiaPalette Palette { get; init; }
        public required string TailNodeId { get; init; }
        public required string TailPin { get; init; }
        public required bool IsStub { get; init; }
        public LadderGraphNode? StubNode { get; init; }
        public required SimPoint AnchorPoint { get; init; }
        public required Point StartCanvasPoint { get; init; }
        public required FrameworkElement CaptureElement { get; init; }

        public bool IsDragging;
        public bool HasHoverCandidate;
        public CloseTarget HoveredTarget;
        public bool HoverOk;

        public Polyline? PreviewLine;
        public Ellipse? TargetGlowRing;
        public Ellipse? TargetGlowDot;
        public Border? ForbiddenBadge;
        public Brush? PreviewBlueBrush;
        public Brush? PreviewGreenBrush;
    }

    private readonly ConditionalWeakTable<LadderNetworkGraph, CachedGraphLayout> _graphLayoutCache = new();
    private readonly Dictionary<int, Line> _graphRailLines = new();
    private readonly Dictionary<int, Border> _graphEmptyHintBorders = new();
    private readonly List<GraphWireVisual> _graphWireVisuals = new();
    private readonly Dictionary<string, GraphInlineVisual> _graphInlineVisuals = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, GraphBoxVisual> _graphBoxVisuals = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<GraphBoolPinVisual> _graphBoolPinDots = new();
    private readonly List<GraphParamPinVisual> _graphParamPinWraps = new();
    private readonly Dictionary<int, Border> _graphCloseBranchBanners = new();
    private readonly List<GraphCloseArrowVisual> _graphCloseArrowVisuals = new();
    private readonly List<GraphInlineCloseTargetSlot> _graphInlineCloseTargetSlots = new();
    private readonly List<(Canvas Canvas, UIElement Dot)> _activeCloseBranchTargetDots = new();

    private LadderNetworkLayout GetOrComputeGraphLayout(LadderNetworkGraph graph, double targetWidth)
    {
        int widthBucket = Math.Max(680, (int)Math.Round(Math.Max(680.0, targetWidth) / 16.0) * 16);
        if (_graphLayoutCache.TryGetValue(graph, out var cached) &&
            cached.StructureVersion == graph.StructureVersion &&
            cached.WidthBucket == widthBucket)
        {
            return cached.Layout;
        }

        var computed = LadderGraphLayoutEngine.ComputeLayout(graph, widthBucket);
        _graphLayoutCache.AddOrUpdate(graph, new CachedGraphLayout(graph.StructureVersion, widthBucket, computed));
        return computed;
    }

    private LadderNetworkGraph? FindGraphContainingNode(LadderGraphNode node)
    {
        var nets = GetActiveNetworks();
        for (int i = 0; i < nets.Count; i++)
        {
            var g = nets[i].Graph;
            if (g is not null && g.Nodes.Contains(node))
                return g;
        }
        return null;
    }

    private bool HasActiveInPlaceGraphOverlay() =>
        !string.IsNullOrWhiteSpace(_inPlaceSwitcherNodeId) ||
        _inPlaceParamEditorTarget is not null;

    private void ClearInPlaceGraphOverlays()
    {
        _inPlaceSwitcherNodeId = null;
        _inPlaceParamEditorTarget = null;
        CloseInPlaceContactSwitcherPopup();
        bool needCloseSync = _closingBranchSource is not null ||
                             _activeCloseBranchTargetDots.Count > 0 ||
                             HasVisibleCloseBranchBanner();
        if (needCloseSync)
        {
            _closingBranchSource = null;
            UpdateCloseBranchEscapeHook();
            UpdateCloseBranchOverlayInPlace(updateSelection: false);
        }
    }

    private bool HasVisibleCloseBranchBanner()
    {
        foreach (var banner in _graphCloseBranchBanners.Values)
        {
            if (banner.Visibility == Visibility.Visible)
                return true;
        }
        return false;
    }

    private void CloseInPlaceContactSwitcherPopup()
    {
        if (_inPlaceContactSwitcherPopup is { } popup)
        {
            _inPlaceContactSwitcherPopup = null;
            _inPlaceSwitcherPopupNodeId = null;
            if (popup.IsOpen)
                popup.IsOpen = false;
        }
        else
        {
            _inPlaceSwitcherPopupNodeId = null;
        }
    }

    private void SetClosingBranchSourceInPlace((int NetIndex, string TailNodeId, string TailPin)? source)
    {
        CloseInPlaceContactSwitcherPopup();
        _closingBranchSource = source;
        UpdateCloseBranchEscapeHook();
        UpdateCloseBranchOverlayInPlace(updateSelection: true);
    }

    private void UpdateCloseBranchEscapeHook()
    {
        if (_closingBranchSource is not null)
        {
            var win = Window.GetWindow(this);
            if (win is not null && !ReferenceEquals(_closeBranchEscWindow, win))
            {
                if (_closeBranchEscWindow is not null)
                    _closeBranchEscWindow.PreviewKeyDown -= OnWindowPreviewKeyDownForInPlaceOverlay;
                _closeBranchEscWindow = win;
                _closeBranchEscWindow.PreviewKeyDown += OnWindowPreviewKeyDownForInPlaceOverlay;
            }
        }
        else if (_closeBranchEscWindow is not null)
        {
            _closeBranchEscWindow.PreviewKeyDown -= OnWindowPreviewKeyDownForInPlaceOverlay;
            _closeBranchEscWindow = null;
        }
    }

    private void OnWindowPreviewKeyDownForInPlaceOverlay(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;
        if (_dragCloseSession is not null ||
            !string.IsNullOrWhiteSpace(_inPlaceSwitcherNodeId) ||
            _inPlaceParamEditorTarget is not null)
        {
            return;
        }

        if (_inPlaceContactSwitcherPopup is { IsOpen: true })
        {
            CloseInPlaceContactSwitcherPopup();
            e.Handled = true;
            return;
        }

        if (_closingBranchSource is not null)
        {
            SetClosingBranchSourceInPlace(null);
            e.Handled = true;
        }
    }

    private void UpdateCloseBranchOverlayInPlace(bool updateSelection)
    {
        // 1. Dọn các chấm đích inline cũ trên Canvas
        for (int i = 0; i < _activeCloseBranchTargetDots.Count; i++)
        {
            var (canvas, dot) = _activeCloseBranchTargetDots[i];
            canvas.Children.Remove(dot);
        }
        _activeCloseBranchTargetDots.Clear();

        // 2. Bật/tắt banner đóng nhánh tại chỗ trên từng Network card
        foreach (var (netIdx, banner) in _graphCloseBranchBanners)
        {
            bool show = _closingBranchSource is { } closing && closing.NetIndex == netIdx;
            banner.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }

        // 3. Cập nhật viền sáng nút mũi tên đóng nhánh » tại chỗ
        for (int i = 0; i < _graphCloseArrowVisuals.Count; i++)
        {
            var av = _graphCloseArrowVisuals[i];
            bool active = _closingBranchSource is { } c &&
                          c.NetIndex == av.NetIdx &&
                          c.TailNodeId.Equals(av.TailNodeId, StringComparison.OrdinalIgnoreCase);
            av.ArrowHandle.Background = active ? GraphCloseArrowActiveBgBrush : GraphCloseArrowIdleBgBrush;
            av.ArrowHandle.BorderBrush = active ? GraphCloseArrowActiveBorderBrush : GraphCloseArrowIdleBorderBrush;
            av.ArrowHandle.BorderThickness = new Thickness(active ? 1.8 : 1.0);
        }

        // 4. Thêm chấm đích inline mới nếu đang ở chế độ Đóng nhánh
        if (_closingBranchSource is { } cb)
        {
            for (int i = 0; i < _graphInlineCloseTargetSlots.Count; i++)
            {
                var slot = _graphInlineCloseTargetSlots[i];
                if (slot.NetIdx == cb.NetIndex &&
                    !cb.TailNodeId.Equals(slot.NodeId, StringComparison.OrdinalIgnoreCase))
                {
                    AddCloseBranchTargetDot(slot.Canvas, slot.Net, cb, slot.X, slot.Y, slot.NodeId, slot.OutPin, isOutputPin: true);
                }
            }
        }

        // 5. Đồng bộ highlight chấm Boolean pin tại chỗ
        if (updateSelection)
            UpdateGraphSelectionInPlace();
    }

    private void RefreshGraphSelectionVisuals(bool forceRebuildIfOverlayCleared = false)
    {
        if (forceRebuildIfOverlayCleared)
        {
            RenderNetworks();
            return;
        }
        UpdateGraphSelectionInPlace();
    }

    private void UpdateGraphSelectionInPlace()
    {
        if (_plc is null) return;
        var pal = GetTiaPalette();
        bool isOnline = _isSimulating && _plc.IsPowered && _plc.CpuState == PlcCpuState.Run && !_plc.IsDownloading;

        var selBlueBrush = CreateBrush(pal.SelectionBlue);
        var canvasBorderBrush = CreateBrush(pal.CanvasBorder);
        var wireOfflineBrush = CreateBrush(pal.WireOffline);
        var wireOnlineTrueBrush = CreateBrush(pal.WireOnlineTrue);
        var wireOnlineFalseBrush = CreateBrush(pal.WireOnlineFalse);
        var boxBorderOfflineBrush = CreateBrush(pal.BoxBorderOffline);
        var inlineSelBg = pal.IsLight ? GraphInlineSelLightBrush : GraphInlineSelDarkBrush;
        var paramSelBg = pal.IsLight ? GraphParamSelLightBrush : GraphParamSelDarkBrush;

        foreach (var (netIdx, card) in _networkCardBorders)
        {
            bool isSelNet = netIdx == _selectedNetworkIndex;
            card.BorderBrush = isSelNet ? selBlueBrush : canvasBorderBrush;
            card.BorderThickness = new Thickness(0, isSelNet ? 1.5 : 1.0, 0, 1.0);
        }

        foreach (var (netIdx, hint) in _graphEmptyHintBorders)
        {
            bool isSelNet = netIdx == _selectedNetworkIndex;
            hint.BorderBrush = isSelNet ? selBlueBrush : canvasBorderBrush;
        }

        foreach (var (netIdx, railLine) in _graphRailLines)
        {
            bool railSel = _selectedNetworkIndex == netIdx &&
                           _selectedPinTarget is { NodeId: LadderNetworkGraph.PowerRailNodeId };
            railLine.Stroke = isOnline ? wireOnlineTrueBrush : (railSel ? selBlueBrush : wireOfflineBrush);
        }

        foreach (var wv in _graphWireVisuals)
        {
            bool wireSel = string.Equals(_selectedConnectionId, wv.ConnectionId, StringComparison.OrdinalIgnoreCase);
            bool wireAct = isOnline && _plc.Runtime.LiveConnectionStates.GetValueOrDefault(wv.ConnectionId);
            wv.Poly.StrokeThickness = wireSel ? 2.6 : 1.9;
            ApplyTiaWireBrush(wv.Poly, isOnline, wireAct, wireSel, wireOnlineTrueBrush, wireOnlineFalseBrush, selBlueBrush, wireOfflineBrush);
            wv.CursorBox.Visibility = wireSel ? Visibility.Visible : Visibility.Collapsed;
        }

        foreach (var iv in _graphInlineVisuals.Values)
        {
            bool isSel = ReferenceEquals(_selectedGraphNode, iv.Node);
            bool pIn = isOnline && _plc.Runtime.LiveNodePowerIn.GetValueOrDefault(iv.Node.Id);
            bool pOut = isOnline && _plc.Runtime.LiveNodePowerOut.GetValueOrDefault(iv.Node.Id);
            iv.SelBox.BorderThickness = new Thickness(isSel ? 1.4 : 0);
            iv.SelBox.Background = isSel ? inlineSelBg : Brushes.Transparent;
            ApplyTiaWireBrush(iv.LeftStub, isOnline, pIn, isSel, wireOnlineTrueBrush, wireOnlineFalseBrush, selBlueBrush, wireOfflineBrush);
            if (iv.RightStub is not null)
                ApplyTiaWireBrush(iv.RightStub, isOnline, pOut, isSel, wireOnlineTrueBrush, wireOnlineFalseBrush, selBlueBrush, wireOfflineBrush);
            if (iv.SwitchBtn is not null)
                iv.SwitchBtn.Opacity = isSel ? 1.0 : 0.72;
        }

        foreach (var bv in _graphBoxVisuals.Values)
        {
            bool isSel = ReferenceEquals(_selectedGraphNode, bv.Node);
            bool active = isOnline &&
                          (_plc.Runtime.LiveNodePowerIn.GetValueOrDefault(bv.Node.Id) ||
                           _plc.Runtime.LiveNodePowerOut.GetValueOrDefault(bv.Node.Id));
            ApplyBoxBorderOnline(bv.BoxRect, isOnline, active, isSel, wireOnlineTrueBrush, wireOnlineFalseBrush, selBlueBrush, boxBorderOfflineBrush);
        }

        foreach (var bp in _graphBoolPinDots)
        {
            bool isPinSel = _selectedNetworkIndex == bp.NetIdx &&
                            _selectedPinTarget is { } pt &&
                            pt.NodeId.Equals(bp.NodeId, StringComparison.OrdinalIgnoreCase) &&
                            pt.PinName.Equals(bp.PinName, StringComparison.OrdinalIgnoreCase);
            bool isClosingTarget = _closingBranchSource is { } cb &&
                                   cb.NetIndex == bp.NetIdx &&
                                   !cb.TailNodeId.Equals(bp.NodeId, StringComparison.OrdinalIgnoreCase);
            double size = isClosingTarget || isPinSel ? 12 : 10;
            bp.Dot.Width = size;
            bp.Dot.Height = size;
            Canvas.SetLeft(bp.Dot, bp.AnchorX - size * 0.5);
            Canvas.SetTop(bp.Dot, bp.AnchorY - size * 0.5);
            bp.Dot.Background = isPinSel ? selBlueBrush : (isClosingTarget ? GraphClosingCyanBrush : GraphHitTransparentBrush);
            bp.Dot.BorderBrush = isPinSel ? Brushes.White : (isClosingTarget ? GraphClosingBorderBrush : (bp.HasWire ? Brushes.Transparent : GraphPinIdleBorderBrush));
            bp.Dot.BorderThickness = new Thickness(isPinSel || isClosingTarget ? 1.6 : (bp.HasWire ? 0 : 1.0));
        }

        foreach (var pp in _graphParamPinWraps)
        {
            bool isPinSel = _selectedPinTarget is { } spt &&
                            spt.NodeId.Equals(pp.NodeId, StringComparison.OrdinalIgnoreCase) &&
                            spt.PinName.Equals(pp.PinName, StringComparison.OrdinalIgnoreCase);
            pp.Wrap.Background = isPinSel ? paramSelBg : Brushes.Transparent;
            pp.Wrap.BorderBrush = isPinSel ? selBlueBrush : Brushes.Transparent;
            pp.Wrap.BorderThickness = new Thickness(isPinSel ? 1.4 : 0);
        }
    }

    private static TiaPalette GetTiaPalette()
    {
        bool isLight = !ThemeManager.IsEffectiveDark;
        if (isLight)
        {
            return new TiaPalette(
                IsLight: true,
                OuterBg: "#F3F4F6",
                HeaderBg: "#DCDFE4",
                HeaderFg: "#111827",
                CommentBg: "#FFFFFF",
                CommentBorder: "#E2E8F0",
                CanvasBg: "#FFFFFF",
                CanvasBorder: "#CBD5E1",
                WireOffline: "#111827",
                WireOnlineTrue: "#16A34A",
                WireOnlineFalse: "#2563EB",
                BoxFill: "#D8DCE4",
                BoxHeaderFill: "#C9CFD9",
                BoxBorderOffline: "#A8B2C1",
                BoxText: "#111827",
                PinLabelText: "#111827",
                ParamStubHex: "#E68A00",
                AddrTeal: "#008080",
                SymbolFg: "#111827",
                LiteralBlue: "#2563EB",
                LiveBadgeBg: "#C8CDD5",
                LiveBadgeFg: "#111827",
                SelectionBlue: "#2563EB");
        }

        return new TiaPalette(
            IsLight: false,
            OuterBg: "#0B1120",
            HeaderBg: "#1E293B",
            HeaderFg: "#F1F5F9",
            CommentBg: "#0F172A",
            CommentBorder: "#334155",
            CanvasBg: "#0F172A",
            CanvasBorder: "#334155",
            WireOffline: "#CBD5E1",
            WireOnlineTrue: "#22C55E",
            WireOnlineFalse: "#3B82F6",
            BoxFill: "#1E293B",
            BoxHeaderFill: "#293548",
            BoxBorderOffline: "#475569",
            BoxText: "#F8FAFC",
            PinLabelText: "#E2E8F0",
            ParamStubHex: "#F59E0B",
            AddrTeal: "#2DD4BF",
            SymbolFg: "#F1F5F9",
            LiteralBlue: "#60A5FA",
            LiveBadgeBg: "#334155",
            LiveBadgeFg: "#F8FAFC",
            SelectionBlue: "#38BDF8");
    }

    private void OnTogglePlcThemeClick(object sender, RoutedEventArgs e)
    {
        ThemeManager.ApplyTheme(ThemeManager.IsEffectiveDark ? AppThemePreference.Light : AppThemePreference.Dark);
        UpdatePlcThemeButtonLabel();
    }

    private void UpdatePlcThemeButtonLabel()
    {
        if (BtnTogglePlcTheme is null) return;
        BtnTogglePlcTheme.Content = ThemeManager.IsEffectiveDark ? "☀ Light TIA" : "🌙 Dark";
    }

    // =========================================================================
    // A. KẾT XUẤT ĐỒ THỊ NETWORK TRÀN VIỀN CHUẨN TIA PORTAL
    // =========================================================================

    private void RenderNetworksGraph()
    {
        CancelDragCloseSession();
        CloseInPlaceContactSwitcherPopup();
        NetworksContainer.Children.Clear();
        _renderedNodeVisuals.Clear();
        _renderedPinVisuals.Clear();
        _nodeSelectionBorders.Clear();
        _networkCardBorders.Clear();
        _emptySlotBorders.Clear();
        _liveOnlineUpdaters.Clear();
        _graphRailLines.Clear();
        _graphEmptyHintBorders.Clear();
        _graphWireVisuals.Clear();
        _graphInlineVisuals.Clear();
        _graphBoxVisuals.Clear();
        _graphBoolPinDots.Clear();
        _graphParamPinWraps.Clear();
        _graphCloseBranchBanners.Clear();
        _graphCloseArrowVisuals.Clear();
        _graphInlineCloseTargetSlots.Clear();
        _activeCloseBranchTargetDots.Clear();
        UpdateCloseBranchEscapeHook();
        UpdatePlcThemeButtonLabel();

        if (_plc is null) return;

        var pal = GetTiaPalette();
        LadderScrollViewer.Background = CreateBrush(pal.OuterBg);

        bool isOnline = _isSimulating && _plc.IsPowered && _plc.CpuState == PlcCpuState.Run && !_plc.IsDownloading;
        var nets = GetActiveNetworks();
        double viewportW = ComputeFullViewportCanvasWidth();

        for (int i = 0; i < nets.Count; i++)
        {
            int netIdx = i;
            var net = nets[i];
            var graph = LadderGraphEditorService.EnsureEditableGraph(net);
            bool isSelectedNet = netIdx == _selectedNetworkIndex;

            var card = new Border
            {
                Background = CreateBrush(pal.CanvasBg),
                BorderBrush = CreateBrush(isSelectedNet ? pal.SelectionBlue : pal.CanvasBorder),
                BorderThickness = new Thickness(0, isSelectedNet ? 1.5 : 1.0, 0, 1.0),
                Margin = new Thickness(0, 0, 0, 8),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            var cardStack = new StackPanel();

            // 1. THANH TIÊU ĐỀ NETWORK TRÀN VIỀN (Giống Ảnh 1–4: ▼ Network 1: <Title> + Duplicate / Insert / Delete)
            var hdrBorder = new Border
            {
                Background = CreateBrush(pal.HeaderBg),
                BorderBrush = CreateBrush(pal.CanvasBorder),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(8, 4, 8, 4),
                Cursor = Cursors.Hand
            };
            hdrBorder.ContextMenu = BuildGraphNetworkContextMenu(netIdx, net);

            var hdrDock = new DockPanel { LastChildFill = true };

            var rightBtns = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var btnDup = new Button
            {
                Content = "⧉",
                Width = 22,
                Height = 20,
                Padding = new Thickness(0),
                FontSize = 10.5,
                Margin = new Thickness(4, 0, 0, 0),
                ToolTip = "Nhân bản Network"
            };
            btnDup.SetResourceReference(StyleProperty, "ToolbarButtonStyle");
            btnDup.Click += (_, e) =>
            {
                e.Handled = true;
                PushUndoSnapshot();
                var clone = net.Clone(regenerateIds: true);
                nets.Insert(netIdx + 1, clone);
                _selectedNetworkIndex = netIdx + 1;
                ClearGraphSubSelection();
                NotifyProgramChanged();
                RenderNetworks();
                UpdatePropertyBarForSelectedNode();
            };

            var btnDelNet = new Button
            {
                Content = "✕",
                Width = 22,
                Height = 20,
                Padding = new Thickness(0),
                FontSize = 10,
                Margin = new Thickness(4, 0, 0, 0),
                ToolTip = LocalizationManager.Get("Str.Plc.CtxDelete")
            };
            btnDelNet.SetResourceReference(StyleProperty, "DangerToolbarButtonStyle");
            btnDelNet.Click += (_, e) =>
            {
                e.Handled = true;
                PushUndoSnapshot();
                nets.RemoveAt(netIdx);
                _selectedNetworkIndex = Math.Max(0, Math.Min(_selectedNetworkIndex, nets.Count - 1));
                ClearGraphSubSelection();
                NotifyProgramChanged();
                RenderNetworks();
                UpdatePropertyBarForSelectedNode();
            };

            rightBtns.Children.Add(btnDup);
            rightBtns.Children.Add(btnDelNet);
            DockPanel.SetDock(rightBtns, Dock.Right);
            hdrDock.Children.Add(rightBtns);

            var collapseBtn = new Button
            {
                Content = net.IsCollapsed ? "▶" : "▼",
                Width = 20,
                Height = 20,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 6, 0),
                FontSize = 9.5,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = CreateBrush(pal.HeaderFg),
                Cursor = Cursors.Hand
            };
            collapseBtn.Click += (_, e) =>
            {
                e.Handled = true;
                net.IsCollapsed = !net.IsCollapsed;
                RenderNetworks();
            };
            DockPanel.SetDock(collapseBtn, Dock.Left);
            hdrDock.Children.Add(collapseBtn);

            var numTb = new TextBlock
            {
                Text = $"Network {netIdx + 1}:",
                FontSize = 12.0,
                FontWeight = FontWeights.Bold,
                Foreground = CreateBrush(pal.HeaderFg),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            DockPanel.SetDock(numTb, Dock.Left);
            hdrDock.Children.Add(numTb);

            var titleEdit = new TextBox
            {
                Text = net.Title ?? string.Empty,
                FontSize = 11.6,
                FontWeight = FontWeights.SemiBold,
                Foreground = CreateBrush(pal.HeaderFg),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center,
                Padding = new Thickness(2, 1, 2, 1)
            };
            titleEdit.LostFocus += (_, _) =>
            {
                string next = titleEdit.Text.Trim();
                if (!string.Equals(next, net.Title, StringComparison.Ordinal))
                {
                    PushUndoSnapshot();
                    net.Title = next;
                    NotifyProgramChanged();
                }
            };
            hdrDock.Children.Add(titleEdit);

            hdrBorder.Child = hdrDock;
            hdrBorder.MouseLeftButtonDown += (_, _) =>
            {
                bool hadOverlay = HasActiveInPlaceGraphOverlay();
                _selectedNetworkIndex = netIdx;
                ClearGraphSubSelection();
                ClearInPlaceGraphOverlays();
                RefreshGraphSelectionVisuals(hadOverlay);
                UpdatePropertyBarForSelectedNode();
                Focus();
            };
            cardStack.Children.Add(hdrBorder);
            _networkCardBorders[netIdx] = card;

            if (!net.IsCollapsed)
            {
                // 2. Ô COMMENT BÊN DƯỚI TIÊU ĐỀ NETWORK (Giống Ảnh 1–4)
                var commentWrap = new Grid
                {
                    Margin = new Thickness(18, 4, 18, 4),
                    Background = CreateBrush(pal.CommentBg)
                };
                var commentBox = new TextBox
                {
                    Text = net.Comment ?? string.Empty,
                    FontSize = 10.6,
                    FontFamily = new FontFamily("Consolas"),
                    Foreground = CreateBrush(pal.HeaderFg),
                    Background = CreateBrush(pal.CommentBg),
                    BorderBrush = CreateBrush(pal.CommentBorder),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(6, 3, 6, 3),
                    AcceptsReturn = false
                };
                var commentPlaceholder = new TextBlock
                {
                    Text = "Comment",
                    FontSize = 10.4,
                    FontFamily = new FontFamily("Consolas"),
                    Foreground = CreateBrush("#94A3B8"),
                    Margin = new Thickness(8, 4, 0, 0),
                    IsHitTestVisible = false,
                    Visibility = string.IsNullOrEmpty(net.Comment) ? Visibility.Visible : Visibility.Collapsed
                };
                commentBox.TextChanged += (_, _) =>
                {
                    commentPlaceholder.Visibility = string.IsNullOrEmpty(commentBox.Text) ? Visibility.Visible : Visibility.Collapsed;
                };
                commentBox.LostFocus += (_, _) =>
                {
                    if (!string.Equals(commentBox.Text, net.Comment, StringComparison.Ordinal))
                    {
                        PushUndoSnapshot();
                        net.Comment = commentBox.Text;
                        NotifyProgramChanged();
                    }
                };
                commentWrap.Children.Add(commentBox);
                commentWrap.Children.Add(commentPlaceholder);
                cardStack.Children.Add(commentWrap);

                // Thanh thông báo khi đang ở chế độ Đóng nhánh (Close Branch Mode — bật/tắt tại chỗ, không dựng lại cây)
                bool showCloseBanner = _closingBranchSource is { } closing && closing.NetIndex == netIdx;
                var closeBanner = new Border
                {
                    Background = CreateBrush(pal.IsLight ? "#DBEAFE" : "#1E3A8A"),
                    BorderBrush = CreateBrush("#3B82F6"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4),
                    Margin = new Thickness(18, 2, 18, 4),
                    Padding = new Thickness(8, 4, 8, 4),
                    Visibility = showCloseBanner ? Visibility.Visible : Visibility.Collapsed
                };
                var bDock = new DockPanel();
                var cancelBtn = new Button
                {
                    Content = "Hủy (Esc)",
                    Padding = new Thickness(8, 1, 8, 1),
                    FontSize = 10,
                    Margin = new Thickness(8, 0, 0, 0)
                };
                cancelBtn.SetResourceReference(StyleProperty, "ToolbarButtonStyle");
                cancelBtn.Click += (_, _) => SetClosingBranchSourceInPlace(null);
                DockPanel.SetDock(cancelBtn, Dock.Right);
                bDock.Children.Add(cancelBtn);
                bDock.Children.Add(new TextBlock
                {
                    Text = "Đang đóng nhánh song song — Bấm vào bất kỳ chân vào (IN/EN/R/S1/CU/CD/LD) hoặc chân ra (Q/QU/QD/ENO/OUT) của phần tử đích để nối mạch!",
                    FontSize = 10.6,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = CreateBrush(pal.IsLight ? "#1D4ED8" : "#DBEAFE"),
                    VerticalAlignment = VerticalAlignment.Center
                });
                closeBanner.Child = bDock;
                cardStack.Children.Add(closeBanner);
                _graphCloseBranchBanners[netIdx] = closeBanner;

                // 3. CANVAS VẼ ĐỒ THỊ LADDER 2D TRỰC GIAO
                var layout = GetOrComputeGraphLayout(graph, Math.Max(680.0, viewportW - 24.0));
                var canvasBorder = new Border
                {
                    Margin = new Thickness(12, 2, 12, 10),
                    BorderBrush = CreateBrush(pal.CanvasBorder),
                    BorderThickness = new Thickness(1),
                    Background = CreateBrush(pal.CanvasBg),
                    AllowDrop = true
                };

                var canvas = new Canvas
                {
                    Width = layout.Width,
                    Height = layout.Height,
                    Background = CreateBrush(pal.CanvasBg),
                    ClipToBounds = false
                };

                PopulateGraphCanvas(canvas, net, graph, layout, netIdx, isOnline, pal);

                // Hỗ trợ kéo thả lệnh từ thư viện / Favorites trực tiếp vào Canvas
                canvasBorder.DragOver += (_, e) =>
                {
                    if (e.Data.GetDataPresent(FavoriteDragFormat))
                    {
                        e.Effects = DragDropEffects.Copy;
                        e.Handled = true;
                    }
                };
                canvasBorder.Drop += (_, e) =>
                {
                    if (e.Data.GetDataPresent(FavoriteDragFormat) && e.Data.GetData(FavoriteDragFormat) is LadderElementKind droppedKind)
                    {
                        _selectedNetworkIndex = netIdx;
                        InsertInstructionGraph(droppedKind);
                        e.Handled = true;
                    }
                };

                canvasBorder.Child = canvas;
                cardStack.Children.Add(canvasBorder);
            }

            card.Child = cardStack;
            NetworksContainer.Children.Add(card);
        }
    }

    private double ComputeFullViewportCanvasWidth()
    {
        double zoom = LadderZoomTransform?.ScaleX > 0.2 ? LadderZoomTransform.ScaleX : 1.0;
        double vw = LadderScrollViewer?.ViewportWidth > 200
            ? LadderScrollViewer.ViewportWidth
            : (LadderScrollViewer?.ActualWidth > 200 ? LadderScrollViewer.ActualWidth - 20 : 880);
        return Math.Max(680.0, (vw - 20.0) / zoom);
    }

    private void PopulateGraphCanvas(
        Canvas canvas,
        LadderNetwork net,
        LadderNetworkGraph graph,
        LadderNetworkLayout layout,
        int netIdx,
        bool isOnline,
        TiaPalette pal)
    {
        // A. THANH NGUỒN TRÁI LIỀN MẠCH (Power Rail)
        bool railSelected = _selectedNetworkIndex == netIdx &&
                            _selectedPinTarget is { NodeId: LadderNetworkGraph.PowerRailNodeId };
        var railLine = new Line
        {
            X1 = layout.RailX,
            Y1 = layout.RailTopY,
            X2 = layout.RailX,
            Y2 = layout.RailBottomY,
            Stroke = CreateBrush(isOnline ? pal.WireOnlineTrue : (railSelected ? pal.SelectionBlue : pal.WireOffline)),
            StrokeThickness = 2.6
        };
        canvas.Children.Add(railLine);
        _graphRailLines[netIdx] = railLine;
        _liveOnlineUpdaters.Add(online =>
        {
            bool selNow = _selectedNetworkIndex == netIdx &&
                          _selectedPinTarget is { NodeId: LadderNetworkGraph.PowerRailNodeId };
            railLine.Stroke = CreateBrush(online ? pal.WireOnlineTrue : (selNow ? pal.SelectionBlue : pal.WireOffline));
        });

        // Vùng bấm chọn Power Rail (để mở nhánh song song trực tiếp từ thanh nguồn như Ảnh 3: 2 khối MUL song song)
        var railHit = new Rectangle
        {
            Width = 14,
            Height = Math.Max(40, layout.RailBottomY - layout.RailTopY),
            Fill = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = "Power Rail — Bấm để chèn nhánh mới trực tiếp từ thanh nguồn trái"
        };
        Canvas.SetLeft(railHit, layout.RailX - 7);
        Canvas.SetTop(railHit, layout.RailTopY);
        railHit.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            bool hadOverlay = HasActiveInPlaceGraphOverlay();
            _selectedNetworkIndex = netIdx;
            _selectedGraphNode = null;
            _selectedConnectionId = null;
            _closingBranchSource = null;
            ClearInPlaceGraphOverlays();
            _selectedPinTarget = (LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, LadderPinVisualSide.Right);
            RefreshGraphSelectionVisuals(hadOverlay);
            UpdatePropertyBarForSelectedNode();
            Focus();
        };
        canvas.Children.Add(railHit);

        // Nếu Network rỗng -> hiển thị ô nhắc chèn
        if (graph.IsEmpty)
        {
            var stub = new Line
            {
                X1 = layout.RailX,
                Y1 = 48,
                X2 = layout.RailX + 36,
                Y2 = 48,
                Stroke = CreateBrush(isOnline ? pal.WireOnlineTrue : pal.WireOffline),
                StrokeThickness = 2.0
            };
            canvas.Children.Add(stub);

            var emptyHint = new Border
            {
                Background = CreateBrush(pal.IsLight ? "#F8FAFC" : "#1E293B"),
                BorderBrush = CreateBrush(_selectedNetworkIndex == netIdx ? pal.SelectionBlue : pal.CanvasBorder),
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(12, 6, 12, 6),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = "▶  Click / Kéo thả lệnh PLC vào đây để bắt đầu Network",
                    FontSize = 10.6,
                    Foreground = CreateBrush("#64748B")
                }
            };
            Canvas.SetLeft(emptyHint, layout.RailX + 36);
            Canvas.SetTop(emptyHint, 34);
            _graphEmptyHintBorders[netIdx] = emptyHint;
            emptyHint.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                bool hadOverlay = HasActiveInPlaceGraphOverlay();
                _selectedNetworkIndex = netIdx;
                ClearGraphSubSelection();
                ClearInPlaceGraphOverlays();
                RefreshGraphSelectionVisuals(hadOverlay);
                UpdatePropertyBarForSelectedNode();
                Focus();
            };
            canvas.Children.Add(emptyHint);
            return;
        }

        // B. CÁC ĐƯỜNG DÂY TRỰC GIAO (Orthogonal Wires — xanh lá liền nét / xanh dương đứt nét khi Online)
        foreach (var wire in layout.Wires)
        {
            bool wireSelected = string.Equals(_selectedConnectionId, wire.Connection.Id, StringComparison.OrdinalIgnoreCase);
            bool wireActive = isOnline && _plc!.Runtime.LiveConnectionStates.GetValueOrDefault(wire.Connection.Id);

            var ptCol = new PointCollection(wire.Points.Select(p => new Point(p.X, p.Y)));
            var poly = new Polyline
            {
                Points = ptCol,
                StrokeThickness = wireSelected ? 2.6 : 1.9,
                StrokeLineJoin = PenLineJoin.Miter
            };
            ApplyTiaWireBrush(poly, isOnline, wireActive, wireSelected, pal);
            canvas.Children.Add(poly);

            var capturedConn = wire.Connection;
            _liveOnlineUpdaters.Add(online =>
            {
                bool act = online && _plc is not null && _plc.Runtime.LiveConnectionStates.GetValueOrDefault(capturedConn.Id);
                bool selNow = string.Equals(_selectedConnectionId, capturedConn.Id, StringComparison.OrdinalIgnoreCase);
                ApplyTiaWireBrush(poly, online, act, selNow, pal);
            });

            // Khung đánh dấu con trỏ chọn trên dây (giống hình chữ nhật xanh lam trên dây đầu vào ở Ảnh 1!)
            var cursorBox = new Rectangle
            {
                Width = 18,
                Height = 6,
                Fill = CreateBrush("#552563EB"),
                Stroke = CreateBrush(pal.SelectionBlue),
                StrokeThickness = 1.2,
                IsHitTestVisible = false,
                Visibility = wireSelected ? Visibility.Visible : Visibility.Collapsed
            };
            Canvas.SetLeft(cursorBox, wire.MidPoint.X - 9);
            Canvas.SetTop(cursorBox, wire.MidPoint.Y - 3);
            canvas.Children.Add(cursorBox);
            _graphWireVisuals.Add(new GraphWireVisual(netIdx, capturedConn.Id, poly, cursorBox));

            // Vùng hit-test ẩn rộng 12px để bấm chọn dây dẫn dễ dàng
            var hitPoly = new Polyline
            {
                Points = ptCol,
                Stroke = Brushes.Transparent,
                StrokeThickness = 12,
                Cursor = Cursors.Hand,
                ToolTip = $"Dây nối {capturedConn.FromNodeId}.{capturedConn.FromPin} → {capturedConn.ToNodeId}.{capturedConn.ToPin}\n(Bấm để chọn vị trí chèn hoặc mở nhánh song song)"
            };
            hitPoly.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                if (_closingBranchSource is { } closing && closing.NetIndex == netIdx)
                {
                    if (!capturedConn.FromNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase))
                    {
                        var wireTarget = new CloseTarget(
                            CloseTargetKind.WireSplit,
                            capturedConn.ToNodeId,
                            capturedConn.ToPin,
                            capturedConn.Id,
                            wire.MidPoint);
                        CompleteCloseOpenBranchTarget(net, closing, in wireTarget);
                    }
                    else
                    {
                        CompleteCloseOpenBranch(net, closing, capturedConn.FromNodeId, capturedConn.FromPin, isOutputPin: true);
                    }
                    return;
                }

                bool hadOverlay = HasActiveInPlaceGraphOverlay();
                _selectedNetworkIndex = netIdx;
                _selectedGraphNode = null;
                _selectedPinTarget = null;
                _closingBranchSource = null;
                ClearInPlaceGraphOverlays();
                _selectedConnectionId = capturedConn.Id;
                RefreshGraphSelectionVisuals(hadOverlay);
                UpdatePropertyBarForSelectedNode();
                Focus();
            };
            hitPoly.ContextMenu = BuildWireContextMenu(net, netIdx, capturedConn);
            canvas.Children.Add(hitPoly);
        }

        // C. CÁC PHẦN TỬ LADDER (Nhánh rỗng OpenBranchStub, Tiếp điểm, Cuộn hút, Khối hàm nhiều chân, BranchJunction)
        foreach (var nl in layout.Nodes)
        {
            if (nl.Node.Kind == LadderElementKind.OpenBranchStub)
            {
                RenderStubOnCanvas(canvas, net, graph, layout, nl, netIdx, isOnline, pal);
            }
            else if (nl.IsJunction)
            {
                RenderJunctionOnCanvas(canvas, nl, isOnline, pal);
            }
            else if (nl.IsInlineGlyph)
            {
                RenderInlineNodeOnCanvas(canvas, net, nl, netIdx, isOnline, pal);
            }
            else
            {
                RenderFunctionBoxOnCanvas(canvas, net, nl, netIdx, isOnline, pal);
            }
        }

        // D. NÚT MŨI TÊN ĐÓNG NHÁNH (CLOSE BRANCH ARROW — Bấm đơn 2 bước hoặc Kéo thả tự do >= 4px)
        foreach (var ob in layout.OpenBranches)
        {
            bool isActiveClosing = _closingBranchSource is { } c &&
                                   c.NetIndex == netIdx &&
                                   c.TailNodeId.Equals(ob.TailNodeId, StringComparison.OrdinalIgnoreCase);

            var leadLine = new Line
            {
                X1 = ob.X - 16,
                Y1 = ob.Y,
                X2 = ob.X - 7,
                Y2 = ob.Y,
                Stroke = CreateBrush(isOnline ? pal.WireOnlineFalse : pal.WireOffline),
                StrokeThickness = 1.8
            };
            canvas.Children.Add(leadLine);

            var arrowHandle = CreateCloseBranchArrowVisual(isActiveClosing,
                "Đóng nhánh song song (Close Branch) — Kéo thả tới chân đích / dây nối, hoặc bấm để chọn điểm đích");
            Canvas.SetLeft(arrowHandle, ob.X - 8);
            Canvas.SetTop(arrowHandle, ob.Y - 8.5);
            AttachDragCloseBehavior(
                arrowHandle, canvas, net, graph, layout, netIdx,
                ob.TailNodeId, ob.TailPin,
                new SimPoint(ob.X, ob.Y),
                isStub: false, stubNode: null, pal);
            canvas.Children.Add(arrowHandle);
            _graphCloseArrowVisuals.Add(new GraphCloseArrowVisual(netIdx, ob.TailNodeId, arrowHandle));
        }

        // E. IN-PLACE OVERLAYS TRÊN CANVAS (Dropdown đổi loại tiếp điểm Ảnh 7 & Ô nhập nhanh tham số PT/PV tại chỗ)
        RenderInPlaceCanvasOverlays(canvas, layout, pal);
    }

    private static void ApplyTiaWireBrush(Shape shape, bool isOnline, bool isActive, bool isSelected, TiaPalette pal)
    {
        if (isOnline)
        {
            shape.Stroke = CreateBrush(isActive ? pal.WireOnlineTrue : pal.WireOnlineFalse);
            shape.StrokeDashArray = isActive ? null : DashedFalseWire;
        }
        else
        {
            shape.Stroke = CreateBrush(isSelected ? pal.SelectionBlue : pal.WireOffline);
            shape.StrokeDashArray = null;
        }
    }

    private static void ApplyTiaWireBrush(
        Shape shape,
        bool isOnline,
        bool isActive,
        bool isSelected,
        Brush wireOnlineTrueBrush,
        Brush wireOnlineFalseBrush,
        Brush selectionBlueBrush,
        Brush wireOfflineBrush)
    {
        if (isOnline)
        {
            shape.Stroke = isActive ? wireOnlineTrueBrush : wireOnlineFalseBrush;
            shape.StrokeDashArray = isActive ? null : DashedFalseWire;
        }
        else
        {
            shape.Stroke = isSelected ? selectionBlueBrush : wireOfflineBrush;
            shape.StrokeDashArray = null;
        }
    }

    private void RenderStubOnCanvas(
        Canvas canvas,
        LadderNetwork net,
        LadderNetworkGraph graph,
        LadderNetworkLayout layout,
        LadderNodeLayout nl,
        int netIdx,
        bool isOnline,
        TiaPalette pal)
    {
        var node = nl.Node;
        bool isSelected = ReferenceEquals(_selectedGraphNode, node);
        bool pIn = isOnline && _plc!.Runtime.LiveNodePowerIn.GetValueOrDefault(node.Id);
        bool isActiveClosing = _closingBranchSource is { } c &&
                               c.NetIndex == netIdx &&
                               c.TailNodeId.Equals(node.Id, StringComparison.OrdinalIgnoreCase);

        double wireY = nl.PrimaryFlowY;
        const double leadLen = 16.0;

        // Khung chọn màu xanh lam bao quanh nhánh rỗng — đăng ký vào _graphInlineVisuals để cập nhật chọn tại chỗ mượt mà
        var selBox = new Border
        {
            Width = leadLen + 23.0,
            Height = 25.0,
            CornerRadius = new CornerRadius(3),
            BorderThickness = new Thickness(isSelected ? 1.4 : 0),
            BorderBrush = CreateBrush(pal.SelectionBlue),
            Background = isSelected ? CreateBrush(pal.IsLight ? "#182563EB" : "#2238BDF8") : Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = "Nhánh rỗng đang hở — Chèn lệnh PLC vào đầu nhánh, nhấn Delete để xóa, hoặc kéo nút » để đóng nhánh"
        };
        Canvas.SetLeft(selBox, nl.X - 2.0);
        Canvas.SetTop(selBox, wireY - 12.5);
        selBox.ContextMenu = BuildStubContextMenu(net, node, netIdx);
        selBox.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            SelectGraphNode(netIdx, node);
        };
        canvas.Children.Add(selBox);
        _renderedNodeVisuals[node.Id] = selBox;

        // Đoạn dây dẫn ngang 16px nối từ điểm rẽ nhánh tới nút mũi tên »
        var leadLine = new Line
        {
            X1 = nl.X,
            Y1 = wireY,
            X2 = nl.X + leadLen,
            Y2 = wireY,
            StrokeThickness = 1.9,
            IsHitTestVisible = false
        };
        ApplyTiaWireBrush(leadLine, isOnline, pIn, isSelected, pal);
        canvas.Children.Add(leadLine);

        _liveOnlineUpdaters.Add(online =>
        {
            bool pi = online && _plc is not null && _plc.Runtime.LiveNodePowerIn.GetValueOrDefault(node.Id);
            bool selNow = ReferenceEquals(_selectedGraphNode, node);
            ApplyTiaWireBrush(leadLine, online, pi, selNow, pal);
        });

        _graphInlineVisuals[node.Id] = new GraphInlineVisual(node, selBox, leadLine, null, null);

        // Nút mũi tên xanh » (17x17 px) — bấm đơn 2 bước hoặc kéo thả tự do >= 4px để đóng nhánh
        var arrowHandle = CreateCloseBranchArrowVisual(isActiveClosing,
            "Nhánh rỗng đang hở — Kéo thả » tới chân đích / dây nối để đóng nhánh, hoặc bấm để chọn điểm đích");
        arrowHandle.ContextMenu = BuildStubContextMenu(net, node, netIdx);
        Canvas.SetLeft(arrowHandle, nl.X + leadLen);
        Canvas.SetTop(arrowHandle, wireY - 8.5);
        AttachDragCloseBehavior(
            arrowHandle, canvas, net, graph, layout, netIdx,
            node.Id, PlcPinNames.Out,
            new SimPoint(nl.X + leadLen + 8.5, wireY),
            isStub: true, stubNode: node, pal);
        canvas.Children.Add(arrowHandle);
        _graphCloseArrowVisuals.Add(new GraphCloseArrowVisual(netIdx, node.Id, arrowHandle));
    }

    private static Border CreateCloseBranchArrowVisual(bool isActiveClosing, string toolTip)
    {
        return new Border
        {
            Width = 17,
            Height = 17,
            CornerRadius = new CornerRadius(2),
            Background = isActiveClosing ? GraphCloseArrowActiveBgBrush : GraphCloseArrowIdleBgBrush,
            BorderBrush = isActiveClosing ? GraphCloseArrowActiveBorderBrush : GraphCloseArrowIdleBorderBrush,
            BorderThickness = new Thickness(isActiveClosing ? 1.8 : 1.0),
            Cursor = Cursors.Hand,
            ToolTip = toolTip,
            Child = new TextBlock
            {
                Text = "»",
                Foreground = Brushes.White,
                FontSize = 10.5,
                FontWeight = FontWeights.ExtraBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -1.5, 0, 0),
                IsHitTestVisible = false
            }
        };
    }

    private ContextMenu BuildStubContextMenu(LadderNetwork net, LadderGraphNode stub, int netIdx)
    {
        var cm = new ContextMenu();
        var closeItem = new MenuItem { Header = "Đóng nhánh song song (Close Branch)", InputGestureText = "F9" };
        closeItem.Click += (_, _) =>
        {
            _selectedNetworkIndex = netIdx;
            _selectedGraphNode = stub;
            SetClosingBranchSourceInPlace((netIdx, stub.Id, PlcPinNames.Out));
            UpdatePropertyBarForSelectedNode();
        };
        cm.Items.Add(closeItem);

        var delItem = new MenuItem { Header = "Xóa nhánh rỗng", InputGestureText = "Delete", Foreground = CreateBrush("#EF4444") };
        delItem.Click += (_, _) =>
        {
            _selectedNetworkIndex = netIdx;
            _selectedGraphNode = stub;
            DeleteSelectionGraph();
        };
        cm.Items.Add(delItem);
        return cm;
    }

    private void AttachDragCloseBehavior(
        Border arrowHandle,
        Canvas canvas,
        LadderNetwork net,
        LadderNetworkGraph graph,
        LadderNetworkLayout layout,
        int netIdx,
        string tailNodeId,
        string tailPin,
        SimPoint anchorPoint,
        bool isStub,
        LadderGraphNode? stubNode,
        TiaPalette pal)
    {
        arrowHandle.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            CancelDragCloseSession();

            _dragCloseSession = new DragCloseSession
            {
                NetIdx = netIdx,
                Net = net,
                Graph = graph,
                Layout = layout,
                Canvas = canvas,
                Palette = pal,
                TailNodeId = tailNodeId,
                TailPin = tailPin,
                IsStub = isStub,
                StubNode = stubNode,
                AnchorPoint = anchorPoint,
                StartCanvasPoint = e.GetPosition(canvas),
                CaptureElement = arrowHandle
            };

            arrowHandle.CaptureMouse();
            Focus();
        };

        arrowHandle.MouseMove += (_, e) =>
        {
            var s = _dragCloseSession;
            if (s is null || !ReferenceEquals(s.CaptureElement, arrowHandle))
                return;

            e.Handled = true;
            Point cur = e.GetPosition(s.Canvas);
            double zoom = LadderZoomTransform?.ScaleX > 0.2 ? LadderZoomTransform.ScaleX : 1.0;

            if (!s.IsDragging)
            {
                double dx = cur.X - s.StartCanvasPoint.X;
                double dy = cur.Y - s.StartCanvasPoint.Y;
                double screenDist = Math.Sqrt(dx * dx + dy * dy) * zoom;
                if (screenDist < DragCloseThresholdPx)
                    return;

                BeginActiveDragCloseSession(s);
            }

            UpdateDragClosePreview(s, cur, zoom);
        };

        arrowHandle.MouseLeftButtonUp += (_, e) =>
        {
            var s = _dragCloseSession;
            if (s is null || !ReferenceEquals(s.CaptureElement, arrowHandle))
                return;

            e.Handled = true;
            _dragCloseSession = null;
            RemoveDragCloseOverlays(s);
            arrowHandle.Cursor = Cursors.Hand;
            if (arrowHandle.IsMouseCaptured)
                arrowHandle.ReleaseMouseCapture();

            if (!s.IsDragging)
            {
                // Bấm đơn (< 4 px): giữ nguyên chế độ chọn điểm đích đóng nhánh 2 bước
                _selectedNetworkIndex = s.NetIdx;
                if (s.StubNode is not null)
                {
                    _selectedGraphNode = s.StubNode;
                    _selectedConnectionId = null;
                    _selectedPinTarget = null;
                }

                bool wasActive = _closingBranchSource is { } curClose &&
                                 curClose.NetIndex == s.NetIdx &&
                                 curClose.TailNodeId.Equals(s.TailNodeId, StringComparison.OrdinalIgnoreCase);
                SetClosingBranchSourceInPlace(wasActive ? null : (s.NetIdx, s.TailNodeId, s.TailPin));
                UpdatePropertyBarForSelectedNode();
                return;
            }

            // Thả chuột sau khi kéo >= 4 px
            if (s.HasHoverCandidate && s.HoverOk)
            {
                try
                {
                    PushUndoSnapshot();
                    bool applied = LadderBranchCloseService.ApplyClose(s.Net, s.TailNodeId, s.TailPin, in s.HoveredTarget);
                    if (applied)
                    {
                        s.Graph.IncrementStructureVersion();
                        _closingBranchSource = null;
                        if (s.IsStub && ReferenceEquals(_selectedGraphNode, s.StubNode))
                            _selectedGraphNode = s.Graph.FindNode(s.HoveredTarget.TargetNodeId);
                        NotifyProgramChanged();
                        RenderNetworks();
                        UpdatePropertyBarForSelectedNode();
                        StatusMessageChanged?.Invoke("Đã đóng nhánh song song thành công.");
                    }
                }
                catch (Exception ex)
                {
                    StatusMessageChanged?.Invoke($"Không thể đóng nhánh: {ex.Message}");
                    RenderNetworks();
                }
            }
        };

        arrowHandle.LostMouseCapture += (_, _) =>
        {
            if (_dragCloseSession is { } s && ReferenceEquals(s.CaptureElement, arrowHandle))
                CancelDragCloseSession();
        };
    }

    private void BeginActiveDragCloseSession(DragCloseSession s)
    {
        s.IsDragging = true;
        s.CaptureElement.Cursor = Cursors.Cross;

        LadderBranchCloseService.CollectTargets(s.Graph, s.Layout, s.TailNodeId, s.TailPin, _dragCloseTargets);

        s.PreviewBlueBrush = CreateBrush(s.Palette.IsLight ? "#2563EB" : "#38BDF8");
        s.PreviewGreenBrush = CreateBrush("#22C55E");

        var pts = new PointCollection(4)
        {
            new Point(s.AnchorPoint.X, s.AnchorPoint.Y),
            new Point(s.AnchorPoint.X, s.AnchorPoint.Y),
            new Point(s.AnchorPoint.X, s.AnchorPoint.Y),
            new Point(s.AnchorPoint.X, s.AnchorPoint.Y)
        };

        s.PreviewLine = new Polyline
        {
            Points = pts,
            Stroke = s.PreviewBlueBrush,
            StrokeThickness = 2.3,
            StrokeDashArray = DashedFalseWire,
            StrokeLineJoin = PenLineJoin.Miter,
            IsHitTestVisible = false
        };
        Panel.SetZIndex(s.PreviewLine, 200);
        s.Canvas.Children.Add(s.PreviewLine);

        s.TargetGlowRing = new Ellipse
        {
            Width = 18,
            Height = 18,
            Fill = CreateBrush("#3322C55E"),
            Stroke = s.PreviewGreenBrush,
            StrokeThickness = 2.2,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed
        };
        Panel.SetZIndex(s.TargetGlowRing, 201);
        s.Canvas.Children.Add(s.TargetGlowRing);

        s.TargetGlowDot = new Ellipse
        {
            Width = 8,
            Height = 8,
            Fill = s.PreviewGreenBrush,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed
        };
        Panel.SetZIndex(s.TargetGlowDot, 202);
        s.Canvas.Children.Add(s.TargetGlowDot);

        s.ForbiddenBadge = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            Background = CreateBrush(s.Palette.IsLight ? "#EEFFFFFF" : "#EE0F172A"),
            BorderBrush = CreateBrush("#EF4444"),
            BorderThickness = new Thickness(1.2),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
            Child = new TextBlock
            {
                Text = "⊘",
                Foreground = CreateBrush("#EF4444"),
                FontSize = 13,
                FontWeight = FontWeights.ExtraBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -1, 0, 0)
            }
        };
        Panel.SetZIndex(s.ForbiddenBadge, 203);
        s.Canvas.Children.Add(s.ForbiddenBadge);
    }

    private void UpdateDragClosePreview(DragCloseSession s, Point cur, double zoom)
    {
        if (s.PreviewLine is null || s.TargetGlowRing is null || s.TargetGlowDot is null || s.ForbiddenBadge is null)
            return;

        double hitRadius = DragCloseHitRadiusPx / zoom;
        if (TryFindDragCloseCandidate(s.Layout, cur.X, cur.Y, hitRadius, out var candidate))
        {
            if (!s.HasHoverCandidate || !SameCloseTarget(in s.HoveredTarget, in candidate))
            {
                var check = LadderBranchCloseService.Validate(s.Graph, s.TailNodeId, s.TailPin, in candidate);
                s.HasHoverCandidate = true;
                s.HoveredTarget = candidate;
                s.HoverOk = check.IsValid;
            }
        }
        else
        {
            s.HasHoverCandidate = false;
            s.HoverOk = false;
        }

        SimPoint endPt = (s.HasHoverCandidate && s.HoverOk)
            ? s.HoveredTarget.AnchorPoint
            : new SimPoint(cur.X, cur.Y);

        LadderBranchCloseService.BuildPreviewPoints(s.AnchorPoint, endPt, _dragPreviewPoints4);
        var pts = s.PreviewLine.Points;
        for (int i = 0; i < 4; i++)
            pts[i] = new Point(_dragPreviewPoints4[i].X, _dragPreviewPoints4[i].Y);

        if (s.HasHoverCandidate && s.HoverOk)
        {
            s.PreviewLine.Stroke = s.PreviewGreenBrush;
            s.PreviewLine.StrokeDashArray = null;

            Canvas.SetLeft(s.TargetGlowRing, s.HoveredTarget.AnchorPoint.X - 9.0);
            Canvas.SetTop(s.TargetGlowRing, s.HoveredTarget.AnchorPoint.Y - 9.0);
            s.TargetGlowRing.Visibility = Visibility.Visible;

            Canvas.SetLeft(s.TargetGlowDot, s.HoveredTarget.AnchorPoint.X - 4.0);
            Canvas.SetTop(s.TargetGlowDot, s.HoveredTarget.AnchorPoint.Y - 4.0);
            s.TargetGlowDot.Visibility = Visibility.Visible;

            s.ForbiddenBadge.Visibility = Visibility.Collapsed;
        }
        else if (s.HasHoverCandidate)
        {
            s.PreviewLine.Stroke = s.PreviewBlueBrush;
            s.PreviewLine.StrokeDashArray = DashedFalseWire;

            s.TargetGlowRing.Visibility = Visibility.Collapsed;
            s.TargetGlowDot.Visibility = Visibility.Collapsed;

            Canvas.SetLeft(s.ForbiddenBadge, cur.X + 10.0);
            Canvas.SetTop(s.ForbiddenBadge, cur.Y - 22.0);
            s.ForbiddenBadge.Visibility = Visibility.Visible;
        }
        else
        {
            s.PreviewLine.Stroke = s.PreviewBlueBrush;
            s.PreviewLine.StrokeDashArray = DashedFalseWire;

            s.TargetGlowRing.Visibility = Visibility.Collapsed;
            s.TargetGlowDot.Visibility = Visibility.Collapsed;
            s.ForbiddenBadge.Visibility = Visibility.Collapsed;
        }
    }

    private bool TryFindDragCloseCandidate(
        LadderNetworkLayout layout,
        double cursorX,
        double cursorY,
        double hitRadius,
        out CloseTarget matched)
    {
        double hitRadiusSq = hitRadius * hitRadius;
        double bestDistSq = double.MaxValue;
        bool found = false;
        matched = default;

        // 1. Ưu tiên bắt dính các chân đích hợp lệ (InputPin / AfterOutputPin) từ CollectTargets
        for (int i = 0; i < _dragCloseTargets.Count; i++)
        {
            var t = _dragCloseTargets[i];
            if (t.Kind == CloseTargetKind.WireSplit)
                continue;

            double dx = t.AnchorPoint.X - cursorX;
            double dy = t.AnchorPoint.Y - cursorY;
            double dSq = dx * dx + dy * dy;
            if (dSq <= hitRadiusSq && dSq < bestDistSq)
            {
                bestDistSq = dSq;
                matched = t;
                found = true;
            }
        }
        if (found)
            return true;

        // 2. Bắt dính điểm chia dây hợp lệ (WireSplit) trong CollectTargets (theo cả trung điểm lẫn đoạn dây)
        var wires = layout.Wires;
        for (int i = 0; i < _dragCloseTargets.Count; i++)
        {
            var t = _dragCloseTargets[i];
            if (t.Kind != CloseTargetKind.WireSplit)
                continue;

            double dx = t.AnchorPoint.X - cursorX;
            double dy = t.AnchorPoint.Y - cursorY;
            double dSq = dx * dx + dy * dy;

            if (dSq > hitRadiusSq && !string.IsNullOrEmpty(t.ConnectionId))
            {
                for (int w = 0; w < wires.Count; w++)
                {
                    if (wires[w].Connection.Id.Equals(t.ConnectionId, StringComparison.OrdinalIgnoreCase))
                    {
                        double segDistSq = DistanceToPolylineSegmentsSq(wires[w].Points, cursorX, cursorY);
                        if (segDistSq < dSq) dSq = segDistSq;
                        break;
                    }
                }
            }

            if (dSq <= hitRadiusSq && dSq < bestDistSq)
            {
                bestDistSq = dSq;
                matched = t;
                found = true;
            }
        }
        if (found)
            return true;

        // 3. Kiểm tra các chân/dây KHÔNG hợp lệ trên Canvas để hiển thị biểu tượng cấm ⊘ khi trỏ vào vùng cấm hoặc gây vòng lặp
        var nodes = layout.Nodes;
        for (int i = 0; i < nodes.Count; i++)
        {
            var nl = nodes[i];
            if (nl.Node.Kind == LadderElementKind.OpenBranchStub)
                continue;

            var leftPins = nl.LeftPins;
            for (int p = 0; p < leftPins.Count; p++)
            {
                var pin = leftPins[p];
                if (pin.Category != PlcPinCategory.BooleanFlow) continue;
                double dx = pin.AnchorX - cursorX;
                double dy = pin.AnchorY - cursorY;
                double dSq = dx * dx + dy * dy;
                if (dSq <= hitRadiusSq && dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    matched = new CloseTarget(CloseTargetKind.InputPin, nl.Node.Id, pin.PinName, null, new SimPoint(pin.AnchorX, pin.AnchorY));
                    found = true;
                }
            }

            var rightPins = nl.RightPins;
            for (int p = 0; p < rightPins.Count; p++)
            {
                var pin = rightPins[p];
                if (pin.Category != PlcPinCategory.BooleanFlow) continue;
                double dx = pin.AnchorX - cursorX;
                double dy = pin.AnchorY - cursorY;
                double dSq = dx * dx + dy * dy;
                if (dSq <= hitRadiusSq && dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    matched = new CloseTarget(CloseTargetKind.AfterOutputPin, nl.Node.Id, pin.PinName, null, new SimPoint(pin.AnchorX, pin.AnchorY));
                    found = true;
                }
            }
        }
        if (found)
            return true;

        for (int w = 0; w < wires.Count; w++)
        {
            var wire = wires[w];
            double segDistSq = DistanceToPolylineSegmentsSq(wire.Points, cursorX, cursorY);
            if (segDistSq <= hitRadiusSq && segDistSq < bestDistSq)
            {
                bestDistSq = segDistSq;
                matched = new CloseTarget(
                    CloseTargetKind.WireSplit,
                    wire.Connection.ToNodeId,
                    wire.Connection.ToPin,
                    wire.Connection.Id,
                    wire.MidPoint);
                found = true;
            }
        }

        return found;
    }

    private static bool SameCloseTarget(in CloseTarget a, in CloseTarget b) =>
        a.Kind == b.Kind &&
        string.Equals(a.TargetNodeId, b.TargetNodeId, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(a.TargetPin, b.TargetPin, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(a.ConnectionId, b.ConnectionId, StringComparison.OrdinalIgnoreCase);

    private static double DistanceToPolylineSegmentsSq(IReadOnlyList<SimPoint> points, double px, double py)
    {
        double best = double.MaxValue;
        for (int i = 0; i < points.Count - 1; i++)
        {
            var a = points[i];
            var b = points[i + 1];
            double abx = b.X - a.X;
            double aby = b.Y - a.Y;
            double lenSq = abx * abx + aby * aby;
            double t = lenSq > 1e-6 ? Math.Clamp(((px - a.X) * abx + (py - a.Y) * aby) / lenSq, 0.0, 1.0) : 0.0;
            double projX = a.X + t * abx;
            double projY = a.Y + t * aby;
            double dx = px - projX;
            double dy = py - projY;
            double dSq = dx * dx + dy * dy;
            if (dSq < best) best = dSq;
        }
        return best;
    }

    private static void RemoveDragCloseOverlays(DragCloseSession s)
    {
        if (s.PreviewLine is not null) s.Canvas.Children.Remove(s.PreviewLine);
        if (s.TargetGlowRing is not null) s.Canvas.Children.Remove(s.TargetGlowRing);
        if (s.TargetGlowDot is not null) s.Canvas.Children.Remove(s.TargetGlowDot);
        if (s.ForbiddenBadge is not null) s.Canvas.Children.Remove(s.ForbiddenBadge);
        s.PreviewLine = null;
        s.TargetGlowRing = null;
        s.TargetGlowDot = null;
        s.ForbiddenBadge = null;
    }

    private void CancelDragCloseSession()
    {
        var s = _dragCloseSession;
        if (s is null)
            return;

        _dragCloseSession = null;
        RemoveDragCloseOverlays(s);
        s.CaptureElement.Cursor = Cursors.Hand;
        if (s.CaptureElement.IsMouseCaptured)
            s.CaptureElement.ReleaseMouseCapture();
    }

    private void RenderJunctionOnCanvas(Canvas canvas, LadderNodeLayout nl, bool isOnline, TiaPalette pal)
    {
        bool act = isOnline && _plc!.Runtime.LiveNodePowerOut.GetValueOrDefault(nl.Node.Id);
        var dot = new Ellipse
        {
            Width = 6,
            Height = 6,
            Fill = CreateBrush(isOnline ? (act ? pal.WireOnlineTrue : pal.WireOnlineFalse) : pal.WireOffline)
        };
        Canvas.SetLeft(dot, nl.X + nl.Width * 0.5 - 3);
        Canvas.SetTop(dot, nl.PrimaryFlowY - 3);
        canvas.Children.Add(dot);

        var capturedId = nl.Node.Id;
        _liveOnlineUpdaters.Add(online =>
        {
            bool a = online && _plc is not null && _plc.Runtime.LiveNodePowerOut.GetValueOrDefault(capturedId);
            dot.Fill = CreateBrush(online ? (a ? pal.WireOnlineTrue : pal.WireOnlineFalse) : pal.WireOffline);
        });
    }

    private void RenderInlineNodeOnCanvas(
        Canvas canvas,
        LadderNetwork net,
        LadderNodeLayout nl,
        int netIdx,
        bool isOnline,
        TiaPalette pal)
    {
        var node = nl.Node;
        var meta = PlcInstructionCatalog.Get(node.Kind);
        bool isSelected = ReferenceEquals(_selectedGraphNode, node);
        bool pIn = isOnline && _plc!.Runtime.LiveNodePowerIn.GetValueOrDefault(node.Id);
        bool pOut = isOnline && _plc!.Runtime.LiveNodePowerOut.GetValueOrDefault(node.Id);

        // Khung chọn nhẹ bao quanh phần tử
        var selBox = new Border
        {
            Width = nl.Width,
            Height = nl.Height + 24,
            CornerRadius = new CornerRadius(3),
            BorderThickness = new Thickness(isSelected ? 1.4 : 0),
            BorderBrush = CreateBrush(pal.SelectionBlue),
            Background = isSelected ? CreateBrush(pal.IsLight ? "#182563EB" : "#2238BDF8") : Brushes.Transparent,
            Cursor = Cursors.Hand
        };
        Canvas.SetLeft(selBox, nl.X);
        Canvas.SetTop(selBox, nl.Y - 22);
        selBox.ContextMenu = BuildGraphNodeContextMenu(net, node, netIdx);
        selBox.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            if (_closingBranchSource is { } closing && closing.NetIndex == netIdx)
            {
                CompleteCloseOpenBranch(net, closing, node.Id, PlcPinSchema.GetPrimaryFlowInputPin(node.Kind), isOutputPin: false);
                return;
            }
            SelectGraphNode(netIdx, node);
            if (IsDoubleClickEvent(e, $"GNODE:{node.Id}"))
                OpenGraphAutocompletePopup(selBox, node, "__OPERAND__");
        };
        canvas.Children.Add(selBox);
        _renderedNodeVisuals[node.Id] = selBox;

        // 1. Nhãn địa chỉ (%M0.0) & Ký hiệu ("ON") phía trên tiếp điểm/cuộn hút
        var (absAddr, quotedSym) = _plc!.DraftProgram.FormatDisplayPair(node.Operand, node.SymbolName);
        var (line1, line2) = _plc.DraftProgram.FormatForDisplayMode(node.Operand, node.SymbolName, _displayMode);
        bool isUndef = absAddr == "<???>";

        var lblStack = new StackPanel { Width = nl.Width + 24, HorizontalAlignment = HorizontalAlignment.Center };
        lblStack.Children.Add(new TextBlock
        {
            Text = string.IsNullOrWhiteSpace(line1) ? "<???>" : line1,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 10.2,
            FontWeight = FontWeights.Bold,
            Foreground = CreateBrush(isUndef ? "#EF4444" : pal.AddrTeal),
            TextAlignment = TextAlignment.Center
        });
        if (!string.IsNullOrEmpty(line2))
        {
            lblStack.Children.Add(new TextBlock
            {
                Text = line2,
                FontSize = 9.6,
                FontWeight = FontWeights.SemiBold,
                Foreground = CreateBrush(pal.SymbolFg),
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }

        var lblBtn = new Border
        {
            Child = lblStack,
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = "Nhấp đúp để đổi địa chỉ / chọn Tag PLC"
        };
        lblBtn.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            SelectGraphNode(netIdx, node);
            if (isUndef || IsDoubleClickEvent(e, $"GNODE:{node.Id}"))
                OpenGraphAutocompletePopup(lblBtn, node, "__OPERAND__");
        };
        Canvas.SetLeft(lblBtn, nl.X - 12);
        Canvas.SetTop(lblBtn, nl.Y - 18);
        canvas.Children.Add(lblBtn);

        // 2. Đường dây dẫn vào/ra + Ký hiệu Vector tiếp điểm / cuộn hút sắc nét
        double wireY = nl.PrimaryFlowY;
        double glyphW = 36.0;
        double glyphLeft = nl.X + (nl.Width - glyphW) * 0.5;

        var leftStub = new Line { X1 = nl.X, Y1 = wireY, X2 = glyphLeft, Y2 = wireY, StrokeThickness = 1.9 };
        var rightStub = new Line { X1 = glyphLeft + glyphW, Y1 = wireY, X2 = nl.X + nl.Width, Y2 = wireY, StrokeThickness = 1.9 };
        ApplyTiaWireBrush(leftStub, isOnline, pIn, isSelected, pal);
        ApplyTiaWireBrush(rightStub, isOnline, pOut, isSelected, pal);
        canvas.Children.Add(leftStub);
        canvas.Children.Add(rightStub);

        // Đuôi kết thúc ngắn sau cuộn hút (giống TIA Portal Ảnh 1: -( )-| )
        if (nl.IsRightAlignedOutput)
        {
            var tailH = new Line { X1 = nl.X + nl.Width, Y1 = wireY, X2 = nl.X + nl.Width + 14, Y2 = wireY, StrokeThickness = 1.9 };
            var tailTick = new Line { X1 = nl.X + nl.Width + 14, Y1 = wireY - 4, X2 = nl.X + nl.Width + 14, Y2 = wireY + 4, StrokeThickness = 2.0 };
            ApplyTiaWireBrush(tailH, isOnline, pOut, false, pal);
            ApplyTiaWireBrush(tailTick, isOnline, pOut, false, pal);
            canvas.Children.Add(tailH);
            canvas.Children.Add(tailTick);
            _liveOnlineUpdaters.Add(online =>
            {
                bool po = online && _plc is not null && _plc.Runtime.LiveNodePowerOut.GetValueOrDefault(node.Id);
                ApplyTiaWireBrush(tailH, online, po, false, pal);
                ApplyTiaWireBrush(tailTick, online, po, false, pal);
            });
        }

        var (glyphVis, updateGlyphOnline) = CreateTiaInlineVector(node.Kind, meta?.BoxHeader ?? node.Kind.ToString(), isOnline, pOut, pal);
        Canvas.SetLeft(glyphVis, glyphLeft);
        Canvas.SetTop(glyphVis, wireY - 12);
        glyphVis.IsHitTestVisible = false;
        canvas.Children.Add(glyphVis);

        _liveOnlineUpdaters.Add(online =>
        {
            bool pi = online && _plc is not null && _plc.Runtime.LiveNodePowerIn.GetValueOrDefault(node.Id);
            bool po = online && _plc is not null && _plc.Runtime.LiveNodePowerOut.GetValueOrDefault(node.Id);
            bool selNow = ReferenceEquals(_selectedGraphNode, node);
            ApplyTiaWireBrush(leftStub, online, pi, selNow, pal);
            ApplyTiaWireBrush(rightStub, online, po, selNow, pal);
            updateGlyphOnline(online, po);
        });

        // 3. MENU CHUYỂN NHANH TIẾP ĐIỂM TẠI CHỖ (Ảnh 7: --||--, --|/|--, --|P|--, --|N|--)
        Button? switchBtn = null;
        if (LadderGraphEditorService.IsSwitchableContact(node.Kind))
        {
            switchBtn = new Button
            {
                Content = "▾",
                Width = 14,
                Height = 14,
                Padding = new Thickness(0),
                FontSize = 8.5,
                Background = CreateBrush(pal.IsLight ? "#E2E8F0" : "#334155"),
                BorderBrush = CreateBrush(pal.IsLight ? "#94A3B8" : "#475569"),
                BorderThickness = new Thickness(0.8),
                Foreground = CreateBrush(pal.BoxText),
                Cursor = Cursors.Hand,
                Opacity = isSelected ? 1.0 : 0.72,
                ToolTip = "Đổi nhanh loại tiếp điểm (--||--, --|/|--, --|P|--, --|N|--)"
            };
            Canvas.SetLeft(switchBtn, glyphLeft + glyphW - 4);
            Canvas.SetTop(switchBtn, wireY + 7);
            switchBtn.Click += (_, e) =>
            {
                e.Handled = true;
                OpenInPlaceContactSwitcher(switchBtn, node);
            };
            canvas.Children.Add(switchBtn);
        }

        _graphInlineVisuals[node.Id] = new GraphInlineVisual(node, selBox, leftStub, rightStub, switchBtn);

        // 4. Điểm nối mục tiêu khi đang ở chế độ Đóng nhánh (Close Branch Mode — bật/tắt tại chỗ)
        string primaryOutPin = PlcPinSchema.GetPrimaryFlowOutputPin(node.Kind);
        _graphInlineCloseTargetSlots.Add(new GraphInlineCloseTargetSlot(netIdx, canvas, net, nl.X + nl.Width, wireY, node.Id, primaryOutPin));
        if (_closingBranchSource is { } cb && cb.NetIndex == netIdx && !cb.TailNodeId.Equals(node.Id, StringComparison.OrdinalIgnoreCase))
        {
            AddCloseBranchTargetDot(canvas, net, cb, nl.X + nl.Width, wireY, node.Id, primaryOutPin, isOutputPin: true);
        }
    }

    private void OpenInPlaceContactSwitcher(UIElement anchor, LadderGraphNode node)
    {
        _inPlaceParamEditorTarget = null;
        if (_inPlaceContactSwitcherPopup is { IsOpen: true } &&
            string.Equals(_inPlaceSwitcherPopupNodeId, node.Id, StringComparison.OrdinalIgnoreCase))
        {
            CloseInPlaceContactSwitcherPopup();
            return;
        }

        CloseInPlaceContactSwitcherPopup();

        var switcherPanel = new StackPanel { Width = 78, Focusable = true };
        string curSym = node.Kind switch
        {
            LadderElementKind.ContactNC => "-|/|-",
            LadderElementKind.EdgePositive => "-|P|-",
            LadderElementKind.EdgeNegative => "-|N|-",
            _ => "-| |-"
        };

        var hdrGrid = new Grid();
        hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        var hdrSym = new TextBlock
        {
            Text = curSym,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 11.5,
            FontWeight = FontWeights.Bold,
            Foreground = CreateBrush("#111827"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0)
        };
        var hdrArrow = new Border
        {
            Background = CreateBrush("#E5E7EB"),
            BorderBrush = CreateBrush("#94A3B8"),
            BorderThickness = new Thickness(1, 0, 0, 0),
            Child = new TextBlock
            {
                Text = "▾",
                FontSize = 11,
                Foreground = CreateBrush("#111827"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        Grid.SetColumn(hdrSym, 0);
        Grid.SetColumn(hdrArrow, 1);
        hdrGrid.Children.Add(hdrSym);
        hdrGrid.Children.Add(hdrArrow);
        switcherPanel.Children.Add(new Border
        {
            Height = 22,
            Background = Brushes.White,
            BorderBrush = CreateBrush("#3B82F6"),
            BorderThickness = new Thickness(1.2),
            Child = hdrGrid
        });

        var listStack = new StackPanel();
        var opts = new (LadderElementKind Kind, string Text)[]
        {
            (LadderElementKind.ContactNO, "-| |-"),
            (LadderElementKind.ContactNC, "-|/|-"),
            (LadderElementKind.EdgePositive, "-|P|-"),
            (LadderElementKind.EdgeNegative, "-|N|-")
        };
        foreach (var (ok, txt) in opts)
        {
            bool active = node.Kind == ok;
            var captured = ok;
            var rowBtn = new Border
            {
                Height = 20,
                Background = active ? CreateBrush("#2563EB") : Brushes.White,
                Padding = new Thickness(6, 1, 4, 1),
                Cursor = Cursors.Hand,
                Child = new TextBlock
                {
                    Text = txt,
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 11.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = active ? Brushes.White : CreateBrush("#111827"),
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            rowBtn.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                CloseInPlaceContactSwitcherPopup();
                if (node.Kind == captured) return;
                PushUndoSnapshot();
                LadderGraphEditorService.SwitchContactKind(node, captured);
                NotifyProgramChanged();
                RenderNetworks();
                UpdatePropertyBarForSelectedNode();
            };
            listStack.Children.Add(rowBtn);
        }

        switcherPanel.Children.Add(new Border
        {
            Margin = new Thickness(0, 1, 0, 0),
            Background = Brushes.White,
            BorderBrush = CreateBrush("#16A34A"),
            BorderThickness = new Thickness(1.5),
            Child = listStack
        });

        switcherPanel.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                CloseInPlaceContactSwitcherPopup();
                e.Handled = true;
                Focus();
            }
        };

        var popup = new Popup
        {
            PlacementTarget = anchor,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            Child = switcherPanel
        };
        popup.Opened += (_, _) => switcherPanel.Focus();
        popup.Closed += (_, _) =>
        {
            if (ReferenceEquals(_inPlaceContactSwitcherPopup, popup))
            {
                _inPlaceContactSwitcherPopup = null;
                _inPlaceSwitcherPopupNodeId = null;
            }
        };

        _inPlaceContactSwitcherPopup = popup;
        _inPlaceSwitcherPopupNodeId = node.Id;
        popup.IsOpen = true;
    }

    private void RenderFunctionBoxOnCanvas(
        Canvas canvas,
        LadderNetwork net,
        LadderNodeLayout nl,
        int netIdx,
        bool isOnline,
        TiaPalette pal)
    {
        var node = nl.Node;
        var meta = PlcInstructionCatalog.Get(node.Kind);
        bool isSelected = ReferenceEquals(_selectedGraphNode, node);
        bool pIn = isOnline && _plc!.Runtime.LiveNodePowerIn.GetValueOrDefault(node.Id);
        bool pOut = isOnline && _plc!.Runtime.LiveNodePowerOut.GetValueOrDefault(node.Id);

        // 1. NHÃN ĐỈNH KHỐI (%DB1 / "T1" cho Timer/Counter, %M2.0 cho RS/SR) + THẺ GIÁ TRỊ LIVE (T#0MS / CV — Ảnh 2 & 4)
        bool showTopOperand = node.RequiresInstanceDb ||
                              node.Kind is LadderElementKind.FlipFlopRS or LadderElementKind.FlipFlopSR
                                  or LadderElementKind.SetBitField or LadderElementKind.ResetBitField
                                  or LadderElementKind.PTrig or LadderElementKind.NTrig
                                  or LadderElementKind.Label or LadderElementKind.CallBlock;

        TextBlock? topLiveBadgeTb = null;
        Border? topLiveBadgeWrap = null;

        if (showTopOperand)
        {
            var (absA, _) = _plc!.DraftProgram.FormatDisplayPair(node.Operand, node.SymbolName);
            var (l1, l2) = _plc.DraftProgram.FormatForDisplayMode(node.Operand, node.SymbolName, _displayMode);
            bool isUndef = absA == "<???>";

            var topStack = new StackPanel { Width = nl.Width + 32, HorizontalAlignment = HorizontalAlignment.Center };

            // Thẻ giá trị thời gian thực (VD: T#0MS phía trên %DB1 giống Ảnh 2 & 4!)
            topLiveBadgeTb = new TextBlock
            {
                Text = GetTopOnlineBadgeText(node),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                Foreground = CreateBrush(pal.LiveBadgeFg),
                TextAlignment = TextAlignment.Center
            };
            topLiveBadgeWrap = new Border
            {
                Background = CreateBrush(pal.LiveBadgeBg),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(4, 0.5, 4, 0.5),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 1),
                Visibility = isOnline && !string.IsNullOrEmpty(topLiveBadgeTb.Text) ? Visibility.Visible : Visibility.Collapsed,
                Child = topLiveBadgeTb
            };
            topStack.Children.Add(topLiveBadgeWrap);

            topStack.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(l1) ? "<???>" : l1,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10.2,
                FontWeight = FontWeights.Bold,
                Foreground = CreateBrush(isUndef ? "#EF4444" : pal.AddrTeal),
                TextAlignment = TextAlignment.Center
            });
            if (!string.IsNullOrEmpty(l2))
            {
                topStack.Children.Add(new TextBlock
                {
                    Text = l2,
                    FontSize = 9.6,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = CreateBrush(pal.SymbolFg),
                    TextAlignment = TextAlignment.Center
                });
            }

            var topHit = new Border { Child = topStack, Background = Brushes.Transparent, Cursor = Cursors.Hand };
            topHit.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                SelectGraphNode(netIdx, node);
                if (node.RequiresInstanceDb && (isUndef || IsDoubleClickEvent(e, $"GDB:{node.Id}")))
                {
                    PromptCallOptionsForGraphNode(node);
                }
                else if (isUndef || IsDoubleClickEvent(e, $"GOP:{node.Id}"))
                {
                    OpenGraphAutocompletePopup(topHit, node, "__OPERAND__");
                }
            };
            Canvas.SetLeft(topHit, nl.X - 16);
            Canvas.SetTop(topHit, nl.Y - 40);
            canvas.Children.Add(topHit);
        }

        // 2. THÂN HỘP KHỐI HÀM ĐỨNG CHUẨN TIA PORTAL (Màu xám nhạt #D8DCE4 khi Light, viền xanh lá/xanh dương khi Online)
        var boxRect = new Rectangle
        {
            Width = nl.Width,
            Height = nl.Height,
            Fill = CreateBrush(pal.BoxFill),
            StrokeThickness = isOnline ? 1.8 : (isSelected ? 2.0 : 1.1)
        };
        ApplyBoxBorderOnline(boxRect, isOnline, pIn || pOut, isSelected, pal);
        Canvas.SetLeft(boxRect, nl.X);
        Canvas.SetTop(boxRect, nl.Y);
        canvas.Children.Add(boxRect);
        _graphBoxVisuals[node.Id] = new GraphBoxVisual(node, boxRect);

        // Header vùng trên của hộp (VD: TON + ô "Time", MUL + ô "Auto (DInt)")
        var headerRect = new Border
        {
            Width = nl.Width - 2,
            Height = LadderGraphLayoutEngine.BoxHeaderHeight - 2,
            Background = CreateBrush(pal.BoxHeaderFill),
            Cursor = Cursors.Hand
        };
        var hdrStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        hdrStack.Children.Add(new TextBlock
        {
            Text = node.Kind == LadderElementKind.EmptyBox ? $"?? {node.Operand}" : (meta?.BoxHeader ?? node.Kind.ToString()),
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 11.2,
            FontWeight = FontWeights.Bold,
            Foreground = CreateBrush(pal.BoxText),
            HorizontalAlignment = HorizontalAlignment.Center
        });

        string typeLabel = GetBoxSubHeaderTypeLabel(node);
        if (!string.IsNullOrEmpty(typeLabel))
        {
            var typePill = new Border
            {
                BorderBrush = CreateBrush(pal.BoxBorderOffline),
                BorderThickness = new Thickness(0.9),
                Background = CreateBrush(pal.IsLight ? "#E6E9EF" : "#1E293B"),
                Padding = new Thickness(5, 0.5, 5, 0.5),
                Margin = new Thickness(0, 1, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
                Cursor = PlcInstructionCatalog.SupportsDataTypeSelector(node.Kind) ? Cursors.Hand : Cursors.Arrow,
                Child = new TextBlock
                {
                    Text = typeLabel,
                    FontSize = 9.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = CreateBrush(pal.BoxText)
                }
            };
            if (PlcInstructionCatalog.SupportsDataTypeSelector(node.Kind))
            {
                typePill.MouseLeftButtonDown += (_, e) =>
                {
                    e.Handled = true;
                    OpenDataTypeQuickMenu(typePill, node);
                };
            }
            hdrStack.Children.Add(typePill);
        }
        headerRect.Child = hdrStack;
        headerRect.ContextMenu = BuildGraphNodeContextMenu(net, node, netIdx);
        headerRect.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            SelectGraphNode(netIdx, node);
            if (node.Kind == LadderElementKind.EmptyBox)
            {
                OpenEmptyBoxPopupForGraphNode(headerRect, node);
            }
            else if (node.Kind == LadderElementKind.Calculate && IsDoubleClickEvent(e, $"GCALC:{node.Id}"))
            {
                OpenCalculateDialogForGraphNode(node);
            }
        };
        Canvas.SetLeft(headerRect, nl.X + 1);
        Canvas.SetTop(headerRect, nl.Y + 1);
        canvas.Children.Add(headerRect);
        _renderedNodeVisuals[node.Id] = headerRect;

        // 3. CÁC CHÂN TRÁI & PHẢI (BooleanFlow + ValueParameter kèm Stub màu cam & Nhãn bên ngoài)
        var pinLiveUpdaters = new List<Action<bool>>();

        foreach (var pin in nl.LeftPins)
            RenderBoxPin(canvas, net, nl, pin, netIdx, isOnline, pal, pinLiveUpdaters);

        foreach (var pin in nl.RightPins)
            RenderBoxPin(canvas, net, nl, pin, netIdx, isOnline, pal, pinLiveUpdaters);

        // Nút ngôi sao vàng "+" thêm chân IN3/IN4 (ADD, MUL...) hoặc +OUT2 (MOVE) bên trong hộp (giống Ảnh 3 & 4!)
        if (PlcInstructionCatalog.SupportsMultiInput(node.Kind) && node.Kind != LadderElementKind.Calculate)
        {
            var starBtn = new Button
            {
                Content = "✳",
                Width = 16,
                Height = 16,
                Padding = new Thickness(0),
                FontSize = 10,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = CreateBrush("#EAB308"),
                Cursor = Cursors.Hand,
                ToolTip = "Thêm chân đầu vào (IN3, IN4...)"
            };
            Canvas.SetLeft(starBtn, nl.X + 28);
            Canvas.SetTop(starBtn, nl.Y + nl.Height - 20);
            starBtn.Click += (_, e) =>
            {
                e.Handled = true;
                PushUndoSnapshot();
                LadderGraphEditorService.AddExtraInputPin(node, net.Graph);
                NotifyProgramChanged();
                RenderNetworks();
            };
            canvas.Children.Add(starBtn);
        }
        else if (PlcInstructionCatalog.SupportsMultiOutput(node.Kind))
        {
            var outStarBtn = new Button
            {
                Content = "✳",
                Width = 16,
                Height = 16,
                Padding = new Thickness(0),
                FontSize = 10,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = CreateBrush("#EAB308"),
                Cursor = Cursors.Hand,
                ToolTip = "Thêm chân đầu ra (OUT2, OUT3...)"
            };
            Canvas.SetLeft(outStarBtn, nl.X + nl.Width - 42);
            Canvas.SetTop(outStarBtn, nl.Y + nl.Height - 20);
            outStarBtn.Click += (_, e) =>
            {
                e.Handled = true;
                PushUndoSnapshot();
                LadderGraphEditorService.AddExtraOutputPin(node, net.Graph);
                NotifyProgramChanged();
                RenderNetworks();
            };
            canvas.Children.Add(outStarBtn);
        }

        // Đường gạch ngang mờ giữa EN và ENO bên trong hộp (giống Ảnh 3 & 4: EN ──── ENO)
        var enPin = nl.FindPin(PlcPinNames.En);
        var enoPin = nl.FindPin(PlcPinNames.Eno);
        if (enPin is not null && enoPin is not null)
        {
            var midLine = new Line
            {
                X1 = nl.X + 26,
                Y1 = enPin.AnchorY,
                X2 = nl.X + nl.Width - 32,
                Y2 = enoPin.AnchorY,
                Stroke = CreateBrush(pal.BoxBorderOffline),
                StrokeThickness = 1.1
            };
            canvas.Children.Add(midLine);
        }

        // Cập nhật Online Monitoring tại chỗ cho hộp, thẻ giá trị trên đỉnh & từng chân tham số
        _liveOnlineUpdaters.Add(online =>
        {
            bool active = online && _plc is not null &&
                          (_plc.Runtime.LiveNodePowerIn.GetValueOrDefault(node.Id) ||
                           _plc.Runtime.LiveNodePowerOut.GetValueOrDefault(node.Id));
            bool selNow = ReferenceEquals(_selectedGraphNode, node);
            ApplyBoxBorderOnline(boxRect, online, active, selNow, pal);

            if (topLiveBadgeTb is not null && topLiveBadgeWrap is not null)
            {
                string txt = online ? GetTopOnlineBadgeText(node) : string.Empty;
                topLiveBadgeTb.Text = txt;
                topLiveBadgeWrap.Visibility = online && !string.IsNullOrEmpty(txt) ? Visibility.Visible : Visibility.Collapsed;
            }

            foreach (var upd in pinLiveUpdaters)
                upd(online);
        });
    }

    private void RenderBoxPin(
        Canvas canvas,
        LadderNetwork net,
        LadderNodeLayout nl,
        LadderPinLayout pin,
        int netIdx,
        bool isOnline,
        TiaPalette pal,
        List<Action<bool>> pinLiveUpdaters)
    {
        var node = nl.Node;
        bool isLeft = pin.Side == LadderPinVisualSide.Left;

        // 1. Nhãn tên chân bên trong hộp (IN, Q, PT, ET, EN, ENO, IN1, IN2, OUT, R, S1, CU, CD, QU, QD...)
        var pinLbl = new TextBlock
        {
            Text = pin.PinName,
            FontFamily = new FontFamily("Segoe UI"),
            FontSize = 10.2,
            FontWeight = FontWeights.SemiBold,
            Foreground = CreateBrush(pin.PinName == PlcPinNames.Eno ? "#64748B" : pal.PinLabelText),
            Width = 34,
            TextAlignment = isLeft ? TextAlignment.Left : TextAlignment.Right,
            IsHitTestVisible = false
        };
        Canvas.SetLeft(pinLbl, isLeft ? nl.X + 4 : nl.X + nl.Width - 38);
        Canvas.SetTop(pinLbl, pin.AnchorY - 7.5);
        canvas.Children.Add(pinLbl);

        // 2. CHÂN ĐIỀU KHIỂN BOOLEAN (BooleanFlow): cổng bấm chọn để nối tiếp điểm / rẽ nhánh / đóng nhánh!
        if (pin.Category == PlcPinCategory.BooleanFlow)
        {
            bool isPinSel = _selectedNetworkIndex == netIdx &&
                            _selectedPinTarget is { } pt &&
                            pt.NodeId.Equals(node.Id, StringComparison.OrdinalIgnoreCase) &&
                            pt.PinName.Equals(pin.PinName, StringComparison.OrdinalIgnoreCase);

            bool hasWire = isLeft
                ? net.ResolveEffectiveGraph().GetIncomingConnections(node.Id, pin.PinName).Any()
                : net.ResolveEffectiveGraph().GetOutgoingConnections(node.Id, pin.PinName).Any();

            string directExpr = isLeft ? node.GetPinExpression(pin.PinName) : string.Empty;

            // Nếu chân Boolean phụ chưa nối dây mà có gán trực tiếp 1 bit Tag -> vẽ stub nhỏ + nhãn Tag bên trái
            if (isLeft && !hasWire && !string.IsNullOrWhiteSpace(directExpr))
            {
                var stub = new Line
                {
                    X1 = nl.X - 16,
                    Y1 = pin.AnchorY,
                    X2 = nl.X,
                    Y2 = pin.AnchorY,
                    Stroke = CreateBrush(pal.WireOffline),
                    StrokeThickness = 1.6
                };
                canvas.Children.Add(stub);
                RenderExternalPinOperandLabel(canvas, netIdx, node, pin, directExpr, nl.X - 18, pin.AnchorY, isLeft: true, isOnline, pal, pinLiveUpdaters);
            }

            // Nút cổng pin nhỏ ở mép hộp (hiện nổi bật khi chọn hoặc khi đang ở chế độ Đóng nhánh)
            bool isClosingTarget = _closingBranchSource is { } cb &&
                                   cb.NetIndex == netIdx &&
                                   !cb.TailNodeId.Equals(node.Id, StringComparison.OrdinalIgnoreCase);

            var portDot = new Border
            {
                Width = isClosingTarget || isPinSel ? 12 : 10,
                Height = isClosingTarget || isPinSel ? 12 : 10,
                CornerRadius = new CornerRadius(6),
                Background = CreateBrush(isPinSel ? pal.SelectionBlue : (isClosingTarget ? "#22D3EE" : "#01000000")),
                BorderBrush = CreateBrush(isPinSel ? "#FFFFFF" : (isClosingTarget ? "#0284C7" : (hasWire ? "Transparent" : "#94A3B8"))),
                BorderThickness = new Thickness(isPinSel || isClosingTarget ? 1.6 : (hasWire ? 0 : 1.0)),
                Cursor = Cursors.Hand,
                ToolTip = isLeft
                    ? $"Chân Boolean vào {pin.PinName} — Bấm để chọn rồi chèn tiếp điểm/nhánh song song, hoặc nhấp đúp để gán trực tiếp Tag bit"
                    : $"Chân Boolean ra {pin.PinName} — Bấm để chọn rồi chèn phần tử kế tiếp hoặc mở nhánh song song từ {pin.PinName}"
            };
            Canvas.SetLeft(portDot, pin.AnchorX - portDot.Width * 0.5);
            Canvas.SetTop(portDot, pin.AnchorY - portDot.Height * 0.5);

            portDot.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                if (_closingBranchSource is { } closing && closing.NetIndex == netIdx)
                {
                    CompleteCloseOpenBranch(net, closing, node.Id, pin.PinName, isOutputPin: !isLeft);
                    return;
                }

                bool hadOverlay = HasActiveInPlaceGraphOverlay();
                _selectedNetworkIndex = netIdx;
                _selectedGraphNode = node;
                _selectedConnectionId = null;
                _closingBranchSource = null;
                ClearInPlaceGraphOverlays();
                _selectedPinTarget = (node.Id, pin.PinName, pin.Side);
                RefreshGraphSelectionVisuals(hadOverlay);
                UpdatePropertyBarForSelectedNode();
                Focus();

                if (isLeft && IsDoubleClickEvent(e, $"GBPIN:{node.Id}:{pin.PinName}"))
                    OpenGraphAutocompletePopup(portDot, node, pin.PinName);
            };
            canvas.Children.Add(portDot);
            _graphBoolPinDots.Add(new GraphBoolPinVisual(netIdx, node.Id, pin.PinName, pin.AnchorX, pin.AnchorY, hasWire, portDot));

            // Nếu là chân ra ENO/Q không nối dây đi tiếp trên nhánh độc lập (VD: 2 khối MUL ở Ảnh 3) -> vẽ dây đuôi nhỏ gọn đẹp
            if (!isLeft && !hasWire && pin.PinName == PlcPinNames.Eno)
            {
                bool pinAct = isOnline && _plc!.Runtime.GetLivePinState(node.Id, pin.PinName);
                var enoTail = new Line { X1 = pin.AnchorX, Y1 = pin.AnchorY, X2 = pin.AnchorX + 36, Y2 = pin.AnchorY, StrokeThickness = 1.9 };
                var enoCap = new Line { X1 = pin.AnchorX + 36, Y1 = pin.AnchorY - 4, X2 = pin.AnchorX + 36, Y2 = pin.AnchorY + 4, StrokeThickness = 2.0 };
                ApplyTiaWireBrush(enoTail, isOnline, pinAct, false, pal);
                ApplyTiaWireBrush(enoCap, isOnline, pinAct, false, pal);
                canvas.Children.Add(enoTail);
                canvas.Children.Add(enoCap);
                pinLiveUpdaters.Add(online =>
                {
                    bool pa = online && _plc is not null && _plc.Runtime.GetLivePinState(node.Id, pin.PinName);
                    ApplyTiaWireBrush(enoTail, online, pa, false, pal);
                    ApplyTiaWireBrush(enoCap, online, pa, false, pal);
                });
            }
            return;
        }

        // 3. CHÂN THAM SỐ / GIÁ TRỊ (ValueParameter): Stub màu cam chuẩn TIA Portal + Nhãn bên ngoài!
        string expr = node.GetPinExpression(pin.PinName);
        if (string.IsNullOrEmpty(expr) && node.Kind == LadderElementKind.Move && pin.PinName == PlcPinNames.Out1)
            expr = node.GetPinExpression(PlcPinNames.Out);

        var stubLine = new Line
        {
            X1 = pin.AnchorX,
            Y1 = pin.AnchorY,
            X2 = pin.StubEndX,
            Y2 = pin.AnchorY,
            Stroke = CreateBrush(isOnline && !string.IsNullOrWhiteSpace(expr) ? pal.WireOffline : pal.ParamStubHex),
            StrokeThickness = 1.8
        };
        canvas.Children.Add(stubLine);

        RenderExternalPinOperandLabel(canvas, netIdx, node, pin, expr, pin.StubEndX, pin.AnchorY, isLeft, isOnline, pal, pinLiveUpdaters);
    }

    private void RenderExternalPinOperandLabel(
        Canvas canvas,
        int netIdx,
        LadderGraphNode node,
        LadderPinLayout pin,
        string expr,
        double stubEndX,
        double anchorY,
        bool isLeft,
        bool isOnline,
        TiaPalette pal,
        List<Action<bool>> pinLiveUpdaters)
    {
        bool isEmpty = string.IsNullOrWhiteSpace(expr);
        bool isLiteral = !isEmpty && OperandResolver.TryParseLiteral(expr, out _);

        string displayLine1;
        string displayLine2 = string.Empty;
        if (isEmpty)
        {
            // Nếu ET hoặc CV chưa gán Tag -> hiển thị giá trị live mặc định mờ (VD: T#0ms hoặc ... giống Ảnh 1 & 2!)
            displayLine1 = pin.PinName == PlcPinNames.Et ? "T#0ms" : (pin.PinName == PlcPinNames.Cv ? "0" : "...");
        }
        else if (isLiteral)
        {
            displayLine1 = expr;
        }
        else
        {
            (displayLine1, displayLine2) = _plc!.DraftProgram.FormatForDisplayMode(expr, null, _displayMode);
        }

        var stack = new StackPanel
        {
            Width = LadderGraphLayoutEngine.LeftParamGutter - 6,
            HorizontalAlignment = isLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left
        };

        // Thẻ giá trị Online ngay phía trên địa chỉ Tag (VD: T#0MS trên %MD12, 0 trên %MD4 — Ảnh 2 & 4!)
        TextBlock? liveValTb = null;
        Border? liveBadge = null;
        if (!isEmpty && !isLiteral)
        {
            liveValTb = new TextBlock
            {
                Text = FormatOnlineOperandShort(expr),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 9.2,
                FontWeight = FontWeights.Bold,
                Foreground = CreateBrush(pal.LiveBadgeFg)
            };
            liveBadge = new Border
            {
                Background = CreateBrush(pal.LiveBadgeBg),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(3, 0, 3, 0),
                HorizontalAlignment = isLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                Visibility = isOnline ? Visibility.Visible : Visibility.Collapsed,
                Child = liveValTb
            };
            stack.Children.Add(liveBadge);
        }

        var line1Tb = new TextBlock
        {
            Text = displayLine1,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 10.0,
            FontWeight = isEmpty ? FontWeights.Normal : FontWeights.Bold,
            Foreground = CreateBrush(isEmpty ? "#94A3B8" : (isLiteral ? pal.LiteralBlue : pal.AddrTeal)),
            TextAlignment = isLeft ? TextAlignment.Right : TextAlignment.Left,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        stack.Children.Add(line1Tb);

        if (!string.IsNullOrEmpty(displayLine2))
        {
            stack.Children.Add(new TextBlock
            {
                Text = displayLine2,
                FontSize = 9.3,
                FontWeight = FontWeights.SemiBold,
                Foreground = CreateBrush(pal.SymbolFg),
                TextAlignment = isLeft ? TextAlignment.Right : TextAlignment.Left,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
        }

        bool isPinSelected = _selectedPinTarget is { } spt &&
                             spt.NodeId.Equals(node.Id, StringComparison.OrdinalIgnoreCase) &&
                             spt.PinName.Equals(pin.PinName, StringComparison.OrdinalIgnoreCase);

        var wrap = new Border
        {
            Child = stack,
            Background = isPinSelected ? CreateBrush(pal.IsLight ? "#242563EB" : "#3338BDF8") : Brushes.Transparent,
            BorderBrush = isPinSelected ? CreateBrush(pal.SelectionBlue) : Brushes.Transparent,
            BorderThickness = new Thickness(isPinSelected ? 1.4 : 0),
            Padding = new Thickness(2, 1, 2, 1),
            CornerRadius = new CornerRadius(3),
            Cursor = Cursors.Hand,
            ToolTip = $"Chân {pin.PinName}: Bấm để nhập hằng số hoặc chọn Tag từ bảng PLC Tags (Enter / F2)"
        };
        _renderedPinVisuals[$"{node.Id}.{pin.PinName}"] = wrap;
        _graphParamPinWraps.Add(new GraphParamPinVisual(node.Id, pin.PinName, wrap));
        wrap.MouseEnter += (_, _) => wrap.Background = CreateBrush(pal.IsLight ? "#182563EB" : "#2238BDF8");
        wrap.MouseLeave += (_, _) =>
        {
            bool selNow = _selectedPinTarget is { } curSpt &&
                          curSpt.NodeId.Equals(node.Id, StringComparison.OrdinalIgnoreCase) &&
                          curSpt.PinName.Equals(pin.PinName, StringComparison.OrdinalIgnoreCase);
            wrap.Background = selNow ? CreateBrush(pal.IsLight ? "#242563EB" : "#3338BDF8") : Brushes.Transparent;
        };
        wrap.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            bool hadOverlay = HasActiveInPlaceGraphOverlay();
            _selectedNetworkIndex = netIdx;
            _closingBranchSource = null;
            ClearInPlaceGraphOverlays();
            _selectedGraphNode = node;
            _selectedConnectionId = null;
            _selectedPinTarget = (node.Id, pin.PinName, pin.Side);
            RefreshGraphSelectionVisuals(hadOverlay);
            UpdatePropertyBarForSelectedNode();
            OpenGraphAutocompletePopup(wrap, node, pin.PinName);
        };

        double labelW = LadderGraphLayoutEngine.LeftParamGutter - 6;
        double leftX = isLeft ? stubEndX - labelW - 3 : stubEndX + 3;
        double topY = anchorY - (string.IsNullOrEmpty(displayLine2) ? 9.0 : 14.0) - (liveBadge is not null && isOnline ? 12.0 : 0.0);
        Canvas.SetLeft(wrap, leftX);
        Canvas.SetTop(wrap, topY);
        canvas.Children.Add(wrap);

        // Cập nhật giá trị live khi Online (kể cả ET / CV chưa gán Tag!)
        pinLiveUpdaters.Add(online =>
        {
            if (liveBadge is not null && liveValTb is not null)
            {
                liveBadge.Visibility = online ? Visibility.Visible : Visibility.Collapsed;
                if (online) liveValTb.Text = FormatOnlineOperandShort(expr);
            }
            else if (isEmpty && (pin.PinName == PlcPinNames.Et || pin.PinName == PlcPinNames.Cv))
            {
                line1Tb.Text = online ? GetUnboundPinLiveValue(node, pin.PinName) : (pin.PinName == PlcPinNames.Et ? "T#0ms" : "0");
            }
        });
    }

    private void AddCloseBranchTargetDot(
        Canvas canvas,
        LadderNetwork net,
        (int NetIndex, string TailNodeId, string TailPin) closing,
        double x,
        double y,
        string targetNodeId,
        string targetPin,
        bool isOutputPin)
    {
        var dot = new Border
        {
            Width = 13,
            Height = 13,
            CornerRadius = new CornerRadius(7),
            Background = GraphClosingCyanBrush,
            BorderBrush = GraphClosingDotBorderBrush,
            BorderThickness = new Thickness(1.6),
            Cursor = Cursors.Hand,
            ToolTip = $"Bấm để đóng nhánh vào {targetNodeId}.{targetPin}"
        };
        Canvas.SetLeft(dot, x - 6.5);
        Canvas.SetTop(dot, y - 6.5);
        dot.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            CompleteCloseOpenBranch(net, closing, targetNodeId, targetPin, isOutputPin);
        };
        canvas.Children.Add(dot);
        _activeCloseBranchTargetDots.Add((canvas, dot));
    }

    private void CompleteCloseOpenBranch(
        LadderNetwork net,
        (int NetIndex, string TailNodeId, string TailPin) closing,
        string targetNodeId,
        string targetPin,
        bool isOutputPin)
    {
        var target = new CloseTarget(
            isOutputPin ? CloseTargetKind.AfterOutputPin : CloseTargetKind.InputPin,
            targetNodeId,
            targetPin,
            null,
            default);
        CompleteCloseOpenBranchTarget(net, closing, in target);
    }

    private void CompleteCloseOpenBranchTarget(
        LadderNetwork net,
        (int NetIndex, string TailNodeId, string TailPin) closing,
        in CloseTarget target)
    {
        try
        {
            var graph = LadderGraphEditorService.EnsureEditableGraph(net);
            var check = LadderBranchCloseService.Validate(graph, closing.TailNodeId, closing.TailPin, in target);
            if (!check.IsValid)
            {
                SetClosingBranchSourceInPlace(null);
                StatusMessageChanged?.Invoke($"Không thể đóng nhánh: {check.RejectReason}");
                return;
            }

            PushUndoSnapshot();
            bool ok = LadderBranchCloseService.ApplyClose(net, closing.TailNodeId, closing.TailPin, in target);
            if (ok)
                graph.IncrementStructureVersion();

            _closingBranchSource = null;
            if (ok)
            {
                if (_selectedGraphNode is { Kind: LadderElementKind.OpenBranchStub } &&
                    _selectedGraphNode.Id.Equals(closing.TailNodeId, StringComparison.OrdinalIgnoreCase))
                {
                    _selectedGraphNode = graph.FindNode(target.TargetNodeId);
                }
                NotifyProgramChanged();
            }
            RenderNetworks();
            UpdatePropertyBarForSelectedNode();
        }
        catch (Exception ex)
        {
            _closingBranchSource = null;
            StatusMessageChanged?.Invoke($"Không thể đóng nhánh: {ex.Message}");
            RenderNetworks();
        }
    }

    private static void ApplyBoxBorderOnline(Rectangle rect, bool isOnline, bool isActive, bool isSelected, TiaPalette pal)
    {
        if (isOnline)
        {
            rect.Stroke = CreateBrush(isActive ? pal.WireOnlineTrue : pal.WireOnlineFalse);
            rect.StrokeDashArray = isActive ? null : DashedFalseWire;
            rect.StrokeThickness = 1.9;
        }
        else
        {
            rect.Stroke = CreateBrush(isSelected ? pal.SelectionBlue : pal.BoxBorderOffline);
            rect.StrokeDashArray = null;
            rect.StrokeThickness = isSelected ? 2.0 : 1.1;
        }
    }

    private static void ApplyBoxBorderOnline(
        Rectangle rect,
        bool isOnline,
        bool isActive,
        bool isSelected,
        Brush wireOnlineTrueBrush,
        Brush wireOnlineFalseBrush,
        Brush selectionBlueBrush,
        Brush boxBorderOfflineBrush)
    {
        if (isOnline)
        {
            rect.Stroke = isActive ? wireOnlineTrueBrush : wireOnlineFalseBrush;
            rect.StrokeDashArray = isActive ? null : DashedFalseWire;
            rect.StrokeThickness = 1.9;
        }
        else
        {
            rect.Stroke = isSelected ? selectionBlueBrush : boxBorderOfflineBrush;
            rect.StrokeDashArray = null;
            rect.StrokeThickness = isSelected ? 2.0 : 1.1;
        }
    }

    private static (UIElement Visual, Action<bool, bool> UpdateOnline) CreateTiaInlineVector(
        LadderElementKind kind,
        string fallbackHeader,
        bool initialOnline,
        bool initialActive,
        TiaPalette pal)
    {
        var shapes = new List<Shape>();
        TextBlock? centerLabel = null;

        Brush ResolveStroke(bool online, bool active) =>
            CreateBrush(online ? (active ? pal.WireOnlineTrue : pal.WireOnlineFalse) : pal.WireOffline);

        void UpdateAll(bool online, bool active)
        {
            var br = ResolveStroke(online, active);
            foreach (var s in shapes) s.Stroke = br;
            if (centerLabel is not null) centerLabel.Foreground = br;
        }

        var br0 = ResolveStroke(initialOnline, initialActive);

        if (kind is LadderElementKind.ContactNO or LadderElementKind.ContactNC or LadderElementKind.EdgePositive or LadderElementKind.EdgeNegative)
        {
            var c = new Canvas { Width = 36, Height = 24 };
            var lStub = new Line { X1 = 0, Y1 = 12, X2 = 11, Y2 = 12, Stroke = br0, StrokeThickness = 1.9 };
            var rStub = new Line { X1 = 25, Y1 = 12, X2 = 36, Y2 = 12, Stroke = br0, StrokeThickness = 1.9 };
            var lBar = new Line { X1 = 11, Y1 = 3, X2 = 11, Y2 = 21, Stroke = br0, StrokeThickness = 2.1 };
            var rBar = new Line { X1 = 25, Y1 = 3, X2 = 25, Y2 = 21, Stroke = br0, StrokeThickness = 2.1 };
            shapes.AddRange([lStub, rStub, lBar, rBar]);
            c.Children.Add(lStub); c.Children.Add(rStub); c.Children.Add(lBar); c.Children.Add(rBar);

            if (kind == LadderElementKind.ContactNC)
            {
                var slash = new Line { X1 = 12, Y1 = 19, X2 = 24, Y2 = 5, Stroke = br0, StrokeThickness = 1.9 };
                shapes.Add(slash);
                c.Children.Add(slash);
            }
            else if (kind is LadderElementKind.EdgePositive or LadderElementKind.EdgeNegative)
            {
                centerLabel = new TextBlock
                {
                    Text = kind == LadderElementKind.EdgePositive ? "P" : "N",
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 10.5,
                    FontWeight = FontWeights.ExtraBold,
                    Foreground = br0,
                    Width = 14,
                    TextAlignment = TextAlignment.Center
                };
                Canvas.SetLeft(centerLabel, 11);
                Canvas.SetTop(centerLabel, 5);
                c.Children.Add(centerLabel);
            }
            return (c, UpdateAll);
        }

        if (kind is LadderElementKind.CoilOut or LadderElementKind.CoilNegate or
            LadderElementKind.CoilSet or LadderElementKind.CoilReset or
            LadderElementKind.CoilEdgePositive or LadderElementKind.CoilEdgeNegative or
            LadderElementKind.CoilTP or LadderElementKind.CoilTON or
            LadderElementKind.CoilTOF or LadderElementKind.CoilTONR or
            LadderElementKind.CoilRT or LadderElementKind.CoilPT)
        {
            string innerTxt = kind switch
            {
                LadderElementKind.CoilNegate => "/",
                LadderElementKind.CoilSet => "S",
                LadderElementKind.CoilReset => "R",
                LadderElementKind.CoilEdgePositive => "P",
                LadderElementKind.CoilEdgeNegative => "N",
                LadderElementKind.CoilTP => "TP",
                LadderElementKind.CoilTON => "TON",
                LadderElementKind.CoilTOF => "TOF",
                LadderElementKind.CoilTONR => "TONR",
                LadderElementKind.CoilRT => "RT",
                LadderElementKind.CoilPT => "PT",
                _ => string.Empty
            };
            var c = new Canvas { Width = 36, Height = 24 };
            var lArc = new Path { Data = Geometry.Parse("M 12,3 A 10,10 0 0 0 12,21"), Stroke = br0, StrokeThickness = 2.0 };
            var rArc = new Path { Data = Geometry.Parse("M 24,3 A 10,10 0 0 1 24,21"), Stroke = br0, StrokeThickness = 2.0 };
            var lStub = new Line { X1 = 0, Y1 = 12, X2 = 7, Y2 = 12, Stroke = br0, StrokeThickness = 1.9 };
            var rStub = new Line { X1 = 29, Y1 = 12, X2 = 36, Y2 = 12, Stroke = br0, StrokeThickness = 1.9 };
            shapes.AddRange([lArc, rArc, lStub, rStub]);
            c.Children.Add(lStub); c.Children.Add(rStub); c.Children.Add(lArc); c.Children.Add(rArc);

            if (!string.IsNullOrEmpty(innerTxt))
            {
                centerLabel = new TextBlock
                {
                    Text = innerTxt,
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = innerTxt.Length >= 3 ? 7.8 : 9.8,
                    FontWeight = FontWeights.ExtraBold,
                    Foreground = br0,
                    Width = 22,
                    TextAlignment = TextAlignment.Center
                };
                Canvas.SetLeft(centerLabel, 7);
                Canvas.SetTop(centerLabel, innerTxt.Length >= 3 ? 6.5 : 5.2);
                c.Children.Add(centerLabel);
            }
            return (c, UpdateAll);
        }

        var fallback = new TextBlock
        {
            Text = fallbackHeader,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 10.5,
            FontWeight = FontWeights.Bold,
            Foreground = br0
        };
        centerLabel = fallback;
        return (fallback, UpdateAll);
    }

    private string GetBoxSubHeaderTypeLabel(LadderGraphNode node)
    {
        if (node.IsTimer) return "Time";
        if (node.IsCounter) return string.IsNullOrWhiteSpace(node.DataType) ? "Int" : node.DataType;
        if (PlcInstructionCatalog.SupportsDataTypeSelector(node.Kind))
            return string.IsNullOrWhiteSpace(node.DataType) ? "Auto (Int)" : node.DataType;
        return string.Empty;
    }

    private string GetTopOnlineBadgeText(LadderGraphNode node)
    {
        if (_plc is null) return string.Empty;
        if (node.IsTimer)
        {
            string dbKey = _plc.LoadedProgram.ResolveAddressForRuntime(node.Operand);
            if (_plc.Runtime.TimerDbs.TryGetValue(dbKey, out var st))
                return PlcRuntimeEngine.FormatElapsedTime(st.ElapsedSeconds).ToUpperInvariant();
            return "T#0MS";
        }
        if (node.IsCounter)
        {
            string dbKey = _plc.LoadedProgram.ResolveAddressForRuntime(node.Operand);
            if (_plc.Runtime.CounterDbs.TryGetValue(dbKey, out var st))
                return st.Cv.ToString(CultureInfo.InvariantCulture);
            return "0";
        }
        return _plc.Runtime.LiveNodeStatusText.GetValueOrDefault(node.Id, string.Empty);
    }

    private string GetUnboundPinLiveValue(LadderGraphNode node, string pinName)
    {
        if (_plc is null) return pinName == PlcPinNames.Et ? "T#0ms" : "0";
        string dbKey = _plc.LoadedProgram.ResolveAddressForRuntime(node.Operand);
        if (pinName == PlcPinNames.Et && _plc.Runtime.TimerDbs.TryGetValue(dbKey, out var t))
            return PlcRuntimeEngine.FormatElapsedTime(t.ElapsedSeconds);
        if (pinName == PlcPinNames.Cv && _plc.Runtime.CounterDbs.TryGetValue(dbKey, out var c))
            return c.Cv.ToString(CultureInfo.InvariantCulture);
        return pinName == PlcPinNames.Et ? "T#0ms" : "0";
    }

    private string FormatOnlineOperandShort(string expr)
    {
        if (_plc is null || string.IsNullOrWhiteSpace(expr)) return string.Empty;
        var (valText, ok, _) = _plc.Runtime.ReadWatchFormatted(_plc.LoadedProgram, expr, PlcWatchFormat.Auto);
        return ok ? valText.ToUpperInvariant() : string.Empty;
    }

    // =========================================================================
    // B. THAO TÁC BIÊN TẬP ĐỒ THỊ (CHÈN, MỞ NHÁNH, ĐÓNG NHÁNH, XÓA, AUTOCOMPLETE)
    // =========================================================================

    private void ClearGraphSubSelection()
    {
        _selectedGraphNode = null;
        _selectedConnectionId = null;
        _selectedPinTarget = null;
        _closingBranchSource = null;
    }

    private void SelectGraphNode(int netIdx, LadderGraphNode node)
    {
        bool hadOverlay = HasActiveInPlaceGraphOverlay();
        _selectedNetworkIndex = netIdx;
        _selectedGraphNode = node;
        _selectedConnectionId = null;
        _selectedPinTarget = null;
        _closingBranchSource = null;
        ClearInPlaceGraphOverlays();
        RefreshGraphSelectionVisuals(hadOverlay);
        UpdatePropertyBarForSelectedNode();
        Focus();
    }

    private void InsertInstructionGraph(LadderElementKind kind)
    {
        if (_plc is null) return;
        if (RbTabLadder.IsChecked != true) RbTabLadder.IsChecked = true;
        CancelInlineEdit(rerender: false);

        PushUndoSnapshot();
        var prog = _plc.DraftProgram;
        var nets = GetActiveNetworks();
        if (nets.Count == 0)
        {
            nets.Add(new LadderNetwork { Title = "Network 1" });
            _selectedNetworkIndex = 0;
        }
        _selectedNetworkIndex = Math.Clamp(_selectedNetworkIndex, 0, nets.Count - 1);
        var net = nets[_selectedNetworkIndex];
        var graph = LadderGraphEditorService.EnsureEditableGraph(net);

        var newNode = LadderGraphEditorService.CreateNode(prog, kind, autoAllocateDb: true);

        // Chèn theo đúng ngữ cảnh đang chọn: Chân Pin -> Dây nối -> Nút đang chọn -> Cuối nhánh chính
        if (_selectedPinTarget is { } pinTarget)
        {
            if (pinTarget.NodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase))
            {
                LadderGraphEditorService.OpenParallelBranchAfterPin(net, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, newNode);
            }
            else if (pinTarget.Side == LadderPinVisualSide.Left)
            {
                // Gắn phần tử mới nối trực tiếp vào chân Boolean vào (VD: RS.S1, TONR.R, CTU.R, CTUD.CD/LD)
                LadderGraphEditorService.AttachBranchToPin(net, pinTarget.NodeId, pinTarget.PinName, [newNode]);
            }
            else
            {
                // Rẽ nhánh nối tiếp từ chân Boolean ra (VD: TON.Q, CTUD.QU, CTUD.QD, MUL.ENO)
                LadderGraphEditorService.OpenParallelBranchAfterPin(net, pinTarget.NodeId, pinTarget.PinName, newNode);
            }
            _selectedPinTarget = null;
        }
        else if (!string.IsNullOrWhiteSpace(_selectedConnectionId) &&
                 graph.Connections.Any(c => c.Id.Equals(_selectedConnectionId, StringComparison.OrdinalIgnoreCase)))
        {
            LadderGraphEditorService.InsertNodeOnConnection(net, _selectedConnectionId, newNode);
            _selectedConnectionId = null;
        }
        else if (_selectedGraphNode is not null && graph.FindNode(_selectedGraphNode.Id) is not null)
        {
            if (_selectedGraphNode.Kind == LadderElementKind.OpenBranchStub)
            {
                LadderGraphEditorService.InsertNodeBeforeStub(net, _selectedGraphNode.Id, newNode);
            }
            else
            {
                string outPin = PlcPinSchema.GetPrimaryFlowOutputPin(_selectedGraphNode.Kind);
                var existingOuts = graph.GetOutgoingConnections(_selectedGraphNode.Id, outPin).ToList();
                if (existingOuts.Count == 1)
                    LadderGraphEditorService.InsertNodeOnConnection(net, existingOuts[0].Id, newNode);
                else
                    LadderGraphEditorService.AddSeriesNode(net, newNode, _selectedGraphNode.Id, outPin);
            }
        }
        else if (graph.Nodes.Count > 0)
        {
            var lastNode = graph.Nodes.LastOrDefault(n => n.Kind is not (LadderElementKind.BranchJunction or LadderElementKind.OpenBranchStub));
            if (lastNode is not null && (!lastNode.IsOutputOrAction || lastNode.IsTimer || lastNode.IsCounter || lastNode.Kind is LadderElementKind.FlipFlopRS or LadderElementKind.FlipFlopSR))
                LadderGraphEditorService.AddSeriesNode(net, newNode, lastNode.Id);
            else
                LadderGraphEditorService.AddSeriesNode(net, newNode);
        }
        else
        {
            LadderGraphEditorService.AddSeriesNode(net, newNode);
        }

        _selectedGraphNode = newNode;
        _closingBranchSource = null;
        NotifyProgramChanged();
        RenderNetworks();
        UpdatePropertyBarForSelectedNode();

        if (kind == LadderElementKind.EmptyBox)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                var anchor = _renderedNodeVisuals.GetValueOrDefault(newNode.Id) ?? (UIElement)BtnEmptyBox;
                OpenEmptyBoxPopupForGraphNode(anchor, newNode);
            });
        }
    }

    private void OpenParallelBranchGraph()
    {
        if (_plc is null) return;
        var nets = GetActiveNetworks();
        if (nets.Count == 0) return;
        RbTabLadder.IsChecked = true;
        PushUndoSnapshot();

        var net = nets[Math.Clamp(_selectedNetworkIndex, 0, nets.Count - 1)];
        var graph = LadderGraphEditorService.EnsureEditableGraph(net);
        LadderGraphNode stub;

        if (_selectedPinTarget is { } pt)
        {
            if (pt.NodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase))
            {
                stub = LadderGraphEditorService.OpenEmptyBranchAfterPin(net, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out);
            }
            else if (pt.Side == LadderPinVisualSide.Right &&
                     graph.FindNode(pt.NodeId) is { } outOwner &&
                     PlcPinSchema.IsBooleanFlowOutputPin(outOwner.Kind, pt.PinName))
            {
                stub = LadderGraphEditorService.OpenEmptyBranchAfterPin(net, pt.NodeId, pt.PinName);
            }
            else
            {
                var inc = graph.GetIncomingConnections(pt.NodeId, pt.PinName).FirstOrDefault();
                stub = LadderGraphEditorService.OpenEmptyBranchFromSourceOf(net, pt.NodeId, inc?.Id);
            }
        }
        else
        {
            stub = LadderGraphEditorService.OpenEmptyBranchFromSourceOf(net, _selectedGraphNode?.Id, _selectedConnectionId);
        }

        _selectedGraphNode = stub;
        _selectedConnectionId = null;
        _selectedPinTarget = null;
        _closingBranchSource = null;
        NotifyProgramChanged();
        RenderNetworks();
        UpdatePropertyBarForSelectedNode();
    }

    private void CloseParallelBranchGraph()
    {
        if (_plc is null) return;
        var nets = GetActiveNetworks();
        if (nets.Count == 0) return;
        int idx = Math.Clamp(_selectedNetworkIndex, 0, nets.Count - 1);
        var net = nets[idx];
        var graph = LadderGraphEditorService.EnsureEditableGraph(net);

        // Nếu đang chọn 1 nút cuối nhánh hở hoặc nhánh rỗng OpenBranchStub -> vào chế độ chọn điểm đích để đóng nhánh tại chỗ
        if (_selectedGraphNode is not null &&
            graph.FindNode(_selectedGraphNode.Id) is not null &&
            !_selectedGraphNode.IsOutputOrAction)
        {
            string outPin = PlcPinSchema.GetPrimaryFlowOutputPin(_selectedGraphNode.Kind);
            SetClosingBranchSourceInPlace((idx, _selectedGraphNode.Id, outPin));
            return;
        }

        // Hoặc tự tìm nhánh hở đầu tiên (OpenBranches hoặc OpenBranchStub) trong Network để kích hoạt chế độ đóng nhánh tại chỗ
        var layout = GetOrComputeGraphLayout(graph, Math.Max(680.0, ComputeFullViewportCanvasWidth() - 24.0));
        if (layout.OpenBranches.Count > 0)
        {
            var first = layout.OpenBranches[0];
            SetClosingBranchSourceInPlace((idx, first.TailNodeId, first.TailPin));
            return;
        }

        var firstStub = graph.Nodes.FirstOrDefault(n => n.Kind == LadderElementKind.OpenBranchStub);
        if (firstStub is not null)
        {
            SetClosingBranchSourceInPlace((idx, firstStub.Id, PlcPinNames.Out));
        }
    }

    private void DeleteSelectionGraph()
    {
        if (_plc is null) return;
        var nets = GetActiveNetworks();
        if (nets.Count == 0) return;
        int netIdx = Math.Clamp(_selectedNetworkIndex, 0, nets.Count - 1);
        var net = nets[netIdx];
        var graph = LadderGraphEditorService.EnsureEditableGraph(net);

        if (_selectedGraphNode is not null && graph.FindNode(_selectedGraphNode.Id) is not null)
        {
            PushUndoSnapshot();
            if (_selectedGraphNode.Kind == LadderElementKind.OpenBranchStub)
                LadderGraphEditorService.RemoveEmptyStub(net, _selectedGraphNode.Id);
            else
                LadderGraphEditorService.RemoveNode(net, _selectedGraphNode.Id, bridgeSeries: true);
            _selectedGraphNode = graph.Nodes.LastOrDefault(n => n.Kind != LadderElementKind.BranchJunction);
            _selectedPinTarget = null;
            _closingBranchSource = null;
            NotifyProgramChanged();
            RenderNetworks();
            UpdatePropertyBarForSelectedNode();
            return;
        }

        if (!string.IsNullOrWhiteSpace(_selectedConnectionId))
        {
            PushUndoSnapshot();
            int removed = graph.Connections.RemoveAll(c => c.Id.Equals(_selectedConnectionId, StringComparison.OrdinalIgnoreCase));
            if (removed > 0) graph.IncrementStructureVersion();
            _selectedConnectionId = null;
            NotifyProgramChanged();
            RenderNetworks();
            UpdatePropertyBarForSelectedNode();
            return;
        }

        if (nets.Count > 0)
        {
            PushUndoSnapshot();
            nets.RemoveAt(netIdx);
            _selectedNetworkIndex = Math.Max(0, Math.Min(_selectedNetworkIndex, nets.Count - 1));
            ClearGraphSubSelection();
            NotifyProgramChanged();
            RenderNetworks();
            UpdatePropertyBarForSelectedNode();
        }
    }

    private void OpenGraphAutocompletePopup(UIElement anchor, LadderGraphNode node, string pinName)
    {
        UIElement effectiveAnchor = PresentationSource.FromVisual(anchor) is not null
            ? anchor
            : (pinName == "__OPERAND__"
                ? _renderedNodeVisuals.GetValueOrDefault(node.Id)
                : _renderedPinVisuals.GetValueOrDefault($"{node.Id}.{pinName}") ?? _renderedNodeVisuals.GetValueOrDefault(node.Id))
              ?? (UIElement)this;

        _autoTargetGraphNode = node;
        _autoTargetGraphPin = pinName;
        _autoTargetNode = null;
        _autoTargetWatch = null;
        OpenTagAutocompletePopup(effectiveAnchor, node: null, targetField: pinName, watchEntry: null, keepGraphTarget: true);
        var meta = PlcInstructionCatalog.Get(node.Kind);
        string displayPin = pinName == "__OPERAND__" ? (meta?.AddrLabel ?? "ADDR") : pinName;
        TxtAutoSearchHint.Text = $"[{meta?.Symbol ?? node.Kind.ToString()} • {displayPin}] {LocalizationManager.Get("Str.Plc.AutoSearchHint")}";
    }

    private bool TryApplyAutocompleteToGraphNode(string value, string symbol)
    {
        if (_plc is null || _autoTargetGraphNode is null) return false;

        PushUndoSnapshot();
        if (_autoTargetGraphPin == "__OPERAND__")
        {
            if (_autoTargetGraphNode.Kind is LadderElementKind.Jump or LadderElementKind.JumpNot or LadderElementKind.Label or LadderElementKind.JumpList or LadderElementKind.Switch or LadderElementKind.CallBlock)
            {
                _autoTargetGraphNode.Operand = value.Trim();
            }
            else
            {
                _autoTargetGraphNode.Operand = PlcProgramModel.NormalizeAddress(value);
                _autoTargetGraphNode.SymbolName = !string.IsNullOrWhiteSpace(symbol)
                    ? PlcAddressHelper.StripQuotes(symbol)
                    : (!PlcAddressHelper.IsAbsoluteAddress(value) ? PlcAddressHelper.StripQuotes(value) : string.Empty);
            }
        }
        else
        {
            var ownerGraph = FindGraphContainingNode(_autoTargetGraphNode);
            LadderGraphEditorService.SetPinBinding(_autoTargetGraphNode, _autoTargetGraphPin, value, _plc.DraftProgram, graph: ownerGraph);
        }

        _selectedGraphNode = _autoTargetGraphNode;
        _autoTargetGraphNode = null;
        TagAutocompletePopup.IsOpen = false;
        NotifyProgramChanged();
        RenderNetworks();
        UpdatePropertyBarForSelectedNode();
        return true;
    }

    private void OpenEmptyBoxPopupForGraphNode(UIElement anchor, LadderGraphNode node)
    {
        UIElement effectiveAnchor = PresentationSource.FromVisual(anchor) is not null
            ? anchor
            : _renderedNodeVisuals.GetValueOrDefault(node.Id) ?? (UIElement)this;

        _emptyBoxTargetGraphNode = node;
        _emptyBoxTargetNode = null;
        EmptyBoxPopup.IsOpen = false;
        EmptyBoxPopup.PlacementTarget = effectiveAnchor;
        TbEmptyBoxCmd.Text = node.Operand == "???" ? string.Empty : node.Operand;
        RebuildEmptyBoxSuggestions();
        SchedulePopupOpenAfterMouseRelease(() =>
        {
            if (EmptyBoxPopup.PlacementTarget is not UIElement target || PresentationSource.FromVisual(target) is null)
                EmptyBoxPopup.PlacementTarget = this;
            EmptyBoxPopup.IsOpen = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                TbEmptyBoxCmd.Focus();
                TbEmptyBoxCmd.SelectAll();
            });
        });
    }

    private bool TryTransformEmptyBoxGraphNode(LadderElementKind resolvedKind)
    {
        if (_plc is null || _emptyBoxTargetGraphNode is null) return false;
        EmptyBoxPopup.IsOpen = false;

        PushUndoSnapshot();
        var replacement = LadderGraphEditorService.CreateNode(_plc.DraftProgram, resolvedKind, autoAllocateDb: true);
        _emptyBoxTargetGraphNode.Kind = replacement.Kind;
        _emptyBoxTargetGraphNode.Operand = replacement.Operand;
        _emptyBoxTargetGraphNode.SymbolName = replacement.SymbolName;
        _emptyBoxTargetGraphNode.DataType = replacement.DataType;
        _emptyBoxTargetGraphNode.Expression = replacement.Expression;
        _emptyBoxTargetGraphNode.Pins.Clear();
        foreach (var kv in replacement.Pins)
            _emptyBoxTargetGraphNode.Pins[kv.Key] = kv.Value.Clone();

        FindGraphContainingNode(_emptyBoxTargetGraphNode)?.IncrementStructureVersion();
        _selectedGraphNode = _emptyBoxTargetGraphNode;
        _emptyBoxTargetGraphNode = null;
        NotifyProgramChanged();
        RenderNetworks();
        UpdatePropertyBarForSelectedNode();
        Focus();
        return true;
    }

    private static bool TryExtractDbNumber(string? addr, out int dbNum)
    {
        dbNum = 0;
        if (string.IsNullOrWhiteSpace(addr)) return false;
        string norm = PlcProgramModel.NormalizeAddress(addr);
        return norm.StartsWith("%DB", StringComparison.OrdinalIgnoreCase) &&
               !norm.Contains('.') &&
               int.TryParse(norm[3..], out dbNum) &&
               dbNum > 0;
    }

    private static bool IsDbAddressUsedByAnyNode(PlcProgramModel prog, string dbAddr, LadderGraphNode? excludeGraphNode = null)
    {
        foreach (var net in prog.EnumerateAllNetworks())
        {
            if (net.Graph is not null)
            {
                foreach (var gn in net.Graph.Nodes)
                {
                    if (ReferenceEquals(gn, excludeGraphNode)) continue;
                    if (gn.RequiresInstanceDb &&
                        PlcProgramModel.NormalizeAddress(gn.Operand).Equals(dbAddr, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
        }
        return false;
    }

    private static void SyncInstanceDbTagAfterEdit(
        PlcProgramModel prog,
        LadderGraphNode node,
        string oldAddr,
        string oldName,
        string newAddr,
        string newName,
        string dbType)
    {
        string normOld = PlcProgramModel.NormalizeAddress(oldAddr);
        string normNew = PlcProgramModel.NormalizeAddress(newAddr);

        // Nếu người dùng đổi sang số %DB khác -> dọn tag %DB cũ mồ côi trước để KHÔNG bị nhân đôi tên Tag khi RenameTagEverywhere!
        if (!string.IsNullOrWhiteSpace(normOld) &&
            !normOld.Equals(normNew, StringComparison.OrdinalIgnoreCase) &&
            TryExtractDbNumber(normOld, out _) &&
            !IsDbAddressUsedByAnyNode(prog, normOld, excludeGraphNode: node))
        {
            prog.Tags.RemoveAll(t => PlcProgramModel.NormalizeAddress(t.Address).Equals(normOld, StringComparison.OrdinalIgnoreCase));

            // Cập nhật các tiếp điểm đang trỏ trực tiếp %DB_cu.Q / .QU / .ET / .CV sang %DB_moi
            string oldPrefix = normOld + ".";
            string newPrefix = normNew + ".";
            foreach (var net in prog.EnumerateAllNetworks())
            {
                if (net.Graph is null) continue;
                foreach (var gn in net.Graph.Nodes)
                {
                    if (gn.Operand.StartsWith(oldPrefix, StringComparison.OrdinalIgnoreCase))
                        gn.Operand = newPrefix + gn.Operand[oldPrefix.Length..];
                }
            }
        }

        // Gỡ bỏ các tag %DB mồ côi khác vô tình trùng tên newName để tra cứu "TenDB".Q / .QU luôn trỏ đúng %DB hiện hành
        if (!string.IsNullOrWhiteSpace(newName))
        {
            prog.Tags.RemoveAll(t =>
                !PlcProgramModel.NormalizeAddress(t.Address).Equals(normNew, StringComparison.OrdinalIgnoreCase) &&
                t.Name.Equals(newName, StringComparison.OrdinalIgnoreCase) &&
                TryExtractDbNumber(t.Address, out _) &&
                !IsDbAddressUsedByAnyNode(prog, PlcProgramModel.NormalizeAddress(t.Address), excludeGraphNode: node));
        }

        prog.EnsureTagExists(normNew, newName, dbType, overwriteDataType: true);
        if (!string.IsNullOrWhiteSpace(oldName) && !oldName.Equals(newName, StringComparison.OrdinalIgnoreCase))
            prog.RenameTagEverywhere(oldName, newName);
    }

    private void PromptCallOptionsForGraphNode(LadderGraphNode node)
    {
        if (_plc is null) return;
        var prog = _plc.DraftProgram;
        var meta = PlcInstructionCatalog.Get(node.Kind);
        int defaultNum = TryExtractDbNumber(node.Operand, out int existingNum)
            ? existingNum
            : prog.AllocateNextDbNumber();
        string suggested = !string.IsNullOrWhiteSpace(node.SymbolName)
            ? PlcAddressHelper.StripQuotes(node.SymbolName)
            : $"{node.Kind}_DB_{defaultNum}";

        var dlg = new PlcCallOptionsDialog(meta?.BoxHeader ?? node.Kind.ToString(), suggested, defaultNum);
        var owner = Window.GetWindow(this);
        if (owner is { IsVisible: true }) dlg.Owner = owner;

        if (dlg.ShowDialog() == true)
        {
            PushUndoSnapshot();
            string oldAddr = node.Operand;
            string oldName = PlcAddressHelper.StripQuotes(node.SymbolName);
            string dbAddr = $"%DB{dlg.SelectedDbNumber}";
            string dbName = dlg.SelectedDbName;
            node.Operand = dbAddr;
            node.SymbolName = dbName;
            SyncInstanceDbTagAfterEdit(prog, node, oldAddr, oldName, dbAddr, dbName, PlcPinSchema.GetInstanceDbDataType(node.Kind));
            NotifyProgramChanged();
            RenderNetworks();
            UpdatePropertyBarForSelectedNode();
        }
    }

    private void OpenCalculateDialogForGraphNode(LadderGraphNode node)
    {
        var dlg = new PlcCalculateDialog(node.DataType, node.Expression);
        var owner = Window.GetWindow(this);
        if (owner is { IsVisible: true }) dlg.Owner = owner;

        if (dlg.ShowDialog() == true)
        {
            PushUndoSnapshot();
            node.DataType = dlg.SelectedDataType;
            node.Expression = dlg.ExpressionText;
            bool addedPin = false;
            for (int k = 3; k <= dlg.RequiredInputs; k++)
            {
                if (!node.Pins.ContainsKey($"IN{k}"))
                {
                    node.SetPin($"IN{k}", "0");
                    addedPin = true;
                }
            }
            if (addedPin) FindGraphContainingNode(node)?.IncrementStructureVersion();
            NotifyProgramChanged();
            RenderNetworks();
            UpdatePropertyBarForSelectedNode();
        }
    }

    private void OpenDataTypeQuickMenu(UIElement anchor, LadderGraphNode node)
    {
        var cm = new ContextMenu();
        foreach (string dt in PlcInstructionCatalog.GetSupportedDataTypesForInstruction(node.Kind))
        {
            string captured = dt;
            var item = new MenuItem { Header = dt, IsChecked = string.Equals(node.DataType, dt, StringComparison.OrdinalIgnoreCase) };
            item.Click += (_, _) =>
            {
                PushUndoSnapshot();
                node.DataType = captured;
                NotifyProgramChanged();
                RenderNetworks();
                UpdatePropertyBarForSelectedNode();
            };
            cm.Items.Add(item);
        }
        cm.PlacementTarget = PresentationSource.FromVisual(anchor) is not null ? anchor : this;
        cm.Placement = PlacementMode.Bottom;
        SchedulePopupOpenAfterMouseRelease(() =>
        {
            if (cm.PlacementTarget is not UIElement target || PresentationSource.FromVisual(target) is null)
                cm.PlacementTarget = this;
            cm.IsOpen = true;
        });
    }

    private ContextMenu BuildGraphNetworkContextMenu(int netIdx, LadderNetwork net)
    {
        var cm = new ContextMenu();
        var insBelow = new MenuItem { Header = LocalizationManager.Get("Str.Plc.CtxInsertNetBelow"), InputGestureText = "Shift+F2" };
        insBelow.Click += (_, _) => { _selectedNetworkIndex = netIdx; InsertNetworkBelowCurrent(); };
        cm.Items.Add(insBelow);

        var dupNet = new MenuItem { Header = "Nhân bản Network" };
        dupNet.Click += (_, _) =>
        {
            PushUndoSnapshot();
            var nets = GetActiveNetworks();
            nets.Insert(netIdx + 1, net.Clone(regenerateIds: true));
            _selectedNetworkIndex = netIdx + 1;
            ClearGraphSubSelection();
            NotifyProgramChanged();
            RenderNetworks();
        };
        cm.Items.Add(dupNet);

        var delNet = new MenuItem { Header = LocalizationManager.Get("Str.Plc.CtxDelete"), Foreground = CreateBrush("#EF4444") };
        delNet.Click += (_, _) =>
        {
            _selectedNetworkIndex = netIdx;
            ClearGraphSubSelection();
            DeleteSelectionGraph();
        };
        cm.Items.Add(delNet);
        return cm;
    }

    private ContextMenu BuildWireContextMenu(LadderNetwork net, int netIdx, LadderConnection conn)
    {
        var cm = new ContextMenu();

        var openBr = new MenuItem { Header = "Mở nhánh song song tại đây", InputGestureText = "Shift+F8" };
        openBr.Click += (_, _) =>
        {
            _selectedNetworkIndex = netIdx;
            _selectedGraphNode = null;
            _selectedConnectionId = conn.Id;
            OpenParallelBranchGraph();
        };
        cm.Items.Add(openBr);

        var insNo = new MenuItem { Header = "Chèn tiếp điểm --||-- trên dây này" };
        insNo.Click += (_, _) =>
        {
            _selectedNetworkIndex = netIdx;
            _selectedConnectionId = conn.Id;
            InsertInstructionGraph(LadderElementKind.ContactNO);
        };
        cm.Items.Add(insNo);

        var delWire = new MenuItem { Header = "Xóa dây nối này", Foreground = CreateBrush("#EF4444") };
        delWire.Click += (_, _) =>
        {
            PushUndoSnapshot();
            var g = net.ResolveEffectiveGraph();
            int removed = g.Connections.RemoveAll(c => c.Id.Equals(conn.Id, StringComparison.OrdinalIgnoreCase));
            if (removed > 0) g.IncrementStructureVersion();
            _selectedConnectionId = null;
            NotifyProgramChanged();
            RenderNetworks();
        };
        cm.Items.Add(delWire);
        return cm;
    }

    private ContextMenu BuildGraphNodeContextMenu(LadderNetwork net, LadderGraphNode node, int netIdx)
    {
        var cm = new ContextMenu();

        if (LadderGraphEditorService.IsSwitchableContact(node.Kind))
        {
            var swMenu = new MenuItem { Header = "Đổi loại tiếp điểm (--||-- / --|/|-- / --|P|-- / --|N|--)" };
            foreach (var (k, lbl) in new[]
            {
                (LadderElementKind.ContactNO, "--| |--  NO"),
                (LadderElementKind.ContactNC, "--|/|--  NC"),
                (LadderElementKind.EdgePositive, "--|P|--  Sườn lên"),
                (LadderElementKind.EdgeNegative, "--|N|--  Sườn xuống")
            })
            {
                var ck = k;
                var sub = new MenuItem { Header = lbl, IsChecked = node.Kind == k };
                sub.Click += (_, _) =>
                {
                    PushUndoSnapshot();
                    LadderGraphEditorService.SwitchContactKind(node, ck);
                    NotifyProgramChanged();
                    RenderNetworks();
                };
                swMenu.Items.Add(sub);
            }
            cm.Items.Add(swMenu);
        }

        var openBr = new MenuItem { Header = "Mở nhánh song song (Open Branch)", InputGestureText = "Shift+F8" };
        openBr.Click += (_, _) =>
        {
            SelectGraphNode(netIdx, node);
            OpenParallelBranchGraph();
        };
        cm.Items.Add(openBr);

        var openBrAfter = new MenuItem { Header = $"Tách nhánh song song SAU chân {PlcPinSchema.GetPrimaryFlowOutputPin(node.Kind)}" };
        openBrAfter.Click += (_, _) =>
        {
            _selectedNetworkIndex = netIdx;
            _selectedPinTarget = (node.Id, PlcPinSchema.GetPrimaryFlowOutputPin(node.Kind), LadderPinVisualSide.Right);
            OpenParallelBranchGraph();
        };
        cm.Items.Add(openBrAfter);

        if (node.RequiresInstanceDb)
        {
            var callOpt = new MenuItem { Header = "Đổi Data Block (Call options)..." };
            callOpt.Click += (_, _) => PromptCallOptionsForGraphNode(node);
            cm.Items.Add(callOpt);
        }

        cm.Items.Add(new Separator());
        var delItem = new MenuItem { Header = LocalizationManager.Get("Str.Plc.CtxDelete"), InputGestureText = "Delete", Foreground = CreateBrush("#EF4444") };
        delItem.Click += (_, _) =>
        {
            _selectedNetworkIndex = netIdx;
            _selectedGraphNode = node;
            DeleteSelectionGraph();
        };
        cm.Items.Add(delItem);
        return cm;
    }

    // =========================================================================
    // C. ĐỒNG BỘ THANH PROPERTY BAR VỚI LADDERGRAPHNODE ĐANG CHỌN
    // =========================================================================

    private void UpdatePropertyBarForGraphNode()
    {
        PanelPropDataType.Visibility = Visibility.Collapsed;
        PanelPropAddress.Visibility = Visibility.Collapsed;
        PanelPropSymbol.Visibility = Visibility.Collapsed;
        PanelPropParam1.Visibility = Visibility.Collapsed;
        PanelPropParam2.Visibility = Visibility.Collapsed;
        PanelPropExtra.Visibility = Visibility.Collapsed;
        PanelPropOut.Visibility = Visibility.Collapsed;
        BtnEditEquation.Visibility = Visibility.Collapsed;
        BtnInsertPinInput.Visibility = Visibility.Collapsed;
        BtnInsertPinOutput.Visibility = Visibility.Collapsed;
        BtnApplyNodeProps.Visibility = Visibility.Collapsed;

        if (_plc is null || _selectedGraphNode is null || _selectedGraphNode.Kind == LadderElementKind.BranchJunction)
        {
            if (_selectedPinTarget is { } pt)
                TxtSelectedNodeSummary.Text = $"Pin: {pt.NodeId}.{pt.PinName} — Chạm lệnh để nối mạch vào chân này";
            else if (!string.IsNullOrWhiteSpace(_selectedConnectionId))
                TxtSelectedNodeSummary.Text = "Đang chọn dây nối — Chèn lệnh vào dây hoặc bấm Mở nhánh song song (Shift+F8)";
            else
                TxtSelectedNodeSummary.Text = LocalizationManager.Get("Str.Plc.DoubleClickHint");
            return;
        }

        if (_selectedGraphNode.Kind == LadderElementKind.OpenBranchStub)
        {
            TxtSelectedNodeSummary.Text = "Nhánh rỗng đang hở — chèn lệnh hoặc đóng nhánh bằng »";
            return;
        }

        var n = _selectedGraphNode;
        var meta = PlcInstructionCatalog.Get(n.Kind);
        TxtSelectedNodeSummary.Text = $"[{meta?.Symbol ?? n.Kind.ToString()}]";
        BtnApplyNodeProps.Visibility = Visibility.Visible;

        if (PlcInstructionCatalog.SupportsDataTypeSelector(n.Kind))
        {
            _updatingPropDataType = true;
            PanelPropDataType.Visibility = Visibility.Visible;
            CbPropDataType.Items.Clear();
            var supported = PlcInstructionCatalog.GetSupportedDataTypesForInstruction(n.Kind);
            foreach (string dt in supported) CbPropDataType.Items.Add(dt);
            string curDt = string.IsNullOrWhiteSpace(n.DataType) ? supported[0] : n.DataType;
            CbPropDataType.SelectedItem = supported.FirstOrDefault(x => x.Equals(curDt, StringComparison.OrdinalIgnoreCase)) ?? supported[0];
            _updatingPropDataType = false;
        }

        if (!string.IsNullOrWhiteSpace(n.Operand) || meta?.AddrLabel is not null || n.RequiresInstanceDb)
        {
            PanelPropAddress.Visibility = Visibility.Visible;
            LblPropAddress.Text = $"{meta?.AddrLabel ?? "Addr"}:";
            TbPropAddress.Text = n.Operand;
            PanelPropSymbol.Visibility = Visibility.Visible;
            TbPropSymbol.Text = _plc.DraftProgram.ResolveTagName(n.Operand, n.SymbolName);
        }

        var valPins = PlcPinSchema.GetValueParameterPins(n.Kind);
        var inValPins = valPins.Where(p => p.Direction == PlcPinDirection.Input).ToList();
        var outValPins = valPins.Where(p => p.Direction is PlcPinDirection.Output or PlcPinDirection.InOut).ToList();

        if (inValPins.Count >= 1)
        {
            PanelPropParam1.Visibility = Visibility.Visible;
            LblPropParam1.Text = $"{inValPins[0].Name}:";
            TbPropParam1.Text = n.GetPinExpression(inValPins[0].Name);
            TbPropParam1.Tag = inValPins[0].Name;
        }
        if (inValPins.Count >= 2)
        {
            PanelPropParam2.Visibility = Visibility.Visible;
            LblPropParam2.Text = $"{inValPins[1].Name}:";
            TbPropParam2.Text = n.GetPinExpression(inValPins[1].Name);
            TbPropParam2.Tag = inValPins[1].Name;
        }
        if (inValPins.Count >= 3)
        {
            PanelPropExtra.Visibility = Visibility.Visible;
            LblPropExtra.Text = $"{inValPins[2].Name}:";
            TbPropExtra.Text = n.GetPinExpression(inValPins[2].Name);
            TbPropExtra.Tag = inValPins[2].Name;
        }
        else if (n.Kind == LadderElementKind.Calculate)
        {
            PanelPropExtra.Visibility = Visibility.Visible;
            LblPropExtra.Text = "Expr:";
            TbPropExtra.Text = n.Expression;
            TbPropExtra.Tag = "__EXPR__";
            BtnEditEquation.Visibility = Visibility.Visible;
        }

        if (outValPins.Count >= 1)
        {
            PanelPropOut.Visibility = Visibility.Visible;
            LblPropOut.Text = $"{outValPins[0].Name}:";
            TbPropOut.Text = n.GetPinExpression(outValPins[0].Name);
            TbPropOut.Tag = outValPins[0].Name;
        }

        if (PlcInstructionCatalog.SupportsMultiInput(n.Kind) && n.Kind != LadderElementKind.Calculate)
            BtnInsertPinInput.Visibility = Visibility.Visible;
        if (PlcInstructionCatalog.SupportsMultiOutput(n.Kind))
            BtnInsertPinOutput.Visibility = Visibility.Visible;
    }

    private void ApplyGraphNodeProperties()
    {
        if (_plc is null || _selectedGraphNode is null ||
            _selectedGraphNode.Kind is LadderElementKind.BranchJunction or LadderElementKind.OpenBranchStub)
            return;

        var n = _selectedGraphNode;
        bool changed = false;

        string? nextOperand = null;
        string? nextSymbol = null;
        if (PanelPropAddress.Visibility == Visibility.Visible)
        {
            string rawAddr = TbPropAddress.Text.Trim();
            nextOperand = n.Kind is LadderElementKind.Jump or LadderElementKind.JumpNot or LadderElementKind.Label or LadderElementKind.CallBlock
                ? rawAddr
                : PlcProgramModel.NormalizeAddress(rawAddr);
            if (!string.Equals(nextOperand, n.Operand, StringComparison.Ordinal))
                changed = true;

            if (PanelPropSymbol.Visibility == Visibility.Visible)
            {
                string rawSym = PlcAddressHelper.StripQuotes(TbPropSymbol.Text.Trim());
                string curDisplayedSym = PlcAddressHelper.StripQuotes(_plc.DraftProgram.ResolveTagName(n.Operand, n.SymbolName));
                if (!string.Equals(rawSym, curDisplayedSym, StringComparison.Ordinal))
                {
                    nextSymbol = rawSym;
                    changed = true;
                }
            }
        }

        string NormalizePinInput(string raw)
        {
            string trimmed = (raw ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(trimmed)) return string.Empty;
            return PlcAddressHelper.IsAbsoluteAddress(trimmed)
                ? PlcAddressHelper.NormalizeAddress(trimmed)
                : trimmed;
        }

        var pinUpdates = new List<(string PinName, string RawText)>();
        void CollectPinDiff(Panel panel, TextBox tb)
        {
            if (panel.Visibility != Visibility.Visible || tb.Tag is not string pinName) return;
            if (pinName == "__EXPR__") return;
            string nextExpr = NormalizePinInput(tb.Text);
            string curExpr = n.GetPinExpression(pinName);
            if (!string.Equals(nextExpr, curExpr, StringComparison.Ordinal))
            {
                pinUpdates.Add((pinName, tb.Text));
                changed = true;
            }
        }

        CollectPinDiff(PanelPropParam1, TbPropParam1);
        CollectPinDiff(PanelPropParam2, TbPropParam2);
        CollectPinDiff(PanelPropExtra, TbPropExtra);
        CollectPinDiff(PanelPropOut, TbPropOut);

        string? nextExpression = null;
        if (PanelPropExtra.Visibility == Visibility.Visible && TbPropExtra.Tag is string pExTag && pExTag == "__EXPR__")
        {
            string trimmedExpr = TbPropExtra.Text.Trim();
            if (!string.Equals(trimmedExpr, n.Expression, StringComparison.Ordinal))
            {
                nextExpression = trimmedExpr;
                changed = true;
            }
        }

        if (!changed) return;

        PushUndoSnapshot();

        string prevAddr = n.Operand;
        string prevSym = PlcAddressHelper.StripQuotes(n.SymbolName);

        if (nextOperand is not null)
            n.Operand = nextOperand;
        if (nextSymbol is not null)
            n.SymbolName = nextSymbol;
        else if (nextOperand is not null && !n.RequiresInstanceDb)
            n.SymbolName = _plc.DraftProgram.ResolveTagName(n.Operand);
        if (nextExpression is not null)
            n.Expression = nextExpression;

        if (n.RequiresInstanceDb && (nextOperand is not null || nextSymbol is not null) && TryExtractDbNumber(n.Operand, out _))
        {
            SyncInstanceDbTagAfterEdit(
                _plc.DraftProgram,
                n,
                prevAddr,
                prevSym,
                n.Operand,
                PlcAddressHelper.StripQuotes(n.SymbolName),
                PlcPinSchema.GetInstanceDbDataType(n.Kind));
        }

        var propOwnerGraph = FindGraphContainingNode(n);
        foreach (var (pinName, rawText) in pinUpdates)
            LadderGraphEditorService.SetPinBinding(n, pinName, rawText, _plc.DraftProgram, graph: propOwnerGraph);

        NotifyProgramChanged();
        RenderNetworks();
        UpdatePropertyBarForSelectedNode();
    }

    // =========================================================================
    // PHÍM TẮT CHUẨN SIEMENS TIA PORTAL & ĐIỀU HƯỚNG ĐỒ THỊ 2D (ARROWS / SPACE / ENTER)
    // =========================================================================

    private bool CycleSelectedContactKindGraph()
    {
        if (_plc is null || _selectedGraphNode is null) return false;
        if (!LadderGraphEditorService.IsSwitchableContact(_selectedGraphNode.Kind)) return false;

        LadderElementKind nextKind = _selectedGraphNode.Kind switch
        {
            LadderElementKind.ContactNO => LadderElementKind.ContactNC,
            LadderElementKind.ContactNC => LadderElementKind.EdgePositive,
            LadderElementKind.EdgePositive => LadderElementKind.EdgeNegative,
            _ => LadderElementKind.ContactNO
        };

        PushUndoSnapshot();
        LadderGraphEditorService.SwitchContactKind(_selectedGraphNode, nextKind, _plc.DraftProgram);
        NotifyProgramChanged();
        RenderNetworks();
        UpdatePropertyBarForSelectedNode();
        return true;
    }

    private bool OpenQuickEditForSelectedGraphTarget()
    {
        if (_plc is null) return false;

        // 1. Nếu con trỏ đang nằm trên một chân cụ thể (PT, PV, IN1, IN2, OUT, R, S1...)
        if (_selectedPinTarget is { } pt)
        {
            var nets = GetActiveNetworks();
            if (_selectedNetworkIndex >= 0 && _selectedNetworkIndex < nets.Count)
            {
                var node = nets[_selectedNetworkIndex].ResolveEffectiveGraph().FindNode(pt.NodeId);
                if (node is not null)
                {
                    var anchor = _renderedPinVisuals.GetValueOrDefault($"{node.Id}.{pt.PinName}")
                                 ?? _renderedNodeVisuals.GetValueOrDefault(node.Id)
                                 ?? (UIElement)TbPropParam1;
                    OpenGraphAutocompletePopup(anchor, node, pt.PinName);
                    return true;
                }
            }
        }

        // 2. Nếu đang chọn một nút trên đồ thị
        if (_selectedGraphNode is null ||
            _selectedGraphNode.Kind is LadderElementKind.BranchJunction or LadderElementKind.OpenBranchStub)
            return false;

        var nodeAnchor = _renderedNodeVisuals.GetValueOrDefault(_selectedGraphNode.Id) ?? (UIElement)BtnEmptyBox;
        if (_selectedGraphNode.Kind == LadderElementKind.EmptyBox)
        {
            OpenEmptyBoxPopupForGraphNode(nodeAnchor, _selectedGraphNode);
            return true;
        }

        // Nếu nút có Operand (tiếp điểm, cuộn dây, Timer/Counter/RS/SR) -> mở nhập địa chỉ Tag; ngược lại (ADD/MUL/MOVE/CMP) -> mở chân tham số đầu tiên
        var meta = PlcInstructionCatalog.Get(_selectedGraphNode.Kind);
        if (!string.IsNullOrWhiteSpace(_selectedGraphNode.Operand) || meta?.AddrLabel is not null || _selectedGraphNode.RequiresInstanceDb)
        {
            OpenGraphAutocompletePopup(nodeAnchor, _selectedGraphNode, "__OPERAND__");
            return true;
        }

        var firstValPin = PlcPinSchema.GetValueParameterPins(_selectedGraphNode.Kind).FirstOrDefault();
        if (firstValPin is not null)
        {
            var pinAnchor = _renderedPinVisuals.GetValueOrDefault($"{_selectedGraphNode.Id}.{firstValPin.Name}") ?? nodeAnchor;
            OpenGraphAutocompletePopup(pinAnchor, _selectedGraphNode, firstValPin.Name);
            return true;
        }

        return false;
    }

    private void NavigateGraphHorizontal(int dir)
    {
        if (_plc is null) return;
        var nets = GetActiveNetworks();
        if (nets.Count == 0) return;
        _selectedNetworkIndex = Math.Clamp(_selectedNetworkIndex, 0, nets.Count - 1);
        var layout = GetOrComputeGraphLayout(nets[_selectedNetworkIndex].ResolveEffectiveGraph(), Math.Max(680.0, ComputeFullViewportCanvasWidth() - 24.0));
        var navNodes = layout.Nodes.Where(n => !n.IsJunction).ToList();
        if (navNodes.Count == 0) return;

        // Nếu đang ở chân bên trái của hộp hàm và bấm Phải -> chuyển sang thân hộp / chân phải; ngược lại từ chân phải bấm Trái -> thân hộp / chân trái
        if (_selectedPinTarget is { } pt && layout.NodeMap.TryGetValue(pt.NodeId, out var pinOwner) && !pinOwner.IsInlineGlyph)
        {
            if (dir > 0 && pt.Side == LadderPinVisualSide.Left)
            {
                bool hadOverlay = HasActiveInPlaceGraphOverlay();
                ClearInPlaceGraphOverlays();
                _selectedGraphNode = pinOwner.Node;
                _selectedPinTarget = null;
                RefreshGraphSelectionVisuals(hadOverlay);
                UpdatePropertyBarForSelectedNode();
                return;
            }
            if (dir < 0 && pt.Side == LadderPinVisualSide.Right)
            {
                bool hadOverlay = HasActiveInPlaceGraphOverlay();
                ClearInPlaceGraphOverlays();
                _selectedGraphNode = pinOwner.Node;
                _selectedPinTarget = null;
                RefreshGraphSelectionVisuals(hadOverlay);
                UpdatePropertyBarForSelectedNode();
                return;
            }
        }

        // Nếu đang ở thân hộp hàm nhiều chân -> bước vào chân trái/phải trước khi nhảy sang nút hàng xóm
        if (_selectedPinTarget is null && _selectedGraphNode is not null &&
            layout.NodeMap.TryGetValue(_selectedGraphNode.Id, out var curBox) && !curBox.IsInlineGlyph)
        {
            var sidePins = dir < 0 ? curBox.LeftPins : curBox.RightPins;
            if (sidePins.Count > 0)
            {
                bool hadOverlay = HasActiveInPlaceGraphOverlay();
                ClearInPlaceGraphOverlays();
                var p = sidePins[0];
                _selectedPinTarget = (curBox.Node.Id, p.PinName, p.Side);
                RefreshGraphSelectionVisuals(hadOverlay);
                UpdatePropertyBarForSelectedNode();
                return;
            }
        }

        // Di chuyển sang nút kế tiếp theo trục X (ưu tiên cùng hàng Y)
        LadderNodeLayout? curNodeLayout = null;
        if (_selectedPinTarget is { } curPt)
            layout.NodeMap.TryGetValue(curPt.NodeId, out curNodeLayout);
        else if (_selectedGraphNode is not null)
            layout.NodeMap.TryGetValue(_selectedGraphNode.Id, out curNodeLayout);

        if (curNodeLayout is null)
        {
            SelectGraphNode(_selectedNetworkIndex, dir > 0 ? navNodes[0].Node : navNodes[^1].Node);
            return;
        }

        double curX = curNodeLayout.X + curNodeLayout.Width * 0.5;
        double curY = curNodeLayout.PrimaryFlowY;

        var candidate = navNodes
            .Where(n => n.Node.Id != curNodeLayout.Node.Id)
            .Where(n => dir > 0 ? (n.X + n.Width * 0.5) > curX + 8 : (n.X + n.Width * 0.5) < curX - 8)
            .OrderBy(n => Math.Abs(n.PrimaryFlowY - curY) * 2.5 + Math.Abs((n.X + n.Width * 0.5) - curX))
            .FirstOrDefault();

        if (candidate is not null)
        {
            bool hadOverlay = HasActiveInPlaceGraphOverlay();
            ClearInPlaceGraphOverlays();
            _selectedPinTarget = null;
            _selectedConnectionId = null;
            _selectedGraphNode = candidate.Node;
            RefreshGraphSelectionVisuals(hadOverlay);
            UpdatePropertyBarForSelectedNode();
            if (_renderedNodeVisuals.TryGetValue(candidate.Node.Id, out var vis))
                vis.BringIntoView();
        }
    }

    private void NavigateGraphVertical(int dir)
    {
        if (_plc is null) return;
        var nets = GetActiveNetworks();
        if (nets.Count == 0) return;
        _selectedNetworkIndex = Math.Clamp(_selectedNetworkIndex, 0, nets.Count - 1);
        var layout = GetOrComputeGraphLayout(nets[_selectedNetworkIndex].ResolveEffectiveGraph(), Math.Max(680.0, ComputeFullViewportCanvasWidth() - 24.0));
        var navNodes = layout.Nodes.Where(n => !n.IsJunction).ToList();

        // 1. Nếu đang chọn một hộp hàm nhiều chân hoặc 1 chân của nó -> duyệt lên/xuống qua từng chân (R, S1, CU, IN, PT, PV, IN1, IN2...)
        if (_selectedPinTarget is { } pt && layout.NodeMap.TryGetValue(pt.NodeId, out var pinOwner) && !pinOwner.IsInlineGlyph)
        {
            var sidePins = pt.Side == LadderPinVisualSide.Left ? pinOwner.LeftPins : pinOwner.RightPins;
            int pIdx = sidePins.FindIndex(p => p.PinName.Equals(pt.PinName, StringComparison.OrdinalIgnoreCase));
            int nextP = pIdx + dir;
            if (nextP >= 0 && nextP < sidePins.Count)
            {
                bool hadOverlay = HasActiveInPlaceGraphOverlay();
                ClearInPlaceGraphOverlays();
                _selectedPinTarget = (pinOwner.Node.Id, sidePins[nextP].PinName, sidePins[nextP].Side);
                _selectedGraphNode = pinOwner.Node;
                RefreshGraphSelectionVisuals(hadOverlay);
                UpdatePropertyBarForSelectedNode();
                return;
            }
        }
        else if (_selectedPinTarget is null && _selectedGraphNode is not null &&
                 layout.NodeMap.TryGetValue(_selectedGraphNode.Id, out var box) && !box.IsInlineGlyph &&
                 box.LeftPins.Count > 1 && dir > 0)
        {
            // Bấm Xuống từ thân hộp hàm -> nhảy vào chân bên trái thứ 2 (VD: PT, R, S1, IN1)
            bool hadOverlay = HasActiveInPlaceGraphOverlay();
            ClearInPlaceGraphOverlays();
            var p = box.LeftPins[1];
            _selectedPinTarget = (box.Node.Id, p.PinName, p.Side);
            RefreshGraphSelectionVisuals(hadOverlay);
            UpdatePropertyBarForSelectedNode();
            return;
        }

        // 2. Chuyển lên/xuống giữa các nhánh song song trong cùng Network
        LadderNodeLayout? curNodeLayout = null;
        if (_selectedPinTarget is { } curPt)
            layout.NodeMap.TryGetValue(curPt.NodeId, out curNodeLayout);
        else if (_selectedGraphNode is not null)
            layout.NodeMap.TryGetValue(_selectedGraphNode.Id, out curNodeLayout);

        if (curNodeLayout is not null)
        {
            double curX = curNodeLayout.X + curNodeLayout.Width * 0.5;
            double curY = curNodeLayout.PrimaryFlowY;

            var parallelTarget = navNodes
                .Where(n => n.Node.Id != curNodeLayout.Node.Id)
                .Where(n => dir > 0 ? n.PrimaryFlowY > curY + 14 : n.PrimaryFlowY < curY - 14)
                .OrderBy(n => Math.Abs(n.PrimaryFlowY - curY) + Math.Abs((n.X + n.Width * 0.5) - curX) * 0.4)
                .FirstOrDefault();

            if (parallelTarget is not null)
            {
                bool hadOverlay = HasActiveInPlaceGraphOverlay();
                ClearInPlaceGraphOverlays();
                _selectedPinTarget = null;
                _selectedConnectionId = null;
                _selectedGraphNode = parallelTarget.Node;
                RefreshGraphSelectionVisuals(hadOverlay);
                UpdatePropertyBarForSelectedNode();
                if (_renderedNodeVisuals.TryGetValue(parallelTarget.Node.Id, out var vis))
                    vis.BringIntoView();
                return;
            }
        }

        // 3. Nếu đã hết nhánh song song -> nhảy sang Network kế trên / kế dưới
        int nextNet = _selectedNetworkIndex + dir;
        if (nextNet >= 0 && nextNet < nets.Count)
        {
            bool hadOverlay = HasActiveInPlaceGraphOverlay();
            _selectedNetworkIndex = nextNet;
            ClearGraphSubSelection();
            ClearInPlaceGraphOverlays();
            _selectedGraphNode = nets[nextNet].ResolveEffectiveGraph().Nodes.FirstOrDefault(n => n.Kind != LadderElementKind.BranchJunction);
            RefreshGraphSelectionVisuals(hadOverlay);
            UpdatePropertyBarForSelectedNode();
            if (_selectedGraphNode is not null && _renderedNodeVisuals.TryGetValue(_selectedGraphNode.Id, out var nextVis))
                nextVis.BringIntoView();
            else if (_networkCardBorders.TryGetValue(nextNet, out var cardVis))
                cardVis.BringIntoView();
        }
    }

    /// <summary>
    /// Cho phép bật đồng thời overlay menu chuyển đổi tiếp điểm tại chỗ (Ảnh 7) và ô nhập tham số (VD: PT)
    /// trực tiếp trên Canvas — dùng cho thao tác tại chỗ &amp; kiểm thử chụp ảnh giao diện.
    /// </summary>
    public void SetInPlaceEditorOverlays(string? contactNodeId, string? paramNodeId, string? paramPinName)
    {
        _inPlaceSwitcherNodeId = contactNodeId;
        _inPlaceParamEditorTarget = (!string.IsNullOrWhiteSpace(paramNodeId) && !string.IsNullOrWhiteSpace(paramPinName))
            ? (paramNodeId, paramPinName)
            : null;
        RenderNetworks();
    }

    private void RenderInPlaceCanvasOverlays(Canvas canvas, LadderNetworkLayout layout, TiaPalette pal)
    {
        // 1. Dropdown chuyển nhanh tiếp điểm tại chỗ (--||-- / --|/|-- / --|P|-- / --|N|--) giống hệt Ảnh 7 TIA Portal
        if (!string.IsNullOrWhiteSpace(_inPlaceSwitcherNodeId) &&
            layout.NodeMap.TryGetValue(_inPlaceSwitcherNodeId, out var cLayout) &&
            LadderGraphEditorService.IsSwitchableContact(cLayout.Node.Kind))
        {
            var node = cLayout.Node;
            double x = cLayout.X + 4;
            double y = cLayout.PrimaryFlowY - 12;

            var switcherPanel = new StackPanel { Width = 78 };

            // Hộp ComboBox header hiển thị ký hiệu đang chọn + mũi tên thả xuống
            string curSym = node.Kind switch
            {
                LadderElementKind.ContactNC => "-|/|-",
                LadderElementKind.EdgePositive => "-|P|-",
                LadderElementKind.EdgeNegative => "-|N|-",
                _ => "-| |-"
            };
            var hdrGrid = new Grid();
            hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            var hdrSym = new TextBlock
            {
                Text = curSym,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11.5,
                FontWeight = FontWeights.Bold,
                Foreground = CreateBrush("#111827"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            };
            var hdrArrow = new Border
            {
                Background = CreateBrush("#E5E7EB"),
                BorderBrush = CreateBrush("#94A3B8"),
                BorderThickness = new Thickness(1, 0, 0, 0),
                Child = new TextBlock
                {
                    Text = "▾",
                    FontSize = 11,
                    Foreground = CreateBrush("#111827"),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Grid.SetColumn(hdrSym, 0);
            Grid.SetColumn(hdrArrow, 1);
            hdrGrid.Children.Add(hdrSym);
            hdrGrid.Children.Add(hdrArrow);
            switcherPanel.Children.Add(new Border
            {
                Height = 22,
                Background = Brushes.White,
                BorderBrush = CreateBrush("#3B82F6"),
                BorderThickness = new Thickness(1.2),
                Child = hdrGrid
            });

            // Danh sách thả xuống 4 loại tiếp điểm với viền xanh lá chuẩn Ảnh 7
            var listStack = new StackPanel();
            var opts = new (LadderElementKind Kind, string Text)[]
            {
                (LadderElementKind.ContactNO, "-| |-"),
                (LadderElementKind.ContactNC, "-|/|-"),
                (LadderElementKind.EdgePositive, "-|P|-"),
                (LadderElementKind.EdgeNegative, "-|N|-")
            };
            foreach (var (ok, txt) in opts)
            {
                bool active = node.Kind == ok;
                var captured = ok;
                var rowBtn = new Border
                {
                    Height = 20,
                    Background = active ? CreateBrush("#2563EB") : Brushes.White,
                    Padding = new Thickness(6, 1, 4, 1),
                    Cursor = Cursors.Hand,
                    Child = new TextBlock
                    {
                        Text = txt,
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = 11.5,
                        FontWeight = FontWeights.Bold,
                        Foreground = active ? Brushes.White : CreateBrush("#111827"),
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                rowBtn.MouseLeftButtonDown += (_, e) =>
                {
                    e.Handled = true;
                    PushUndoSnapshot();
                    LadderGraphEditorService.SwitchContactKind(node, captured);
                    _inPlaceSwitcherNodeId = null;
                    NotifyProgramChanged();
                    RenderNetworks();
                    UpdatePropertyBarForSelectedNode();
                };
                listStack.Children.Add(rowBtn);
            }

            switcherPanel.Children.Add(new Border
            {
                Margin = new Thickness(0, 1, 0, 0),
                Background = Brushes.White,
                BorderBrush = CreateBrush("#16A34A"),
                BorderThickness = new Thickness(1.5),
                Child = listStack
            });

            Canvas.SetLeft(switcherPanel, x);
            Canvas.SetTop(switcherPanel, y);
            Panel.SetZIndex(switcherPanel, 95);
            canvas.Children.Add(switcherPanel);
        }

        // 2. Ô nhập tham số tại chỗ (VD: chân PT của TON kèm gợi ý Tag/Hằng số)
        if (_inPlaceParamEditorTarget is { } pe &&
            layout.NodeMap.TryGetValue(pe.NodeId, out var pNodeLayout))
        {
            var pin = pNodeLayout.FindPin(pe.PinName);
            if (pin is not null)
            {
                string currentVal = pNodeLayout.Node.GetPinExpression(pe.PinName);
                var editorStack = new StackPanel { Width = 148 };

                var inputBox = new Border
                {
                    Height = 24,
                    Background = Brushes.White,
                    BorderBrush = CreateBrush("#2563EB"),
                    BorderThickness = new Thickness(1.6),
                    CornerRadius = new CornerRadius(2),
                    Padding = new Thickness(5, 2, 5, 2),
                    Child = new DockPanel
                    {
                        Children =
                        {
                            new TextBlock
                            {
                                Text = $"{pe.PinName}:",
                                FontFamily = new FontFamily("Consolas"),
                                FontSize = 10,
                                FontWeight = FontWeights.Bold,
                                Foreground = CreateBrush("#E68A00"),
                                Margin = new Thickness(0, 0, 4, 0),
                                VerticalAlignment = VerticalAlignment.Center
                            },
                            new TextBlock
                            {
                                Text = string.IsNullOrWhiteSpace(currentVal) ? "T#3s|" : $"{currentVal}|",
                                FontFamily = new FontFamily("Consolas"),
                                FontSize = 10.5,
                                FontWeight = FontWeights.Bold,
                                Foreground = CreateBrush("#111827"),
                                VerticalAlignment = VerticalAlignment.Center
                            }
                        }
                    }
                };
                editorStack.Children.Add(inputBox);

                // Gợi ý thả xuống Tag / Hằng số cho chân tham số
                var sugList = new StackPanel();
                var suggestions = new List<(string Badge, string Text, string Type, bool Active)>
                {
                    ("T", "%MD12  \"TIME 1\"", "Time", true),
                    ("T", "%MD16  \"TIME 2\"", "Time", false),
                    ("#", "T#3s", "Const", false),
                    ("#", "T#5s", "Const", false)
                };
                foreach (var (badge, text, type, isAct) in suggestions)
                {
                    var sg = new Grid { Margin = new Thickness(3, 1.5, 3, 1.5) };
                    sg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
                    sg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    sg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
                    var bLbl = new Border
                    {
                        Width = 14,
                        Height = 14,
                        CornerRadius = new CornerRadius(2),
                        Background = CreateBrush(badge == "T" ? "#0284C7" : "#10B981"),
                        Child = new TextBlock { Text = badge, FontSize = 8.5, FontWeight = FontWeights.Bold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                    };
                    var tLbl = new TextBlock { Text = text, FontFamily = new FontFamily("Consolas"), FontSize = 9.5, FontWeight = FontWeights.SemiBold, Foreground = isAct ? Brushes.White : CreateBrush("#111827"), Margin = new Thickness(3, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                    var tyLbl = new TextBlock { Text = type, FontSize = 8.8, Foreground = isAct ? CreateBrush("#DBEAFE") : CreateBrush("#64748B"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                    Grid.SetColumn(bLbl, 0);
                    Grid.SetColumn(tLbl, 1);
                    Grid.SetColumn(tyLbl, 2);
                    sg.Children.Add(bLbl);
                    sg.Children.Add(tLbl);
                    sg.Children.Add(tyLbl);
                    sugList.Children.Add(new Border
                    {
                        Background = isAct ? CreateBrush("#2563EB") : Brushes.White,
                        Child = sg
                    });
                }

                editorStack.Children.Add(new Border
                {
                    Margin = new Thickness(0, 1, 0, 0),
                    Background = Brushes.White,
                    BorderBrush = CreateBrush("#94A3B8"),
                    BorderThickness = new Thickness(1),
                    Child = sugList
                });

                double leftX = pin.Side == LadderPinVisualSide.Left
                    ? Math.Max(20, pin.StubEndX - 150)
                    : pin.StubEndX + 4;
                Canvas.SetLeft(editorStack, leftX);
                Canvas.SetTop(editorStack, pin.AnchorY - 12);
                Panel.SetZIndex(editorStack, 96);
                canvas.Children.Add(editorStack);
            }
        }
    }
}
