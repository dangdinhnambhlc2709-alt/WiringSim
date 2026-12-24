using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using WiringSim.UI.Dialogs;
using WiringSim.UI.Services;

namespace WiringSim.UI.Controls;

/// <summary>
/// Trình soạn thảo Ladder PLC chuẩn IEC 61131-3:
/// - Phím tắt đầy đủ: Ctrl+Z/Y (60 bước), Ctrl+C/X/V/Delete, mũi tên điều hướng, Enter/F2 Inline Edit + Tab nhảy chân, Esc,
///   Shift+F2 (Insert Network), Shift+F7 (Coil), Shift+F8/F9 (Open/Close branch), F8 (Empty Box + gợi ý lệnh), Alt+Shift+D/N.
/// - Thanh Favorites kéo thả tùy chỉnh + 3 chế độ hiển thị địa chỉ + Menu chuột phải thông minh + Watch Table.
/// </summary>
public partial class PlcLadderEditorControl : UserControl
{
    private const int MaxUndoSteps = 60;
    private const string FavoriteDragFormat = "WiringSim.PlcInstructionKind";

    private PlcControllerComponent? _plc;
    private bool _isInstructionsVisible = true;
    private bool _isSimulating;
    private bool _updatingZoomUi;
    private bool _updatingPropDataType;
    private bool _updatingMemConfigUi;
    private bool _updatingTagRow;

    private int _selectedNetworkIndex = 0;
    private LadderBranch? _selectedBranch;
    private LadderNode? _selectedNode;
    private PlcTagEntry? _selectedTag;
    private PlcWatchEntry? _selectedWatch;
    private PlcAddressDisplayMode _displayMode = PlcAddressDisplayMode.SymbolicAndAbsolute;

    // Undo / Redo Stack (tối thiểu 50 bước — hỗ trợ 60 bước)
    private readonly LinkedList<PlcProgramModel> _undoStack = new();
    private readonly Stack<PlcProgramModel> _redoStack = new();

    // Clipboard nội bộ (hỗ trợ cả phần tử Ladder lẫn nguyên Network)
    private LadderNode? _clipboardNode;
    private LadderNetwork? _clipboardNetwork;

    // Trạng thái Inline Edit (Enter / F2 + Tab nhảy qua các chân)
    private LadderNode? _inlineEditNode;
    private readonly Dictionary<string, FrameworkElement> _renderedNodeVisuals = new();
    private readonly Dictionary<int, Border> _networkCardBorders = new();
    private string? _lastClickKey;
    private long _lastClickTickMs;

    // Danh sách callback cập nhật Online Monitoring tại chỗ (không phá Visual Tree khi đang chạy 10Hz)
    private readonly List<Action<bool>> _liveOnlineUpdaters = new();
    private static readonly DoubleCollection DashedFalseWire = CreateFrozenDashArray();

    private static DoubleCollection CreateFrozenDashArray()
    {
        var dc = new DoubleCollection { 3.0, 2.0 };
        dc.Freeze();
        return dc;
    }

    // Trạng thái Drag-to-Favorites & Drag-to-Ladder từ cây thư viện / thanh Favorites
    private Point _instrDragStart;
    private LadderElementKind? _instrDragKind;

    // Trạng thái Address Picker Popup (bảng PLC Tags)
    private PlcTagEntry? _addrPickerTag;
    private bool _updatingAddrPickerUi;

    // Trạng thái Autocomplete Popup 3 cột (Ladder, Property Bar & Watch Table)
    private LadderNode? _autoTargetNode;
    private PlcWatchEntry? _autoTargetWatch;
    private string _autoTargetField = "Address";
    private PlcTagEntry? _autoExpandedTag;
    private bool _autoExpandedIsSlice;
    private bool _updatingAutoSearch;
    private readonly List<Action> _autoRowActions = new();
    private readonly List<Border> _autoRowBorders = new();
    private int _autoSelectedIndex;
    private Action? _pressedAutoExpandAction;

    // Trì hoãn mở Popup (StaysOpen="False") sang sau khi nhả chuột trái để không bị WPF tự đóng ngay khi MouseLeftButtonUp
    private Action? _pendingPopupOpenAction;
    private UIElement? _pendingPopupHostElement;
    private Window? _pendingPopupHostWindow;
    private MouseButtonEventHandler? _pendingPopupMouseUpHandler;
    private MouseButtonEventHandler? _pendingPopupMouseDownHandler;
    private EventHandler? _pendingPopupDeactivatedHandler;

    // Trạng thái Empty Box [F8] Command Autocomplete Popup
    private LadderNode? _emptyBoxTargetNode;
    private List<PlcInstructionMeta> _emptyBoxMatches = new();
    private int _emptyBoxSelectedIndex;

    // Hỗ trợ tự focus ô Name của dòng mới tạo hoặc dòng <Add new> khi nhấn Enter trong bảng PLC Tags
    private PlcTagEntry? _pendingFocusTag;
    private bool _pendingFocusAddNewRow;

    // Trạng thái Watch Table live updates (cập nhật tại chỗ, không phá focus TextBox)
    private readonly Dictionary<string, TextBlock> _watchLiveTextBlocks = new();
    private readonly Dictionary<string, TextBlock> _watchTypeTextBlocks = new();
    private readonly Dictionary<string, TextBlock> _watchAddrTextBlocks = new();

    public event Action? HideRequested;
    public event Action? ProgramEdited;
    public event Action? PlcHardwareVisualChanged;
    public event Action<string>? StatusMessageChanged;

    public PlcControllerComponent? ActivePlc => _plc;

    public bool ShowEmbeddedHeader
    {
        get => EmbeddedHeaderBar.Visibility == Visibility.Visible;
        set => EmbeddedHeaderBar.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    public PlcLadderEditorControl()
    {
        InitializeComponent();
        BuildInstructionsTree(string.Empty);
        UpdateDisplayModeButtonText();
        UpdatePlcThemeButtonLabel();

        Loaded += OnEditorLoaded;
        Unloaded += OnEditorUnloaded;
        TagAutocompletePopup.Closed += (_, _) => _pressedAutoExpandAction = null;
        if (TagAutocompletePopup.Child is UIElement popupContent)
        {
            popupContent.PreviewMouseLeftButtonUp += (_, _) =>
            {
                if (_pressedAutoExpandAction is { } expandAct)
                {
                    _pressedAutoExpandAction = null;
                    Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
                    {
                        if (TagAutocompletePopup.IsOpen)
                            expandAct();
                    });
                }
            };
        }
        SizeChanged += (_, _) =>
        {
            if (_isInstructionsVisible && InstructionsColumn is not null)
            {
                double targetW = ActualWidth > 100 && ActualWidth < 900 ? 216 : 264;
                if (Math.Abs(InstructionsColumn.Width.Value - targetW) > 1.0)
                    InstructionsColumn.Width = new GridLength(targetW);
            }
        };
    }

    private void OnEditorLoaded(object sender, RoutedEventArgs e)
    {
        LocalizationManager.LanguageChanged -= OnEditorLanguageChanged;
        LocalizationManager.LanguageChanged += OnEditorLanguageChanged;
        ThemeManager.ThemeChanged -= OnEditorThemeChanged;
        ThemeManager.ThemeChanged += OnEditorThemeChanged;
    }

    private void OnEditorUnloaded(object sender, RoutedEventArgs e)
    {
        CancelPendingPopupOpen();
        ClearInPlaceGraphOverlays();
        UpdateCloseBranchEscapeHook();
        LocalizationManager.LanguageChanged -= OnEditorLanguageChanged;
        ThemeManager.ThemeChanged -= OnEditorThemeChanged;
    }

    private void OnEditorLanguageChanged()
    {
        BuildInstructionsTree(TbInstructionSearch?.Text ?? string.Empty);
        UpdateDisplayModeButtonText();
        RenderFavoritesBar();
        RefreshAllViews();
    }

    private void OnEditorThemeChanged() => OnThemeChanged();

    private void OnThemeChanged()
    {
        UpdatePlcThemeButtonLabel();
        RefreshAllViews();
    }

    public void BindPlc(PlcControllerComponent? plc, bool openTagTable = false)
    {
        _plc = plc;
        _activeBlock = null;
        _selectedNetworkIndex = 0;
        _selectedNode = null;
        _selectedBranch = plc?.DraftProgram.Networks.FirstOrDefault()?.MainBranch;
        ClearGraphSubSelection();
        ClearInPlaceGraphOverlays();
        _autoTargetGraphNode = null;
        _emptyBoxTargetGraphNode = null;
        _addrPickerTag = null;
        var firstNet = plc?.DraftProgram.Networks.FirstOrDefault();
        _selectedGraphNode = firstNet is not null ? firstNet.ResolveEffectiveGraph().Nodes.FirstOrDefault() : null;
        _selectedTag = null;
        _selectedWatch = null;
        _selectedForceEntry = null;
        _selectedDbNumber = null;
        _selectedDbIsInstance = false;
        _dbFieldLiveTextBlocks.Clear();
        _lastRenderedDiagCount = -1;
        CancelInlineEdit(rerender: false);
        CloseAllPopups();
        ClearUndoRedo();

        // Giải phóng toàn bộ Visual Tree & danh sách Live Updaters cũ để tránh rò rỉ tham chiếu khi BindPlc(null) hoặc đổi PLC
        NetworksContainer.Children.Clear();
        _liveOnlineUpdaters.Clear();
        _renderedNodeVisuals.Clear();
        _renderedPinVisuals.Clear();
        _networkCardBorders.Clear();
        _graphRailLines.Clear();
        _graphEmptyHintBorders.Clear();
        _graphWireVisuals.Clear();
        _graphInlineVisuals.Clear();
        _graphBoxVisuals.Clear();
        _graphBoolPinDots.Clear();
        _graphParamPinWraps.Clear();
        TagRowsStack.Children.Clear();
        _tagLiveTextBlocks.Clear();
        _sysTagLiveEntries.Clear();
        WatchRowsStack.Children.Clear();
        _watchLiveTextBlocks.Clear();
        _watchTypeTextBlocks.Clear();
        _watchAddrTextBlocks.Clear();
        ForceRowsStack.Children.Clear();
        _forceLiveTextBlocks.Clear();

        if (openTagTable)
            RbTabTags.IsChecked = true;
        else
            RbTabLadder.IsChecked = true;

        DiagnosticsStack.Children.Clear();
        DiagnosticsScroller.Visibility = Visibility.Collapsed;
        TxtCompileSummary.Text = string.Empty;

        RebuildBlockSelectorCombo();
        RenderFavoritesBar();
        RefreshAllViews();
    }

    public void SetSimulationMode(bool isSimulating)
    {
        _isSimulating = isSimulating;
        RefreshOnlineMonitoring();
    }

    public void RefreshOnlineMonitoring()
    {
        if (_plc is null) return;
        UpdateCpuStateBadges();

        if (RbTabLadder.IsChecked == true)
        {
            // Cập nhật màu dây (xanh liền = TRUE, lam nét đứt = FALSE) & giá trị live tại chỗ, không dựng lại Visual Tree
            if (_inlineEditNode is null && !AnyPopupOpen())
                UpdateOnlineOverlayInPlace();
        }
        else if (RbTabTags.IsChecked == true)
        {
            if (!IsKeyboardFocusWithinTagInputs())
                RefreshTagLiveValuesInPlace();
        }
        else if (RbTabDataBlocks.IsChecked == true)
        {
            RefreshDbLiveValuesInPlace();
        }
        else if (RbTabWatch.IsChecked == true)
        {
            RefreshWatchLiveValuesInPlace();
        }
        else if (RbTabForce.IsChecked == true)
        {
            RefreshForceLiveValuesInPlace();
        }
        else if (RbTabDiag.IsChecked == true)
        {
            RenderDiagnosticsBuffer();
        }
    }

