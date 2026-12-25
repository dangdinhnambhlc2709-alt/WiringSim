using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using WiringSim.Avalonia.Controls;
using WiringSim.Avalonia.Helpers;
using WiringSim.Avalonia.Services;
using WiringSim.Core.Services;
using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Enums;
using WiringSim.Models.Plc;

namespace WiringSim.Avalonia.Views;

/// <summary>
/// Trình soạn thảo Ladder PLC bản Mobile / Android (Avalonia) dùng chung 100% lõi
/// LadderGraphEditorService, LadderGraphLayoutEngine, PlcInstructionCatalog &amp; PlcProgramSerializer
/// với bản Windows WPF theo đúng chuẩn Siemens TIA Portal.
/// </summary>
public partial class PlcLadderView : UserControl
{
    private sealed record MobileTiaPalette(
        bool IsLight,
        string PageBg,
        string HeaderBg,
        string HeaderBorder,
        string CardHeaderBg,
        string CardHeaderFg,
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
        string ParamStub,
        string AddrTeal,
        string SymbolFg,
        string LiteralBlue,
        string LiveBadgeBg,
        string LiveBadgeFg,
        string SelectionBlue,
        string FooterBg);

    private const int MaxUndoSteps = 50;
    private static readonly AvaloniaList<double> DashedFalseArray = new() { 4.0, 2.5 };

    private PlcControllerComponent? _plc;
    private int _selectedNetworkIndex;
    private bool _onlineMonitoring = true;

    // Trạng thái chọn phần tử / dây / chân trên đồ thị (Touch Selection Cursor)
    private LadderGraphNode? _selectedGraphNode;
    private string? _selectedConnectionId;
    private (string NodeId, string PinName, LadderPinVisualSide Side)? _selectedPinTarget;
    private (int NetIndex, string TailNodeId, string TailPin)? _closingBranchSource;

    // Undo / Redo dùng chung PlcProgramModel.Clone()
    private readonly LinkedList<PlcProgramModel> _undoStack = new();
    private readonly Stack<PlcProgramModel> _redoStack = new();

    // Danh sách callback cập nhật Online Monitoring tại chỗ (tránh dựng lại toàn bộ Visual Tree 10Hz)
    private readonly List<Action<bool>> _liveOnlineUpdaters = new();

    // Bộ nhớ đệm bố cục theo (StructureVersion, widthBucket) & tham chiếu phần tử để cập nhật chọn tại chỗ trên cảm ứng
    private sealed record CachedMobileLayout(int StructureVersion, int WidthBucket, LadderNetworkLayout Layout);
    private sealed record MobileNetworkCardVisual(int NetIdx, Border Card, Button Badge);
    private sealed record MobileWireVisual(int NetIdx, string ConnId, Polyline Poly, Border CursorDot);
    private sealed record MobileInlineVisual(int NetIdx, LadderGraphNode Node, Border GlyphBorder, Button EditChip);
    private sealed record MobileStubVisual(int NetIdx, LadderGraphNode Node, Border SelBox, Line LeadLine);
    private sealed record MobileBoxVisual(int NetIdx, LadderGraphNode Node, string PrimaryOutPin, Rectangle BoxRect);
    private sealed record MobileBoolPinVisual(int NetIdx, string NodeId, string PinName, Border PortBtn);

    private readonly ConditionalWeakTable<LadderNetworkGraph, CachedMobileLayout> _layoutCache = new();
    private readonly List<MobileNetworkCardVisual> _networkCardVisuals = new();
    private readonly List<MobileWireVisual> _wireVisuals = new();
    private readonly List<MobileInlineVisual> _inlineNodeVisuals = new();
    private readonly List<MobileStubVisual> _stubNodeVisuals = new();
    private readonly List<MobileBoxVisual> _boxNodeVisuals = new();
    private readonly List<MobileBoolPinVisual> _boolPinVisuals = new();
    private readonly Dictionary<int, TextBlock> _tagLiveTextBlocks = new();
    private bool _isRebuildingUi;
    private bool _tagsTabDirty = true;
    private bool _dataBlocksTabDirty = true;
    private int? _lastBuiltDbNumber;
    private bool _lastBuiltDbIsInstance;

    // Phiên kéo thả tự do từ nút » để đóng nhánh trên cảm ứng/chuột (Zero-GC trong lúc di chuyển 60-120 FPS)
    private const double DragCloseThresholdPx = 4.0;
    private const double DragCloseHitRadiusPx = 18.0;
    private readonly List<CloseTarget> _dragCloseTargets = new(32);
    private readonly SimPoint[] _dragPreviewPoints4 = new SimPoint[4];
    private MobileDragCloseSession? _dragCloseSession;

    private sealed class MobileDragCloseSession
    {
        public required int NetIdx { get; init; }
        public required LadderNetwork Net { get; init; }
        public required LadderNetworkGraph Graph { get; init; }
        public required LadderNetworkLayout Layout { get; init; }
        public required Canvas Canvas { get; init; }
        public required MobileTiaPalette Palette { get; init; }
        public required string TailNodeId { get; init; }
        public required string TailPin { get; init; }
        public required bool IsStub { get; init; }
        public LadderGraphNode? StubNode { get; init; }
        public required SimPoint AnchorPoint { get; init; }
        public required Point StartCanvasPoint { get; init; }
        public required Control CaptureControl { get; init; }
        public required IPointer Pointer { get; init; }

        public bool IsDragging;
        public bool HasHoverCandidate;
        public CloseTarget HoveredTarget;
        public bool HoverOk;

        public Polyline? PreviewLine;
        public Ellipse? TargetGlowRing;
        public Ellipse? TargetGlowDot;
        public Border? ForbiddenBadge;
        public IBrush? PreviewBlueBrush;
        public IBrush? PreviewGreenBrush;
    }

    // Modal chỉnh sửa Node & Pin động
    private LadderGraphNode? _editingGraphNode;
    private readonly Dictionary<string, TextBox> _dynamicPinBoxes = new(StringComparer.OrdinalIgnoreCase);
    private string _activePickerPinKey = "__OPERAND__";

    private readonly List<Border> _diChips = new();
    private readonly List<Border> _dqChips = new();
    private bool? _lastIsCompactPortrait;

    public event Action? CloseRequested;
    public event Action? ProgramModified;
    public event Action? PlcStateChanged;