    private void UpdateOnlineOverlayInPlace()
    {
        if (_plc is null) return;
        bool isOnline = _isSimulating && _plc.IsPowered && _plc.CpuState == PlcCpuState.Run && !_plc.IsDownloading;
        foreach (var updater in _liveOnlineUpdaters)
            updater(isOnline);
    }

    private bool AnyPopupOpen() =>
        TagAutocompletePopup.IsOpen || AddressPickerPopup.IsOpen || EmptyBoxPopup.IsOpen || PlcMemConfigPopup.IsOpen;

    private void CloseAllPopups()
    {
        CancelPendingPopupOpen();
        _pressedAutoExpandAction = null;
        AddressPickerPopup.IsOpen = false;
        TagAutocompletePopup.IsOpen = false;
        EmptyBoxPopup.IsOpen = false;
        PlcMemConfigPopup.IsOpen = false;
    }

    private void CancelPendingPopupOpen()
    {
        _pendingPopupOpenAction = null;
        if (_pendingPopupHostElement is not null)
        {
            if (_pendingPopupMouseUpHandler is not null)
                _pendingPopupHostElement.RemoveHandler(UIElement.PreviewMouseLeftButtonUpEvent, _pendingPopupMouseUpHandler);
            if (_pendingPopupMouseDownHandler is not null)
                _pendingPopupHostElement.RemoveHandler(UIElement.PreviewMouseLeftButtonDownEvent, _pendingPopupMouseDownHandler);
            _pendingPopupHostElement = null;
        }
        if (_pendingPopupHostWindow is not null && _pendingPopupDeactivatedHandler is not null)
        {
            _pendingPopupHostWindow.Deactivated -= _pendingPopupDeactivatedHandler;
            _pendingPopupHostWindow = null;
        }
        _pendingPopupMouseUpHandler = null;
        _pendingPopupMouseDownHandler = null;
        _pendingPopupDeactivatedHandler = null;
    }

    /// <summary>
    /// Mở Popup (StaysOpen="False") an toàn:
    /// - Nếu gọi từ bàn phím hoặc Button.Click (chuột trái đã nhả) -> mở tức thì.
    /// - Nếu gọi trong sự kiện MouseLeftButtonDown (nhấp đúp / nhấp nhãn trên Canvas) -> chờ nhả chuột trái
    ///   (PreviewMouseLeftButtonUp) rồi mới đặt IsOpen = true để WPF Popup không tự đóng ngay khi nhả chuột.
    /// </summary>
    private void SchedulePopupOpenAfterMouseRelease(Action openAction)
    {
        CancelPendingPopupOpen();

        if (Mouse.LeftButton != MouseButtonState.Pressed)
        {
            openAction();
            return;
        }

        _pendingPopupOpenAction = openAction;
        var hostWindow = Window.GetWindow(this);
        UIElement hostElement = (UIElement?)hostWindow ?? this;
        _pendingPopupHostElement = hostElement;
        _pendingPopupHostWindow = hostWindow;

        _pendingPopupMouseUpHandler = (_, _) =>
        {
            var action = _pendingPopupOpenAction;
            CancelPendingPopupOpen();
            if (action is null) return;

            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (_plc is null || !IsLoaded) return;
                action();
            });
        };

        _pendingPopupMouseDownHandler = (_, _) => CancelPendingPopupOpen();
        _pendingPopupDeactivatedHandler = (_, _) => CancelPendingPopupOpen();

        hostElement.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, _pendingPopupMouseUpHandler, handledEventsToo: true);
        hostElement.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, _pendingPopupMouseDownHandler, handledEventsToo: true);
        if (hostWindow is not null)
            hostWindow.Deactivated += _pendingPopupDeactivatedHandler;
    }

    private bool IsKeyboardFocusWithinTagInputs() =>
        TagTableContainer.Visibility == Visibility.Visible &&
        (TagTableContainer.IsKeyboardFocusWithin || AddressPickerPopup.IsOpen);

    private void RefreshAllViews()
    {
        bool hasPlc = _plc is not null;
        TxtNoPlcPlaceholder.Visibility = hasPlc ? Visibility.Collapsed : Visibility.Visible;
        LadderWorkspaceGrid.Visibility = hasPlc && RbTabLadder.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        TagTableContainer.Visibility = hasPlc && RbTabTags.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        DataBlockTableContainer.Visibility = hasPlc && RbTabDataBlocks.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        WatchTableContainer.Visibility = hasPlc && RbTabWatch.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ForceTableContainer.Visibility = hasPlc && RbTabForce.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        DiagnosticsContainer.Visibility = hasPlc && RbTabDiag.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PropertyEditBar.Visibility = hasPlc && RbTabLadder.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        FavoritesToolbarBorder.Visibility = hasPlc && RbTabLadder.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        TxtPlcHeader.Text = hasPlc
            ? $"{_plc!.DisplayName} — {LocalizationManager.Get("Str.Plc.TabLadder")}"
            : LocalizationManager.Get("Str.Plc.EditorTitle");

        UpdateCpuStateBadges();
        UpdateUndoRedoButtons();
        if (!hasPlc) return;

        if (RbTabLadder.IsChecked == true)
        {
            RebuildBlockSelectorCombo();
            RenderNetworks();
            UpdatePropertyBarForSelectedNode();
        }
        else if (RbTabTags.IsChecked == true)
        {
            RenderTagTable();
        }
        else if (RbTabDataBlocks.IsChecked == true)
        {
            RenderDataBlockTab();
        }
        else if (RbTabWatch.IsChecked == true)
        {
            RenderWatchTable();
        }
        else if (RbTabForce.IsChecked == true)
        {
            RenderForceTable();
        }
        else if (RbTabDiag.IsChecked == true)
        {
            RenderDiagnosticsBuffer(forceRebuild: true);
        }
    }

    private void UpdateCpuStateBadges()
    {
        if (_plc is null)
        {
            CpuStatePill.Visibility = Visibility.Collapsed;
            OnlinePill.Visibility = Visibility.Collapsed;
            ForcePill.Visibility = Visibility.Collapsed;
            return;
        }

        CpuStatePill.Visibility = Visibility.Visible;
        if (_plc.IsDownloading)
        {
            TxtCpuState.Text = "LOADING";
            CpuStatePill.SetResourceReference(Border.BackgroundProperty, "AccentWarningFillBrush");
        }
        else if (_plc.HasOutputShortFault || _plc.HasCompileError || _plc.CpuState == PlcCpuState.Error)
        {
            TxtCpuState.Text = "ERROR";
            CpuStatePill.SetResourceReference(Border.BackgroundProperty, "AccentDangerFillBrush");
        }
        else if (_plc.CpuState == PlcCpuState.Run)
        {
            TxtCpuState.Text = "RUN";
            CpuStatePill.SetResourceReference(Border.BackgroundProperty, "AccentSuccessFillBrush");
        }
        else
        {
            TxtCpuState.Text = "STOP";
            CpuStatePill.SetResourceReference(Border.BackgroundProperty, "AccentWarningFillBrush");
        }

        ForcePill.Visibility = _plc.Runtime.HasActiveForces ? Visibility.Visible : Visibility.Collapsed;

        bool isOnline = _isSimulating && _plc.IsPowered && _plc.CpuState == PlcCpuState.Run && !_plc.IsDownloading;
        OnlinePill.Visibility = isOnline ? Visibility.Visible : Visibility.Collapsed;
        if (isOnline)
        {
            if (_plc.HasPendingDownload)
            {
                OnlinePill.SetResourceReference(Border.BackgroundProperty, "AccentWarningFillBrush");
                OnlinePill.SetResourceReference(Border.BorderBrushProperty, "AccentWarningBrush");
                TxtOnlinePill.Text = LocalizationManager.Get("Str.Plc.OnlineOutOfSync");
                TxtOnlinePill.Foreground = Brushes.White;
                OnlinePill.ToolTip = LocalizationManager.Get("Str.Plc.OnlineOutOfSyncTip");
            }
            else
            {
                OnlinePill.SetResourceReference(Border.BackgroundProperty, "AccentSuccessFillBrush");
                OnlinePill.SetResourceReference(Border.BorderBrushProperty, "AccentGreenBrush");
                TxtOnlinePill.Text = "● ONLINE";
                TxtOnlinePill.Foreground = Brushes.White;
                OnlinePill.ToolTip = null;
            }
        }
    }

    // =========================================================================
    // 0. UNDO / REDO (60 BƯỚC) & CLIPBOARD (CUT / COPY / PASTE)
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

    private void ClearUndoRedo()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        UpdateUndoRedoButtons();
    }

    private void UpdateUndoRedoButtons()
    {
        if (BtnUndo is not null) BtnUndo.IsEnabled = _undoStack.Count > 0;
        if (BtnRedo is not null) BtnRedo.IsEnabled = _redoStack.Count > 0;
    }

    private void PerformUndo()
    {
        if (_plc is null || _undoStack.Count == 0) return;
        CancelInlineEdit(rerender: false);
        _redoStack.Push(_plc.DraftProgram.Clone());
        _plc.DraftProgram = _undoStack.Last!.Value;
        _undoStack.RemoveLast();
        ResyncSelectionAfterModelReplace();
        NotifyProgramChanged();
        RenderFavoritesBar();
        RefreshAllViews();
        StatusMessageChanged?.Invoke(LocalizationManager.Get("Str.Status.Undone"));
    }

    private void PerformRedo()
    {
        if (_plc is null || _redoStack.Count == 0) return;
        CancelInlineEdit(rerender: false);
        _undoStack.AddLast(_plc.DraftProgram.Clone());
        _plc.DraftProgram = _redoStack.Pop();
        ResyncSelectionAfterModelReplace();
        NotifyProgramChanged();
        RenderFavoritesBar();
        RefreshAllViews();
        StatusMessageChanged?.Invoke(LocalizationManager.Get("Str.Status.Redone"));
    }

    private void ResyncSelectionAfterModelReplace()
    {
        if (_plc is null) return;
        RebuildBlockSelectorCombo();
        var nets = GetActiveNetworks();
        if (nets.Count == 0)
        {
            _selectedNetworkIndex = 0;
            _selectedBranch = null;
            _selectedNode = null;
            ClearGraphSubSelection();
            ClearInPlaceGraphOverlays();
            return;
        }
        _selectedNetworkIndex = Math.Clamp(_selectedNetworkIndex, 0, nets.Count - 1);
        _selectedBranch = nets[_selectedNetworkIndex].MainBranch;
        _selectedNode = _selectedBranch.Nodes.FirstOrDefault();
        ClearGraphSubSelection();
        ClearInPlaceGraphOverlays();
        _selectedGraphNode = nets[_selectedNetworkIndex].ResolveEffectiveGraph().Nodes.FirstOrDefault();
    }

    private void OnUndoClick(object sender, RoutedEventArgs e) => PerformUndo();
    private void OnRedoClick(object sender, RoutedEventArgs e) => PerformRedo();

    private void CopySelection()
    {
        if (_plc is null) return;
        var nets = GetActiveNetworks();
        if (_selectedGraphNode is not null && _selectedGraphNode.Kind != LadderElementKind.BranchJunction)
        {
            _clipboardGraphNode = _selectedGraphNode.Clone(regenerateIds: true);
            _clipboardNode = null;
            _clipboardNetwork = null;
            StatusMessageChanged?.Invoke(LocalizationManager.Get("Str.Plc.StatusCopiedNode"));
        }
        else if (_selectedNode is not null)
        {
            _clipboardNode = _selectedNode.Clone(regenerateIds: true);
            _clipboardGraphNode = null;
            _clipboardNetwork = null;
            StatusMessageChanged?.Invoke(LocalizationManager.Get("Str.Plc.StatusCopiedNode"));
        }
        else if (_selectedNetworkIndex >= 0 && _selectedNetworkIndex < nets.Count)
        {
            _clipboardNetwork = nets[_selectedNetworkIndex].Clone(regenerateIds: true);
            _clipboardGraphNode = null;
            _clipboardNode = null;
            StatusMessageChanged?.Invoke(LocalizationManager.Get("Str.Plc.StatusCopiedNet"));
        }
    }

    private void CutSelection()
    {
        if (_plc is null) return;
        CopySelection();
        DeleteSelection();
    }

    private void PasteSelection()
    {
        if (_plc is null) return;
        if (_clipboardGraphNode is not null)
        {
            PushUndoSnapshot();
            var nets = GetActiveNetworks();
            if (nets.Count == 0)
            {
                nets.Add(new LadderNetwork { Title = "Network 1" });
                _selectedNetworkIndex = 0;
            }
            _selectedNetworkIndex = Math.Clamp(_selectedNetworkIndex, 0, nets.Count - 1);
            var net = nets[_selectedNetworkIndex];
            var graph = LadderGraphEditorService.EnsureEditableGraph(net);
            var pasted = _clipboardGraphNode.Clone(regenerateIds: true);

            // Tạo node mới qua EditorService rồi sao chép thuộc tính/binding từ clipboard
            if (pasted.RequiresInstanceDb)
            {
                int dbNum = _plc.DraftProgram.AllocateNextDbNumber();
                pasted.Operand = $"%DB{dbNum}";
                pasted.SymbolName = $"DB_{dbNum}";
            }

            bool validAnchor = _selectedGraphNode is not null && graph.FindNode(_selectedGraphNode.Id) is not null;
            string fromId = validAnchor ? _selectedGraphNode!.Id : LadderNetworkGraph.PowerRailNodeId;
            string fromPin = validAnchor
                ? PlcPinSchema.GetPrimaryFlowOutputPin(_selectedGraphNode!.Kind)
                : PlcPinNames.Out;
            graph.Nodes.Add(pasted);
            graph.AddConnection(fromId, fromPin, pasted.Id, PlcPinSchema.GetPrimaryFlowInputPin(pasted.Kind));
            graph.IncrementStructureVersion();

            ClearGraphSubSelection();
            ClearInPlaceGraphOverlays();
            _selectedGraphNode = pasted;
            NotifyProgramChanged();
            RenderNetworks();
            UpdatePropertyBarForSelectedNode();
            StatusMessageChanged?.Invoke(LocalizationManager.Get("Str.Plc.StatusPasted"));
            return;
        }
        if (_clipboardNode is not null)
        {
            PushUndoSnapshot();
            var nets = GetActiveNetworks();
            if (nets.Count == 0)
            {
                nets.Add(new LadderNetwork { Title = "Network 1" });
                _selectedNetworkIndex = 0;
            }
            _selectedNetworkIndex = Math.Clamp(_selectedNetworkIndex, 0, nets.Count - 1);
            var branch = _selectedBranch ?? nets[_selectedNetworkIndex].MainBranch;
            var pasted = _clipboardNode.Clone(regenerateIds: true);

            int idx = _selectedNode is not null ? branch.Nodes.IndexOf(_selectedNode) + 1 : branch.Nodes.Count;
            if (idx <= 0 || idx > branch.Nodes.Count) idx = branch.Nodes.Count;
            branch.Nodes.Insert(idx, pasted);
            _selectedBranch = branch;
            _selectedNode = pasted;

            NotifyProgramChanged();
            RenderNetworks();
            UpdatePropertyBarForSelectedNode();
            StatusMessageChanged?.Invoke(LocalizationManager.Get("Str.Plc.StatusPasted"));
        }
        else if (_clipboardNetwork is not null)
        {
            PushUndoSnapshot();
            var nets = GetActiveNetworks();
            var pastedNet = _clipboardNetwork.Clone(regenerateIds: true);
            int insertIdx = Math.Clamp(_selectedNetworkIndex + 1, 0, nets.Count);
            nets.Insert(insertIdx, pastedNet);
            _selectedNetworkIndex = insertIdx;
            _selectedBranch = pastedNet.MainBranch;
            _selectedNode = null;
            NotifyProgramChanged();
            RenderNetworks();
            UpdatePropertyBarForSelectedNode();
            StatusMessageChanged?.Invoke(LocalizationManager.Get("Str.Plc.StatusPasted"));
        }
    }

    private void DeleteSelection()
    {
        DeleteSelectionGraph();
    }

    private void DeleteSelectionLegacy()
    {
        if (_plc is null) return;
        var nets = GetActiveNetworks();
        if (_selectedNode is not null && _selectedBranch is not null)
        {
            PushUndoSnapshot();
            int idx = _selectedBranch.Nodes.IndexOf(_selectedNode);
            _selectedBranch.Nodes.Remove(_selectedNode);

            // Nếu xóa phần tử trong nhánh song song khiến nhánh con trống, dọn nhánh nếu còn < 2 nhánh
            if (nets.Count > 0)
            {
                var net = nets[Math.Clamp(_selectedNetworkIndex, 0, nets.Count - 1)];
                CleanupCollapsedParallelBlocks(net.MainBranch);
            }

            _selectedNode = idx >= 0 && _selectedBranch.Nodes.Count > 0
                ? _selectedBranch.Nodes[Math.Min(idx, _selectedBranch.Nodes.Count - 1)]
                : null;
            NotifyProgramChanged();
            RenderNetworks();
            UpdatePropertyBarForSelectedNode();
        }
        else if (_selectedNetworkIndex >= 0 && _selectedNetworkIndex < nets.Count)
        {
            PushUndoSnapshot();
            nets.RemoveAt(_selectedNetworkIndex);
            _selectedNetworkIndex = Math.Max(0, Math.Min(_selectedNetworkIndex, nets.Count - 1));
            _selectedBranch = nets.ElementAtOrDefault(_selectedNetworkIndex)?.MainBranch;
            _selectedNode = null;
            NotifyProgramChanged();
            RenderNetworks();
            UpdatePropertyBarForSelectedNode();
        }
    }

    private static void CleanupCollapsedParallelBlocks(LadderBranch branch)
    {
        for (int i = branch.Nodes.Count - 1; i >= 0; i--)
        {
            var n = branch.Nodes[i];
            if (n.Kind != LadderElementKind.ParallelBlock || n.Branches is null) continue;
            foreach (var sub in n.Branches) CleanupCollapsedParallelBlocks(sub);
            if (n.Branches.All(b => b.Nodes.Count == 0))
            {
                branch.Nodes.RemoveAt(i);
            }
        }
    }

    // =========================================================================
    // 1. FAVORITES TOOLBAR (KÉO THẢ GHIM / BỎ GHIM) & 3 CHẾ ĐỘ HIỂN THỊ ĐỊA CHỈ
    // =========================================================================

    private List<LadderElementKind> GetActiveFavorites()
    {
        if (_plc is null)
            return new List<LadderElementKind>(PlcInstructionCatalog.DefaultFavoriteInstructions);

        if (_plc.DraftProgram.FavoriteInstructions is null || _plc.DraftProgram.FavoriteInstructions.Count == 0)
            _plc.DraftProgram.FavoriteInstructions = new List<LadderElementKind>(PlcInstructionCatalog.DefaultFavoriteInstructions);

        return _plc.DraftProgram.FavoriteInstructions;
    }

    private void RenderFavoritesBar()
    {
        if (FavoritesItemsPanel is null) return;
        FavoritesItemsPanel.Children.Clear();

        var favs = GetActiveFavorites();
        foreach (var kind in favs)
        {
            var meta = PlcInstructionCatalog.Get(kind);
            if (meta is null) continue;

            var capturedKind = kind;
            string shortcutBadge = kind switch
            {
                LadderElementKind.ContactNO => " [Shift+F2]  (Đổi nhanh: Space / Ctrl+T)",
                LadderElementKind.ContactNC => " [Shift+F3]  (Đổi nhanh: Space / Ctrl+T)",
                LadderElementKind.EdgePositive or LadderElementKind.EdgeNegative => " (Đổi nhanh: Space / Ctrl+T)",
                LadderElementKind.CoilOut => " [F7 / Shift+F7]",
                LadderElementKind.EmptyBox => " [Shift+F5]",
                _ => string.Empty
            };
            var btn = new Button
            {
                Content = meta.Symbol,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10.6,
                FontWeight = FontWeights.Bold,
                Foreground = CreateBrush(meta.AccentHex),
                Padding = new Thickness(7, 3, 7, 3),
                Margin = new Thickness(0, 0, 4, 0),
                ToolTip = $"{meta.Symbol}{shortcutBadge} — {PlcInstructionCatalog.GetDescription(meta)}\n({LocalizationManager.Get("Str.Plc.FavRightClickUnpin")})"
            };
            btn.SetResourceReference(StyleProperty, "ToolbarButtonStyle");
            btn.Click += (_, _) => InsertInstruction(capturedKind);
            btn.PreviewMouseLeftButtonDown += (_, e) =>
            {
                _instrDragStart = e.GetPosition(null);
                _instrDragKind = capturedKind;
            };
            btn.PreviewMouseMove += (_, e) =>
            {
                if (e.LeftButton == MouseButtonState.Pressed && _instrDragKind == capturedKind)
                {
                    Vector diff = _instrDragStart - e.GetPosition(null);
                    if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                        Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
                    {
                        _instrDragKind = null;
                        DragDrop.DoDragDrop(btn, new DataObject(FavoriteDragFormat, capturedKind), DragDropEffects.Copy);
                    }
                }
            };

            var cm = new ContextMenu();
            var unpinItem = new MenuItem { Header = LocalizationManager.Format("Str.Plc.FavUnpin", meta.Symbol) };
            unpinItem.Click += (_, _) =>
            {
                var list = GetActiveFavorites();
                list.Remove(capturedKind);
                NotifyProgramChanged();
                RenderFavoritesBar();
            };
            var resetItem = new MenuItem { Header = LocalizationManager.Get("Str.Plc.FavResetDefault") };
            resetItem.Click += (_, _) =>
            {
                if (_plc is not null)
                    _plc.DraftProgram.FavoriteInstructions = new List<LadderElementKind>(PlcInstructionCatalog.DefaultFavoriteInstructions);
                NotifyProgramChanged();
                RenderFavoritesBar();
            };
            cm.Items.Add(unpinItem);
            cm.Items.Add(new Separator());
            cm.Items.Add(resetItem);
            btn.ContextMenu = cm;

            FavoritesItemsPanel.Children.Add(btn);
        }
    }

    private void OnFavoritesDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(FavoriteDragFormat))
        {
            e.Effects = DragDropEffects.Copy;
            FavoritesToolbarBorder.SetResourceReference(Border.BorderBrushProperty, "AccentBlueBrush");
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void OnFavoritesDrop(object sender, DragEventArgs e)
    {
        FavoritesToolbarBorder.SetResourceReference(Border.BorderBrushProperty, "BorderSubtleBrush");
        if (e.Data.GetDataPresent(FavoriteDragFormat) && e.Data.GetData(FavoriteDragFormat) is LadderElementKind kind)
        {
            var favs = GetActiveFavorites();
            if (!favs.Contains(kind))
            {
                favs.Add(kind);
                NotifyProgramChanged();
                RenderFavoritesBar();
                var meta = PlcInstructionCatalog.Get(kind);
                StatusMessageChanged?.Invoke(LocalizationManager.Format("Str.Plc.FavPinnedMsg", meta?.Symbol ?? kind.ToString()));
            }
        }
        e.Handled = true;
    }

    private void OnCycleDisplayModeClick(object sender, RoutedEventArgs e)
    {
        _displayMode = _displayMode switch
        {
            PlcAddressDisplayMode.SymbolicAndAbsolute => PlcAddressDisplayMode.SymbolicOnly,
            PlcAddressDisplayMode.SymbolicOnly => PlcAddressDisplayMode.AbsoluteOnly,
            _ => PlcAddressDisplayMode.SymbolicAndAbsolute
        };
        UpdateDisplayModeButtonText();
        RenderNetworks();
    }

    private void UpdateDisplayModeButtonText()
    {
        if (BtnDisplayMode is null) return;
        string activeMode = _displayMode switch
        {
            PlcAddressDisplayMode.SymbolicOnly => LocalizationManager.Get("Str.Plc.DispModeSym"),
            PlcAddressDisplayMode.AbsoluteOnly => LocalizationManager.Get("Str.Plc.DispModeAbs"),
            _ => LocalizationManager.Get("Str.Plc.DispModeBoth")
        };
        BtnDisplayMode.ToolTip = $"{activeMode} — {LocalizationManager.Get("Str.Plc.DisplayModeTip")}";
    }

    // =========================================================================
    // 2. CÂY THƯ VIỆN 10 NHÓM LỆNH PLC (CLICK CHÈN + KÉO THẢ VÀO FAVORITES)
    // =========================================================================

    private void OnInstructionSearchChanged(object sender, TextChangedEventArgs e)
    {
        string q = TbInstructionSearch.Text ?? string.Empty;
        TxtSearchPlaceholder.Visibility = string.IsNullOrEmpty(q) ? Visibility.Visible : Visibility.Collapsed;
        BtnClearSearch.Visibility = string.IsNullOrEmpty(q) ? Visibility.Collapsed : Visibility.Visible;
        BuildInstructionsTree(q);
    }

    private void OnClearSearchClick(object sender, RoutedEventArgs e)
    {
        TbInstructionSearch.Text = string.Empty;
        TbInstructionSearch.Focus();
    }

    private void BuildInstructionsTree(string searchFilter)
    {
        InstructionsStack.Children.Clear();
        string q = searchFilter.Trim();
        bool isFiltering = !string.IsNullOrEmpty(q);

        foreach (var (grpIdx, titleKey, accentHex) in PlcInstructionCatalog.Groups)
        {
            var itemsInGroup = PlcInstructionCatalog.All
                .Where(m => m.GroupIndex == grpIdx)
                .Where(m => !isFiltering ||
                            m.Symbol.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                            m.BoxHeader.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                            PlcInstructionCatalog.GetDescription(m).Contains(q, StringComparison.OrdinalIgnoreCase) ||
                            (m.SubGroupName is not null && m.SubGroupName.Contains(q, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            if (itemsInGroup.Count == 0) continue;

            var panel = new StackPanel { Margin = new Thickness(2, 2, 0, 4) };
            string? currentSub = null;

            foreach (var meta in itemsInGroup)
            {
                if (meta.SubGroupName != currentSub && !string.IsNullOrEmpty(meta.SubGroupName))
                {
                    currentSub = meta.SubGroupName;
                    panel.Children.Add(new TextBlock
                    {
                        Text = $"▸ {currentSub}",
                        FontSize = 9.8,
                        FontWeight = FontWeights.Bold,
                        Foreground = CreateBrush(accentHex),
                        Margin = new Thickness(4, 5, 2, 2)
                    });
                }

                panel.Children.Add(CreateInstructionRowButton(meta));
            }

            var exp = new Expander
            {
                Header = new TextBlock
                {
                    Text = LocalizationManager.Get(titleKey),
                    FontSize = 10.6,
                    FontWeight = FontWeights.Bold,
                    TextTrimming = TextTrimming.CharacterEllipsis
                },
                IsExpanded = isFiltering || grpIdx <= 2,
                Margin = new Thickness(0, 1, 0, 3),
                Content = panel
            };
            exp.SetResourceReference(ForegroundProperty, "TextPrimaryBrush");
            InstructionsStack.Children.Add(exp);
        }
    }

    private Button CreateInstructionRowButton(PlcInstructionMeta meta)
    {
        string desc = PlcInstructionCatalog.GetDescription(meta);

        var rowGrid = new Grid();
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var symTb = new TextBlock
        {
            Text = meta.Symbol,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 10.4,
            FontWeight = FontWeights.Bold,
            Foreground = CreateBrush(meta.AccentHex),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(symTb, 0);

        var descTb = new TextBlock
        {
            Text = desc,
            FontSize = 9.8,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(4, 0, 0, 0)
        };
        descTb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        Grid.SetColumn(descTb, 1);

        rowGrid.Children.Add(symTb);
        rowGrid.Children.Add(descTb);

        var btn = new Button
        {
            Content = rowGrid,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(5, 3.5, 5, 3.5),
            Margin = new Thickness(0, 0, 0, 2.5),
            ToolTip = $"{meta.Symbol} — {desc}\n({LocalizationManager.Get("Str.Plc.DragToFavTip")})"
        };
        btn.SetResourceReference(StyleProperty, "ToolbarButtonStyle");
        btn.Click += (_, _) => InsertInstruction(meta.Kind);

        btn.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _instrDragStart = e.GetPosition(null);
            _instrDragKind = meta.Kind;
        };
        btn.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed && _instrDragKind == meta.Kind)
            {
                Vector diff = _instrDragStart - e.GetPosition(null);
                if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                    Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
                {
                    _instrDragKind = null;
                    var data = new DataObject(FavoriteDragFormat, meta.Kind);
                    DragDrop.DoDragDrop(btn, data, DragDropEffects.Copy);
                }
            }
        };

        return btn;
    }

    private void InsertInstruction(LadderElementKind kind)
    {
        InsertInstructionGraph(kind);
    }

    private void InsertInstructionLegacy(LadderElementKind kind)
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
        var targetNet = nets[_selectedNetworkIndex];
        var branch = _selectedBranch ?? targetNet.MainBranch;

        var node = PlcInstructionCatalog.CreateDefaultNode(kind, prog, allocateDbTag: false);

        if (node.RequiresCallOptions)
            PromptCallOptionsForNode(node, isNewInsert: true);

        int insertIdx = _selectedNode is not null ? branch.Nodes.IndexOf(_selectedNode) + 1 : branch.Nodes.Count;
        if (insertIdx <= 0 || insertIdx > branch.Nodes.Count)
            insertIdx = branch.Nodes.Count;

        branch.Nodes.Insert(insertIdx, node);
        _selectedBranch = branch;
        _selectedNode = node;

        NotifyProgramChanged();
        RenderNetworks();
        UpdatePropertyBarForSelectedNode();

        if (kind == LadderElementKind.EmptyBox)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                if (_renderedNodeVisuals.TryGetValue(node.Id, out var vis))
                    OpenEmptyBoxPopup(vis, node);
                else
                    OpenEmptyBoxPopup(BtnEmptyBox, node);
            });
        }
    }

    private bool PromptCallOptionsForNode(LadderNode node, bool isNewInsert, bool pushUndoOnSuccess = false)
    {
        if (_plc is null) return false;
        var prog = _plc.DraftProgram;
        bool isTrig = node.Kind is LadderElementKind.RTrig or LadderElementKind.FTrig;
        bool isTimer = node.IsTimer || node.IsTimerCoil;
        var meta = PlcInstructionCatalog.Get(node.Kind);
        string instrName = meta?.BoxHeader ?? node.Kind.ToString();

        int autoNum = (!isNewInsert && TryExtractDbNumber(node.Address, out int existingLegacyDb))
            ? existingLegacyDb
            : prog.AllocateNextDbNumber();
        string suggestedName = !isNewInsert && !string.IsNullOrWhiteSpace(node.SymbolName)
            ? PlcAddressHelper.StripQuotes(node.SymbolName)
            : node.Kind switch
            {
                LadderElementKind.CtrlPwm => $"CTRL_PWM_DB_{autoNum}",
                LadderElementKind.CtrlHsc => $"CTRL_HSC_DB_{autoNum}",
                LadderElementKind.PidCompact => $"PID_Compact_{autoNum}",
                LadderElementKind.ModbusCommLoad => $"Modbus_Comm_Load_DB_{autoNum}",
                LadderElementKind.ModbusMaster => $"Modbus_Master_DB_{autoNum}",
                LadderElementKind.ModbusTcpClient => $"MB_CLIENT_DB_{autoNum}",
                _ => prog.SuggestNextDbName(isTimer, isTrig)
            };

        var dlg = new PlcCallOptionsDialog(instrName, suggestedName, autoNum);
        var owner = Window.GetWindow(this);
        if (owner is { IsVisible: true })
            dlg.Owner = owner;

        if (dlg.ShowDialog() == true)
        {
            if (pushUndoOnSuccess)
                PushUndoSnapshot();

            string oldName = PlcAddressHelper.StripQuotes(node.SymbolName);
            string dbAddr = $"%DB{dlg.SelectedDbNumber}";
            string dbName = dlg.SelectedDbName;
            node.Address = dbAddr;
            node.SymbolName = dbName;
            string dbType = node.Kind switch
            {
                LadderElementKind.CtrlPwm => "IEC_PWM",
                LadderElementKind.CtrlHsc => "IEC_HSC",
                LadderElementKind.PidCompact => "PID_Compact",
                LadderElementKind.ModbusCommLoad => "Modbus_Comm_Load",
                LadderElementKind.ModbusMaster => "Modbus_Master",
                LadderElementKind.ModbusTcpClient => "MB_CLIENT",
                _ => isTrig ? "IEC_Trig" : (isTimer ? "IEC_Timer" : "IEC_Counter")
            };
            prog.EnsureTagExists(dbAddr, dbName, dbType, overwriteDataType: true);
            if (!isNewInsert && !string.IsNullOrWhiteSpace(oldName) && !oldName.Equals(dbName, StringComparison.OrdinalIgnoreCase))
                prog.RenameTagEverywhere(oldName, dbName);
            return true;
        }

        if (isNewInsert)
        {
            node.Address = "<???>";
            node.SymbolName = string.Empty;
        }
        return false;
    }

    // =========================================================================
    // 3. HỆ THỐNG PHÍM TẮT & ĐIỀU HƯỚNG BÀN PHÍM THÔNG MINH
    // =========================================================================

    private void OnEditorPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_plc is null) return;

        // Esc luôn hủy kéo đóng nhánh, đóng popup, hủy chế độ đóng nhánh, đóng in-place overlay hoặc hủy Inline Edit
        if (e.Key == Key.Escape)
        {
            if (_dragCloseSession is not null)
            {
                CancelDragCloseSession();
                e.Handled = true;
                return;
            }
            if (_inPlaceSwitcherNodeId is not null || _inPlaceParamEditorTarget is not null)
            {
                _inPlaceSwitcherNodeId = null;
                _inPlaceParamEditorTarget = null;
                RenderNetworks();
                e.Handled = true;
                return;
            }
            if (_closingBranchSource is not null)
            {
                _closingBranchSource = null;
                RenderNetworks();
                e.Handled = true;
                return;
            }
            if (AnyPopupOpen())
            {
                CloseAllPopups();
                e.Handled = true;
                return;
            }
            if (_inlineEditNode is not null)
            {
                CancelInlineEdit(rerender: true);
                Focus();
                e.Handled = true;
                return;
            }
        }

        if (AnyPopupOpen()) return;

        bool focusInTextBox = Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase or ComboBox;

        // Undo / Redo (hoạt động cả trên Ladder & PLC Tags khi không gõ trong TextBox)
        if (!focusInTextBox && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (e.Key == Key.Z) { PerformUndo(); e.Handled = true; return; }
            if (e.Key == Key.Y) { PerformRedo(); e.Handled = true; return; }
        }

        if (RbTabLadder.IsChecked != true) return;
        if (focusInTextBox) return;

        // Cut / Copy / Paste / Add Network / Cycle Contact
        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (e.Key == Key.C) { CopySelection(); e.Handled = true; return; }
            if (e.Key == Key.X) { CutSelection(); e.Handled = true; return; }
            if (e.Key == Key.V) { PasteSelection(); e.Handled = true; return; }
            if (e.Key == Key.R) { InsertNetworkBelowCurrent(); e.Handled = true; return; }
            if (e.Key == Key.T) { CycleSelectedContactKindGraph(); e.Handled = true; return; }
        }

        // Alt + Shift + D (Define tag) | Alt + Shift + N (Rename tag)
        Key realKey = e.Key == Key.System ? e.SystemKey : e.Key;
        if (Keyboard.Modifiers == (ModifierKeys.Alt | ModifierKeys.Shift))
        {
            if (realKey == Key.D && _selectedNode is not null)
            {
                OpenDefineTagForNode(_selectedNode);
                e.Handled = true;
                return;
            }
            if (realKey == Key.N && _selectedNode is not null)
            {
                OpenRenameTagForNode(_selectedNode);
                e.Handled = true;
                return;
            }
        }

        // Phím tắt không Modifier (chuẩn Siemens TIA Portal)
        if (Keyboard.Modifiers == ModifierKeys.None)
        {
            switch (e.Key)
            {
                case Key.F7:
                    InsertInstruction(LadderElementKind.CoilOut);
                    e.Handled = true;
                    return;
                case Key.F8:
                    OnOpenParallelBranchClick(sender, e);
                    e.Handled = true;
                    return;
                case Key.F9:
                    OnCloseParallelBranchClick(sender, e);
                    e.Handled = true;
                    return;
                case Key.Space:
                    if (CycleSelectedContactKindGraph())
                        e.Handled = true;
                    return;
                case Key.Delete:
                    DeleteSelection();
                    e.Handled = true;
                    return;
                case Key.Enter:
                case Key.F2:
                    if (OpenQuickEditForSelectedGraphTarget())
                    {
                        e.Handled = true;
                        return;
                    }
                    if (_selectedNode is not null)
                    {
                        if (_selectedNode.Kind == LadderElementKind.EmptyBox)
                        {
                            var anchor = _renderedNodeVisuals.GetValueOrDefault(_selectedNode.Id) ?? (UIElement)BtnEmptyBox;
                            OpenEmptyBoxPopup(anchor, _selectedNode);
                        }
                        else if (_selectedNode.Kind != LadderElementKind.ParallelBlock)
                        {
                            StartInlineEdit(_selectedNode, GetOrderedEditableFields(_selectedNode).FirstOrDefault());
                        }
                        e.Handled = true;
                    }
                    return;
                case Key.Left:
                    NavigateGraphHorizontal(-1);
                    e.Handled = true;
                    return;
                case Key.Right:
                    NavigateGraphHorizontal(+1);
                    e.Handled = true;
                    return;
                case Key.Up:
                    NavigateGraphVertical(-1);
                    e.Handled = true;
                    return;
                case Key.Down:
                    NavigateGraphVertical(+1);
                    e.Handled = true;
                    return;
            }
        }
        else if (Keyboard.Modifiers == ModifierKeys.Shift)
        {
            switch (e.Key)
            {
                case Key.F2:
                    InsertInstruction(LadderElementKind.ContactNO);
                    e.Handled = true;
                    return;
                case Key.F3:
                    InsertInstruction(LadderElementKind.ContactNC);
                    e.Handled = true;
                    return;
                case Key.F5:
                    InsertInstruction(LadderElementKind.EmptyBox);
                    e.Handled = true;
                    return;
                case Key.F7:
                    InsertInstruction(LadderElementKind.CoilOut);
                    e.Handled = true;
                    return;
                case Key.F8:
                    OnOpenParallelBranchClick(sender, e);
                    e.Handled = true;
                    return;
                case Key.F9:
                    OnCloseParallelBranchClick(sender, e);
                    e.Handled = true;
                    return;
            }
        }
    }

    private static bool TryFindParentParallel(
        LadderBranch root,
        LadderBranch target,
        out LadderBranch parentBranch,
        out LadderNode parallelNode,
        out int subIndex)
    {
        foreach (var n in root.Nodes)
        {
            if (n.Kind == LadderElementKind.ParallelBlock && n.Branches is not null)
            {
                for (int i = 0; i < n.Branches.Count; i++)
                {
                    if (n.Branches[i] == target)
                    {
                        parentBranch = root;
                        parallelNode = n;
                        subIndex = i;
                        return true;
                    }
                    if (TryFindParentParallel(n.Branches[i], target, out parentBranch, out parallelNode, out subIndex))
                        return true;
                }
            }
        }
        parentBranch = root;
        parallelNode = null!;
        subIndex = -1;
        return false;
    }

    // =========================================================================
    // 4. INLINE EDIT (ENTER / F2 + TAB NHẢY CHÂN THAM SỐ)
    // =========================================================================

    private static List<string> GetOrderedEditableFields(LadderNode node)
    {
        var list = new List<string>();
        var meta = PlcInstructionCatalog.Get(node.Kind);
        if (meta is null) return list;

        if (meta.AddrLabel is not null && !node.IsTimer && !node.IsCounter && node.Kind is not (LadderElementKind.RTrig or LadderElementKind.FTrig))
            list.Add("Address");
        else if (meta.AddrLabel is not null && (node.IsTimer || node.IsCounter || node.Kind is LadderElementKind.RTrig or LadderElementKind.FTrig))
            list.Add("Address");

        if (meta.Param1Label is not null) list.Add("Param1");
        if (meta.Param2Label is not null) list.Add("Param2");

        if (PlcInstructionCatalog.SupportsMultiInput(node.Kind) && node.ExtraInputs is not null)
        {
            for (int i = 0; i < node.ExtraInputs.Count; i++)
                list.Add($"ExtraInput:{i}");
        }

        if (meta.ExtraLabel is not null) list.Add("ExtraParam");
        if (meta.OutLabel is not null) list.Add("OutputAddress");
        if (PlcInstructionCatalog.SupportsMultiOutput(node.Kind) && node.ExtraOutputs is not null)
        {
            for (int i = 0; i < node.ExtraOutputs.Count; i++)
                list.Add($"ExtraOutput:{i}");
        }
        return list;
    }

    private void SetNodeFieldValue(LadderNode node, string field, string rawValue)
    {
        string trimmed = rawValue.Trim();
        if (field.StartsWith("ExtraInput:", StringComparison.Ordinal) &&
            int.TryParse(field[11..], out int idx) &&
            node.ExtraInputs is not null && idx >= 0 && idx < node.ExtraInputs.Count)
        {
            node.ExtraInputs[idx] = PlcProgramModel.NormalizeAddress(trimmed);
            return;
        }

        if (field.StartsWith("ExtraOutput:", StringComparison.Ordinal) &&
            int.TryParse(field[12..], out int outIdx) &&
            node.ExtraOutputs is not null && outIdx >= 0 && outIdx < node.ExtraOutputs.Count)
        {
            node.ExtraOutputs[outIdx] = PlcProgramModel.NormalizeAddress(trimmed);
            return;
        }

        switch (field)
        {
            case "Address":
                if (node.Kind is LadderElementKind.Jump or LadderElementKind.JumpNot or LadderElementKind.Label or LadderElementKind.JumpList or LadderElementKind.Switch or LadderElementKind.CallBlock)
                    node.Address = trimmed;
                else
                {
                    node.Address = PlcProgramModel.NormalizeAddress(trimmed);
                    // Nếu người dùng gõ tên Tag mới chưa khai báo -> giữ SymbolName sạch
                    if (!PlcAddressHelper.IsAbsoluteAddress(trimmed))
                        node.SymbolName = PlcAddressHelper.StripQuotes(trimmed);
                    else
                        node.SymbolName = string.Empty;
                }
                break;
            case "Param1":
                node.Param1 = node.IsTimer || node.IsTimerCoil || node.Kind == LadderElementKind.CoilPT
                    ? trimmed
                    : PlcProgramModel.NormalizeAddress(trimmed);
                break;
            case "Param2":
                node.Param2 = PlcProgramModel.NormalizeAddress(trimmed);
                break;
            case "ExtraParam":
                node.ExtraParam = node.Kind == LadderElementKind.Calculate ? trimmed : PlcProgramModel.NormalizeAddress(trimmed);
                if (node.Kind == LadderElementKind.Calculate)
                    PlcProgramModel.SyncCalculateExtraInputs(node);
                break;
            case "OutputAddress":
                node.OutputAddress = PlcProgramModel.NormalizeAddress(trimmed);
                break;
        }
    }

    private void StartInlineEdit(LadderNode node, string? field)
    {
        if (string.IsNullOrEmpty(field)) return;
        _inlineEditNode = node;
        RenderNetworks();
    }

    private void CancelInlineEdit(bool rerender)
    {
        _inlineEditNode = null;
        if (rerender) RenderNetworks();
    }

    private void OnInsertEmptyBoxClick(object sender, RoutedEventArgs e) => InsertInstruction(LadderElementKind.EmptyBox);

    // =========================================================================
    // 5. EMPTY BOX [F8] SMART INSTRUCTION COMMAND POPUP
    // =========================================================================

    private void OpenEmptyBoxPopup(UIElement anchor, LadderNode node)
    {
        _emptyBoxTargetNode = node;
        _emptyBoxTargetGraphNode = null;
        EmptyBoxPopup.IsOpen = false;
        EmptyBoxPopup.PlacementTarget = PresentationSource.FromVisual(anchor) is not null ? anchor : this;
        TbEmptyBoxCmd.Text = node.Address == "???" ? string.Empty : node.Address;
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

    private void OnEmptyBoxCmdTextChanged(object sender, TextChangedEventArgs e) => RebuildEmptyBoxSuggestions();

    private void RebuildEmptyBoxSuggestions()
    {
        EmptyBoxSuggestionsStack.Children.Clear();
        _emptyBoxMatches = PlcInstructionCatalog.SearchByPrefixOrText(TbEmptyBoxCmd.Text, 14);
        _emptyBoxSelectedIndex = 0;

        for (int i = 0; i < _emptyBoxMatches.Count; i++)
        {
            int idx = i;
            var meta = _emptyBoxMatches[i];
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var sym = new TextBlock
            {
                Text = meta.Symbol,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Foreground = CreateBrush(meta.AccentHex),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(sym, 0);

            var desc = new TextBlock
            {
                Text = PlcInstructionCatalog.GetDescription(meta),
                FontSize = 10.2,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            desc.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            Grid.SetColumn(desc, 1);

            row.Children.Add(sym);
            row.Children.Add(desc);

            var rowBorder = new Border
            {
                Child = row,
                Background = idx == _emptyBoxSelectedIndex ? (Brush)FindResource("MenuHoverBrush") : Brushes.Transparent,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(6, 5, 6, 5),
                Cursor = Cursors.Hand,
                SnapsToDevicePixels = true
            };
            rowBorder.SetResourceReference(Border.BorderBrushProperty, "BorderSubtleBrush");
            rowBorder.MouseEnter += (_, _) =>
            {
                _emptyBoxSelectedIndex = idx;
                HighlightEmptyBoxRow(bringIntoView: false);
            };
            rowBorder.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                TransformEmptyBoxTo(meta.Kind);
            };
            EmptyBoxSuggestionsStack.Children.Add(rowBorder);
        }
    }

    private void HighlightEmptyBoxRow(bool bringIntoView = true)
    {
        for (int i = 0; i < EmptyBoxSuggestionsStack.Children.Count; i++)
        {
            if (EmptyBoxSuggestionsStack.Children[i] is Border b)
            {
                if (i == _emptyBoxSelectedIndex)
                {
                    b.SetResourceReference(Border.BackgroundProperty, "MenuHoverBrush");
                    if (bringIntoView) b.BringIntoView();
                }
                else
                {
                    b.Background = Brushes.Transparent;
                }
            }
        }
    }

    private void OnEmptyBoxCmdPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            EmptyBoxPopup.IsOpen = false;
            Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Down && _emptyBoxMatches.Count > 0)
        {
            _emptyBoxSelectedIndex = (_emptyBoxSelectedIndex + 1) % _emptyBoxMatches.Count;
            HighlightEmptyBoxRow();
            e.Handled = true;
        }
        else if (e.Key == Key.Up && _emptyBoxMatches.Count > 0)
        {
            _emptyBoxSelectedIndex = (_emptyBoxSelectedIndex - 1 + _emptyBoxMatches.Count) % _emptyBoxMatches.Count;
            HighlightEmptyBoxRow();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
            string typed = TbEmptyBoxCmd.Text.Trim();
            if (PlcInstructionCatalog.TryResolveByName(typed, out var exactKind))
                TransformEmptyBoxTo(exactKind);
            else if (_emptyBoxMatches.Count > 0)
                TransformEmptyBoxTo(_emptyBoxMatches[Math.Clamp(_emptyBoxSelectedIndex, 0, _emptyBoxMatches.Count - 1)].Kind);
            else
                EmptyBoxPopup.IsOpen = false;
        }
    }

    private void TransformEmptyBoxTo(LadderElementKind resolvedKind)
    {
        if (TryTransformEmptyBoxGraphNode(resolvedKind))
            return;
        if (_plc is null || _emptyBoxTargetNode is null) return;
        EmptyBoxPopup.IsOpen = false;

        PushUndoSnapshot();
        var replacement = PlcInstructionCatalog.CreateDefaultNode(resolvedKind, _plc.DraftProgram, allocateDbTag: false);
        _emptyBoxTargetNode.Kind = replacement.Kind;
        _emptyBoxTargetNode.Address = replacement.Address;
        _emptyBoxTargetNode.SymbolName = replacement.SymbolName;
        _emptyBoxTargetNode.DataType = replacement.DataType;
        _emptyBoxTargetNode.Param1 = replacement.Param1;
        _emptyBoxTargetNode.Param2 = replacement.Param2;
        _emptyBoxTargetNode.ExtraInputs = replacement.ExtraInputs;
        _emptyBoxTargetNode.ExtraOutputs = replacement.ExtraOutputs;
        _emptyBoxTargetNode.ExtraParam = replacement.ExtraParam;
        _emptyBoxTargetNode.OutputAddress = replacement.OutputAddress;

        if (_emptyBoxTargetNode.RequiresCallOptions)
            PromptCallOptionsForNode(_emptyBoxTargetNode, isNewInsert: true);

        _selectedNode = _emptyBoxTargetNode;
        NotifyProgramChanged();
        RenderNetworks();
        UpdatePropertyBarForSelectedNode();
        Focus();
    }

    // =========================================================================
    // 6. KẾT XUẤT NETWORKS + PARALLEL BRANCHES + CONTEXT MENU + DYNAMIC PINS
    // =========================================================================

    private bool IsDoubleClickEvent(MouseButtonEventArgs e, string clickKey)
    {
        long now = Environment.TickCount64;
        bool isDouble = e.ClickCount >= 2 ||
                        (string.Equals(_lastClickKey, clickKey, StringComparison.Ordinal) && (now - _lastClickTickMs) <= 450);
        if (isDouble)
        {
            _lastClickKey = null;
            _lastClickTickMs = 0;
        }
        else
        {
            _lastClickKey = clickKey;
            _lastClickTickMs = now;
        }
        return isDouble;
    }

    private double ComputePreferredCardMinWidth()
    {
        double zoom = LadderZoomTransform?.ScaleX > 0.2 ? LadderZoomTransform.ScaleX : 1.0;
        double vw = LadderScrollViewer?.ViewportWidth > 200
            ? LadderScrollViewer.ViewportWidth
            : (LadderScrollViewer?.ActualWidth > 200 ? LadderScrollViewer.ActualWidth - 18 : 680);
        return Math.Max(500, (vw - 28) / zoom);
    }

    private double _lastViewportWidth;

    private void OnLadderScrollViewerSizeChanged(object sender, SizeChangedEventArgs e)
    {
        double vw = LadderScrollViewer?.ViewportWidth ?? 0;
        if (vw > 100 && Math.Abs(vw - _lastViewportWidth) > 24 && _plc is not null && RbTabLadder.IsChecked == true)
        {
            _lastViewportWidth = vw;
            RenderNetworks();
            return;
        }
        double minW = ComputePreferredCardMinWidth();
        foreach (var card in _networkCardBorders.Values)
            card.MinWidth = minW;
    }

    private void RenderNetworks()
    {
        RenderNetworksGraph();
    }

    // =========================================================================
    // 7. MENU CHUỘT PHẢI THÔNG MINH (DEFINE TAG / RENAME TAG / CALL TYPE / EQUATION / CUT-COPY-PASTE)
    // =========================================================================

    private void OpenDefineTagForNode(LadderNode node)
    {
        if (_plc is null) return;
        var prog = _plc.DraftProgram;
        string raw = !string.IsNullOrWhiteSpace(node.Address) ? node.Address : node.OutputAddress;
        string suggestedName = !string.IsNullOrWhiteSpace(node.SymbolName)
            ? PlcAddressHelper.StripQuotes(node.SymbolName)
            : (!PlcAddressHelper.IsAbsoluteAddress(raw) ? PlcAddressHelper.StripQuotes(raw) : prog.ResolveTagName(raw));
        string suggestedAddr = PlcAddressHelper.IsAbsoluteAddress(raw) ? PlcProgramModel.NormalizeAddress(raw) : string.Empty;
        string suggestedType = node.IsContactOrCoilGlyph ? "Bool" : (string.IsNullOrWhiteSpace(node.DataType) ? "Int" : node.DataType);

        var dlg = new PlcDefineTagDialog(prog, suggestedName, suggestedAddr, suggestedType);
        var owner = Window.GetWindow(this);
        if (owner is { IsVisible: true }) dlg.Owner = owner;

        if (dlg.ShowDialog() == true)
        {
            PushUndoSnapshot();
            var existing = prog.Tags.FirstOrDefault(t =>
                t.Name.Equals(dlg.TagName, StringComparison.OrdinalIgnoreCase) ||
                PlcProgramModel.NormalizeAddress(t.Address).Equals(dlg.TagAddress, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                existing.Name = dlg.TagName;
                existing.Address = dlg.TagAddress;
                existing.DataType = dlg.TagDataType;
                if (!string.IsNullOrWhiteSpace(dlg.TagComment)) existing.Comment = dlg.TagComment;
            }
            else
            {
                prog.Tags.Add(new PlcTagEntry
                {
                    Name = dlg.TagName,
                    Address = dlg.TagAddress,
                    DataType = dlg.TagDataType,
                    Comment = dlg.TagComment
                });
            }

            if (!string.IsNullOrWhiteSpace(node.Address) || node.IsContactOrCoilGlyph)
            {
                node.Address = dlg.TagAddress;
                node.SymbolName = dlg.TagName;
            }
            else if (!string.IsNullOrWhiteSpace(node.OutputAddress))
            {
                node.OutputAddress = dlg.TagAddress;
            }

            NotifyProgramChanged();
            RenderNetworks();
            UpdatePropertyBarForSelectedNode();
            StatusMessageChanged?.Invoke(LocalizationManager.Format("Str.Plc.DefineTagDone", dlg.TagName, dlg.TagAddress));
        }
    }

    private void OpenRenameTagForNode(LadderNode node)
    {
        if (_plc is null) return;
        var prog = _plc.DraftProgram;
        string currentName = prog.ResolveTagName(node.Address, node.SymbolName);
        if (string.IsNullOrWhiteSpace(currentName) && !PlcAddressHelper.IsAbsoluteAddress(node.Address))
            currentName = PlcAddressHelper.StripQuotes(node.Address);

        if (string.IsNullOrWhiteSpace(currentName))
        {
            OpenDefineTagForNode(node);
            return;
        }

        // Bỏ phần ".Q" hoặc ".x0" nếu đang đứng trên truy xuất thành viên / slice
        int dot = currentName.IndexOf('.');
        if (dot > 0) currentName = currentName[..dot];

        string? nextName = InputPromptDialog.Prompt(
            Window.GetWindow(this),
            LocalizationManager.Get("Str.Plc.CtxRenameTag"),
            LocalizationManager.Format("Str.Plc.RenameTagPrompt", currentName),
            currentName);

        if (!string.IsNullOrWhiteSpace(nextName))
        {
            string cleanNew = PlcAddressHelper.StripQuotes(nextName.Trim());
            if (!cleanNew.Equals(currentName, StringComparison.Ordinal))
            {
                PushUndoSnapshot();
                int count = prog.RenameTagEverywhere(currentName, cleanNew);
                NotifyProgramChanged();
                RenderNetworks();
                UpdatePropertyBarForSelectedNode();
                StatusMessageChanged?.Invoke(LocalizationManager.Format("Str.Plc.RenameTagDone", currentName, cleanNew, count));
            }
        }
    }

    private void OpenCalculateEquationDialog(LadderNode node)
    {
        if (_plc is null) return;
        var dlg = new PlcCalculateDialog(node.DataType, node.ExtraParam);
        var owner = Window.GetWindow(this);
        if (owner is { IsVisible: true }) dlg.Owner = owner;

        if (dlg.ShowDialog() == true)
        {
            PushUndoSnapshot();
            node.DataType = dlg.SelectedDataType;
            node.ExtraParam = dlg.ExpressionText;

            int extraNeeded = Math.Max(0, dlg.RequiredInputs - 2);
            if (extraNeeded == 0)
            {
                node.ExtraInputs = null;
            }
            else
            {
                node.ExtraInputs ??= new List<string>();
                while (node.ExtraInputs.Count < extraNeeded)
                    node.ExtraInputs.Add("0");
                while (node.ExtraInputs.Count > extraNeeded)
                    node.ExtraInputs.RemoveAt(node.ExtraInputs.Count - 1);
            }

            NotifyProgramChanged();
            RenderNetworks();
            UpdatePropertyBarForSelectedNode();
        }
    }

    private void InsertExtraInputOnNode(LadderNode node)
    {
        if (_plc is null) return;
        if ((node.ExtraInputs?.Count ?? 0) >= 14) return;
        PushUndoSnapshot();
        node.ExtraInputs ??= new List<string>();
        node.ExtraInputs.Add("0");
        NotifyProgramChanged();
        RenderNetworks();
        UpdatePropertyBarForSelectedNode();
    }

    private void InsertExtraOutputOnNode(LadderNode node)
    {
        if (_plc is null) return;
        if ((node.ExtraOutputs?.Count ?? 0) >= 14) return;
        PushUndoSnapshot();
        node.ExtraOutputs ??= new List<string>();
        node.ExtraOutputs.Add("%MW6");
        NotifyProgramChanged();
        RenderNetworks();
        UpdatePropertyBarForSelectedNode();
    }

    // =========================================================================
    // 8. POPUP GỢI Ý 3 CỘT (USER TAGS + SYSTEM/CLOCK MEMORY + DB MEMBERS + SLICES)
    // =========================================================================

    private void OnOpenAutocompleteFromPropClick(object sender, RoutedEventArgs e)
    {
        if (_plc is null || sender is not Button btn) return;
        string field = btn.Tag as string ?? "Address";
        if (_selectedGraphNode is not null)
        {
            string? pinName = field switch
            {
                "Address" => "__OPERAND__",
                "Param1" => TbPropParam1.Tag as string,
                "Param2" => TbPropParam2.Tag as string,
                "ExtraParam" => TbPropExtra.Tag as string,
                "Out" => TbPropOut.Tag as string,
                _ => "__OPERAND__"
            };
            if (!string.IsNullOrWhiteSpace(pinName) && pinName != "__EXPR__")
            {
                OpenGraphAutocompletePopup(btn, _selectedGraphNode, pinName);
                return;
            }
        }
        if (_selectedNode is null) return;
        OpenTagAutocompletePopup(btn, _selectedNode, field);
    }

    private void OpenTagAutocompletePopup(UIElement anchor, LadderNode? node, string targetField, PlcWatchEntry? watchEntry = null, bool keepGraphTarget = false)
    {
        if (_plc is null) return;

        if (!keepGraphTarget)
            _autoTargetGraphNode = null;
        _autoTargetNode = node;
        _autoTargetWatch = watchEntry;
        _autoTargetField = targetField;
        _autoExpandedTag = null;
        _autoExpandedIsSlice = false;
        _pressedAutoExpandAction = null;

        TagAutocompletePopup.IsOpen = false;
        TagAutocompletePopup.PlacementTarget = PresentationSource.FromVisual(anchor) is not null ? anchor : this;
        _updatingAutoSearch = true;
        TbAutoSearch.Text = string.Empty;
        _updatingAutoSearch = false;

        if (node is not null)
        {
            var m = PlcInstructionCatalog.Get(node.Kind);
            string pinName = targetField switch
            {
                "Param1" => m?.Param1Label ?? "IN1",
                "Param2" => m?.Param2Label ?? "IN2",
                "ExtraParam" => m?.ExtraLabel ?? "PARAM",
                "Out" or "OutputAddress" => m?.OutLabel ?? "OUT",
                _ when targetField.StartsWith("ExtraInput:", StringComparison.Ordinal) => $"IN{int.Parse(targetField[11..]) + 3}",
                _ when targetField.StartsWith("ExtraOutput:", StringComparison.Ordinal) => $"OUT{int.Parse(targetField[12..]) + 2}",
                _ => m?.AddrLabel ?? "ADDR"
            };
            TxtAutoSearchHint.Text = $"[{m?.Symbol ?? node.Kind.ToString()} • {pinName}] {LocalizationManager.Get("Str.Plc.AutoSearchHint")}";
        }
        else
        {
            TxtAutoSearchHint.Text = LocalizationManager.Get("Str.Plc.AutoSearchHint");
        }
        TxtAutoSearchHint.Visibility = Visibility.Visible;

        RebuildAutocompleteResults();
        SchedulePopupOpenAfterMouseRelease(() =>
        {
            if (TagAutocompletePopup.PlacementTarget is not UIElement target || PresentationSource.FromVisual(target) is null)
                TagAutocompletePopup.PlacementTarget = this;
            TagAutocompletePopup.IsOpen = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                TbAutoSearch.Focus();
                TbAutoSearch.SelectAll();
            });
        });
    }

    private void OnAutoSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_updatingAutoSearch || _plc is null) return;
        string raw = TbAutoSearch.Text ?? string.Empty;
        TxtAutoSearchHint.Visibility = string.IsNullOrEmpty(raw) ? Visibility.Visible : Visibility.Collapsed;

        int dot = raw.IndexOf('.');
        if (dot > 0)
        {
            string left = PlcAddressHelper.StripQuotes(raw[..dot]);
            bool keepCurrentExpanded = _autoExpandedTag is not null &&
                (_autoExpandedTag.Name.Equals(left, StringComparison.OrdinalIgnoreCase) ||
                 _autoExpandedTag.Address.TrimStart('%').Equals(left, StringComparison.OrdinalIgnoreCase));
            if (!keepCurrentExpanded)
            {
                var db = _plc.DraftProgram.GetAllDataBlocks().FirstOrDefault(d =>
                    d.Name.Equals(left, StringComparison.OrdinalIgnoreCase) ||
                    d.Address.TrimStart('%').Equals(left, StringComparison.OrdinalIgnoreCase));
                if (db is not null)
                {
                    _autoExpandedTag = db;
                    _autoExpandedIsSlice = false;
                }
                else
                {
                    var sliceTag = _plc.DraftProgram.Tags.FirstOrDefault(t =>
                        t.Name.Equals(left, StringComparison.OrdinalIgnoreCase) &&
                        PlcDataTypeHelper.TryParse(t.DataType, out var dt) &&
                        PlcDataTypeHelper.CanSlice(dt));
                    if (sliceTag is not null)
                    {
                        _autoExpandedTag = sliceTag;
                        _autoExpandedIsSlice = true;
                    }
                }
            }
        }
        else if (string.IsNullOrWhiteSpace(raw))
        {
            _autoExpandedTag = null;
            _autoExpandedIsSlice = false;
        }

        RebuildAutocompleteResults();
    }

    private void OnAutoSearchPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            TagAutocompletePopup.IsOpen = false;
            e.Handled = true;
        }
        else if (e.Key == Key.Down && _autoRowActions.Count > 0)
        {
            _autoSelectedIndex = (_autoSelectedIndex + 1) % _autoRowActions.Count;
            HighlightAutoRow(bringIntoView: true);
            e.Handled = true;
        }
        else if (e.Key == Key.Up && _autoRowActions.Count > 0)
        {
            _autoSelectedIndex = (_autoSelectedIndex - 1 + _autoRowActions.Count) % _autoRowActions.Count;
            HighlightAutoRow(bringIntoView: true);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            if (_autoRowActions.Count > 0)
                _autoRowActions[Math.Clamp(_autoSelectedIndex, 0, _autoRowActions.Count - 1)].Invoke();
            else if (!string.IsNullOrWhiteSpace(TbAutoSearch.Text))
                ApplyAutocompleteSelection(TbAutoSearch.Text.Trim(), string.Empty);
            e.Handled = true;
        }
    }

    private void HighlightAutoRow(bool bringIntoView = false)
    {
        for (int i = 0; i < _autoRowBorders.Count; i++)
        {
            if (i == _autoSelectedIndex)
            {
                _autoRowBorders[i].SetResourceReference(Border.BackgroundProperty, "MenuHoverBrush");
                if (bringIntoView) _autoRowBorders[i].BringIntoView();
            }
            else
            {
                _autoRowBorders[i].Background = Brushes.Transparent;
            }
        }
    }

    private void OnAutoBackToAllClick(object sender, RoutedEventArgs e)
    {
        _autoExpandedTag = null;
        _autoExpandedIsSlice = false;
        _updatingAutoSearch = true;
        TbAutoSearch.Text = string.Empty;
        _updatingAutoSearch = false;
        TxtAutoSearchHint.Visibility = Visibility.Visible;
        RebuildAutocompleteResults();
        TbAutoSearch.Focus();
    }

    private void RebuildAutocompleteResults()
    {
        AutoResultsStack.Children.Clear();
        _autoRowActions.Clear();
        _autoRowBorders.Clear();
        _pressedAutoExpandAction = null;
        _autoSelectedIndex = 0;
        if (_plc is null) return;

        var prog = _plc.DraftProgram;
        string query = (TbAutoSearch.Text ?? string.Empty).Trim();

        // Chế độ 2: Đang mở rộng thuộc tính DB ("T1".Q, .ET) hoặc Slice ("Tag".x0, .b0, .w0)
        if (_autoExpandedTag is not null)
        {
            AutoDbHeaderBanner.Visibility = Visibility.Visible;
            TxtAutoActiveDb.Text = $"\"{_autoExpandedTag.Name}\" ({_autoExpandedTag.Address})";

            string memberFilter = string.Empty;
            int dot = query.IndexOf('.');
            if (dot >= 0 && dot < query.Length - 1)
                memberFilter = query[(dot + 1)..].Trim();
            else if (dot < 0 && !query.Equals(_autoExpandedTag.Name, StringComparison.OrdinalIgnoreCase))
                memberFilter = query;

            string? targetPinType = _autoTargetField switch
            {
                "Param1" or "Param2" => "Time",
                _ => null
            };
            var globalSuggestions = !_autoExpandedIsSlice
                ? PlcDataBlockEditorService.EnumerateDbMemberSuggestions(prog, targetPinType)
                    .Where(s =>
                        s.DbName.Equals(_autoExpandedTag.Name, StringComparison.OrdinalIgnoreCase) ||
                        ($"%DB{s.DbNumber}").Equals(PlcProgramModel.NormalizeAddress(_autoExpandedTag.Address), StringComparison.OrdinalIgnoreCase))
                    .Where(s => string.IsNullOrEmpty(memberFilter) ||
                                s.FieldName.Contains(memberFilter, StringComparison.OrdinalIgnoreCase) ||
                                s.DataType.Contains(memberFilter, StringComparison.OrdinalIgnoreCase))
                    .ToList()
                : new List<PlcDbMemberSuggestion>();

            if (globalSuggestions.Count > 0)
            {
                foreach (var sug in globalSuggestions)
                {
                    string pickMember = sug.SymbolicOperand;
                    string cleanLabel = $"{sug.DbName}.{sug.FieldName}";
                    string absMember = $"%DB{sug.DbNumber}.{sug.FieldName}";
                    Action selectAction = () => ApplyAutocompleteSelection(pickMember, cleanLabel);
                    _autoRowActions.Add(selectAction);

                    var tokens = WiringSim.Core.Services.ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
                    AutoResultsStack.Children.Add(CreateAutocompleteRow(
                        iconText: "DB",
                        iconBgHex: tokens["AccentPlcFillBrush"],
                        displayName: $".{sug.FieldName}",
                        dataType: sug.DataType,
                        absAddr: absMember,
                        onClick: selectAction,
                        onExpandDb: null));
                }
                return;
            }

            var members = (_autoExpandedIsSlice
                ? PlcAddressHelper.GetSliceMembers(_autoExpandedTag.DataType)
                : PlcAddressHelper.GetDbMembers(_autoExpandedTag.DataType))
                .Where(m => string.IsNullOrEmpty(memberFilter) ||
                            m.Name.Contains(memberFilter, StringComparison.OrdinalIgnoreCase) ||
                            m.DataType.Contains(memberFilter, StringComparison.OrdinalIgnoreCase))
                .ToList();

            bool hasDuplicateDbName = !_autoExpandedIsSlice &&
                prog.GetAllDataBlocks().Count(d => d.Name.Equals(_autoExpandedTag.Name, StringComparison.OrdinalIgnoreCase)) > 1;

            var memberTokens = WiringSim.Core.Services.ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
            foreach (var mem in members)
            {
                string symbolicMember = $"\"{_autoExpandedTag.Name}\".{mem.Name}";
                string cleanMemberLabel = $"{_autoExpandedTag.Name}.{mem.Name}";
                string absMember = $"{PlcProgramModel.NormalizeAddress(_autoExpandedTag.Address)}.{mem.Name}";
                string pickMember = hasDuplicateDbName ? absMember : symbolicMember;
                Action selectAction = () => ApplyAutocompleteSelection(pickMember, cleanMemberLabel);
                _autoRowActions.Add(selectAction);

                AutoResultsStack.Children.Add(CreateAutocompleteRow(
                    iconText: _autoExpandedIsSlice ? "S" : ".",
                    iconBgHex: _autoExpandedIsSlice ? memberTokens["AccentPlcFillBrush"] : memberTokens["AccentPrimaryFillBrush"],
                    displayName: $".{mem.Name}  ({mem.Description})",
                    dataType: mem.DataType,
                    absAddr: absMember,
                    onClick: selectAction,
                    onExpandDb: null));
            }

            if (members.Count == 0) AddAutocompleteEmptyRow();
            return;
        }

        // Chế độ 1: PLC Tags + Data Blocks + System & Clock Memory
        AutoDbHeaderBanner.Visibility = Visibility.Collapsed;

        var combined = new List<(PlcTagEntry Entry, string Badge, string BgHex, bool CanExpand, bool IsSlice)>();
        var seenAddr = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var autoTokens = WiringSim.Core.Services.ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        string plcFillHex = autoTokens["AccentPlcFillBrush"];
        string primaryFillHex = autoTokens["AccentPrimaryFillBrush"];
        string warnFillHex = autoTokens["AccentWarningFillBrush"];
        string successFillHex = autoTokens["AccentSuccessFillBrush"];

        // 1A. User Tags
        foreach (var tag in prog.Tags)
        {
            string norm = PlcProgramModel.NormalizeAddress(tag.Address);
            bool isDb = norm.StartsWith("%DB", StringComparison.OrdinalIgnoreCase) && !norm.Contains('.');
            bool isSliceable = !isDb && PlcDataTypeHelper.TryParse(tag.DataType, out var dt) && PlcDataTypeHelper.CanSlice(dt);
            if (!string.IsNullOrWhiteSpace(norm)) seenAddr.Add(norm);
            combined.Add((tag, isDb ? "DB" : "T", isDb ? plcFillHex : primaryFillHex, isDb || isSliceable, isSliceable));
        }

        // 1B. Data Blocks chưa nằm trong Tags
        foreach (var db in prog.GetAllDataBlocks())
        {
            string norm = PlcProgramModel.NormalizeAddress(db.Address);
            if (seenAddr.Add(norm))
                combined.Add((db, "DB", plcFillHex, true, false));
        }

        // 1C. System & Clock Memory (luôn có mặt trong Autocomplete khi được bật!)
        foreach (var sys in prog.GetSystemAndClockTags())
        {
            bool isClock = sys.Name.StartsWith("Clock_", StringComparison.OrdinalIgnoreCase);
            combined.Add((sys, isClock ? "CLK" : "SYS", isClock ? warnFillHex : plcFillHex, false, false));
        }

        var filtered = combined.Where(item =>
            string.IsNullOrEmpty(query) ||
            item.Entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            item.Entry.Address.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            item.Entry.DataType.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();

        // Nếu người dùng gõ trực tiếp hằng số (0, 100, T#3s, 'ABC') hoặc địa chỉ tuyệt đối (%MW20) chưa khớp chính xác dòng đầu -> thêm dòng áp dụng trực tiếp!
        if (!string.IsNullOrWhiteSpace(query) &&
            (PlcAddressHelper.IsAbsoluteAddress(query) || OperandResolver.TryParseLiteral(query, out _)))
        {
            string normTyped = PlcAddressHelper.IsAbsoluteAddress(query) ? PlcProgramModel.NormalizeAddress(query) : query;
            bool exactTagMatch = filtered.Any(f =>
                PlcProgramModel.NormalizeAddress(f.Entry.Address).Equals(normTyped, StringComparison.OrdinalIgnoreCase));
            if (!exactTagMatch)
            {
                string capturedVal = normTyped;
                Action directAction = () => ApplyAutocompleteSelection(capturedVal, string.Empty);
                _autoRowActions.Add(directAction);
                AutoResultsStack.Children.Add(CreateAutocompleteRow(
                    iconText: "✓",
                    iconBgHex: successFillHex,
                    displayName: capturedVal,
                    dataType: PlcAddressHelper.IsAbsoluteAddress(query) ? "Address" : "Literal",
                    absAddr: capturedVal,
                    onClick: directAction,
                    onExpandDb: null));
            }
        }

        foreach (var (entry, badge, bgHex, canExpand, isSlice) in filtered)
        {
            string normAddr = PlcProgramModel.NormalizeAddress(entry.Address);
            var captured = entry;
            Action? expandAction = canExpand
                ? () =>
                {
                    _autoExpandedTag = captured;
                    _autoExpandedIsSlice = isSlice;
                    _updatingAutoSearch = true;
                    TbAutoSearch.Text = $"\"{captured.Name}\".";
                    TbAutoSearch.CaretIndex = TbAutoSearch.Text.Length;
                    _updatingAutoSearch = false;
                    TxtAutoSearchHint.Visibility = Visibility.Collapsed;
                    RebuildAutocompleteResults();
                    TbAutoSearch.Focus();
                }
                : null;

            bool isExpandOnly = badge == "DB";
            Action clickAction = isExpandOnly
                ? expandAction!
                : () =>
                {
                    string pickVal = entry.IsSystemGenerated ? $"\"{entry.Name}\"" : normAddr;
                    ApplyAutocompleteSelection(pickVal, entry.Name);
                };

            _autoRowActions.Add(clickAction);

            AutoResultsStack.Children.Add(CreateAutocompleteRow(
                iconText: badge,
                iconBgHex: bgHex,
                displayName: string.IsNullOrWhiteSpace(entry.Name) ? normAddr : $"\"{entry.Name}\"",
                dataType: entry.DataType,
                absAddr: badge == "DB" ? normAddr.TrimStart('%') : normAddr,
                onClick: clickAction,
                onExpandDb: expandAction,
                isExpandOnly: isExpandOnly));
        }

        // 1D. Gợi ý trường Global DB tập trung từ Core (R4: EnumerateDbMemberSuggestions)
        var dbMemberSuggestions = PlcDataBlockEditorService.EnumerateDbMemberSuggestions(prog, pinType: null)
            .Where(s =>
                string.IsNullOrEmpty(query) ||
                s.SymbolicOperand.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                s.DbName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                s.FieldName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                s.DataType.Contains(query, StringComparison.OrdinalIgnoreCase))
            .ToList();

        foreach (var sug in dbMemberSuggestions)
        {
            string pickOperand = sug.SymbolicOperand;
            string cleanLabel = $"{sug.DbName}.{sug.FieldName}";
            Action pickAction = () => ApplyAutocompleteSelection(pickOperand, cleanLabel);
            _autoRowActions.Add(pickAction);

            AutoResultsStack.Children.Add(CreateAutocompleteRow(
                iconText: "DB",
                iconBgHex: plcFillHex,
                displayName: pickOperand,
                dataType: sug.DataType,
                absAddr: $"DB{sug.DbNumber}.{sug.FieldName}",
                onClick: pickAction,
                onExpandDb: null));
        }

        if (filtered.Count == 0 && dbMemberSuggestions.Count == 0) AddAutocompleteEmptyRow();
    }

    private UIElement CreateAutocompleteRow(
        string iconText,
        string iconBgHex,
        string displayName,
        string dataType,
        string absAddr,
        Action onClick,
        Action? onExpandDb,
        bool isExpandOnly = false)
    {
        var rowGrid = new Grid();
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(78) });

        var nameDock = new DockPanel { LastChildFill = true };
        var badge = new Border
        {
            Background = CreateBrush(iconBgHex),
            CornerRadius = new CornerRadius(3),
            MinWidth = 22,
            Height = 16,
            Padding = new Thickness(3, 0, 3, 0),
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = iconText,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 8.4,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        DockPanel.SetDock(badge, Dock.Left);
        nameDock.Children.Add(badge);

        if (onExpandDb is not null)
        {
            var expandText = new TextBlock
            {
                Text = ">>",
                FontFamily = new FontFamily("Consolas"),
                FontSize = 9.5,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            expandText.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");

            var expandPill = new Border
            {
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(4, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Child = expandText
            };
            expandPill.SetResourceReference(Border.BackgroundProperty, "ButtonBgBrush");
            expandPill.SetResourceReference(Border.BorderBrushProperty, "ButtonBorderBrush");
            expandPill.MouseEnter += (_, _) => expandPill.SetResourceReference(Border.BackgroundProperty, "ButtonHoverBrush");
            expandPill.MouseLeave += (_, _) => expandPill.SetResourceReference(Border.BackgroundProperty, "ButtonBgBrush");
            expandPill.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                _pressedAutoExpandAction = onExpandDb;
            };
            DockPanel.SetDock(expandPill, Dock.Right);
            nameDock.Children.Add(expandPill);
        }

        var nameTb = new TextBlock
        {
            Text = displayName,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        nameTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        nameDock.Children.Add(nameTb);
        Grid.SetColumn(nameDock, 0);
        rowGrid.Children.Add(nameDock);

        var typeTb = new TextBlock
        {
            Text = dataType,
            FontSize = 10.4,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        typeTb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        Grid.SetColumn(typeTb, 1);
        rowGrid.Children.Add(typeTb);

        var addrTb = new TextBlock
        {
            Text = absAddr,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 10.4,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        addrTb.SetResourceReference(TextBlock.ForegroundProperty, "AccentPlcTealBrush");
        Grid.SetColumn(addrTb, 2);
        rowGrid.Children.Add(addrTb);

        var rowBorder = new Border
        {
            Child = rowGrid,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(6, 5, 6, 5),
            Cursor = Cursors.Hand,
            SnapsToDevicePixels = true
        };
        int rowIdx = _autoRowBorders.Count;
        _autoRowBorders.Add(rowBorder);
        if (rowIdx == 0) rowBorder.SetResourceReference(Border.BackgroundProperty, "MenuHoverBrush");
        rowBorder.SetResourceReference(Border.BorderBrushProperty, "BorderSubtleBrush");
        rowBorder.MouseEnter += (_, _) => { _autoSelectedIndex = rowIdx; HighlightAutoRow(bringIntoView: false); };

        if (isExpandOnly && onExpandDb is not null)
        {
            rowBorder.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                _pressedAutoExpandAction = onExpandDb;
            };
        }
        else
        {
            rowBorder.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                _pressedAutoExpandAction = null;
                onClick();
            };
        }
        return rowBorder;
    }

    private void AddAutocompleteEmptyRow()
    {
        var tb = new TextBlock
        {
            Text = LocalizationManager.Get("Str.Plc.AutoEmpty"),
            FontSize = 10.8,
            FontStyle = FontStyles.Italic,
            Margin = new Thickness(10, 10, 10, 10),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        AutoResultsStack.Children.Add(tb);
    }

    private void ApplyAutocompleteSelection(string value, string symbol)
    {
        if (_plc is null) return;

        if (TryApplyAutocompleteToGraphNode(value, symbol))
            return;

        if (_autoTargetWatch is not null)
        {
            _autoTargetWatch.Expression = !string.IsNullOrWhiteSpace(symbol) && !symbol.Contains('.') ? $"\"{symbol}\"" : value;
            TagAutocompletePopup.IsOpen = false;
            NotifyProgramChanged();
            RenderWatchTable();
            return;
        }

        if (_autoTargetNode is null) return;
        PushUndoSnapshot();
        string mappedField = _autoTargetField == "Out" ? "OutputAddress" : _autoTargetField;
        if (mappedField == "Address")
        {
            _autoTargetNode.Address = value;
            _autoTargetNode.SymbolName = symbol;
        }
        else
        {
            SetNodeFieldValue(_autoTargetNode, mappedField, value);
        }

        TagAutocompletePopup.IsOpen = false;
        _selectedNode = _autoTargetNode;
        NotifyProgramChanged();
        RenderNetworks();
        UpdatePropertyBarForSelectedNode();
    }

    private void InsertNetworkBelowCurrent()
    {
        if (_plc is null) return;
        RbTabLadder.IsChecked = true;
        PushUndoSnapshot();
        var nets = GetActiveNetworks();
        int insertIdx = nets.Count == 0 ? 0 : Math.Clamp(_selectedNetworkIndex + 1, 0, nets.Count);
        var net = new LadderNetwork { Title = string.Empty };
        LadderGraphEditorService.EnsureEditableGraph(net);
        nets.Insert(insertIdx, net);
        _selectedNetworkIndex = insertIdx;
        _selectedBranch = net.MainBranch;
        _selectedNode = null;
        ClearGraphSubSelection();
        NotifyProgramChanged();
        RenderNetworks();
        UpdatePropertyBarForSelectedNode();
    }
}