    public PlcLadderView()
    {
        InitializeComponent();
        BuildIoChips();
        SizeChanged += OnViewSizeChanged;
        ApplySafeAreaInsets(SafeAreaService.Insets);
        ApplyThemeChrome();
        RefreshLocalizedTexts();
        UpdateUndoRedoButtons();
        if (Bounds.Width > 0 && Bounds.Height > 0)
            ApplyResponsiveLayout(Bounds.Width, Bounds.Height);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        LocalizationManager.LanguageChanged -= RefreshLocalizedTexts;
        LocalizationManager.LanguageChanged += RefreshLocalizedTexts;
        ThemeManager.ThemeChanged -= OnThemeChanged;
        ThemeManager.ThemeChanged += OnThemeChanged;
        SafeAreaService.InsetsChanged -= ApplySafeAreaInsets;
        SafeAreaService.InsetsChanged += ApplySafeAreaInsets;
        ApplySafeAreaInsets(SafeAreaService.Insets);
        if (Bounds.Width > 0 && Bounds.Height > 0)
            ApplyResponsiveLayout(Bounds.Width, Bounds.Height);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        CancelDragCloseSession();
        base.OnDetachedFromVisualTree(e);
        LocalizationManager.LanguageChanged -= RefreshLocalizedTexts;
        ThemeManager.ThemeChanged -= OnThemeChanged;
        SafeAreaService.InsetsChanged -= ApplySafeAreaInsets;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (DbConfirmOverlay.IsVisible)
            {
                OnDbConfirmCancelClick(this, e);
                e.Handled = true;
                return;
            }
            if (DbFieldEditorOverlay.IsVisible)
            {
                OnCloseDbFieldOverlayClick(this, e);
                e.Handled = true;
                return;
            }
            if (DbEditorOverlay.IsVisible)
            {
                OnCloseDbEditorOverlayClick(this, e);
                e.Handled = true;
                return;
            }
            if (_dragCloseSession is not null)
            {
                CancelDragCloseSession();
                e.Handled = true;
                return;
            }
            if (_closingBranchSource is not null)
            {
                _closingBranchSource = null;
                CloseBranchBanner.IsVisible = false;
                RebuildNetworksUi();
                UpdateSelectionStatusBar();
                e.Handled = true;
                return;
            }
        }
        base.OnKeyDown(e);
    }

    private static MobileTiaPalette GetPalette()
    {
        var lp = ThemeTokenCatalog.GetLadderPalette(ThemeManager.IsEffectiveDark);
        return new MobileTiaPalette(
            IsLight: lp.IsLight,
            PageBg: lp.OuterBg,
            HeaderBg: lp.ToolbarHeaderBg,
            HeaderBorder: lp.ToolbarBorder,
            CardHeaderBg: lp.CardHeaderBg,
            CardHeaderFg: lp.CardHeaderFg,
            CommentBg: lp.CommentBg,
            CommentBorder: lp.CommentBorder,
            CanvasBg: lp.CanvasBg,
            CanvasBorder: lp.CanvasBorder,
            WireOffline: lp.WireOffline,
            WireOnlineTrue: lp.WireOnlineTrue,
            WireOnlineFalse: lp.WireOnlineFalse,
            BoxFill: lp.BoxFill,
            BoxHeaderFill: lp.BoxHeaderFill,
            BoxBorderOffline: lp.BoxBorderOffline,
            BoxText: lp.BoxText,
            ParamStub: lp.ParamStub,
            AddrTeal: lp.AddrTeal,
            SymbolFg: lp.SymbolFg,
            LiteralBlue: lp.LiteralBlue,
            LiveBadgeBg: lp.LiveBadgeBg,
            LiveBadgeFg: lp.LiveBadgeFg,
            SelectionBlue: lp.SelectionBlue,
            FooterBg: lp.FooterBg);
    }

    private void OnThemeChanged()
    {
        ApplyThemeChrome();
        _tagsTabDirty = true;
        _dataBlocksTabDirty = true;
        if (_plc is not null && TabLadderPanel.IsVisible)
            RebuildNetworksUi();
        else if (_plc is not null && TabTagsPanel.IsVisible)
            RebuildTagsUi();
        else if (_plc is not null && TabDataBlocksPanel.IsVisible)
        {
            RebuildDataBlocksUi();
            _dataBlocksTabDirty = false;
            _lastBuiltDbNumber = _selectedDbNumber;
            _lastBuiltDbIsInstance = _selectedDbIsInstance;
        }
        RefreshLiveState();
    }

    private void OnToggleThemeClick(object? sender, RoutedEventArgs e)
    {
        int next = ThemeManager.IsEffectiveDark ? AppSettingsService.ThemeLight : AppSettingsService.ThemeDark;
        AppSettingsService.SaveThemePreference(next);
        ThemeManager.ApplyTheme(next, persist: false);
    }

    private void ApplyThemeChrome()
    {
        var pal = GetPalette();
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        Background = ComponentRenderer.CreateSolid(pal.PageBg);
        PlcHeaderBorder.Background = ComponentRenderer.CreateSolid(pal.HeaderBg);
        PlcHeaderBorder.BorderBrush = ComponentRenderer.CreateSolid(pal.HeaderBorder);
        BottomToolbarBorder.Background = ComponentRenderer.CreateSolid(pal.HeaderBg);
        BottomToolbarBorder.BorderBrush = ComponentRenderer.CreateSolid(pal.HeaderBorder);
        PlcFooterBorder.Background = ComponentRenderer.CreateSolid(pal.FooterBg);
        PlcFooterBorder.BorderBrush = ComponentRenderer.CreateSolid(pal.HeaderBorder);
        TxtPlcStatusBar.Foreground = ComponentRenderer.CreateSolid(tokens["TextMutedBrush"]);
        IconPlcTheme.Data = AppIcon.ResolveGeometry(pal.IsLight ? "Icon.ThemeLight" : "Icon.ThemeDark");
        TxtPlcTheme.Text = LocalizationManager.Get(pal.IsLight ? "Str.Plc.AvThemeLight" : "Str.Plc.AvThemeDark");
    }

    private void OnViewSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        ApplyResponsiveLayout(e.NewSize.Width, e.NewSize.Height);
    }

    private void ApplyResponsiveLayout(double width, double height)
    {
        if (width < 100.0) return;

        bool isTwoRowHeader = width < 1150.0;
        bool isPortraitCompact = width < 640.0;

        if (isTwoRowHeader)
        {
            PlcHeaderGrid.RowSpacing = 5.0;
            Grid.SetRow(PlcHeaderNavPanel, 0);
            Grid.SetColumn(PlcHeaderNavPanel, 0);
            Grid.SetColumnSpan(PlcHeaderNavPanel, 2);

            Grid.SetRow(PlcHeaderActionPanel, 1);
            Grid.SetColumn(PlcHeaderActionPanel, 0);
            Grid.SetColumnSpan(PlcHeaderActionPanel, 2);
            PlcHeaderActionPanel.HorizontalAlignment = HorizontalAlignment.Left;
        }
        else
        {
            PlcHeaderGrid.RowSpacing = 0.0;
            Grid.SetRow(PlcHeaderNavPanel, 0);
            Grid.SetColumn(PlcHeaderNavPanel, 0);
            Grid.SetColumnSpan(PlcHeaderNavPanel, 1);

            Grid.SetRow(PlcHeaderActionPanel, 0);
            Grid.SetColumn(PlcHeaderActionPanel, 1);
            Grid.SetColumnSpan(PlcHeaderActionPanel, 1);
            PlcHeaderActionPanel.HorizontalAlignment = HorizontalAlignment.Right;
        }

        if (_lastIsCompactPortrait != isPortraitCompact)
        {
            _lastIsCompactPortrait = isPortraitCompact;
            var btnPadding = isPortraitCompact ? new Thickness(6, 0) : new Thickness(10, 0);
            double btnFontSize = isPortraitCompact ? 11.5 : 12.0;

            ApplyHeaderButtonSizing(PlcHeaderNavPanel, btnPadding, btnFontSize);
            ApplyHeaderButtonSizing(PlcHeaderActionPanel, btnPadding, btnFontSize);
        }

        if (height >= 100.0)
        {
            double modalMaxH = Math.Max(240.0, height - 40.0);
            BlockPickerCard.MaxHeight = Math.Min(520.0, modalMaxH);
            NodeEditorCard.MaxHeight = Math.Min(560.0, modalMaxH);
            DbFieldEditorOverlayCard.MaxHeight = Math.Min(580.0, modalMaxH);
            DbConfirmOverlayCard.MaxHeight = Math.Min(480.0, modalMaxH);
        }
    }

    private static void ApplyHeaderButtonSizing(Panel panel, Thickness padding, double fontSize)
    {
        for (int i = 0; i < panel.Children.Count; i++)
        {
            if (panel.Children[i] is Button btn)
            {
                btn.Padding = padding;
                btn.FontSize = fontSize;
            }
        }
    }

    private void ApplySafeAreaInsets(Thickness insets)
    {
        PlcHeaderBorder.Padding = new Thickness(10 + insets.Left, 6 + insets.Top, 10 + insets.Right, 6);
        BottomToolbarBorder.Padding = new Thickness(8 + insets.Left, 7, 8 + insets.Right, 7);
        PlcFooterBorder.Padding = new Thickness(12 + insets.Left, 5, 12 + insets.Right, 5 + insets.Bottom);
        TabDataBlocksPanel.Margin = new Thickness(12 + insets.Left, 10 + insets.Top, 12 + insets.Right, 10 + insets.Bottom);
        DbEditorOverlay.Padding = new Thickness(16 + insets.Left, 16 + insets.Top, 16 + insets.Right, 16 + insets.Bottom);
        DbFieldEditorOverlay.Padding = new Thickness(16 + insets.Left, 16 + insets.Top, 16 + insets.Right, 16 + insets.Bottom);
        DbConfirmOverlay.Padding = new Thickness(16 + insets.Left, 16 + insets.Top, 16 + insets.Right, 16 + insets.Bottom);
        NodeEditorOverlay.Padding = new Thickness(16 + insets.Left, 16 + insets.Top, 16 + insets.Right, 16 + insets.Bottom);
        BlockPickerOverlay.Padding = new Thickness(16 + insets.Left, 16 + insets.Top, 16 + insets.Right, 16 + insets.Bottom);
    }

    public void BindPlc(PlcControllerComponent plc)
    {
        _plc = plc;
        _selectedNetworkIndex = 0;
        ClearGraphSubSelection();
        _closingBranchSource = null;
        _undoStack.Clear();
        _redoStack.Clear();
        UpdateUndoRedoButtons();

        var firstNet = plc.DraftProgram.Networks.FirstOrDefault();
        if (firstNet is not null)
        {
            var g = LadderGraphEditorService.EnsureEditableGraph(firstNet);
            _selectedGraphNode = g.Nodes.FirstOrDefault();
        }

        TxtPlcHeader.Text = plc.DisplayName;
        NodeEditorOverlay.IsVisible = false;
        BlockPickerOverlay.IsVisible = false;
        DbEditorOverlay.IsVisible = false;
        DbFieldEditorOverlay.IsVisible = false;
        DbConfirmOverlay.IsVisible = false;
        CloseBranchBanner.IsVisible = false;
        _selectedDbNumber = null;
        _selectedDbIsInstance = false;
        _tagsTabDirty = true;
        _dataBlocksTabDirty = true;
        _lastBuiltDbNumber = null;
        _lastBuiltDbIsInstance = false;

        ShowTab(0);
        UpdateDownloadPendingVisual();
        RefreshLiveState();
        UpdateSelectionStatusBar();
    }

    public void RefreshLiveState()
    {
        if (_plc is null) return;

        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        bool powered = _plc.IsPowered;
        bool running = powered && _plc.CpuState == PlcCpuState.Run;

        TxtCpuBadge.Text = !powered ? "OFF" : (running ? "RUN" : "STOP");
        var badgeFg = ComponentRenderer.CreateSolid(!powered ? tokens["TextMutedBrush"] : "#FFFFFF");
        TxtCpuBadge.Foreground = badgeFg;
        CpuStateDot.Background = badgeFg;
        CpuStateBadge.Background = ComponentRenderer.CreateSolid(
            !powered ? tokens["ButtonBgBrush"] : (running ? tokens["AccentSuccessFillBrush"] : tokens["AccentWarningFillBrush"]));
        BtnOnline.Opacity = (_onlineMonitoring && !powered) ? 0.62 : 1.0;
        BtnOnline.Classes.Set("PlcGreen", _onlineMonitoring && powered);

        for (int i = 0; i < _diChips.Count && i < _plc.Runtime.Di.Length; i++)
            StyleIoChip(_diChips[i], powered && _plc.Runtime.Di[i], tokens["AccentSuccessFillBrush"], tokens["AccentGreenBrush"], tokens);

        for (int i = 0; i < _dqChips.Count && i < _plc.Runtime.Dq.Length; i++)
            StyleIoChip(_dqChips[i], powered && _plc.Runtime.Dq[i], tokens["AccentPrimaryFillBrush"], tokens["AccentBlueBrush"], tokens);

        bool live = _onlineMonitoring && running;
        if (TabLadderPanel.IsVisible && !NodeEditorOverlay.IsVisible && !BlockPickerOverlay.IsVisible)
        {
            // Cập nhật Online Monitoring tại chỗ (màu dây xanh liền / lam đứt nét + live value badges) không dựng lại cây Visual Tree
            foreach (var updater in _liveOnlineUpdaters)
                updater(live);
        }

        if (TabTagsPanel.IsVisible)
            RefreshTagsLiveValuesInPlace();
        if (TabDataBlocksPanel.IsVisible)
            RefreshDbLiveValuesInPlace();
    }

    // =========================================================================
    // UNDO / REDO (50 BƯỚC)
    // =========================================================================

    private void PushUndoSnapshot()
    {
        if (_plc is null) return;
        _undoStack.AddLast(_plc.DraftProgram.Clone());
        while (_undoStack.Count > MaxUndoSteps)
            _undoStack.RemoveFirst();
        _redoStack.Clear();
        UpdateUndoRedoButtons();
    }

    private void UpdateUndoRedoButtons()
    {
        if (BtnUndo is not null) BtnUndo.IsEnabled = _undoStack.Count > 0;
        if (BtnRedo is not null) BtnRedo.IsEnabled = _redoStack.Count > 0;
    }

    private void OnUndoClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null || _undoStack.Count == 0) return;
        _redoStack.Push(_plc.DraftProgram.Clone());
        _plc.DraftProgram = _undoStack.Last!.Value;
        _undoStack.RemoveLast();
        ResyncAfterModelReplace();
        UpdateUndoRedoButtons();
        NotifyModified();
        _tagsTabDirty = true;
        _dataBlocksTabDirty = true;
        if (TabLadderPanel.IsVisible) RebuildNetworksUi();
        else if (TabTagsPanel.IsVisible) RebuildTagsUi();
        else if (TabDataBlocksPanel.IsVisible)
        {
            RebuildDataBlocksUi();
            _dataBlocksTabDirty = false;
            _lastBuiltDbNumber = _selectedDbNumber;
            _lastBuiltDbIsInstance = _selectedDbIsInstance;
        }
    }

    private void OnRedoClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null || _redoStack.Count == 0) return;
        _undoStack.AddLast(_plc.DraftProgram.Clone());
        _plc.DraftProgram = _redoStack.Pop();
        ResyncAfterModelReplace();
        UpdateUndoRedoButtons();
        NotifyModified();
        _tagsTabDirty = true;
        _dataBlocksTabDirty = true;
        if (TabLadderPanel.IsVisible) RebuildNetworksUi();
        else if (TabTagsPanel.IsVisible) RebuildTagsUi();
        else if (TabDataBlocksPanel.IsVisible)
        {
            RebuildDataBlocksUi();
            _dataBlocksTabDirty = false;
            _lastBuiltDbNumber = _selectedDbNumber;
            _lastBuiltDbIsInstance = _selectedDbIsInstance;
        }
    }

    private void ResyncAfterModelReplace()
    {
        ClearGraphSubSelection();
        _closingBranchSource = null;
        CloseBranchBanner.IsVisible = false;
        if (_plc is null || _plc.DraftProgram.Networks.Count == 0)
        {
            _selectedNetworkIndex = 0;
            return;
        }
        _selectedNetworkIndex = Math.Clamp(_selectedNetworkIndex, 0, _plc.DraftProgram.Networks.Count - 1);
        _selectedGraphNode = _plc.DraftProgram.Networks[_selectedNetworkIndex].ResolveEffectiveGraph().Nodes.FirstOrDefault();
    }

    private void ClearGraphSubSelection()
    {
        _selectedGraphNode = null;
        _selectedConnectionId = null;
        _selectedPinTarget = null;
    }

    private void NotifyModified()
    {
        if (_plc is not null)
            _plc.HasPendingDownload = true;
        UpdateDownloadPendingVisual();
        if (!TabTagsPanel.IsVisible) _tagsTabDirty = true;
        if (!TabDataBlocksPanel.IsVisible) _dataBlocksTabDirty = true;
        ProgramModified?.Invoke();
    }

    private void UpdateDownloadPendingVisual()
    {
        bool pending = _plc?.HasPendingDownload == true;
        if (DownloadPendingDot is not null)
            DownloadPendingDot.IsVisible = pending;
        if (BtnDownload is not null)
            ToolTip.SetTip(BtnDownload, LocalizationManager.Get(pending ? "Str.Plc.OnlineOutOfSyncTip" : "Str.Plc.DownloadTip"));
    }

    // =========================================================================
    // NAVIGATION, TABS, COMPILE, DOWNLOAD, RUN/STOP
    // =========================================================================

    private void OnBackClick(object? sender, RoutedEventArgs e) => CloseRequested?.Invoke();

    private void OnTabLadderClick(object? sender, RoutedEventArgs e) => ShowTab(0);
    private void OnTabTagsClick(object? sender, RoutedEventArgs e) => ShowTab(1);
    private void OnTabIoClick(object? sender, RoutedEventArgs e) => ShowTab(2);
    private void OnTabDataBlocksClick(object? sender, RoutedEventArgs e) => ShowTab(3);

    private void ShowTab(int index)
    {
        TabLadderPanel.IsVisible = index == 0;
        TabTagsPanel.IsVisible = index == 1;
        TabIoPanel.IsVisible = index == 2;
        TabDataBlocksPanel.IsVisible = index == 3;

        BtnTabLadder.Classes.Set("PlcBtnActive", index == 0);
        BtnTabTags.Classes.Set("PlcBtnActive", index == 1);
        BtnTabIo.Classes.Set("PlcBtnActive", index == 2);
        BtnTabDataBlocks.Classes.Set("PlcBtnActive", index == 3);

        if (index == 0)
        {
            RebuildNetworksUi();
        }
        else if (index == 1)
        {
            if (_tagsTabDirty)
                RebuildTagsUi();
            else
                RefreshTagsLiveValuesInPlace();
        }
        else if (index == 3)
        {
            if (_dataBlocksTabDirty || _lastBuiltDbNumber != _selectedDbNumber || _lastBuiltDbIsInstance != _selectedDbIsInstance)
            {
                RebuildDataBlocksUi();
                _dataBlocksTabDirty = false;
                _lastBuiltDbNumber = _selectedDbNumber;
                _lastBuiltDbIsInstance = _selectedDbIsInstance;
            }
            else
            {
                RefreshDbLiveValuesInPlace();
            }
        }
        else RefreshLiveState();
    }

    private void OnToggleOnlineClick(object? sender, RoutedEventArgs e)
    {
        _onlineMonitoring = !_onlineMonitoring;
        TxtOnline.Text = _onlineMonitoring ? "Online: ON" : "Online: OFF";
        bool powered = _plc?.IsPowered == true;
        BtnOnline.Opacity = (_onlineMonitoring && !powered) ? 0.62 : 1.0;
        BtnOnline.Classes.Set("PlcGreen", _onlineMonitoring && powered);
        RefreshLiveState();
    }

    private void OnCpuRunClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null) return;
        _plc.SetRunMode();
        RefreshLiveState();
        PlcStateChanged?.Invoke();
    }

    private void OnCpuStopClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null) return;
        _plc.SetStopMode();
        RefreshLiveState();
        PlcStateChanged?.Invoke();
    }

    private void OnCompileClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null) return;
        var res = PlcProgramCompiler.Compile(_plc.DraftProgram);
        _plc.HasCompileError = !res.Success;
        RenderDiagnostics(res);
        TxtPlcStatusBar.Text = res.Success
            ? LocalizationManager.Format("Str.Plc.AvCompileOk", res.WarningCount)
            : LocalizationManager.Format("Str.Plc.AvCompileFail", res.ErrorCount, res.Diagnostics.FirstOrDefault()?.Message ?? string.Empty);
    }

    private void OnDownloadClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null) return;
        var res = PlcProgramCompiler.Compile(_plc.DraftProgram);
        _plc.HasCompileError = !res.Success;
        RenderDiagnostics(res);

        if (!res.Success)
        {
            TxtPlcStatusBar.Text = LocalizationManager.Format("Str.Plc.AvDownloadBlocked", res.ErrorCount, res.Diagnostics.FirstOrDefault()?.Message ?? string.Empty);
            ShowTab(2);
            return;
        }

        _plc.CommitDownloadedProgram(_plc.DraftProgram);
        UpdateDownloadPendingVisual();
        ProgramModified?.Invoke();
        PlcStateChanged?.Invoke();
        RebuildNetworksUi();
        RefreshLiveState();
        TxtPlcStatusBar.Text = LocalizationManager.Format("Str.Plc.AvDownloadOk", _plc.LoadedProgram.Networks.Count, _plc.DisplayName);
    }

    private void RenderDiagnostics(PlcCompileResult res)
    {
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        DiagnosticsHost.Children.Clear();
        if (res.Diagnostics.Count == 0)
        {
            DiagnosticsHost.Children.Add(new TextBlock
            {
                Text = "OK - 0 errors, 0 warnings.",
                FontSize = 11.5,
                Foreground = ComponentRenderer.CreateSolid(tokens["AccentGreenBrush"])
            });
            return;
        }

        foreach (var d in res.Diagnostics)
        {
            var capturedDiag = d;
            string codePrefix = string.IsNullOrWhiteSpace(d.Code) ? string.Empty : $"[{d.Code}] ";
            string nwPart = d.NetworkNumber > 0 ? $" [NW {d.NetworkNumber}]" : string.Empty;
            var diagBtn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(4, 4),
                Content = new TextBlock
                {
                    Text = $"{(d.IsError ? "[ERR]" : "[WARN]")} {codePrefix}{nwPart.TrimStart()} {d.Message}".Replace("  ", " "),
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = ComponentRenderer.CreateSolid(d.IsError ? tokens["DangerRedBrush"] : tokens["AccentWarningBrush"])
                }
            };
            diagBtn.Click += (_, _) => JumpToDiagnostic(capturedDiag);
            DiagnosticsHost.Children.Add(diagBtn);
        }
    }

    // =========================================================================
    // CHÈN LỆNH, MỞ NHÁNH, ĐÓNG NHÁNH & XÓA QUA LADDERGRAPHEDITORSERVICE (DÙNG CHUNG CORE)
    // =========================================================================

    private void OnAddNetworkClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null) return;
        PushUndoSnapshot();
        var net = new LadderNetwork { Title = string.Empty };
        LadderGraphEditorService.EnsureEditableGraph(net);
        int insertIdx = _plc.DraftProgram.Networks.Count == 0
            ? 0
            : Math.Clamp(_selectedNetworkIndex + 1, 0, _plc.DraftProgram.Networks.Count);
        _plc.DraftProgram.Networks.Insert(insertIdx, net);
        _selectedNetworkIndex = insertIdx;
        ClearGraphSubSelection();
        NotifyModified();
        RebuildNetworksUi();
        UpdateSelectionStatusBar();
    }

    private void OnOpenBlockPickerClick(object? sender, RoutedEventArgs e)
    {
        BlockPickerOverlay.IsVisible = true;
    }

    private void OnCloseBlockPickerClick(object? sender, RoutedEventArgs e)
    {
        BlockPickerOverlay.IsVisible = false;
    }

    private void OnBlockPickItemClick(object? sender, RoutedEventArgs e)
    {
        BlockPickerOverlay.IsVisible = false;
        OnInsertInstructionClick(sender, e);
    }

    private void OnInsertInstructionClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null || sender is not Button btn || btn.Tag is not string tag) return;
        if (!Enum.TryParse<LadderElementKind>(tag, out var kind)) return;
        InsertInstructionUsingGraphService(kind);
    }

    private void InsertInstructionUsingGraphService(LadderElementKind kind)
    {
        if (_plc is null) return;
        PushUndoSnapshot();
        _closingBranchSource = null;
        CloseBranchBanner.IsVisible = false;

        var prog = _plc.DraftProgram;
        if (prog.Networks.Count == 0)
            prog.Networks.Add(new LadderNetwork { Title = string.Empty });

        _selectedNetworkIndex = Math.Clamp(_selectedNetworkIndex, 0, prog.Networks.Count - 1);
        var net = prog.Networks[_selectedNetworkIndex];
        var graph = LadderGraphEditorService.EnsureEditableGraph(net);

        LadderGraphNode? created = null;

        // 1. Đang chọn đoạn dây dẫn -> chèn trực tiếp lên giữa đoạn dây
        if (!string.IsNullOrWhiteSpace(_selectedConnectionId) &&
            graph.Connections.Any(c => c.Id == _selectedConnectionId))
        {
            var newNode = LadderGraphEditorService.CreateNode(prog, kind);
            created = LadderGraphEditorService.InsertNodeOnConnection(net, _selectedConnectionId, newNode);
        }
        // 2. Đang chọn chân BooleanFlow vào (R, S1, S, R1, CU, CD, LD, IN, EN...)
        else if (_selectedPinTarget is { Side: LadderPinVisualSide.Left } leftPin)
        {
            var existingIn = graph.GetIncomingConnections(leftPin.NodeId, leftPin.PinName).FirstOrDefault();
            if (existingIn is not null)
            {
                var newNode = LadderGraphEditorService.CreateNode(prog, kind);
                created = LadderGraphEditorService.InsertNodeOnConnection(net, existingIn.Id, newNode);
            }
            else
            {
                // Chân phụ chưa nối dây -> cấp từ Power Rail vào phần tử mới rồi nối thẳng vào chân đó
                created = LadderGraphEditorService.AddSeriesNode(net, prog, kind, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out);
                string outPin = PlcPinSchema.GetPrimaryFlowOutputPin(created.Kind);
                LadderGraphEditorService.ConnectPins(net, created.Id, outPin, leftPin.NodeId, leftPin.PinName);
            }
        }
        // 3. Đang chọn chân BooleanFlow ra (Q, QU, QD, ENO...)
        else if (_selectedPinTarget is { Side: LadderPinVisualSide.Right } rightPin)
        {
            created = LadderGraphEditorService.AddSeriesNode(net, prog, kind, rightPin.NodeId, rightPin.PinName);
        }
        // 4. Đang chọn một phần tử -> chèn trước OpenBranchStub hoặc nối tiếp phía sau phần tử đó
        else if (_selectedGraphNode is not null && graph.FindNode(_selectedGraphNode.Id) is not null)
        {
            if (_selectedGraphNode.Kind == LadderElementKind.OpenBranchStub)
            {
                var newNode = LadderGraphEditorService.CreateNode(prog, kind);
                created = LadderGraphEditorService.InsertNodeBeforeStub(net, _selectedGraphNode.Id, newNode);
            }
            else
            {
                string outPin = PlcPinSchema.GetPrimaryFlowOutputPin(_selectedGraphNode.Kind);
                var existingOut = graph.GetOutgoingConnections(_selectedGraphNode.Id, outPin).FirstOrDefault();
                if (existingOut is not null && !PlcInstructionCatalog.IsOutputOrAction(_selectedGraphNode.Kind))
                {
                    var newNode = LadderGraphEditorService.CreateNode(prog, kind);
                    created = LadderGraphEditorService.InsertNodeOnConnection(net, existingOut.Id, newNode);
                }
                else
                {
                    created = LadderGraphEditorService.AddSeriesNode(net, prog, kind, _selectedGraphNode.Id, outPin);
                }
            }
        }
        else
        {
            var lastNode = graph.Nodes.LastOrDefault(n => n.Kind is not (LadderElementKind.BranchJunction or LadderElementKind.OpenBranchStub));
            if (lastNode is not null && !PlcInstructionCatalog.IsOutputOrAction(lastNode.Kind))
                created = LadderGraphEditorService.AddSeriesNode(net, prog, kind, lastNode.Id, PlcPinSchema.GetPrimaryFlowOutputPin(lastNode.Kind));
            else
                created = LadderGraphEditorService.AddSeriesNode(net, prog, kind, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out);
        }

        if (created is not null)
        {
            ClearGraphSubSelection();
            _selectedGraphNode = created;
        }

        NotifyModified();
        RebuildNetworksUi();
        UpdateSelectionStatusBar();
    }

    private void OnOpenBranchClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null) return;
        var prog = _plc.DraftProgram;
        if (prog.Networks.Count == 0) return;
        _selectedNetworkIndex = Math.Clamp(_selectedNetworkIndex, 0, prog.Networks.Count - 1);
        var net = prog.Networks[_selectedNetworkIndex];
        var graph = LadderGraphEditorService.EnsureEditableGraph(net);

        PushUndoSnapshot();
        _closingBranchSource = null;
        CloseBranchBanner.IsVisible = false;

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

        ClearGraphSubSelection();
        _selectedGraphNode = stub;

        NotifyModified();
        RebuildNetworksUi();
        UpdateSelectionStatusBar();
    }

    private void OnCloseBranchClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null) return;
        var prog = _plc.DraftProgram;
        if (prog.Networks.Count == 0) return;

        if (_closingBranchSource is not null)
        {
            _closingBranchSource = null;
            CloseBranchBanner.IsVisible = false;
            RebuildNetworksUi();
            return;
        }

        _selectedNetworkIndex = Math.Clamp(_selectedNetworkIndex, 0, prog.Networks.Count - 1);
        var net = prog.Networks[_selectedNetworkIndex];
        var graph = LadderGraphEditorService.EnsureEditableGraph(net);

        if (_selectedGraphNode is { Kind: LadderElementKind.OpenBranchStub } selectedStub &&
            graph.FindNode(selectedStub.Id) is not null)
        {
            BeginCloseBranchTargeting(_selectedNetworkIndex, selectedStub.Id, PlcPinNames.Out);
            return;
        }

        var layout = GetOrComputeMobileLayout(graph, Math.Max(540, Bounds.Width - 44));

        LadderOpenBranchAnchor? anchor = null;
        if (_selectedGraphNode is not null)
            anchor = layout.OpenBranches.FirstOrDefault(a => a.TailNodeId == _selectedGraphNode.Id);
        anchor ??= layout.OpenBranches.FirstOrDefault();

        if (anchor is not null)
        {
            BeginCloseBranchTargeting(_selectedNetworkIndex, anchor.TailNodeId, anchor.TailPin);
            return;
        }

        var firstStub = graph.Nodes.FirstOrDefault(n => n.Kind == LadderElementKind.OpenBranchStub);
        if (firstStub is not null)
        {
            BeginCloseBranchTargeting(_selectedNetworkIndex, firstStub.Id, PlcPinNames.Out);
            return;
        }

        TxtPlcStatusBar.Text = LocalizationManager.Get("Str.Plc.AvNoOpenBranch");
    }

    private void BeginCloseBranchTargeting(int netIdx, string tailNodeId, string tailPin)
    {
        _selectedNetworkIndex = netIdx;
        _closingBranchSource = (netIdx, tailNodeId, tailPin);
        CloseBranchBanner.IsVisible = true;
        RebuildNetworksUi();
        UpdateSelectionStatusBar();
    }

    private void OnCancelCloseBranchClick(object? sender, RoutedEventArgs e)
    {
        _closingBranchSource = null;
        CloseBranchBanner.IsVisible = false;
        RebuildNetworksUi();
        UpdateSelectionStatusBar();
    }

    private void CompleteCloseBranchTarget(int netIdx, string targetNodeId, string targetPin, bool isAfterOutputPin)
    {
        if (_plc is null || _closingBranchSource is not { } src) return;
        if (src.NetIndex != netIdx) return;

        var net = _plc.DraftProgram.Networks[netIdx];
        var graph = LadderGraphEditorService.EnsureEditableGraph(net);
        var target = new CloseTarget(
            isAfterOutputPin ? CloseTargetKind.AfterOutputPin : CloseTargetKind.InputPin,
            targetNodeId,
            targetPin,
            null,
            default);
        var check = LadderBranchCloseService.Validate(graph, src.TailNodeId, src.TailPin, in target);

        bool ok = false;
        if (check.IsValid)
        {
            PushUndoSnapshot();
            try
            {
                var tailNode = graph.FindNode(src.TailNodeId);
                if (tailNode is { Kind: LadderElementKind.OpenBranchStub })
                {
                    ok = LadderGraphEditorService.CloseEmptyBranch(net, src.TailNodeId, targetNodeId, targetPin, isAfterOutputPin);
                }
                else if (isAfterOutputPin)
                {
                    LadderGraphEditorService.CloseOpenBranchAfterOutputPin(net, src.TailNodeId, src.TailPin, targetNodeId, targetPin);
                    ok = true;
                }
                else
                {
                    LadderGraphEditorService.ConnectPins(net, src.TailNodeId, src.TailPin, targetNodeId, targetPin);
                    ok = true;
                }

                if (ok)
                    graph.IncrementStructureVersion();
            }
            catch (InvalidOperationException)
            {
                ok = false;
            }
        }

        FinishCloseBranchTarget(graph, src.TailNodeId, targetNodeId, ok);
    }

    private void CompleteCloseBranchTargetCore(int netIdx, in CloseTarget target)
    {
        if (_plc is null || _closingBranchSource is not { } src) return;
        if (src.NetIndex != netIdx) return;

        var net = _plc.DraftProgram.Networks[netIdx];
        var graph = LadderGraphEditorService.EnsureEditableGraph(net);
        var check = LadderBranchCloseService.Validate(graph, src.TailNodeId, src.TailPin, in target);

        bool ok = false;
        if (check.IsValid)
        {
            PushUndoSnapshot();
            try
            {
                ok = LadderBranchCloseService.ApplyClose(net, src.TailNodeId, src.TailPin, in target);
                if (ok)
                    graph.IncrementStructureVersion();
            }
            catch (InvalidOperationException)
            {
                ok = false;
            }
        }

        FinishCloseBranchTarget(graph, src.TailNodeId, target.TargetNodeId, ok);
    }

    private void FinishCloseBranchTarget(LadderNetworkGraph graph, string tailNodeId, string targetNodeId, bool ok)
    {
        _closingBranchSource = null;
        CloseBranchBanner.IsVisible = false;

        if (ok)
        {
            if (_selectedGraphNode is { Kind: LadderElementKind.OpenBranchStub } &&
                _selectedGraphNode.Id.Equals(tailNodeId, StringComparison.OrdinalIgnoreCase))
            {
                _selectedGraphNode = graph.FindNode(targetNodeId);
            }
            NotifyModified();
            RebuildNetworksUi();
            TxtPlcStatusBar.Text = LocalizationManager.Get("Str.Plc.AvClosedBranch");
        }
        else
        {
            RebuildNetworksUi();
            TxtPlcStatusBar.Text = LocalizationManager.Get("Str.Plc.AvCannotCloseBranch");
        }
    }

    private void OnDeleteSelectionClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null || _plc.DraftProgram.Networks.Count == 0) return;
        _selectedNetworkIndex = Math.Clamp(_selectedNetworkIndex, 0, _plc.DraftProgram.Networks.Count - 1);
        var net = _plc.DraftProgram.Networks[_selectedNetworkIndex];

        if (_selectedGraphNode is not null)
        {
            PushUndoSnapshot();
            if (_selectedGraphNode.Kind == LadderElementKind.OpenBranchStub)
                LadderGraphEditorService.RemoveEmptyStub(net, _selectedGraphNode.Id);
            else
                LadderGraphEditorService.RemoveNode(net, _selectedGraphNode.Id);
            ClearGraphSubSelection();
            _closingBranchSource = null;
            CloseBranchBanner.IsVisible = false;
            _selectedGraphNode = net.ResolveEffectiveGraph().Nodes.LastOrDefault(n => n.Kind != LadderElementKind.BranchJunction);
            NotifyModified();
            RebuildNetworksUi();
            UpdateSelectionStatusBar();
        }
        else if (!string.IsNullOrWhiteSpace(_selectedConnectionId))
        {
            PushUndoSnapshot();
            var graph = LadderGraphEditorService.EnsureEditableGraph(net);
            int removed = graph.Connections.RemoveAll(c => c.Id == _selectedConnectionId);
            if (removed > 0) graph.IncrementStructureVersion();
            _selectedConnectionId = null;
            NotifyModified();
            RebuildNetworksUi();
            UpdateSelectionStatusBar();
        }
    }

    // =========================================================================
    // KẾT XUẤT ĐỒ THỊ 2D CHUẨN SIEMENS TIA PORTAL (LADDERGRAPHLAYOUTENGINE)
    // =========================================================================

    private LadderNetworkLayout GetOrComputeMobileLayout(LadderNetworkGraph graph, double minCanvasW)
    {
        int widthBucket = Math.Max(540, (int)Math.Round(Math.Max(540.0, minCanvasW) / 16.0) * 16);
        if (_layoutCache.TryGetValue(graph, out var cached) &&
            cached.StructureVersion == graph.StructureVersion &&
            cached.WidthBucket == widthBucket)
        {
            return cached.Layout;
        }

        var computed = LadderGraphLayoutEngine.ComputeLayout(graph, widthBucket);
        _layoutCache.AddOrUpdate(graph, new CachedMobileLayout(graph.StructureVersion, widthBucket, computed));
        return computed;
    }

    private void UpdateGraphSelectionInPlace()
    {
        if (_plc is null) return;
        var pal = GetPalette();
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        bool isOnline = _onlineMonitoring && _plc.IsPowered && _plc.CpuState == PlcCpuState.Run;

        var selBlue = ComponentRenderer.CreateSolid(pal.SelectionBlue);
        var canvasBorder = ComponentRenderer.CreateSolid(pal.CanvasBorder);
        var canvasBg = ComponentRenderer.CreateSolid(pal.CanvasBg);
        var badgeSelBg = ComponentRenderer.CreateSolid(tokens["AccentPrimaryFillBrush"]);
        var badgeSelFg = ComponentRenderer.CreateSolid("#FFFFFF");
        var badgeNormBg = ComponentRenderer.CreateSolid(tokens["ButtonBgBrush"]);
        var badgeNormFg = ComponentRenderer.CreateSolid(pal.CardHeaderFg);
        var inlineSelBg = ComponentRenderer.CreateSolid(tokens["BannerInfoBgBrush"]);
        var wireOffline = ComponentRenderer.CreateSolid(pal.WireOffline);
        var wireOnlineTrue = ComponentRenderer.CreateSolid(pal.WireOnlineTrue);
        var wireOnlineFalse = ComponentRenderer.CreateSolid(pal.WireOnlineFalse);
        var boxBorderOffline = ComponentRenderer.CreateSolid(pal.BoxBorderOffline);
        var pinNormBorder = ComponentRenderer.CreateSolid(tokens["ButtonBorderBrush"]);

        foreach (var cv in _networkCardVisuals)
        {
            bool isSelNet = cv.NetIdx == _selectedNetworkIndex;
            cv.Card.BorderBrush = isSelNet ? selBlue : canvasBorder;
            cv.Card.BorderThickness = new Thickness(isSelNet ? 1.8 : 1.0);
            cv.Badge.Background = isSelNet ? badgeSelBg : badgeNormBg;
            cv.Badge.Foreground = isSelNet ? badgeSelFg : badgeNormFg;
        }

        foreach (var wv in _wireVisuals)
        {
            bool isSelWire = _selectedConnectionId == wv.ConnId && _selectedNetworkIndex == wv.NetIdx;
            bool wireActive = isOnline && _plc.Runtime.LiveConnectionStates.TryGetValue(wv.ConnId, out bool act) && act;
            wv.Poly.StrokeThickness = isSelWire ? 3.2 : 2.1;
            wv.Poly.Stroke = isSelWire ? selBlue : (isOnline ? (wireActive ? wireOnlineTrue : wireOnlineFalse) : wireOffline);
            wv.Poly.StrokeDashArray = (!isSelWire && isOnline && !wireActive) ? DashedFalseArray : null;
            wv.CursorDot.IsVisible = isSelWire;
        }

        foreach (var iv in _inlineNodeVisuals)
        {
            bool isSel = _selectedGraphNode?.Id == iv.Node.Id && _selectedNetworkIndex == iv.NetIdx;
            iv.GlyphBorder.Background = isSel ? inlineSelBg : canvasBg;
            iv.GlyphBorder.BorderBrush = isSel ? selBlue : Brushes.Transparent;
            iv.GlyphBorder.BorderThickness = new Thickness(isSel ? 1.8 : 0);
            iv.EditChip.IsVisible = isSel;
        }

        foreach (var sv in _stubNodeVisuals)
        {
            bool isSel = _selectedGraphNode?.Id == sv.Node.Id && _selectedNetworkIndex == sv.NetIdx;
            bool pIn = isOnline && _plc.Runtime.LiveNodePowerIn.TryGetValue(sv.Node.Id, out bool pi) && pi;
            sv.SelBox.Background = isSel ? inlineSelBg : Brushes.Transparent;
            sv.SelBox.BorderBrush = isSel ? selBlue : Brushes.Transparent;
            sv.SelBox.BorderThickness = new Thickness(isSel ? 1.8 : 0);
            sv.LeadLine.Stroke = isSel ? selBlue : (isOnline ? (pIn ? wireOnlineTrue : wireOnlineFalse) : wireOffline);
        }

        foreach (var bv in _boxNodeVisuals)
        {
            bool isSel = _selectedGraphNode?.Id == bv.Node.Id && _selectedNetworkIndex == bv.NetIdx;
            bool boxActive = isOnline && _plc.Runtime.GetLivePinState(bv.Node.Id, bv.PrimaryOutPin);
            bv.BoxRect.Stroke = isSel ? selBlue : (isOnline ? (boxActive ? wireOnlineTrue : wireOnlineFalse) : boxBorderOffline);
            bv.BoxRect.StrokeThickness = isSel ? 2.4 : (isOnline ? 1.8 : 1.3);
            bv.BoxRect.StrokeDashArray = (!isSel && isOnline && !boxActive) ? DashedFalseArray : null;
        }

        foreach (var pv in _boolPinVisuals)
        {
            bool isSelPin = _selectedPinTarget is { } pt &&
                            pt.NodeId == pv.NodeId &&
                            pt.PinName == pv.PinName &&
                            _selectedNetworkIndex == pv.NetIdx;
            pv.PortBtn.Background = isSelPin ? selBlue : Brushes.Transparent;
            pv.PortBtn.BorderBrush = isSelPin ? Brushes.White : pinNormBorder;
            pv.PortBtn.BorderThickness = new Thickness(isSelPin ? 2.0 : 1.0);
            pv.PortBtn.Opacity = isSelPin ? 1.0 : 0.45;
        }
    }

    private void RebuildNetworksUi()
    {
        _isRebuildingUi = true;
        try
        {
            RebuildNetworksUiCore();
        }
        finally
        {
            _isRebuildingUi = false;
        }
    }

    private void RebuildNetworksUiCore()
    {
        CancelDragCloseSession();
        NetworksHost.Children.Clear();
        _liveOnlineUpdaters.Clear();
        _networkCardVisuals.Clear();
        _wireVisuals.Clear();
        _inlineNodeVisuals.Clear();
        _stubNodeVisuals.Clear();
        _boxNodeVisuals.Clear();
        _boolPinVisuals.Clear();
        if (_plc is null) return;

        var pal = GetPalette();
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        bool live = _onlineMonitoring && _plc.IsPowered && _plc.CpuState == PlcCpuState.Run;
        var nets = _plc.DraftProgram.Networks;
        double minCanvasW = Math.Max(540, Bounds.Width - 44);

        for (int i = 0; i < nets.Count; i++)
        {
            int netIdx = i;
            var net = nets[i];
            var graph = net.ResolveEffectiveGraph();
            bool isSelNet = netIdx == _selectedNetworkIndex;

            var card = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = ComponentRenderer.CreateSolid(pal.CanvasBg),
                BorderBrush = ComponentRenderer.CreateSolid(isSelNet ? pal.SelectionBlue : pal.CanvasBorder),
                BorderThickness = new Thickness(isSelNet ? 1.8 : 1.0),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            var vbox = new StackPanel { Spacing = 0 };

            // 1. Header Network chuẩn TIA Portal: [▾] Network N: [Title sửa trực tiếp] [Nhân bản] [Xóa]
            var hdrBar = new Border
            {
                Background = ComponentRenderer.CreateSolid(pal.CardHeaderBg),
                CornerRadius = new CornerRadius(7, 7, 0, 0),
                Padding = new Thickness(8, 5)
            };
            var hdrGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto,Auto"), ColumnSpacing = 6 };

            var btnCollapse = new Button
            {
                Content = AppIcon.FromResource(
                    net.IsCollapsed ? "Icon.ChevronRight" : "Icon.ChevronDown",
                    size: 13,
                    foreground: ComponentRenderer.CreateSolid(pal.CardHeaderFg)),
                Width = 28,
                Height = 28,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(5),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent,
                Foreground = ComponentRenderer.CreateSolid(pal.CardHeaderFg)
            };
            btnCollapse.Click += (_, _) =>
            {
                net.IsCollapsed = !net.IsCollapsed;
                RebuildNetworksUi();
            };
            Grid.SetColumn(btnCollapse, 0);

            var nwBadge = new Button
            {
                Content = $"Network {netIdx + 1}:",
                Height = 28,
                Padding = new Thickness(8, 0),
                CornerRadius = new CornerRadius(5),
                FontSize = 12,
                FontWeight = FontWeight.Bold,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = ComponentRenderer.CreateSolid(isSelNet ? tokens["AccentPrimaryFillBrush"] : tokens["ButtonBgBrush"]),
                Foreground = ComponentRenderer.CreateSolid(isSelNet ? "#FFFFFF" : pal.CardHeaderFg)
            };
            nwBadge.Click += (_, _) =>
            {
                _selectedNetworkIndex = netIdx;
                ClearGraphSubSelection();
                UpdateGraphSelectionInPlace();
                UpdateSelectionStatusBar();
            };
            _networkCardVisuals.Add(new MobileNetworkCardVisual(netIdx, card, nwBadge));
            Grid.SetColumn(nwBadge, 1);

            var tbTitle = new TextBox
            {
                Text = net.Title,
                Watermark = LocalizationManager.Get("Str.Plc.CtxRenameNet"),
                FontFamily = AppFonts.Inter,
                FontSize = 12,
                FontWeight = FontWeight.SemiBold,
                MinHeight = 28,
                Padding = new Thickness(6, 3),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = ComponentRenderer.CreateSolid(pal.CardHeaderFg),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            tbTitle.GotFocus += (_, _) =>
            {
                if (_selectedNetworkIndex != netIdx)
                {
                    _selectedNetworkIndex = netIdx;
                    ClearGraphSubSelection();
                    UpdateGraphSelectionInPlace();
                    UpdateSelectionStatusBar();
                }
            };
            tbTitle.LostFocus += (_, _) =>
            {
                if (_isRebuildingUi || _plc is null || !_plc.DraftProgram.Networks.Contains(net))
                    return;
                string t = (tbTitle.Text ?? string.Empty).Trim();
                if (t != net.Title)
                {
                    PushUndoSnapshot();
                    net.Title = t;
                    NotifyModified();
                }
            };
            Grid.SetColumn(tbTitle, 2);

            var btnDup = new Button
            {
                Content = AppIcon.FromResource("Icon.Copy", size: 14, foreground: ComponentRenderer.CreateSolid(pal.CardHeaderFg)),
                Width = 30,
                Height = 28,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(6),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = ComponentRenderer.CreateSolid(tokens["ButtonBgBrush"]),
                Foreground = ComponentRenderer.CreateSolid(pal.CardHeaderFg)
            };
            btnDup.Click += (_, _) =>
            {
                PushUndoSnapshot();
                var copy = net.Clone(regenerateIds: true);
                nets.Insert(netIdx + 1, copy);
                _selectedNetworkIndex = netIdx + 1;
                ClearGraphSubSelection();
                NotifyModified();
                RebuildNetworksUi();
            };
            Grid.SetColumn(btnDup, 3);

            var btnDel = new Button
            {
                Content = AppIcon.FromResource("Icon.Trash", size: 14, foreground: Brushes.White),
                Width = 30,
                Height = 28,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(6),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = ComponentRenderer.CreateSolid(tokens["AccentDangerFillBrush"]),
                Foreground = Brushes.White
            };
            btnDel.Click += (_, _) =>
            {
                if (nets.Count <= 1) return;
                PushUndoSnapshot();
                nets.RemoveAt(netIdx);
                _selectedNetworkIndex = Math.Clamp(_selectedNetworkIndex, 0, nets.Count - 1);
                ClearGraphSubSelection();
                NotifyModified();
                RebuildNetworksUi();
            };
            Grid.SetColumn(btnDel, 4);

            hdrGrid.Children.Add(btnCollapse);
            hdrGrid.Children.Add(nwBadge);
            hdrGrid.Children.Add(tbTitle);
            hdrGrid.Children.Add(btnDup);
            hdrGrid.Children.Add(btnDel);
            hdrBar.Child = hdrGrid;
            vbox.Children.Add(hdrBar);

            if (!net.IsCollapsed)
            {
                // 2. Ô Comment chuẩn TIA Portal
                var cmtBorder = new Border
                {
                    Background = ComponentRenderer.CreateSolid(pal.CommentBg),
                    BorderBrush = ComponentRenderer.CreateSolid(pal.CommentBorder),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(10, 3)
                };
                var tbCmt = new TextBox
                {
                    Text = net.Comment,
                    Watermark = "Comment",
                    FontSize = 11,
                    MinHeight = 24,
                    Padding = new Thickness(2, 2),
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = ComponentRenderer.CreateSolid(tokens["TextSecondaryBrush"])
                };
                tbCmt.LostFocus += (_, _) =>
                {
                    if (_isRebuildingUi || _plc is null || !_plc.DraftProgram.Networks.Contains(net))
                        return;
                    string c = (tbCmt.Text ?? string.Empty).Trim();
                    if (c != net.Comment)
                    {
                        PushUndoSnapshot();
                        net.Comment = c;
                        NotifyModified();
                    }
                };
                cmtBorder.Child = tbCmt;
                vbox.Children.Add(cmtBorder);

                // 3. Khung Canvas 2D cuộn ngang mượt mà cho mạch nhiều khối nối tầng
                var layout = GetOrComputeMobileLayout(graph, minCanvasW);
                var canvas = new Canvas
                {
                    Width = Math.Max(minCanvasW, layout.Width),
                    Height = Math.Max(118, layout.Height),
                    Background = ComponentRenderer.CreateSolid(pal.CanvasBg)
                };

                RenderNetworkGraphCanvas(canvas, netIdx, net, graph, layout, live, pal);

                var hScroll = new ScrollViewer
                {
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    Content = canvas
                };
                vbox.Children.Add(hScroll);
            }

            card.Child = vbox;
            NetworksHost.Children.Add(card);
        }
    }

    private void RenderNetworkGraphCanvas(
        Canvas canvas,
        int netIdx,
        LadderNetwork net,
        LadderNetworkGraph graph,
        LadderNetworkLayout layout,
        bool isOnline,
        MobileTiaPalette pal)
    {
        if (_plc is null) return;

        // 1. Thanh nguồn trái (Left Power Rail)
        var railLine = new Line
        {
            StartPoint = new Point(layout.RailX, layout.RailTopY),
            EndPoint = new Point(layout.RailX, layout.RailBottomY),
            StrokeThickness = 3.0,
            Stroke = ComponentRenderer.CreateSolid(isOnline ? pal.WireOnlineTrue : pal.WireOffline)
        };
        canvas.Children.Add(railLine);
        _liveOnlineUpdaters.Add(on =>
            railLine.Stroke = ComponentRenderer.CreateSolid(on ? pal.WireOnlineTrue : pal.WireOffline));

        // Nếu Network rỗng -> hiển thị nút chạm gợi ý chèn ngay từ thanh nguồn trái
        if (graph.Nodes.Count == 0)
        {
            var emptyWire = new Line
            {
                StartPoint = new Point(layout.RailX, 56),
                EndPoint = new Point(layout.RailX + 180, 56),
                StrokeThickness = 2.0,
                Stroke = ComponentRenderer.CreateSolid(pal.WireOffline)
            };
            canvas.Children.Add(emptyWire);

            var hintTokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
            var hintBtn = new Button
            {
                Content = "+ " + LocalizationManager.Get("Str.Plc.ToggleInstructions"),
                Height = 32,
                Padding = new Thickness(12, 0),
                CornerRadius = new CornerRadius(7),
                FontSize = 11.5,
                Background = ComponentRenderer.CreateSolid(hintTokens["BannerInfoBgBrush"]),
                Foreground = ComponentRenderer.CreateSolid(hintTokens["BannerInfoFgBrush"]),
                BorderBrush = ComponentRenderer.CreateSolid(pal.SelectionBlue),
                BorderThickness = new Thickness(1)
            };
            hintBtn.Click += (_, _) =>
            {
                _selectedNetworkIndex = netIdx;
                ClearGraphSubSelection();
                UpdateGraphSelectionInPlace();
                UpdateSelectionStatusBar();
            };
            Canvas.SetLeft(hintBtn, layout.RailX + 26);
            Canvas.SetTop(hintBtn, 40);
            canvas.Children.Add(hintBtn);
            return;
        }

        // 2. Các dây nối trực giao (Orthogonal Wires) — chạm chọn được (vùng hit 18px)
        foreach (var wire in layout.Wires)
        {
            string connId = wire.Connection.Id;
            bool isSelWire = _selectedConnectionId == connId && _selectedNetworkIndex == netIdx;
            var pts = new Points();
            foreach (var sp in wire.Points)
                pts.Add(new Point(sp.X, sp.Y));

            bool wireActive = isOnline && _plc.Runtime.LiveConnectionStates.TryGetValue(connId, out bool act) && act;

            var visPoly = new Polyline
            {
                Points = pts,
                StrokeThickness = isSelWire ? 3.2 : 2.1,
                Stroke = ComponentRenderer.CreateSolid(
                    isSelWire ? pal.SelectionBlue
                    : (isOnline ? (wireActive ? pal.WireOnlineTrue : pal.WireOnlineFalse) : pal.WireOffline)),
                StrokeDashArray = (!isSelWire && isOnline && !wireActive) ? DashedFalseArray : null
            };
            canvas.Children.Add(visPoly);

            // Vùng chạm cảm ứng rộng 18px dọc theo dây
            var hitPoly = new Polyline
            {
                Points = pts,
                StrokeThickness = 18.0,
                Stroke = Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            var capturedWire = wire;
            hitPoly.PointerPressed += (_, e) =>
            {
                e.Handled = true;
                if (_closingBranchSource is { } closing && closing.NetIndex == netIdx)
                {
                    if (!capturedWire.Connection.FromNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase))
                    {
                        var wireTarget = new CloseTarget(
                            CloseTargetKind.WireSplit,
                            capturedWire.Connection.ToNodeId,
                            capturedWire.Connection.ToPin,
                            capturedWire.Connection.Id,
                            capturedWire.MidPoint);
                        CompleteCloseBranchTargetCore(netIdx, in wireTarget);
                    }
                    return;
                }

                _selectedNetworkIndex = netIdx;
                ClearGraphSubSelection();
                _selectedConnectionId = connId;
                UpdateGraphSelectionInPlace();
                UpdateSelectionStatusBar();
            };
            canvas.Children.Add(hitPoly);

            // Con trỏ chọn trên dây (chấm tròn xanh +) để người dùng thấy rõ vị trí sẽ chèn lệnh
            var cursorDot = new Border
            {
                Width = 16,
                Height = 16,
                CornerRadius = new CornerRadius(8),
                Background = ComponentRenderer.CreateSolid(pal.SelectionBlue),
                IsVisible = isSelWire,
                IsHitTestVisible = false,
                Child = new TextBlock
                {
                    Text = "+",
                    FontSize = 11,
                    FontWeight = FontWeight.Bold,
                    Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            Canvas.SetLeft(cursorDot, wire.MidPoint.X - 8);
            Canvas.SetTop(cursorDot, wire.MidPoint.Y - 8);
            canvas.Children.Add(cursorDot);
            _wireVisuals.Add(new MobileWireVisual(netIdx, connId, visPoly, cursorDot));

            _liveOnlineUpdaters.Add(on =>
            {
                if (_plc is null) return;
                bool selNow = _selectedConnectionId == connId && _selectedNetworkIndex == netIdx;
                if (selNow) return;
                bool actNow = on && _plc.Runtime.LiveConnectionStates.TryGetValue(connId, out bool a) && a;
                visPoly.Stroke = ComponentRenderer.CreateSolid(on ? (actNow ? pal.WireOnlineTrue : pal.WireOnlineFalse) : pal.WireOffline);
                visPoly.StrokeDashArray = (on && !actNow) ? DashedFalseArray : null;
            });
        }

        // 3. Các nút (OpenBranchStub, BranchJunction, Contact/Coil, FunctionBox)
        bool isClosingThisNet = _closingBranchSource is { } cbs && cbs.NetIndex == netIdx;
        foreach (var nl in layout.Nodes)
        {
            if (nl.Node.Kind == LadderElementKind.OpenBranchStub)
            {
                RenderStubNode(canvas, netIdx, net, graph, layout, nl, isOnline, pal);
                continue;
            }

            if (nl.IsJunction || nl.Node.Kind == LadderElementKind.BranchJunction)
            {
                RenderJunctionNode(canvas, nl, isOnline, pal);
                continue;
            }

            if (!nl.IsInlineGlyph)
                RenderFunctionBoxNode(canvas, netIdx, nl, isOnline, isClosingThisNet, pal);
            else
                RenderInlineNode(canvas, netIdx, nl, isOnline, isClosingThisNet, pal);
        }

        // 4. Biểu tượng mũi tên xanh Đóng nhánh (») ở cuối nhánh hở — chạm đơn 2 bước hoặc kéo thả tự do >= 4px
        foreach (var anchor in layout.OpenBranches)
        {
            var stub = new Line
            {
                StartPoint = new Point(anchor.X - 18, anchor.Y),
                EndPoint = new Point(anchor.X, anchor.Y),
                StrokeThickness = 2.0,
                Stroke = ComponentRenderer.CreateSolid(pal.WireOffline)
            };
            canvas.Children.Add(stub);

            bool isThisSrc = _closingBranchSource is { } c && c.NetIndex == netIdx && c.TailNodeId == anchor.TailNodeId;
            var closeHandle = CreateCloseBranchArrowVisual(isThisSrc);
            Canvas.SetLeft(closeHandle, anchor.X - 2);
            Canvas.SetTop(closeHandle, anchor.Y - 12);
            AttachDragCloseBehavior(
                closeHandle, canvas, netIdx, net, graph, layout,
                anchor.TailNodeId, anchor.TailPin,
                new SimPoint(anchor.X + 10.0, anchor.Y),
                isStub: false, stubNode: null, pal);
            canvas.Children.Add(closeHandle);
        }
    }

    private void RenderStubNode(
        Canvas canvas,
        int netIdx,
        LadderNetwork net,
        LadderNetworkGraph graph,
        LadderNetworkLayout layout,
        LadderNodeLayout nl,
        bool isOnline,
        MobileTiaPalette pal)
    {
        if (_plc is null) return;
        var node = nl.Node;
        bool isSelected = _selectedGraphNode?.Id == node.Id && _selectedNetworkIndex == netIdx;
        bool isThisSrc = _closingBranchSource is { } c && c.NetIndex == netIdx && c.TailNodeId == node.Id;
        bool pIn = isOnline && _plc.Runtime.LiveNodePowerIn.TryGetValue(node.Id, out bool vi) && vi;

        const double leadLen = 18.0;
        double wireY = nl.PrimaryFlowY;

        var stubTokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        // Khung chọn cảm ứng cho nhánh rỗng
        var selBox = new Border
        {
            Width = leadLen + 30.0,
            Height = 32.0,
            CornerRadius = new CornerRadius(5),
            Background = isSelected ? ComponentRenderer.CreateSolid(stubTokens["BannerInfoBgBrush"]) : Brushes.Transparent,
            BorderBrush = isSelected ? ComponentRenderer.CreateSolid(pal.SelectionBlue) : Brushes.Transparent,
            BorderThickness = new Thickness(isSelected ? 1.8 : 0),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        Canvas.SetLeft(selBox, nl.X - 3.0);
        Canvas.SetTop(selBox, wireY - 16.0);
        selBox.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            _selectedNetworkIndex = netIdx;
            ClearGraphSubSelection();
            _selectedGraphNode = node;
            UpdateGraphSelectionInPlace();
            UpdateSelectionStatusBar();
        };
        canvas.Children.Add(selBox);

        // Đoạn dây ngắn 18px nối tới nút mũi tên »
        var leadLine = new Line
        {
            StartPoint = new Point(nl.X, wireY),
            EndPoint = new Point(nl.X + leadLen, wireY),
            StrokeThickness = 2.0,
            Stroke = ComponentRenderer.CreateSolid(
                isSelected ? pal.SelectionBlue : (isOnline ? (pIn ? pal.WireOnlineTrue : pal.WireOnlineFalse) : pal.WireOffline)),
            IsHitTestVisible = false
        };
        canvas.Children.Add(leadLine);
        _stubNodeVisuals.Add(new MobileStubVisual(netIdx, node, selBox, leadLine));

        _liveOnlineUpdaters.Add(on =>
        {
            if (_plc is null) return;
            bool selNow = _selectedGraphNode?.Id == node.Id && _selectedNetworkIndex == netIdx;
            if (selNow) return;
            bool inNow = on && _plc.Runtime.LiveNodePowerIn.TryGetValue(node.Id, out bool pi) && pi;
            leadLine.Stroke = ComponentRenderer.CreateSolid(on ? (inNow ? pal.WireOnlineTrue : pal.WireOnlineFalse) : pal.WireOffline);
        });

        // Nút mũi tên » (24x24 px chuẩn chạm cảm ứng) — chạm để chọn / đóng 2 bước hoặc kéo >= 4px để đóng nhánh trực tiếp
        var arrowHandle = CreateCloseBranchArrowVisual(isThisSrc);
        Canvas.SetLeft(arrowHandle, nl.X + leadLen);
        Canvas.SetTop(arrowHandle, wireY - 12.0);
        AttachDragCloseBehavior(
            arrowHandle, canvas, netIdx, net, graph, layout,
            node.Id, PlcPinNames.Out,
            new SimPoint(nl.X + leadLen + 12.0, wireY),
            isStub: true, stubNode: node, pal);
        canvas.Children.Add(arrowHandle);
    }

    private static Border CreateCloseBranchArrowVisual(bool isActiveClosing)
    {
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        return new Border
        {
            Width = 24,
            Height = 24,
            CornerRadius = new CornerRadius(4),
            Background = ComponentRenderer.CreateSolid(isActiveClosing ? tokens["AccentWarningFillBrush"] : tokens["AccentPrimaryFillBrush"]),
            BorderBrush = ComponentRenderer.CreateSolid(isActiveClosing ? tokens["AccentWarningBrush"] : tokens["AccentBlueBrush"]),
            BorderThickness = new Thickness(isActiveClosing ? 1.8 : 1.0),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = new TextBlock
            {
                Text = "»",
                FontSize = 14,
                FontWeight = FontWeight.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -1, 0, 0),
                IsHitTestVisible = false
            }
        };
    }

    private void AttachDragCloseBehavior(
        Border arrowHandle,
        Canvas canvas,
        int netIdx,
        LadderNetwork net,
        LadderNetworkGraph graph,
        LadderNetworkLayout layout,
        string tailNodeId,
        string tailPin,
        SimPoint anchorPoint,
        bool isStub,
        LadderGraphNode? stubNode,
        MobileTiaPalette pal)
    {
        arrowHandle.PointerPressed += (_, e) =>
        {
            var pointInfo = e.GetCurrentPoint(canvas);
            if (e.Pointer.Type == PointerType.Mouse && !pointInfo.Properties.IsLeftButtonPressed)
                return;

            e.Handled = true;
            CancelDragCloseSession();

            _dragCloseSession = new MobileDragCloseSession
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
                StartCanvasPoint = pointInfo.Position,
                CaptureControl = arrowHandle,
                Pointer = e.Pointer
            };

            e.Pointer.Capture(arrowHandle);
        };

        arrowHandle.PointerMoved += (_, e) =>
        {
            var s = _dragCloseSession;
            if (s is null || !ReferenceEquals(s.CaptureControl, arrowHandle))
                return;

            e.Handled = true;
            Point cur = e.GetPosition(s.Canvas);
            double zoom = (s.Canvas.RenderTransform as ScaleTransform)?.ScaleX is > 0.2 and double zx ? zx : 1.0;

            if (!s.IsDragging)
            {
                double dx = cur.X - s.StartCanvasPoint.X;
                double dy = cur.Y - s.StartCanvasPoint.Y;
                double dist = Math.Sqrt(dx * dx + dy * dy) * zoom;
                if (dist < DragCloseThresholdPx)
                    return;

                BeginActiveDragCloseSession(s);
            }

            UpdateDragClosePreview(s, cur, zoom);
        };

        arrowHandle.PointerReleased += (_, e) =>
        {
            var s = _dragCloseSession;
            if (s is null || !ReferenceEquals(s.CaptureControl, arrowHandle))
                return;

            e.Handled = true;
            _dragCloseSession = null;
            RemoveDragCloseOverlays(s);
            if (ReferenceEquals(e.Pointer.Captured, arrowHandle))
                e.Pointer.Capture(null);

            if (!s.IsDragging)
            {
                // Chạm nhanh (< 4 px): chọn nhánh rỗng (nếu là stub) và bật/tắt chế độ chọn đích đóng nhánh 2 bước
                bool wasThisSrc = _closingBranchSource is { } curClose &&
                                  curClose.NetIndex == s.NetIdx &&
                                  curClose.TailNodeId.Equals(s.TailNodeId, StringComparison.OrdinalIgnoreCase);

                if (s.StubNode is not null)
                {
                    _selectedNetworkIndex = s.NetIdx;
                    ClearGraphSubSelection();
                    _selectedGraphNode = s.StubNode;
                }

                if (wasThisSrc)
                {
                    _closingBranchSource = null;
                    CloseBranchBanner.IsVisible = false;
                    RebuildNetworksUi();
                    UpdateSelectionStatusBar();
                }
                else
                {
                    BeginCloseBranchTargeting(s.NetIdx, s.TailNodeId, s.TailPin);
                }
                return;
            }

            // Nhả ngón tay / thả chuột sau khi kéo >= 4 px
            if (s.HasHoverCandidate && s.HoverOk)
            {
                PushUndoSnapshot();
                bool applied = false;
                try
                {
                    applied = LadderBranchCloseService.ApplyClose(s.Net, s.TailNodeId, s.TailPin, in s.HoveredTarget);
                    if (applied)
                        s.Graph.IncrementStructureVersion();
                }
                catch (InvalidOperationException)
                {
                    applied = false;
                }

                if (applied)
                {
                    _closingBranchSource = null;
                    CloseBranchBanner.IsVisible = false;
                    if (s.IsStub && _selectedGraphNode?.Id == s.TailNodeId)
                        _selectedGraphNode = s.Graph.FindNode(s.HoveredTarget.TargetNodeId);
                    NotifyModified();
                    RebuildNetworksUi();
                    TxtPlcStatusBar.Text = LocalizationManager.Get("Str.Plc.AvClosedBranch");
                }
            }
        };

        arrowHandle.PointerCaptureLost += (_, _) =>
        {
            if (_dragCloseSession is { } s && ReferenceEquals(s.CaptureControl, arrowHandle))
                CancelDragCloseSession();
        };
    }

    private void BeginActiveDragCloseSession(MobileDragCloseSession s)
    {
        s.IsDragging = true;

        LadderBranchCloseService.CollectTargets(s.Graph, s.Layout, s.TailNodeId, s.TailPin, _dragCloseTargets);

        var dragTokens = ThemeTokenCatalog.GetChromeTokens(!s.Palette.IsLight);
        s.PreviewBlueBrush = ComponentRenderer.CreateSolid(s.Palette.SelectionBlue);
        s.PreviewGreenBrush = ComponentRenderer.CreateSolid(s.Palette.WireOnlineTrue);

        var pts = new Points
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
            StrokeThickness = 2.6,
            StrokeDashArray = DashedFalseArray,
            StrokeJoin = PenLineJoin.Miter,
            IsHitTestVisible = false,
            ZIndex = 200
        };
        s.Canvas.Children.Add(s.PreviewLine);

        s.TargetGlowRing = new Ellipse
        {
            Width = 22,
            Height = 22,
            Fill = ComponentRenderer.CreateSolid("#33" + s.Palette.WireOnlineTrue.TrimStart('#')),
            Stroke = s.PreviewGreenBrush,
            StrokeThickness = 2.4,
            IsHitTestVisible = false,
            IsVisible = false,
            ZIndex = 201
        };
        s.Canvas.Children.Add(s.TargetGlowRing);

        s.TargetGlowDot = new Ellipse
        {
            Width = 10,
            Height = 10,
            Fill = s.PreviewGreenBrush,
            IsHitTestVisible = false,
            IsVisible = false,
            ZIndex = 202
        };
        s.Canvas.Children.Add(s.TargetGlowDot);

        string dangerHex = dragTokens["DangerRedBrush"];
        s.ForbiddenBadge = new Border
        {
            Width = 24,
            Height = 24,
            CornerRadius = new CornerRadius(12),
            Background = ComponentRenderer.CreateSolid("#EE" + s.Palette.CanvasBg.TrimStart('#')),
            BorderBrush = ComponentRenderer.CreateSolid(dangerHex),
            BorderThickness = new Thickness(1.4),
            IsHitTestVisible = false,
            IsVisible = false,
            ZIndex = 203,
            Child = new TextBlock
            {
                Text = "⊘",
                Foreground = ComponentRenderer.CreateSolid(dangerHex),
                FontSize = 15,
                FontWeight = FontWeight.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -1, 0, 0)
            }
        };
        s.Canvas.Children.Add(s.ForbiddenBadge);
    }

    private void UpdateDragClosePreview(MobileDragCloseSession s, Point cur, double zoom)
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
        s.PreviewLine.InvalidateVisual();

        if (s.HasHoverCandidate && s.HoverOk)
        {
            s.PreviewLine.Stroke = s.PreviewGreenBrush;
            s.PreviewLine.StrokeDashArray = null;

            Canvas.SetLeft(s.TargetGlowRing, s.HoveredTarget.AnchorPoint.X - 11.0);
            Canvas.SetTop(s.TargetGlowRing, s.HoveredTarget.AnchorPoint.Y - 11.0);
            s.TargetGlowRing.IsVisible = true;

            Canvas.SetLeft(s.TargetGlowDot, s.HoveredTarget.AnchorPoint.X - 5.0);
            Canvas.SetTop(s.TargetGlowDot, s.HoveredTarget.AnchorPoint.Y - 5.0);
            s.TargetGlowDot.IsVisible = true;

            s.ForbiddenBadge.IsVisible = false;
        }
        else if (s.HasHoverCandidate)
        {
            s.PreviewLine.Stroke = s.PreviewBlueBrush;
            s.PreviewLine.StrokeDashArray = DashedFalseArray;

            s.TargetGlowRing.IsVisible = false;
            s.TargetGlowDot.IsVisible = false;

            Canvas.SetLeft(s.ForbiddenBadge, cur.X + 12.0);
            Canvas.SetTop(s.ForbiddenBadge, cur.Y - 26.0);
            s.ForbiddenBadge.IsVisible = true;
        }
        else
        {
            s.PreviewLine.Stroke = s.PreviewBlueBrush;
            s.PreviewLine.StrokeDashArray = DashedFalseArray;

            s.TargetGlowRing.IsVisible = false;
            s.TargetGlowDot.IsVisible = false;
            s.ForbiddenBadge.IsVisible = false;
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

        // 1. Ưu tiên bắt dính các chân đích hợp lệ (InputPin / AfterOutputPin)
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

        // 2. Bắt dính điểm chia dây hợp lệ (WireSplit)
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

        // 3. Kiểm tra chân/dây không hợp lệ để hiện biểu tượng cấm ⊘ màu đỏ khi trỏ vào vùng cấm hoặc gây chu trình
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

    private static void RemoveDragCloseOverlays(MobileDragCloseSession s)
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
        if (ReferenceEquals(s.Pointer.Captured, s.CaptureControl))
            s.Pointer.Capture(null);
    }

    private void RenderJunctionNode(Canvas canvas, LadderNodeLayout nl, bool isOnline, MobileTiaPalette pal)
    {
        if (_plc is null) return;
        string nodeId = nl.Node.Id;
        bool active = isOnline && _plc.Runtime.LiveNodePowerOut.TryGetValue(nodeId, out bool v) && v;
        var dot = new Ellipse
        {
            Width = 8,
            Height = 8,
            Fill = ComponentRenderer.CreateSolid(isOnline ? (active ? pal.WireOnlineTrue : pal.WireOnlineFalse) : pal.WireOffline)
        };
        Canvas.SetLeft(dot, nl.X + nl.Width * 0.5 - 4);
        Canvas.SetTop(dot, nl.PrimaryFlowY - 4);
        canvas.Children.Add(dot);

        _liveOnlineUpdaters.Add(on =>
        {
            if (_plc is null) return;
            bool a = on && _plc.Runtime.LiveNodePowerOut.TryGetValue(nodeId, out bool ov) && ov;
            dot.Fill = ComponentRenderer.CreateSolid(on ? (a ? pal.WireOnlineTrue : pal.WireOnlineFalse) : pal.WireOffline);
        });
    }

    private void RenderInlineNode(
        Canvas canvas,
        int netIdx,
        LadderNodeLayout nl,
        bool isOnline,
        bool isClosingThisNet,
        MobileTiaPalette pal)
    {
        if (_plc is null) return;
        var node = nl.Node;
        bool isSelected = _selectedGraphNode?.Id == node.Id && _selectedNetworkIndex == netIdx;
        bool pOut = isOnline && _plc.Runtime.LiveNodePowerOut.TryGetValue(node.Id, out bool vo) && vo;

        // Nhãn địa chỉ (%M0.0) & tên biến ("ON") phía trên tiếp điểm / cuộn dây
        var (absAddr, symName) = _plc.DraftProgram.FormatDisplayPair(node.Operand, node.SymbolName);
        var labelStack = new StackPanel
        {
            Width = Math.Max(nl.Width + 24, 98),
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 0
        };
        if (!string.IsNullOrWhiteSpace(absAddr))
        {
            labelStack.Children.Add(new TextBlock
            {
                Text = absAddr,
                FontSize = 10.5,
                FontWeight = FontWeight.Bold,
                FontFamily = AppFonts.JetBrainsMono,
                Foreground = ComponentRenderer.CreateSolid(pal.AddrTeal),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center
            });
        }
        if (!string.IsNullOrWhiteSpace(symName))
        {
            string cleanSym = PlcAddressHelper.StripQuotes(symName);
            labelStack.Children.Add(new TextBlock
            {
                Text = $"\"{cleanSym}\"",
                FontSize = 10,
                Foreground = ComponentRenderer.CreateSolid(pal.SymbolFg),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center
            });
        }
        Canvas.SetLeft(labelStack, nl.X + nl.Width * 0.5 - labelStack.Width * 0.5);
        Canvas.SetTop(labelStack, Math.Max(2, nl.PrimaryFlowY - 40));
        canvas.Children.Add(labelStack);

        // Khung tương tác cảm ứng cho ký hiệu tiếp điểm / cuộn dây
        var inlineTokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        string glyph = FormatInlineGlyph(node.Kind);
        var glyphBorder = new Border
        {
            Width = nl.Width,
            Height = 32,
            CornerRadius = new CornerRadius(5),
            Background = ComponentRenderer.CreateSolid(isSelected
                ? inlineTokens["BannerInfoBgBrush"]
                : pal.CanvasBg),
            BorderBrush = ComponentRenderer.CreateSolid(isSelected ? pal.SelectionBlue : "Transparent"),
            BorderThickness = new Thickness(isSelected ? 1.8 : 0),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        var glyphText = new TextBlock
        {
            Text = glyph,
            FontFamily = AppFonts.JetBrainsMono,
            FontSize = 14,
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = ComponentRenderer.CreateSolid(
                isOnline ? (pOut ? pal.WireOnlineTrue : pal.WireOnlineFalse) : pal.WireOffline)
        };
        glyphBorder.Child = glyphText;

        glyphBorder.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            bool isSelectedNow = _selectedGraphNode?.Id == node.Id && _selectedNetworkIndex == netIdx;
            if (isSelectedNow)
            {
                // Chạm lần 2 vào phần tử đang chọn -> mở Modal chỉnh sửa + Contact Switcher + Tag Picker
                OpenGraphNodeEditor(node, "__OPERAND__");
            }
            else
            {
                _selectedNetworkIndex = netIdx;
                ClearGraphSubSelection();
                _selectedGraphNode = node;
                UpdateGraphSelectionInPlace();
                UpdateSelectionStatusBar();
            }
        };

        Canvas.SetLeft(glyphBorder, nl.X);
        Canvas.SetTop(glyphBorder, nl.PrimaryFlowY - 16);
        canvas.Children.Add(glyphBorder);

        // Compact vector edit chip shown when an inline node is selected (WCAG >= 6.45:1 on Light & Dark)
        var editChip = new Button
        {
            Content = AppIcon.FromResource("Icon.Design", size: 12, foreground: Brushes.White),
            Width = 28,
            Height = 22,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(4),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = ComponentRenderer.CreateSolid(inlineTokens["AccentPrimaryFillBrush"]),
            Foreground = Brushes.White,
            IsVisible = isSelected
        };
        ToolTip.SetTip(editChip, LocalizationManager.Get("Str.Plc.CtxInlineEdit"));
        editChip.Click += (_, _) => OpenGraphNodeEditor(node, "__OPERAND__");
        Canvas.SetLeft(editChip, nl.X + nl.Width * 0.5 - 14);
        Canvas.SetTop(editChip, nl.PrimaryFlowY + 18);
        canvas.Children.Add(editChip);
        _inlineNodeVisuals.Add(new MobileInlineVisual(netIdx, node, glyphBorder, editChip));

        _liveOnlineUpdaters.Add(on =>
        {
            if (_plc is null) return;
            bool outNow = on && _plc.Runtime.LiveNodePowerOut.TryGetValue(node.Id, out bool o) && o;
            glyphText.Foreground = ComponentRenderer.CreateSolid(
                on ? (outNow ? pal.WireOnlineTrue : pal.WireOnlineFalse) : pal.WireOffline);
        });

        // Điểm đích đóng nhánh khi đang ở chế độ Đóng nhánh
        if (isClosingThisNet && _closingBranchSource is { } src && src.TailNodeId != node.Id)
        {
            foreach (var pin in nl.LeftPins.Concat(nl.RightPins))
            {
                if (pin.Category != PlcPinCategory.BooleanFlow) continue;
                bool isRight = pin.Side == LadderPinVisualSide.Right;
                AddCloseBranchDot(canvas, netIdx, node.Id, pin.PinName, pin.AnchorX, pin.AnchorY, isRight);
            }
        }
    }

    private void RenderFunctionBoxNode(
        Canvas canvas,
        int netIdx,
        LadderNodeLayout nl,
        bool isOnline,
        bool isClosingThisNet,
        MobileTiaPalette pal)
    {
        if (_plc is null) return;
        var node = nl.Node;
        var meta = PlcInstructionCatalog.Get(node.Kind);
        bool isSelected = _selectedGraphNode?.Id == node.Id && _selectedNetworkIndex == netIdx;
        string primaryOutPin = PlcPinSchema.GetPrimaryFlowOutputPin(node.Kind);
        bool boxActive = isOnline && _plc.Runtime.GetLivePinState(node.Id, primaryOutPin);

        // 1. Instance DB Header phía trên hộp (VD: T#0MS pill + %DB1 + "T1")
        if (node.RequiresInstanceDb || !string.IsNullOrWhiteSpace(node.Operand))
        {
            var topStack = new StackPanel { Width = nl.Width + 24, Spacing = 1, HorizontalAlignment = HorizontalAlignment.Center };

            // Pill giá trị live (VD: T#0MS / 0) phía trên %DB giống Ảnh 3 & 4 TIA Portal
            var livePillText = new TextBlock
            {
                Text = GetTopOnlineBadgeText(node),
                FontFamily = AppFonts.JetBrainsMono,
                FontSize = 9.5,
                FontWeight = FontWeight.Bold,
                Foreground = ComponentRenderer.CreateSolid(pal.LiveBadgeFg),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            var livePill = new Border
            {
                Background = ComponentRenderer.CreateSolid(pal.LiveBadgeBg),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(5, 1),
                HorizontalAlignment = HorizontalAlignment.Center,
                IsVisible = isOnline && !string.IsNullOrWhiteSpace(livePillText.Text),
                Child = livePillText
            };
            topStack.Children.Add(livePill);

            _liveOnlineUpdaters.Add(on =>
            {
                string txt = on ? GetTopOnlineBadgeText(node) : string.Empty;
                livePillText.Text = txt;
                livePill.IsVisible = on && !string.IsNullOrWhiteSpace(txt);
            });

            var (absDb, symDb) = _plc.DraftProgram.FormatDisplayPair(node.Operand, node.SymbolName);
            if (!string.IsNullOrWhiteSpace(absDb))
            {
                topStack.Children.Add(new TextBlock
                {
                    Text = absDb,
                    FontFamily = AppFonts.JetBrainsMono,
                    FontSize = 10.5,
                    FontWeight = FontWeight.Bold,
                    Foreground = ComponentRenderer.CreateSolid(pal.AddrTeal),
                    HorizontalAlignment = HorizontalAlignment.Center
                });
            }
            if (!string.IsNullOrWhiteSpace(symDb))
            {
                string cleanSymDb = PlcAddressHelper.StripQuotes(symDb);
                topStack.Children.Add(new TextBlock
                {
                    Text = $"\"{cleanSymDb}\"",
                    FontSize = 10,
                    Foreground = ComponentRenderer.CreateSolid(pal.SymbolFg),
                    HorizontalAlignment = HorizontalAlignment.Center
                });
            }

            topStack.PointerPressed += (_, e) =>
            {
                e.Handled = true;
                OpenGraphNodeEditor(node, "__OPERAND__");
            };
            Canvas.SetLeft(topStack, nl.X - 12);
            Canvas.SetTop(topStack, Math.Max(2, nl.Y - 46));
            canvas.Children.Add(topStack);
        }

        // 2. Thân hộp đứng chuẩn TIA Portal (#D8DCE4 Light / #1E293B Dark)
        var boxRect = new Rectangle
        {
            Width = nl.Width,
            Height = nl.Height,
            Fill = ComponentRenderer.CreateSolid(pal.BoxFill),
            Stroke = ComponentRenderer.CreateSolid(
                isSelected ? pal.SelectionBlue
                : (isOnline ? (boxActive ? pal.WireOnlineTrue : pal.WireOnlineFalse) : pal.BoxBorderOffline)),
            StrokeThickness = isSelected ? 2.4 : (isOnline ? 1.8 : 1.3),
            StrokeDashArray = (!isSelected && isOnline && !boxActive) ? DashedFalseArray : null,
            RadiusX = 2,
            RadiusY = 2
        };
        Canvas.SetLeft(boxRect, nl.X);
        Canvas.SetTop(boxRect, nl.Y);
        canvas.Children.Add(boxRect);
        _boxNodeVisuals.Add(new MobileBoxVisual(netIdx, node, primaryOutPin, boxRect));

        _liveOnlineUpdaters.Add(on =>
        {
            if (_plc is null) return;
            bool selNow = _selectedGraphNode?.Id == node.Id && _selectedNetworkIndex == netIdx;
            if (selNow) return;
            bool actNow = on && _plc.Runtime.GetLivePinState(node.Id, primaryOutPin);
            boxRect.Stroke = ComponentRenderer.CreateSolid(on ? (actNow ? pal.WireOnlineTrue : pal.WireOnlineFalse) : pal.BoxBorderOffline);
            boxRect.StrokeThickness = on ? 1.8 : 1.3;
            boxRect.StrokeDashArray = (on && !actNow) ? DashedFalseArray : null;
        });

        // Header tên khối hàm (TON, MUL, CTU, RS, ADD...) + hộp con DataType (Time / Auto (DInt))
        var hdrPanel = new Border
        {
            Width = nl.Width - 2,
            Height = 36,
            Background = ComponentRenderer.CreateSolid(pal.BoxHeaderFill),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        var hdrStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 1 };
        hdrStack.Children.Add(new TextBlock
        {
            Text = meta?.BoxHeader ?? node.Kind.ToString(),
            FontFamily = AppFonts.JetBrainsMono,
            FontSize = 11.5,
            FontWeight = FontWeight.Bold,
            Foreground = ComponentRenderer.CreateSolid(pal.BoxText),
            HorizontalAlignment = HorizontalAlignment.Center
        });
        string dtLabel = GetBoxSubHeaderTypeLabel(node);
        if (!string.IsNullOrWhiteSpace(dtLabel))
        {
            hdrStack.Children.Add(new Border
            {
                BorderBrush = ComponentRenderer.CreateSolid(pal.BoxBorderOffline),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(5, 0),
                CornerRadius = new CornerRadius(2),
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = new TextBlock
                {
                    Text = dtLabel,
                    FontSize = 9.5,
                    Foreground = ComponentRenderer.CreateSolid(pal.BoxText),
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            });
        }
        hdrPanel.Child = hdrStack;
        hdrPanel.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            bool isSelectedNow = _selectedGraphNode?.Id == node.Id && _selectedNetworkIndex == netIdx;
            if (isSelectedNow)
            {
                OpenGraphNodeEditor(node, "__OPERAND__");
            }
            else
            {
                _selectedNetworkIndex = netIdx;
                ClearGraphSubSelection();
                _selectedGraphNode = node;
                UpdateGraphSelectionInPlace();
                UpdateSelectionStatusBar();
            }
        };
        Canvas.SetLeft(hdrPanel, nl.X + 1);
        Canvas.SetTop(hdrPanel, nl.Y + 1);
        canvas.Children.Add(hdrPanel);

        // 3. Các chân trái / phải (BooleanFlow + ValueParameter với đoạn dây cam + nhãn giá trị ngoài hộp)
        foreach (var pin in nl.LeftPins.Concat(nl.RightPins))
        {
            string pinName = pin.PinName;
            bool isLeft = pin.Side == LadderPinVisualSide.Left;
            bool isBoolFlow = pin.Category == PlcPinCategory.BooleanFlow;

            // Tên chân bên trong hộp
            var pinLbl = new TextBlock
            {
                Text = pinName,
                FontFamily = AppFonts.JetBrainsMono,
                FontSize = 10.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = ComponentRenderer.CreateSolid(pal.BoxText)
            };
            Canvas.SetLeft(pinLbl, isLeft ? nl.X + 5 : nl.X + nl.Width - Math.Max(22, pinName.Length * 7.2) - 4);
            Canvas.SetTop(pinLbl, pin.AnchorY - 7.5);
            canvas.Children.Add(pinLbl);

            if (isBoolFlow)
            {
                bool isSelPin = _selectedPinTarget is { } pt &&
                                pt.NodeId == node.Id &&
                                pt.PinName == pinName &&
                                _selectedNetworkIndex == netIdx;

                // Cổng chạm cảm ứng chọn chân BooleanFlow (để nối tiếp điểm/nhánh vào R, S1, CU, CD, LD, IN, EN hoặc tách nhánh từ Q, QU, QD, ENO)
                var pinTokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
                var portBtn = new Border
                {
                    Width = 18,
                    Height = 18,
                    CornerRadius = new CornerRadius(9),
                    Background = ComponentRenderer.CreateSolid(isSelPin ? pal.SelectionBlue : "Transparent"),
                    BorderBrush = ComponentRenderer.CreateSolid(isSelPin ? "#FFFFFF" : pinTokens["ButtonBorderBrush"]),
                    BorderThickness = new Thickness(isSelPin ? 2.0 : 1.0),
                    Opacity = isSelPin ? 1.0 : 0.45,
                    Cursor = new Cursor(StandardCursorType.Hand)
                };
                portBtn.PointerPressed += (_, e) =>
                {
                    e.Handled = true;
                    _selectedNetworkIndex = netIdx;
                    ClearGraphSubSelection();
                    _selectedPinTarget = (node.Id, pinName, pin.Side);
                    UpdateGraphSelectionInPlace();
                    UpdateSelectionStatusBar();
                };
                Canvas.SetLeft(portBtn, pin.AnchorX - 9);
                Canvas.SetTop(portBtn, pin.AnchorY - 9);
                canvas.Children.Add(portBtn);
                _boolPinVisuals.Add(new MobileBoolPinVisual(netIdx, node.Id, pinName, portBtn));

                // Điểm đóng nhánh khi đang bật chế độ Đóng nhánh
                if (isClosingThisNet && _closingBranchSource is { } src && src.TailNodeId != node.Id)
                {
                    AddCloseBranchDot(canvas, netIdx, node.Id, pinName, pin.AnchorX, pin.AnchorY, isAfterOutputPin: !isLeft);
                }
            }
            else
            {
                // Chân ValueParameter (PT, ET, PV, CV, IN1, IN2, OUT): đoạn dây cam + nhãn Tag/Hằng số + live badge
                double stubLen = 14;
                var stubLine = new Line
                {
                    StartPoint = new Point(isLeft ? pin.AnchorX - stubLen : pin.AnchorX, pin.AnchorY),
                    EndPoint = new Point(isLeft ? pin.AnchorX : pin.AnchorX + stubLen, pin.AnchorY),
                    StrokeThickness = 1.8,
                    Stroke = ComponentRenderer.CreateSolid(pal.ParamStub)
                };
                canvas.Children.Add(stubLine);

                string expr = node.GetPinExpression(pinName);
                RenderExternalParamLabel(canvas, node, pinName, expr, isLeft, pin.AnchorX, pin.AnchorY, stubLen, isOnline, pal);
            }
        }
    }

    private void RenderExternalParamLabel(
        Canvas canvas,
        LadderGraphNode node,
        string pinName,
        string expr,
        bool isLeft,
        double anchorX,
        double anchorY,
        double stubLen,
        bool isOnline,
        MobileTiaPalette pal)
    {
        if (_plc is null) return;

        bool isEmpty = string.IsNullOrWhiteSpace(expr) || expr == "...";
        bool isLiteral = !isEmpty && OperandResolver.TryParseLiteral(expr, out _);
        var (abs, sym) = !isEmpty && !isLiteral
            ? _plc.DraftProgram.FormatDisplayPair(expr, node.Pins.TryGetValue(pinName, out var b) ? b.SymbolName : string.Empty)
            : (string.Empty, string.Empty);

        var stack = new StackPanel
        {
            Width = 104,
            Spacing = 0,
            Cursor = new Cursor(StandardCursorType.Hand)
        };

        // Live Value Pill phía trên chân tham số khi Online Monitoring (giống Ảnh 3 & 4 TIA Portal)
        var liveTxt = new TextBlock
        {
            Text = isOnline ? FormatOnlinePinBadge(node, pinName, expr) : string.Empty,
            FontFamily = AppFonts.JetBrainsMono,
            FontSize = 9,
            FontWeight = FontWeight.Bold,
            Foreground = ComponentRenderer.CreateSolid(pal.LiveBadgeFg)
        };
        var liveBorder = new Border
        {
            Background = ComponentRenderer.CreateSolid(pal.LiveBadgeBg),
            CornerRadius = new CornerRadius(2),
            Padding = new Thickness(4, 0.5),
            HorizontalAlignment = isLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            IsVisible = isOnline && !string.IsNullOrWhiteSpace(liveTxt.Text),
            Child = liveTxt
        };
        stack.Children.Add(liveBorder);

        _liveOnlineUpdaters.Add(on =>
        {
            string val = on ? FormatOnlinePinBadge(node, pinName, expr) : string.Empty;
            liveTxt.Text = val;
            liveBorder.IsVisible = on && !string.IsNullOrWhiteSpace(val);
        });

        if (isEmpty)
        {
            var emptyTokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
            stack.Children.Add(new TextBlock
            {
                Text = pinName is PlcPinNames.Et ? "T#0ms" : "...",
                FontFamily = AppFonts.JetBrainsMono,
                FontSize = 10,
                Foreground = ComponentRenderer.CreateSolid(emptyTokens["TextMutedBrush"]),
                HorizontalAlignment = isLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left
            });
        }
        else if (isLiteral)
        {
            stack.Children.Add(new TextBlock
            {
                Text = expr,
                FontFamily = AppFonts.JetBrainsMono,
                FontSize = 10.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = ComponentRenderer.CreateSolid(pal.LiteralBlue),
                HorizontalAlignment = isLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left
            });
        }
        else
        {
            stack.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(abs) ? expr : abs,
                FontFamily = AppFonts.JetBrainsMono,
                FontSize = 10,
                FontWeight = FontWeight.Bold,
                Foreground = ComponentRenderer.CreateSolid(pal.AddrTeal),
                HorizontalAlignment = isLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left
            });
            if (!string.IsNullOrWhiteSpace(sym))
            {
                string cleanSym = PlcAddressHelper.StripQuotes(sym);
                stack.Children.Add(new TextBlock
                {
                    Text = $"\"{cleanSym}\"",
                    FontSize = 9.5,
                    Foreground = ComponentRenderer.CreateSolid(pal.SymbolFg),
                    HorizontalAlignment = isLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left
                });
            }
        }

        // Chạm vào chân tham số -> mở thẳng Modal Pin & Tag Picker focus đúng chân này!
        stack.PointerPressed += (_, e) =>
        {
            e.Handled = true;
            OpenGraphNodeEditor(node, pinName);
        };

        double leftPos = isLeft ? anchorX - stubLen - 108 : anchorX + stubLen + 4;
        Canvas.SetLeft(stack, Math.Max(4, leftPos));
        Canvas.SetTop(stack, anchorY - 12);
        canvas.Children.Add(stack);
    }

    private void AddCloseBranchDot(
        Canvas canvas,
        int netIdx,
        string targetNodeId,
        string targetPin,
        double x,
        double y,
        bool isAfterOutputPin)
    {
        var dotTokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        var btn = new Button
        {
            Content = "●",
            Width = 22,
            Height = 22,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(11),
            FontSize = 11,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = ComponentRenderer.CreateSolid(dotTokens["AccentPrimaryFillBrush"]),
            Foreground = Brushes.White,
            BorderBrush = Brushes.White,
            BorderThickness = new Thickness(1.5)
        };
        btn.Click += (_, _) => CompleteCloseBranchTarget(netIdx, targetNodeId, targetPin, isAfterOutputPin);
        Canvas.SetLeft(btn, x - 11);
        Canvas.SetTop(btn, y - 11);
        canvas.Children.Add(btn);
    }

    private string GetBoxSubHeaderTypeLabel(LadderGraphNode node)
    {
        if (node.Kind is LadderElementKind.TimerTON or LadderElementKind.TimerTOF or LadderElementKind.TimerTP or LadderElementKind.TimerTONR)
            return "Time";
        if (node.Kind is LadderElementKind.CounterCTU or LadderElementKind.CounterCTD or LadderElementKind.CounterCTUD)
            return string.IsNullOrWhiteSpace(node.DataType) ? "Int" : node.DataType;
        if (PlcInstructionCatalog.SupportsDataTypeSelector(node.Kind))
            return string.IsNullOrWhiteSpace(node.DataType) ? "Auto (Int)" : $"Auto ({node.DataType})";
        return string.Empty;
    }

    private string GetTopOnlineBadgeText(LadderGraphNode node)
    {
        if (_plc is null) return string.Empty;
        if (_plc.Runtime.LiveNodeStatusText.TryGetValue(node.Id, out string? status) && !string.IsNullOrWhiteSpace(status))
            return status.ToUpperInvariant();
        return string.Empty;
    }

    private string FormatOnlinePinBadge(LadderGraphNode node, string pinName, string expr)
    {
        if (_plc is null) return string.Empty;
        if (string.IsNullOrWhiteSpace(expr) || expr == "...")
        {
            if (pinName == PlcPinNames.Et && _plc.Runtime.LiveNodeStatusText.TryGetValue(node.Id, out string? et))
                return et;
            return string.Empty;
        }
        if (OperandResolver.TryParseLiteral(expr, out _))
            return string.Empty;
        return _plc.Runtime.FormatLiveValueForAddress(_plc.LoadedProgram, expr);
    }

    private static string FormatInlineGlyph(LadderElementKind kind) => kind switch
    {
        LadderElementKind.ContactNO => "-| |-",
        LadderElementKind.ContactNC => "-|/|-",
        LadderElementKind.EdgePositive => "-|P|-",
        LadderElementKind.EdgeNegative => "-|N|-",
        LadderElementKind.InvertRLO => "-|NOT|-",
        LadderElementKind.CoilOut => "-( )-",
        LadderElementKind.CoilNegate => "-(/)-",
        LadderElementKind.CoilSet => "-(S)-",
        LadderElementKind.CoilReset => "-(R)-",
        LadderElementKind.CoilEdgePositive => "-(P)-",
        LadderElementKind.CoilEdgeNegative => "-(N)-",
        _ => PlcInstructionCatalog.Get(kind)?.Symbol ?? kind.ToString()
    };

    private void UpdateSelectionStatusBar()
    {
        if (_plc is null) return;
        if (_closingBranchSource is not null)
        {
            TxtPlcStatusBar.Text = LocalizationManager.Get("Str.Plc.AvClosingBranchHint");
        }
        else if (_selectedPinTarget is { } pt)
        {
            string sideText = LocalizationManager.Get(pt.Side == LadderPinVisualSide.Left ? "Str.Plc.AvPinSideInput" : "Str.Plc.AvPinSideOutput");
            TxtPlcStatusBar.Text = LocalizationManager.Format("Str.Plc.AvPinSelectedHint", pt.PinName, sideText);
        }
        else if (!string.IsNullOrWhiteSpace(_selectedConnectionId))
        {
            TxtPlcStatusBar.Text = LocalizationManager.Get("Str.Plc.AvWireSelectedHint");
        }
        else if (_selectedGraphNode is { Kind: LadderElementKind.OpenBranchStub })
        {
            TxtPlcStatusBar.Text = LocalizationManager.Get("Str.Plc.AvEmptyStubHint");
        }
        else if (_selectedGraphNode is not null)
        {
            var meta = PlcInstructionCatalog.Get(_selectedGraphNode.Kind);
            string dispSymbol = meta?.IsInlineGlyph == true
                ? FormatInlineGlyph(_selectedGraphNode.Kind)
                : (meta?.Symbol ?? _selectedGraphNode.Kind.ToString());
            TxtPlcStatusBar.Text = LocalizationManager.Format("Str.Plc.AvNodeSelectedHint", dispSymbol, _selectedGraphNode.Operand);
        }
        else
        {
            TxtPlcStatusBar.Text = $"{_plc.DisplayName} — Network {_selectedNetworkIndex + 1}/{_plc.DraftProgram.Networks.Count} • {_plc.DraftProgram.Tags.Count} Tags";
        }
    }

    // =========================================================================
    // MODAL CHỈNH SỬA NODE, ĐỔI LOẠI TIẾP ĐIỂM & TAG PICKER ĐỘNG
    // =========================================================================

    /// <summary>
    /// Mở trực tiếp bảng chọn Tag &amp; tham số cho một nút/chân cụ thể (hỗ trợ kiểm thử giao diện &amp; snapshot).
    /// </summary>
    public void OpenNodePinEditorById(string nodeId, string focusPinKey)
    {
        if (_plc is null) return;
        for (int i = 0; i < _plc.DraftProgram.Networks.Count; i++)
        {
            var node = _plc.DraftProgram.Networks[i].ResolveEffectiveGraph().FindNode(nodeId);
            if (node is not null)
            {
                _selectedNetworkIndex = i;
                ClearGraphSubSelection();
                _selectedGraphNode = node;
                RebuildNetworksUi();
                OpenGraphNodeEditor(node, focusPinKey);
                return;
            }
        }
    }

    private void OpenGraphNodeEditor(LadderGraphNode node, string focusPinKey)
    {
        if (_plc is null) return;
        _editingGraphNode = node;
        _dynamicPinBoxes.Clear();
        DynamicPinEditorsHost.Children.Clear();
        ClearNodeEditError();

        var meta = PlcInstructionCatalog.Get(node.Kind);
        if (meta?.IsInlineGlyph == true)
        {
            TxtNodeEditTitle.FontFamily = AppFonts.JetBrainsMono;
            TxtNodeEditTitle.Text = FormatInlineGlyph(node.Kind);
        }
        else
        {
            TxtNodeEditTitle.FontFamily = AppFonts.Inter;
            TxtNodeEditTitle.Text = meta?.BoxHeader ?? node.Kind.ToString();
        }

        bool isStub = node.Kind == LadderElementKind.OpenBranchStub;
        if (isStub)
        {
            ContactSwitchChipsHost.Children.Clear();
            ContactSwitchRow.IsVisible = false;
            NodeDataTypeRow.IsVisible = false;
            DynamicPinEditorsHost.IsVisible = false;
            TxtActivePinPickerHint.IsVisible = false;
            QuickTagChipsHost.IsVisible = false;
            QuickConstChipsHost.IsVisible = false;
            QuickTagChipsHost.Children.Clear();
            QuickConstChipsHost.Children.Clear();
            NodeEditorOverlay.IsVisible = true;
            return;
        }

        DynamicPinEditorsHost.IsVisible = true;
        TxtActivePinPickerHint.IsVisible = true;
        QuickTagChipsHost.IsVisible = true;
        QuickConstChipsHost.IsVisible = true;

        // 1. Quick in-place contact switcher (-| |-, -|/|-, -|P|-, -|N|-) — ligature-free canonical glyphs
        ContactSwitchChipsHost.Children.Clear();
        bool isSwitchable = LadderGraphEditorService.IsSwitchableContact(node.Kind);
        ContactSwitchRow.IsVisible = isSwitchable;
        if (isSwitchable)
        {
            var contactOptions = new (LadderElementKind Kind, string Label)[]
            {
                (LadderElementKind.ContactNO, "-| |-"),
                (LadderElementKind.ContactNC, "-|/|-"),
                (LadderElementKind.EdgePositive, "-|P|-"),
                (LadderElementKind.EdgeNegative, "-|N|-")
            };
            var swTokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
            foreach (var (cKind, cLbl) in contactOptions)
            {
                bool active = node.Kind == cKind;
                var chip = new Button
                {
                    Content = cLbl,
                    Height = 34,
                    Padding = new Thickness(10, 0),
                    CornerRadius = new CornerRadius(7),
                    FontFamily = AppFonts.JetBrainsMono,
                    FontSize = 12,
                    FontWeight = FontWeight.Bold,
                    Background = ComponentRenderer.CreateSolid(active ? swTokens["AccentPrimaryFillBrush"] : swTokens["ButtonBgBrush"]),
                    Foreground = ComponentRenderer.CreateSolid(active ? "#FFFFFF" : swTokens["TextPrimaryBrush"]),
                    BorderBrush = ComponentRenderer.CreateSolid(active ? swTokens["AccentBlueBrush"] : swTokens["ButtonBorderBrush"]),
                    BorderThickness = new Thickness(1)
                };
                chip.Click += (_, _) =>
                {
                    if (_editingGraphNode is null || _editingGraphNode.Kind == cKind) return;
                    PushUndoSnapshot();
                    LadderGraphEditorService.SwitchContactKind(_editingGraphNode, cKind, _plc.DraftProgram);
                    NotifyModified();
                    OpenGraphNodeEditor(_editingGraphNode, "__OPERAND__");
                    RebuildNetworksUi();
                };
                ContactSwitchChipsHost.Children.Add(chip);
            }
        }

        // 2. DataType selector nếu khối hỗ trợ
        bool hasDt = PlcInstructionCatalog.SupportsDataTypeSelector(node.Kind);
        NodeDataTypeRow.IsVisible = hasDt;
        if (hasDt)
        {
            CboEditDataType.Items.Clear();
            var dts = PlcInstructionCatalog.GetSupportedDataTypesForInstruction(node.Kind);
            foreach (string dt in dts) CboEditDataType.Items.Add(dt);
            string curDt = string.IsNullOrWhiteSpace(node.DataType) ? dts[0] : node.DataType;
            CboEditDataType.SelectedItem = dts.FirstOrDefault(x => x.Equals(curDt, StringComparison.OrdinalIgnoreCase)) ?? dts[0];
        }

        // 3. Trường Operand / Instance DB (nếu có)
        if (!string.IsNullOrWhiteSpace(node.Operand) || meta?.AddrLabel is not null || node.RequiresInstanceDb)
        {
            string lbl = node.RequiresInstanceDb ? "Instance DB:" : $"{meta?.AddrLabel ?? "Address"}:";
            AddDynamicPinRow("__OPERAND__", lbl, node.Operand, "%I0.0, %Q0.0, %M0.0, %DB1");
        }

        // 4. Toàn bộ chân ValueParameter từ PlcPinSchema (PT, ET, PV, CV, IN1, IN2, IN, OUT...)
        foreach (var pin in PlcPinSchema.GetValueParameterPins(node.Kind))
        {
            string hint = pin.Name switch
            {
                PlcPinNames.Pt => "T#3s / %MD12",
                PlcPinNames.Pv => "5 / %MW10",
                _ => $"{pin.DefaultDataType} / Tag (%MW/%MD)"
            };
            AddDynamicPinRow(pin.Name, $"{pin.Name} ({pin.DefaultDataType}):", node.GetPinExpression(pin.Name), hint);
        }

        // Chọn ô đang focus cho Tag Picker và xây dựng Tag Picker chips tương ứng chân đang chọn
        _activePickerPinKey = _dynamicPinBoxes.ContainsKey(focusPinKey)
            ? focusPinKey
            : (_dynamicPinBoxes.Keys.FirstOrDefault() ?? "__OPERAND__");
        HighlightActivePinBox(refreshChips: true);

        NodeEditorOverlay.IsVisible = true;
    }

    private void ClearNodeEditError()
    {
        if (TxtNodeEditError is null) return;
        TxtNodeEditError.Text = string.Empty;
        TxtNodeEditError.IsVisible = false;
    }

    private void ShowNodeEditError(string message, TextBox? failingBox)
    {
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        if (TxtNodeEditError is not null)
        {
            TxtNodeEditError.Text = message;
            TxtNodeEditError.IsVisible = true;
        }
        if (failingBox is not null)
            failingBox.BorderBrush = ComponentRenderer.CreateSolid(tokens["DangerRedBrush"]);
    }

    private void AddDynamicPinRow(string pinKey, string label, string currentValue, string watermark)
    {
        var rowTokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("118,*"), ColumnSpacing = 8 };
        var lbl = new TextBlock
        {
            Text = label,
            FontSize = 11.5,
            Foreground = ComponentRenderer.CreateSolid(rowTokens["TextSecondaryBrush"]),
            VerticalAlignment = VerticalAlignment.Center
        };
        var tb = new TextBox
        {
            Text = currentValue,
            Watermark = watermark,
            FontFamily = AppFonts.JetBrainsMono,
            FontSize = 12
        };
        tb.GotFocus += (_, _) =>
        {
            bool changed = !string.Equals(_activePickerPinKey, pinKey, StringComparison.Ordinal);
            _activePickerPinKey = pinKey;
            HighlightActivePinBox(refreshChips: changed);
        };
        tb.TextChanged += (_, _) =>
        {
            if (TxtNodeEditError is { IsVisible: true })
            {
                ClearNodeEditError();
                HighlightActivePinBox(refreshChips: false);
            }
        };
        Grid.SetColumn(lbl, 0);
        Grid.SetColumn(tb, 1);
        row.Children.Add(lbl);
        row.Children.Add(tb);
        DynamicPinEditorsHost.Children.Add(row);
        _dynamicPinBoxes[pinKey] = tb;
    }

    private void HighlightActivePinBox(bool refreshChips = true)
    {
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        foreach (var (k, tb) in _dynamicPinBoxes)
            tb.BorderBrush = ComponentRenderer.CreateSolid(k == _activePickerPinKey ? tokens["AccentBlueBrush"] : tokens["ButtonBorderBrush"]);

        string dispPin = _activePickerPinKey == "__OPERAND__" ? "Address / DB" : _activePickerPinKey;
        TxtActivePinPickerHint.Text = LocalizationManager.Format("Str.Plc.AvPinPickerHint", dispPin);
        if (refreshChips)
            BuildQuickTagAndConstChips();
    }

    private void BuildQuickTagAndConstChips()
    {
        QuickTagChipsHost.Children.Clear();
        QuickConstChipsHost.Children.Clear();
        if (_plc is null) return;

        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        string chipBg = tokens["ButtonBgBrush"];
        string chipBorder = tokens["ButtonBorderBrush"];

        // Prioritize tags matching the focused pin data type (Time/Numeric for PT/ET/PV/CV/IN/IN1/IN2/OUT/OUT1)
        bool preferTimeOrNumeric = _activePickerPinKey is PlcPinNames.Pt or PlcPinNames.Et
            or PlcPinNames.Pv or PlcPinNames.Cv
            or PlcPinNames.In or PlcPinNames.In1 or PlcPinNames.In2
            or PlcPinNames.Out or PlcPinNames.Out1;
        var orderedTags = _plc.DraftProgram.Tags
            .OrderByDescending(t => preferTimeOrNumeric
                ? (t.DataType is "Time" or "DInt" or "Int" or "Word" or "Real" ? 1 : 0)
                : (t.DataType == "Bool" ? 1 : 0))
            .ToList();

        foreach (var tag in orderedTags)
        {
            string addr = tag.Address;
            string disp = string.IsNullOrWhiteSpace(tag.Name) ? addr : $"\"{tag.Name}\" ({addr})";
            AddChipButton(QuickTagChipsHost, disp, chipBg, tokens["AccentBlueBrush"], chipBorder, () => ApplyQuickPickerValue(addr));
        }
        // R4 (BH-14): Gợi ý trường Global DB tập trung từ Core (EnumerateDbMemberSuggestions)
        string? pinTypeHint = _activePickerPinKey switch
        {
            PlcPinNames.Pt or PlcPinNames.Et => "Time",
            PlcPinNames.Pv or PlcPinNames.Cv or PlcPinNames.In or PlcPinNames.In1 or PlcPinNames.In2 or PlcPinNames.Out or PlcPinNames.Out1 => "Int",
            "__OPERAND__" => null,
            _ => "Bool"
        };
        foreach (var sug in PlcDataBlockEditorService.EnumerateDbMemberSuggestions(_plc.DraftProgram, pinTypeHint))
        {
            string operand = sug.SymbolicOperand;
            AddChipButton(QuickTagChipsHost, $"{operand} ({sug.DataType})", tokens["SubtleSurfaceBrush"], tokens["AccentPlcTealBrush"], tokens["AccentPlcTealBrush"], () => ApplyQuickPickerValue(operand));
        }

        // System & Clock Memory
        foreach (var sys in _plc.DraftProgram.GetSystemAndClockTags())
        {
            string sym = $"\"{sys.Name}\"";
            AddChipButton(QuickTagChipsHost, $"{sys.Name} ({sys.Address})", chipBg, tokens["AccentWarningBrush"], chipBorder, () => ApplyQuickPickerValue(sym));
        }

        // Pin-aware quick constant chips: Time-only for PT, numeric presets otherwise
        string[] constPresets = _activePickerPinKey.Equals(PlcPinNames.Pt, StringComparison.OrdinalIgnoreCase)
            ? ["T#500ms", "T#1s", "T#3s", "T#5s", "T#10s"]
            : ["0", "1", "5", "10", "100", "1000"];
        foreach (string c in constPresets)
        {
            string captured = c;
            AddChipButton(QuickConstChipsHost, captured, tokens["BannerInfoBgBrush"], tokens["BannerInfoFgBrush"], tokens["AccentBlueBrush"], () => ApplyQuickPickerValue(captured));
        }
    }

    private static void AddChipButton(Panel host, string text, string bgHex, string fgHex, string borderHex, Action onClick)
    {
        var chip = new Button
        {
            Content = new TextBlock
            {
                Text = text,
                FontSize = 11,
                FontFamily = AppFonts.JetBrainsMono,
                Foreground = ComponentRenderer.CreateSolid(fgHex),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            },
            Height = 30,
            MaxWidth = 210,
            Margin = new Thickness(0, 0, 5, 5),
            Padding = new Thickness(9, 0),
            CornerRadius = new CornerRadius(6),
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = ComponentRenderer.CreateSolid(bgHex),
            BorderBrush = ComponentRenderer.CreateSolid(borderHex),
            BorderThickness = new Thickness(1)
        };
        chip.Click += (_, _) => onClick();
        host.Children.Add(chip);
    }

    private void ApplyQuickPickerValue(string value)
    {
        if (_dynamicPinBoxes.TryGetValue(_activePickerPinKey, out var tb))
            tb.Text = value;
    }

    private void OnCloseNodeEditClick(object? sender, RoutedEventArgs e)
    {
        NodeEditorOverlay.IsVisible = false;
        _editingGraphNode = null;
    }

    private void OnSaveNodeEditClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null || _editingGraphNode is null) return;

        var n = _editingGraphNode;
        var prog = _plc.DraftProgram;
        int netNum = Math.Clamp(_selectedNetworkIndex, 0, Math.Max(0, prog.Networks.Count - 1)) + 1;
        var pinDefs = PlcPinSchema.GetValueParameterPins(n.Kind);
        ClearNodeEditError();
        HighlightActivePinBox(refreshChips: false);

        bool changed = false;

        string? nextDataType = null;
        if (NodeDataTypeRow.IsVisible && CboEditDataType.SelectedItem is string dt)
        {
            if (!string.Equals(dt, n.DataType, StringComparison.OrdinalIgnoreCase))
            {
                nextDataType = dt;
                changed = true;
            }
        }

        string? nextOperand = null;
        string? nextSymbol = null;
        var pinUpdates = new List<(string PinKey, string RawText)>();

        foreach (var (pinKey, tb) in _dynamicPinBoxes)
        {
            string raw = (tb.Text ?? string.Empty).Trim();
            if (pinKey == "__OPERAND__")
            {
                if (!ValidateEditorOperand(n, raw, prog, out string opErr))
                {
                    ShowNodeEditError(opErr, tb);
                    return;
                }

                string norm = n.Kind is LadderElementKind.Jump or LadderElementKind.JumpNot or LadderElementKind.Label or LadderElementKind.JumpList or LadderElementKind.Switch or LadderElementKind.CallBlock
                    ? raw
                    : PlcAddressHelper.NormalizeAddress(raw);
                var matchTag = prog.Tags.FirstOrDefault(t =>
                    string.Equals(PlcProgramModel.NormalizeAddress(t.Address), norm, StringComparison.OrdinalIgnoreCase));
                string sym = matchTag?.Name ?? n.SymbolName;

                if (!string.Equals(norm, n.Operand, StringComparison.Ordinal) ||
                    !string.Equals(sym, n.SymbolName, StringComparison.Ordinal))
                {
                    nextOperand = norm;
                    nextSymbol = sym;
                    changed = true;
                }
            }
            else
            {
                if (pinKey.Equals(PlcPinNames.Pt, StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(raw))
                    {
                        ShowNodeEditError(LocalizationManager.Get("Str.Plc.ErrMissingOperand"), tb);
                        return;
                    }
                    if (OperandResolver.TryNormalizeTimeShorthand(raw, out string normPt))
                    {
                        raw = normPt;
                        tb.Text = normPt;
                    }
                    if (!PlcProgramCompiler.IsValidTimeOperand(raw, out _, prog))
                    {
                        ShowNodeEditError(LocalizationManager.Format("Str.Plc.ErrInvalidPt", netNum, raw), tb);
                        return;
                    }
                }
                else if (pinKey.Equals(PlcPinNames.Pv, StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(raw) ||
                        !PlcProgramCompiler.IsValidNumericOrAddress(raw, mustBeWritable: false, out _, prog))
                    {
                        ShowNodeEditError(LocalizationManager.Format("Str.Plc.ErrInvalidPv", netNum, raw), tb);
                        return;
                    }
                }
                else
                {
                    var pinDef = pinDefs.FirstOrDefault(p => p.Name.Equals(pinKey, StringComparison.OrdinalIgnoreCase));
                    if (string.IsNullOrWhiteSpace(raw))
                    {
                        if (pinDef is { IsRequired: true })
                        {
                            ShowNodeEditError(LocalizationManager.Get("Str.Plc.ErrMissingOperand"), tb);
                            return;
                        }
                    }
                    else if (!ValidateEditorValuePin(pinKey, pinDef, raw, prog, out string pinErr))
                    {
                        ShowNodeEditError(pinErr, tb);
                        return;
                    }
                }

                string nextExpr = PlcAddressHelper.IsAbsoluteAddress(raw)
                    ? PlcAddressHelper.NormalizeAddress(raw)
                    : raw;
                string curExpr = n.GetPinExpression(pinKey);
                if (!string.Equals(nextExpr, curExpr, StringComparison.Ordinal))
                {
                    pinUpdates.Add((pinKey, raw));
                    changed = true;
                }
            }
        }

        if (!changed)
        {
            NodeEditorOverlay.IsVisible = false;
            _editingGraphNode = null;
            return;
        }

        PushUndoSnapshot();

        if (nextDataType is not null)
            n.DataType = nextDataType;
        if (nextOperand is not null)
            n.Operand = nextOperand;
        if (nextSymbol is not null)
            n.SymbolName = nextSymbol;

        foreach (var (pinKey, raw) in pinUpdates)
            LadderGraphEditorService.SetPinBinding(n, pinKey, raw, prog);

        NodeEditorOverlay.IsVisible = false;
        _editingGraphNode = null;
        NotifyModified();
        RebuildNetworksUi();
        UpdateSelectionStatusBar();
        TxtPlcStatusBar.Text = LocalizationManager.Get("Str.Plc.OnlineOutOfSyncTip");
    }

    private bool ValidateEditorOperand(LadderGraphNode node, string raw, PlcProgramModel prog, out string error)
    {
        error = string.Empty;
        if (node.Kind is LadderElementKind.Jump or LadderElementKind.JumpNot or LadderElementKind.Label
            or LadderElementKind.JumpList or LadderElementKind.Switch or LadderElementKind.CallBlock
            or LadderElementKind.EmptyBox or LadderElementKind.OpenBranchStub or LadderElementKind.BranchJunction)
        {
            return true;
        }

        if (node.RequiresInstanceDb || node.Kind is LadderElementKind.CoilRT or LadderElementKind.CoilPT)
            return PlcProgramCompiler.IsValidDbInstanceAddress(raw, out _, out error, prog);

        if (node.Kind is LadderElementKind.ContactNO or LadderElementKind.ContactNC)
            return PlcProgramCompiler.IsValidBitAddress(raw, allowInputsAndDb: true, out error, prog);

        if (node.Kind is LadderElementKind.EdgePositive or LadderElementKind.EdgeNegative
            or LadderElementKind.CoilEdgePositive or LadderElementKind.CoilEdgeNegative)
        {
            bool allowRo = node.Kind is LadderElementKind.EdgePositive or LadderElementKind.EdgeNegative &&
                           _dynamicPinBoxes.TryGetValue(PlcPinNames.MBit, out var mBox) &&
                           !string.IsNullOrWhiteSpace(mBox.Text);
            return PlcProgramCompiler.IsValidBitAddress(raw, allowInputsAndDb: allowRo, out error, prog);
        }

        if (node.Kind is LadderElementKind.CoilOut or LadderElementKind.CoilNegate or LadderElementKind.CoilSet
            or LadderElementKind.CoilReset or LadderElementKind.PTrig or LadderElementKind.NTrig
            or LadderElementKind.FlipFlopRS or LadderElementKind.FlipFlopSR
            or LadderElementKind.SetBitField or LadderElementKind.ResetBitField)
        {
            return PlcProgramCompiler.IsValidBitAddress(raw, allowInputsAndDb: false, out error, prog);
        }

        if (node.Kind is LadderElementKind.CheckOk or LadderElementKind.CheckNotOk)
            return PlcProgramCompiler.IsValidNumericOrAddress(raw, mustBeWritable: false, out error, prog);

        return true;
    }

    private static bool ValidateEditorValuePin(string pinKey, PlcPinDefinition? pinDef, string raw, PlcProgramModel prog, out string error)
    {
        error = string.Empty;
        if (pinKey is PlcPinNames.AddrLen or PlcPinNames.DirRv or PlcPinNames.Gains or PlcPinNames.LP
            or PlcPinNames.Match or PlcPinNames.Type or PlcPinNames.Db or PlcPinNames.Src1 or PlcPinNames.Src2)
        {
            return true;
        }

        if (pinKey.Equals(PlcPinNames.MBit, StringComparison.OrdinalIgnoreCase))
            return PlcProgramCompiler.IsValidBitAddress(raw, allowInputsAndDb: false, out error, prog);

        if (pinDef is not null)
            return PlcProgramCompiler.IsValidNumericOrAddress(raw, mustBeWritable: pinDef.MustBeWritable, out error, prog);

        return true;
    }

    private void OnDeleteNodeClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null || _editingGraphNode is null) return;
        if (_plc.DraftProgram.Networks.Count == 0) return;

        PushUndoSnapshot();
        var net = _plc.DraftProgram.Networks[Math.Clamp(_selectedNetworkIndex, 0, _plc.DraftProgram.Networks.Count - 1)];
        if (_editingGraphNode.Kind == LadderElementKind.OpenBranchStub)
            LadderGraphEditorService.RemoveEmptyStub(net, _editingGraphNode.Id);
        else
            LadderGraphEditorService.RemoveNode(net, _editingGraphNode.Id);
        if (_selectedGraphNode?.Id == _editingGraphNode.Id)
            ClearGraphSubSelection();

        NodeEditorOverlay.IsVisible = false;
        _editingGraphNode = null;
        NotifyModified();
        RebuildNetworksUi();
        UpdateSelectionStatusBar();
    }

    // =========================================================================
    // QUẢN LÝ BẢNG PLC TAGS
    // =========================================================================

    private void OnAddTagClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null) return;
        PushUndoSnapshot();
        string name = (TxtNewTagName.Text ?? string.Empty).Trim();
        string dt = (CboNewTagType.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Bool";
        string addr = PlcAddressHelper.NormalizeAddress(TxtNewTagAddr.Text);

        if (string.IsNullOrWhiteSpace(addr))
        {
            string? lastAddr = _plc.DraftProgram.Tags
                .LastOrDefault(t => !PlcProgramModel.NormalizeAddress(t.Address).StartsWith("%DB", StringComparison.OrdinalIgnoreCase))
                ?.Address;
            addr = string.IsNullOrWhiteSpace(lastAddr) ? "%M0.0" : PlcAddressHelper.ComputeNextAddress(lastAddr, dt);
        }
        if (string.IsNullOrWhiteSpace(name))
            name = $"TAG_{_plc.DraftProgram.Tags.Count + 1}";

        _plc.DraftProgram.Tags.Add(new PlcTagEntry
        {
            Name = name,
            Address = addr,
            DataType = dt,
            Comment = (TxtNewTagComment.Text ?? string.Empty).Trim()
        });

        TxtNewTagName.Text = string.Empty;
        TxtNewTagAddr.Text = PlcAddressHelper.ComputeNextAddress(addr, dt);
        TxtNewTagComment.Text = string.Empty;

        NotifyModified();
        RebuildTagsUi();
    }

    private void RebuildTagsUi()
    {
        TagsHost.Children.Clear();
        _tagLiveTextBlocks.Clear();
        if (_plc is null) return;
        _tagsTabDirty = false;

        var pal = GetPalette();
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        bool live = _onlineMonitoring && _plc.IsPowered;

        for (int i = 0; i < _plc.DraftProgram.Tags.Count; i++)
        {
            int capturedIdx = i;
            var tag = _plc.DraftProgram.Tags[i];
            string liveVal = live ? _plc.Runtime.FormatLiveValueForAddress(_plc.LoadedProgram, tag.Address) : "-";

            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("150,95,75,100,*,Auto"),
                ColumnSpacing = 8
            };

            row.Children.Add(MakeCell(tag.Name, tokens["TextPrimaryBrush"], FontWeight.Bold, 0));
            row.Children.Add(MakeCell(tag.Address, pal.AddrTeal, FontWeight.SemiBold, 1, mono: true));
            row.Children.Add(MakeCell(tag.DataType, tokens["TextSecondaryBrush"], FontWeight.Normal, 2));
            var liveCell = MakeCell(liveVal, live && liveVal.StartsWith("TRUE") ? tokens["AccentGreenBrush"] : tokens["AccentWarningBrush"], FontWeight.Bold, 3, mono: true);
            _tagLiveTextBlocks[i] = liveCell;
            row.Children.Add(liveCell);
            row.Children.Add(MakeCell(tag.Comment, tokens["TextMutedBrush"], FontWeight.Normal, 4));

            var delBtn = new Button
            {
                Content = AppIcon.FromResource("Icon.Close", size: 14, foreground: Brushes.White),
                Width = 30,
                Height = 30,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(7),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = ComponentRenderer.CreateSolid(tokens["AccentDangerFillBrush"]),
                Foreground = Brushes.White
            };
            delBtn.Click += (_, _) =>
            {
                PushUndoSnapshot();
                _plc.DraftProgram.Tags.RemoveAt(capturedIdx);
                NotifyModified();
                RebuildTagsUi();
            };
            Grid.SetColumn(delBtn, 5);
            row.Children.Add(delBtn);

            TagsHost.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = ComponentRenderer.CreateSolid(pal.CanvasBg),
                BorderBrush = ComponentRenderer.CreateSolid(pal.CanvasBorder),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7),
                Child = row
            });
        }
    }

    private void RefreshTagsLiveValuesInPlace()
    {
        if (_plc is null) return;
        var tags = _plc.DraftProgram.Tags;
        if (_tagLiveTextBlocks.Count != tags.Count)
        {
            RebuildTagsUi();
            return;
        }

        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        bool live = _onlineMonitoring && _plc.IsPowered;
        var greenBrush = ComponentRenderer.CreateSolid(tokens["AccentGreenBrush"]);
        var normalBrush = ComponentRenderer.CreateSolid(tokens["AccentWarningBrush"]);

        for (int i = 0; i < tags.Count; i++)
        {
            if (!_tagLiveTextBlocks.TryGetValue(i, out var tb)) continue;
            string liveVal = live ? _plc.Runtime.FormatLiveValueForAddress(_plc.LoadedProgram, tags[i].Address) : "-";
            if (!string.Equals(tb.Text, liveVal, StringComparison.Ordinal))
                tb.Text = liveVal;
            tb.Foreground = live && liveVal.StartsWith("TRUE", StringComparison.Ordinal) ? greenBrush : normalBrush;
        }
    }

    private static TextBlock MakeCell(string text, string hex, FontWeight weight, int col, bool mono = false)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 11.5,
            FontWeight = weight,
            Foreground = ComponentRenderer.CreateSolid(hex),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        if (mono) tb.FontFamily = AppFonts.JetBrainsMono;
        Grid.SetColumn(tb, col);
        return tb;
    }

    private void BuildIoChips()
    {
        IoDiHost.Children.Clear();
        IoDqHost.Children.Clear();
        _diChips.Clear();
        _dqChips.Clear();

        foreach (string n in PlcControllerComponent.DiNames)
        {
            var c = CreateIoChip(n);
            _diChips.Add(c);
            IoDiHost.Children.Add(c);
        }
        foreach (string n in PlcControllerComponent.DqNames)
        {
            var c = CreateIoChip(n);
            _dqChips.Add(c);
            IoDqHost.Children.Add(c);
        }
    }

    private static Border CreateIoChip(string label)
    {
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        return new Border
        {
            Width = 54,
            Height = 32,
            Margin = new Thickness(3),
            CornerRadius = new CornerRadius(7),
            Background = ComponentRenderer.CreateSolid(tokens["ButtonBgBrush"]),
            BorderBrush = ComponentRenderer.CreateSolid(tokens["ButtonBorderBrush"]),
            BorderThickness = new Thickness(1),
            Child = new TextBlock
            {
                Text = label,
                FontSize = 11,
                FontWeight = FontWeight.Bold,
                FontFamily = AppFonts.JetBrainsMono,
                Foreground = ComponentRenderer.CreateSolid(tokens["TextMutedBrush"]),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
    }

    private static void StyleIoChip(Border chip, bool active, string bgHex, string borderHex, IReadOnlyDictionary<string, string> tokens)
    {
        chip.Background = ComponentRenderer.CreateSolid(active ? bgHex : tokens["ButtonBgBrush"]);
        chip.BorderBrush = ComponentRenderer.CreateSolid(active ? borderHex : tokens["ButtonBorderBrush"]);
        if (chip.Child is TextBlock tb)
            tb.Foreground = ComponentRenderer.CreateSolid(active ? "#FFFFFF" : tokens["TextMutedBrush"]);
    }

    private void RefreshLocalizedTexts()
    {
        TxtBack.Text = LocalizationManager.Get("Str.Plc.AvBack");
        TxtCompile.Text = LocalizationManager.Get("Str.Plc.AvCompile");
        TxtDownload.Text = LocalizationManager.Get("Str.Plc.AvDownload");
        TxtOpenBranch.Text = TextSanitizer.Clean(LocalizationManager.Get("Str.Plc.AvOpenBranch"));
        TxtCloseBranch.Text = LocalizationManager.Get("Str.Plc.AvCloseBranch");
        TxtBlocksBtn.Text = LocalizationManager.Get("Str.Plc.AvBlocksBtn");
        TxtDeleteSel.Text = LocalizationManager.Get("Str.Toolbar.Delete");
        TxtAddTag.Text = LocalizationManager.Get("Str.Plc.AvAddTag");
        TxtDelNode.Text = LocalizationManager.Get("Str.Plc.AvDelNode");
        TxtCancelNode.Text = LocalizationManager.Get("Str.Dialog.Cancel");
        TxtSaveNode.Text = LocalizationManager.Get("Str.Plc.DbSave");
        TxtDiagTitle.Text = LocalizationManager.Get("Str.Plc.AvDiagTitle");
        TxtNewTagName.Watermark = LocalizationManager.Get("Str.Plc.AvTagNameWatermark");
        TxtNewTagComment.Watermark = LocalizationManager.Get("Str.Plc.AvTagCommentWatermark");
        RefreshDbLocalizedTexts();
        ApplyThemeChrome();
        UpdateDownloadPendingVisual();
        UpdateSelectionStatusBar();
        if (_plc is not null && TabLadderPanel.IsVisible)
        {
            RebuildNetworksUi();
        }
        if (_plc is not null && TabTagsPanel.IsVisible)
        {
            RebuildTagsUi();
        }
        else
        {
            _tagsTabDirty = true;
        }
        if (_plc is not null && TabDataBlocksPanel.IsVisible)
        {
            RebuildDataBlocksUi();
            _dataBlocksTabDirty = false;
            _lastBuiltDbNumber = _selectedDbNumber;
            _lastBuiltDbIsInstance = _selectedDbIsInstance;
        }
        else
        {
            _dataBlocksTabDirty = true;
        }
    }
}
