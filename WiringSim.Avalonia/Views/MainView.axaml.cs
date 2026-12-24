using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using WiringSim.Avalonia.Controls;
using WiringSim.Avalonia.Helpers;
using WiringSim.Avalonia.Services;
using WiringSim.Core.Services;
using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Enums;
using WiringSim.Models.Presets;
using WiringSim.Models.Schematic;
using WiringSim.Models.Serialization;
using WiringSim.Simulation;

namespace WiringSim.Avalonia.Views;

public partial class MainView : UserControl
{
    private readonly AvaloniaSimulationTimer _simTimer;
    private readonly CircuitSimulationEngine _simEngine;
    private readonly SchematicDocument _schematicDoc = new();

    private bool _isSimPaused;
    private bool _isDirty;
    private bool _suppressDirtyTracking;
    private string _projectTitle = "New Circuit";
    private IStorageFile? _currentStorageFile;
    private Func<Task>? _pendingDiscardAction;

    private VfdComponent? _activeVfd;
    private bool _updatingVfdSlider;
    private ElectricalComponent? _activeSheetComponent;
    private WireModel? _activeSheetWire;
    private Point _activeSheetCanvasPt;
    private int _paletteColumns = 2;
    private int _plcMonitorTickDivider;
    private bool _statusRepeatsProjectTitle;
    private double _lastLayoutWidth;

    private AppUpdateCheckResult? _latestUpdateResult;
    private bool _isCheckingUpdates;

    private static readonly FilePickerFileType JsonFileType = new("WiringSim Circuit (.json)")
    {
        Patterns = ["*.json"],
        MimeTypes = ["application/json", "text/plain", "*/*"]
    };

    public MainView() : this(showLanguageMigrationBanner: false)
    {
    }

    public MainView(bool showLanguageMigrationBanner)
    {
        InitializeComponent();

        _simTimer = new AvaloniaSimulationTimer();
        _simEngine = new CircuitSimulationEngine(_simTimer);

        _simEngine.SimulationTickCompleted += OnSimulationTickCompleted;
        _simEngine.ShortCircuitDetected += OnShortCircuitDetected;
        _simEngine.ComponentFaultAlert += OnComponentFaultAlert;

        WiringCanvas.CircuitModified += OnCircuitModified;
        WiringCanvas.SelectionChanged += UpdateHudState;
        WiringCanvas.UserInteractedInSimulation += OnUserInteractedInSimulation;
        WiringCanvas.StatusMessageChanged += msg => SetStatusMessage(msg);
        WiringCanvas.ZoomChanged += z => TxtZoomInfo.Text = $"{Math.Round(z * 100)}%";
        WiringCanvas.VfdControlRequested += OpenVfdOverlay;
        WiringCanvas.PlcControlRequested += plc => OpenPlcLadderForComponent(plc, openTagTable: false);
        WiringCanvas.ComponentLongPressed += OnComponentLongPressed;
        WiringCanvas.WireLongPressed += OnWireLongPressed;

        SchematicOverlayView.CloseRequested += () => SchematicOverlayView.IsVisible = false;
        SchematicOverlayView.SchematicModified += MarkDirty;
        SchematicOverlayView.UserInteractedInSimulation += OnUserInteractedInSimulation;

        PlcLadderOverlayView.CloseRequested += () => PlcLadderOverlayView.IsVisible = false;
        PlcLadderOverlayView.ProgramModified += MarkDirty;
        PlcLadderOverlayView.PlcStateChanged += OnUserInteractedInSimulation;

        SizeChanged += OnViewSizeChanged;

        ApplySafeAreaInsets(SafeAreaService.Insets);
        BuildComponentPalette();
        BuildPresetsList();
        ApplyUiChromeTheme();
        RefreshLocalizedTexts();

        // Khởi động với bản vẽ TRỐNG sạch sẽ ("Mạch mới")
        ResetToBlankProject();

        if (showLanguageMigrationBanner)
        {
            ShowLanguageMigrationBanner();
        }

        // Tự động kiểm tra cập nhật ngầm từ GitHub Releases sau 3 giây
        _ = RunStartupUpdateCheckAsync();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeManager.ThemeChanged -= ApplyUiChromeTheme;
        ThemeManager.ThemeChanged += ApplyUiChromeTheme;
        LocalizationManager.LanguageChanged -= RefreshLocalizedTexts;
        LocalizationManager.LanguageChanged += RefreshLocalizedTexts;
        SafeAreaService.InsetsChanged -= ApplySafeAreaInsets;
        SafeAreaService.InsetsChanged += ApplySafeAreaInsets;
        ApplySafeAreaInsets(SafeAreaService.Insets);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ThemeManager.ThemeChanged -= ApplyUiChromeTheme;
        LocalizationManager.LanguageChanged -= RefreshLocalizedTexts;
        SafeAreaService.InsetsChanged -= ApplySafeAreaInsets;
        _simEngine.Stop();
        WiringCanvas.SetAnimationRunning(false);
    }

    // =========================================================================
    // RESPONSIVE BREAKPOINTS (PHONE / WIDE PHONE / TABLET) & SAFE AREA INSETS
    // =========================================================================

    private void OnViewSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        ApplyResponsiveLayout(e.NewSize.Width, e.NewSize.Height);
    }

    private void SetStatusMessage(string? msg, bool forceRepeatTitle = false)
    {
        string clean = msg ?? string.Empty;
        _statusRepeatsProjectTitle = forceRepeatTitle
            || (!string.IsNullOrWhiteSpace(_projectTitle) && clean.Contains(_projectTitle, StringComparison.OrdinalIgnoreCase))
            || (!string.IsNullOrWhiteSpace(TxtProjectName.Text) && clean.Contains(TxtProjectName.Text, StringComparison.OrdinalIgnoreCase));

        TxtStatusMessage.Text = clean;
        double effectiveWidth = _lastLayoutWidth > 0 ? _lastLayoutWidth : Bounds.Width;
        TxtStatusMessage.IsVisible = effectiveWidth >= 1050.0
            && !_statusRepeatsProjectTitle
            && !string.IsNullOrWhiteSpace(clean);
    }

    private void ApplyResponsiveLayout(double width, double height)
    {
        if (width < 100) return;

        _lastLayoutWidth = width;
        bool isWideOrTablet = width >= 800.0;
        bool isCompactStatus = width < 1050.0;
        bool isPortraitNarrow = width < 640.0;
        bool isIconOnlyBottomActions = width < 420.0;

        // 1. Chiều rộng Ngăn kéo Menu chính co giãn theo kích thước màn hình
        MainMenuDrawer.Width = isWideOrTablet
            ? Math.Clamp(width * 0.34, 340.0, 380.0)
            : Math.Clamp(width * 0.44, 280.0, 310.0);

        // 2. Ngăn kéo Thư viện thiết bị: 2 cột trên Phone (<800dp), 3 cột trên Wide/Tablet (>=800dp)
        int targetCols = isWideOrTablet ? 3 : 2;
        PaletteDrawer.Width = isWideOrTablet
            ? Math.Clamp(width * 0.56, 460.0, 560.0)
            : Math.Clamp(width * 0.56, 330.0, 410.0);

        if (targetCols != _paletteColumns)
        {
            _paletteColumns = targetCols;
            BuildComponentPalette();
        }

        // 3. Thanh đáy & thanh trạng thái responsive (chống chồng đè ở mọi độ rộng)
        TxtBtnRotate.IsVisible = !isIconOnlyBottomActions;
        TxtBtnDelete.IsVisible = !isIconOnlyBottomActions;

        if (isPortraitNarrow)
        {
            BottomHudGrid.RowSpacing = 6.0;
            Grid.SetRow(StatusPillBorder, 0);
            Grid.SetColumn(StatusPillBorder, 0);
            Grid.SetColumnSpan(StatusPillBorder, 2);
            StatusPillBorder.HorizontalAlignment = HorizontalAlignment.Left;

            Grid.SetRow(BottomActionsPanel, 1);
            Grid.SetColumn(BottomActionsPanel, 0);
            Grid.SetColumnSpan(BottomActionsPanel, 2);
            BottomActionsPanel.HorizontalAlignment = HorizontalAlignment.Left;

            TxtCircuitStats.IsVisible = false;
            TxtStatusMessage.IsVisible = false;
            TxtProjectName.MaxWidth = Math.Max(110.0, width - 210.0);
        }
        else
        {
            BottomHudGrid.RowSpacing = 0.0;
            Grid.SetRow(BottomActionsPanel, 0);
            Grid.SetColumn(BottomActionsPanel, 0);
            Grid.SetColumnSpan(BottomActionsPanel, 1);
            BottomActionsPanel.HorizontalAlignment = HorizontalAlignment.Left;

            Grid.SetRow(StatusPillBorder, 0);
            Grid.SetColumn(StatusPillBorder, 1);
            Grid.SetColumnSpan(StatusPillBorder, 1);
            StatusPillBorder.HorizontalAlignment = HorizontalAlignment.Right;

            TxtCircuitStats.IsVisible = true;
            TxtProjectName.MaxWidth = isCompactStatus ? 170.0 : 200.0;
            TxtStatusMessage.IsVisible = !isCompactStatus
                && !_statusRepeatsProjectTitle
                && !string.IsNullOrWhiteSpace(TxtStatusMessage.Text);
        }

        // 4. Giới hạn chiều cao modal hợp lý trên màn hình ngang
        PresetsCard.MaxHeight = Math.Max(260.0, height - 48.0);
        UpdateCard.MaxHeight = Math.Max(250.0, height - 48.0);
        PropertySheetScrollViewer.MaxHeight = Math.Max(220.0, height - 64.0);
        DevicePropertySheetOverlay.VerticalAlignment = isPortraitNarrow ? VerticalAlignment.Bottom : VerticalAlignment.Center;
    }

    private void ApplySafeAreaInsets(Thickness insets)
    {
        HudLayerGrid.Margin = new Thickness(
            12 + insets.Left,
            10 + insets.Top,
            12 + insets.Right,
            12 + insets.Bottom);

        MainMenuDrawer.Padding = new Thickness(
            14 + insets.Left,
            14 + insets.Top,
            10,
            14 + insets.Bottom);

        PaletteDrawer.Padding = new Thickness(
            14 + insets.Left,
            14 + insets.Top,
            10,
            14 + insets.Bottom);
    }

    // =========================================================================
    // QUẢN LÝ DỰ ÁN TRỐNG, THEO DÕI IsDirty & FILE .JSON (STORAGEPROVIDER)
    // =========================================================================

    private void ResetToBlankProject()
    {
        SetAppMode(AppMode.Design);
        _suppressDirtyTracking = true;
        try
        {
            _schematicDoc.Clear();
            _currentStorageFile = null;
            _projectTitle = LocalizationManager.Get("Str.Av.NewCircuit");
            _isDirty = false;
            WiringCanvas.LoadCircuit(Array.Empty<ElectricalComponent>(), Array.Empty<WireModel>(), autoFit: false, clearHistory: true);
            SchematicOverlayView.BindProject(_schematicDoc, () => WiringCanvas.Components, () => WiringCanvas.Wires, WiringCanvas.CurrentMode);
        }
        finally
        {
            _suppressDirtyTracking = false;
        }

        UpdateProjectLabel();
        SetStatusMessage(LocalizationManager.Get("Str.Status.NewCanvas"));
        UpdateHudState();
    }

    private void MarkDirty()
    {
        if (_suppressDirtyTracking) return;
        _isDirty = true;
        UpdateProjectLabel();
    }

    private void ConfirmIfDirtyThen(Func<Task> action)
    {
        if (!_isDirty)
        {
            _ = action();
            return;
        }

        _pendingDiscardAction = action;
        UnsavedDialogOverlay.IsVisible = true;
    }

    private void OnUnsavedCancelClick(object? sender, RoutedEventArgs e)
    {
        _pendingDiscardAction = null;
        UnsavedDialogOverlay.IsVisible = false;
    }

    private async void OnUnsavedSaveFirstClick(object? sender, RoutedEventArgs e)
    {
        UnsavedDialogOverlay.IsVisible = false;
        var next = _pendingDiscardAction;
        _pendingDiscardAction = null;

        bool saved = await SaveProjectAsync(forceSaveAs: false);
        if (saved && next is not null)
        {
            await next();
        }
    }

    private async void OnUnsavedDiscardClick(object? sender, RoutedEventArgs e)
    {
        UnsavedDialogOverlay.IsVisible = false;
        var next = _pendingDiscardAction;
        _pendingDiscardAction = null;

        if (next is not null)
        {
            await next();
        }
    }

    private void OnMenuNewClick(object? sender, RoutedEventArgs e)
    {
        CloseAllDrawers();
        ConfirmIfDirtyThen(() =>
        {
            ResetToBlankProject();
            return Task.CompletedTask;
        });
    }

    private void OnMenuOpenClick(object? sender, RoutedEventArgs e)
    {
        CloseAllDrawers();
        ConfirmIfDirtyThen(OpenProjectAsync);
    }

    private async void OnMenuSaveClick(object? sender, RoutedEventArgs e)
    {
        CloseAllDrawers();
        await SaveProjectAsync(forceSaveAs: false);
    }

    private async void OnMenuSaveAsClick(object? sender, RoutedEventArgs e)
    {
        CloseAllDrawers();
        await SaveProjectAsync(forceSaveAs: true);
    }

    private async Task OpenProjectAsync()
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null || !storage.CanOpen)
        {
            SetStatusMessage("StorageProvider unavailable.");
            return;
        }

        try
        {
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = LocalizationManager.Get("Str.Dialog.OpenTitle"),
                AllowMultiple = false,
                FileTypeFilter = [JsonFileType, FilePickerFileTypes.All]
            });

            if (files.Count == 0) return;
            var file = files[0];

            string json;
            await using (var stream = await file.OpenReadAsync())
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                json = await reader.ReadToEndAsync();
            }

            var (comps, wires, syms, schWires, title) = CircuitSerializer.DeserializeFullFromJsonString(json);

            SetAppMode(AppMode.Design);
            _suppressDirtyTracking = true;
            try
            {
                _schematicDoc.ReplaceAll(syms, schWires);
                _currentStorageFile = file;
                _projectTitle = !string.IsNullOrWhiteSpace(title)
                    ? title
                    : Path.GetFileNameWithoutExtension(file.Name);
                _isDirty = false;
                WiringCanvas.LoadCircuit(comps, wires, autoFit: true, clearHistory: true);
                SchematicOverlayView.BindProject(_schematicDoc, () => WiringCanvas.Components, () => WiringCanvas.Wires, WiringCanvas.CurrentMode);
            }
            finally
            {
                _suppressDirtyTracking = false;
            }

            UpdateProjectLabel();
            SetStatusMessage(LocalizationManager.Format("Str.Status.LoadedFile", _projectTitle, comps.Count, wires.Count));
            UpdateHudState();
        }
        catch (Exception ex)
        {
            SetStatusMessage(LocalizationManager.Format("Str.Dialog.FileError", ex.Message));
        }
    }

    private async Task<bool> SaveProjectAsync(bool forceSaveAs)
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null || !storage.CanSave)
        {
            SetStatusMessage("StorageProvider unavailable.");
            return false;
        }

        try
        {
            IStorageFile? target = forceSaveAs ? null : _currentStorageFile;
            if (target is null)
            {
                string suggested = string.IsNullOrWhiteSpace(_projectTitle) ? "WiringSim_Circuit" : _projectTitle;
                target = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = LocalizationManager.Get("Str.Dialog.SaveTitle"),
                    SuggestedFileName = suggested,
                    DefaultExtension = "json",
                    FileTypeChoices = [JsonFileType]
                });
            }

            if (target is null) return false;

            string titleToSave = Path.GetFileNameWithoutExtension(target.Name);
            if (string.IsNullOrWhiteSpace(titleToSave)) titleToSave = _projectTitle;

            string json = CircuitSerializer.SerializeToJsonString(
                WiringCanvas.Components,
                WiringCanvas.Wires,
                titleToSave,
                indented: true,
                _schematicDoc.Symbols.Count > 0 ? _schematicDoc.Symbols : null,
                _schematicDoc.Wires.Count > 0 ? _schematicDoc.Wires : null);

            await using (var stream = await target.OpenWriteAsync())
            {
                stream.SetLength(0);
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                await stream.WriteAsync(bytes);
                await stream.FlushAsync();
            }

            _currentStorageFile = target;
            _projectTitle = titleToSave;
            _isDirty = false;
            UpdateProjectLabel();
            SetStatusMessage(LocalizationManager.Format("Str.Status.SavedFile", target.Name));
            UpdateHudState();
            return true;
        }
        catch (Exception ex)
        {
            SetStatusMessage(LocalizationManager.Format("Str.Dialog.FileError", ex.Message));
            return false;
        }
    }

    // =========================================================================
    // ĐIỀU KHIỂN CHẾ ĐỘ THIẾT KẾ / MÔ PHỎNG & PLAY / PAUSE / RESET
    // =========================================================================

    private void OnModeToggleClick(object? sender, RoutedEventArgs e)
    {
        SetAppMode(WiringCanvas.CurrentMode == AppMode.Design ? AppMode.Simulation : AppMode.Design);
    }

    private void SetAppMode(AppMode mode)
    {
        if (WiringCanvas.CurrentMode == mode && (mode == AppMode.Design || _simEngine.IsRunning))
            return;

        ClosePropertySheet();
        WiringCanvas.CurrentMode = mode;
        WiringCanvas.ResetInteractionState();
        FaultBanner.IsVisible = false;
        WiringCanvas.SetActiveFault(null);
        SchematicOverlayView.SetMode(mode);

        if (mode == AppMode.Simulation)
        {
            CloseAllDrawers();
            _isSimPaused = false;
            _simEngine.BindCircuit(WiringCanvas.Components, WiringCanvas.Wires);
            _simEngine.Start();
            WiringCanvas.SetAnimationRunning(true);
            SetStatusMessage(LocalizationManager.Get("Str.Status.ModeSim"));
        }
        else
        {
            _isSimPaused = false;
            _simEngine.Stop();
            WiringCanvas.SetAnimationRunning(false);
            SetStatusMessage(LocalizationManager.Get("Str.Status.ModeDesign"));
        }

        UpdateHudState();
        WiringCanvas.InvalidateVisual();
    }

    private void OnSimPlayPauseClick(object? sender, RoutedEventArgs e)
    {
        if (WiringCanvas.CurrentMode != AppMode.Simulation) return;

        if (_isSimPaused)
        {
            _isSimPaused = false;
            _simTimer.Start();
            WiringCanvas.SetAnimationRunning(true);
        }
        else
        {
            _isSimPaused = true;
            _simTimer.Stop();
            WiringCanvas.SetAnimationRunning(false);
        }

        UpdateHudState();
    }

    private void OnSimResetClick(object? sender, RoutedEventArgs e)
    {
        CloseAllDrawers();
        FaultBanner.IsVisible = false;
        WiringCanvas.SetActiveFault(null);

        if (WiringCanvas.CurrentMode == AppMode.Simulation)
        {
            _simEngine.Stop();
            _isSimPaused = false;
            _simEngine.BindCircuit(WiringCanvas.Components, WiringCanvas.Wires);
            _simEngine.Start();
            WiringCanvas.SetAnimationRunning(true);
        }
        else
        {
            _simEngine.Stop();
            foreach (var comp in WiringCanvas.Components) comp.ResetSimulationState();
            foreach (var w in WiringCanvas.Wires) w.ResetSimulationState();
        }

        UpdateHudState();
        WiringCanvas.InvalidateVisual();
        SchematicOverlayView.RefreshVisual();
    }

    private void OnSimulationTickCompleted()
    {
        if (_activeVfd is not null && VfdOverlay.IsVisible)
            RefreshVfdOverlay();
        if (SchematicOverlayView.IsVisible)
            SchematicOverlayView.RefreshVisual();
        if (PlcLadderOverlayView.IsVisible && (++_plcMonitorTickDivider % 2 == 0))
            PlcLadderOverlayView.RefreshLiveState();

        // Không gọi WiringCanvas.InvalidateVisual() chồng chéo khi vòng animation 60-120 FPS đang tự vẽ
        WiringCanvas.NotifySimulationTickCompleted();
    }

    private void OnUserInteractedInSimulation()
    {
        if (WiringCanvas.CurrentMode == AppMode.Simulation && _simEngine.IsRunning)
            _simEngine.StepSimulation(0.0);
    }

    private void OnShortCircuitDetected(ShortCircuitFaultInfo fault)
    {
        WiringCanvas.SetActiveFault(fault);
        TxtFaultTitle.Text = TextSanitizer.Clean(fault.Title);
        TxtFaultDetail.Text = TextSanitizer.Clean($"{fault.DetailMessage} — {fault.LocationDescription}");
        FaultBanner.IsVisible = true;
    }

    private void OnComponentFaultAlert(string message)
    {
        TxtFaultTitle.Text = TextSanitizer.Clean(LocalizationManager.Get("Str.Fault.BurnoutHeader"));
        TxtFaultDetail.Text = TextSanitizer.Clean(message);
        FaultBanner.IsVisible = true;
    }

    private void OnDismissFaultClick(object? sender, RoutedEventArgs e)
    {
        FaultBanner.IsVisible = false;
        _simEngine.ClearFaultAlert();
        WiringCanvas.SetActiveFault(null);
    }

    // =========================================================================
    // MENU CHÍNH, THƯ VIỆN, MẠCH NGUYÊN LÝ & PLC LADDER
    // =========================================================================

    private void CloseAllDrawers()
    {
        MainMenuBackdrop.IsVisible = false;
        PaletteBackdrop.IsVisible = false;
    }

    private void OnToggleMainMenuClick(object? sender, RoutedEventArgs e)
    {
        bool show = !MainMenuBackdrop.IsVisible;
        PaletteBackdrop.IsVisible = false;
        MainMenuBackdrop.IsVisible = show;
    }

    private void OnCloseMainMenuClick(object? sender, RoutedEventArgs e) => MainMenuBackdrop.IsVisible = false;

    private void OnMainMenuBackdropPressed(object? sender, PointerPressedEventArgs e) => MainMenuBackdrop.IsVisible = false;

    private void OnPaletteBackdropPressed(object? sender, PointerPressedEventArgs e) => PaletteBackdrop.IsVisible = false;

    private void OnDrawerContentPointerPressed(object? sender, PointerPressedEventArgs e) => e.Handled = true;

    private void OnToggleDrawerClick(object? sender, RoutedEventArgs e)
    {
        if (WiringCanvas.CurrentMode == AppMode.Simulation)
            SetAppMode(AppMode.Design);
        MainMenuBackdrop.IsVisible = false;
        PaletteBackdrop.IsVisible = !PaletteBackdrop.IsVisible;
    }

    private void OnCloseDrawerClick(object? sender, RoutedEventArgs e) => PaletteBackdrop.IsVisible = false;

    private void OnOpenPresetsClick(object? sender, RoutedEventArgs e)
    {
        CloseAllDrawers();
        PresetsOverlay.IsVisible = true;
    }

    private void OnClosePresetsClick(object? sender, RoutedEventArgs e) => PresetsOverlay.IsVisible = false;

    private void OnOpenSchematicClick(object? sender, RoutedEventArgs e)
    {
        CloseAllDrawers();
        SchematicOverlayView.BindProject(_schematicDoc, () => WiringCanvas.Components, () => WiringCanvas.Wires, WiringCanvas.CurrentMode);
        SchematicOverlayView.IsVisible = true;
    }

    private void OnOpenPlcLadderFromMenuClick(object? sender, RoutedEventArgs e)
    {
        CloseAllDrawers();
        var plc = WiringCanvas.SelectedComponent as PlcControllerComponent
                  ?? WiringCanvas.Components.OfType<PlcControllerComponent>().FirstOrDefault();

        if (plc is null)
        {
            SetStatusMessage(LocalizationManager.Get("Str.Av.NoPlcInCircuit"));
            PaletteBackdrop.IsVisible = true;
            return;
        }

        OpenPlcLadderForComponent(plc);
    }

    private void OpenPlcLadderForComponent(PlcControllerComponent plc, bool openTagTable = false)
    {
        CloseAllDrawers();
        PlcLadderOverlayView.BindPlc(plc);
        PlcLadderOverlayView.IsVisible = true;
        if (openTagTable)
        {
            PlcLadderOverlayView.FindControl<Button>("BtnTabTags")?
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
    }

    // =========================================================================
    // THAO TÁC NHANH DƯỚI-TRÁI & CÀI ĐẶT DÂY / THEME / NGÔN NGỮ
    // =========================================================================

    private void OnUndoClick(object? sender, RoutedEventArgs e)
    {
        WiringCanvas.Undo();
        SetStatusMessage(LocalizationManager.Get("Str.Status.Undone"));
        UpdateHudState();
    }

    private void OnRedoClick(object? sender, RoutedEventArgs e)
    {
        WiringCanvas.Redo();
        SetStatusMessage(LocalizationManager.Get("Str.Status.Redone"));
        UpdateHudState();
    }

    private void OnRotateClick(object? sender, RoutedEventArgs e) => WiringCanvas.RotateSelectedComponent();

    private void OnDeleteClick(object? sender, RoutedEventArgs e) => WiringCanvas.DeleteSelected();

    private void OnFitClick(object? sender, RoutedEventArgs e)
    {
        CloseAllDrawers();
        WiringCanvas.FitToContent();
    }

    private void OnWireColorClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;

        WiringCanvas.ActiveWireColor = tag switch
        {
            "Yellow" => WireColorPreset.Yellow_L2,
            "Blue" => WireColorPreset.Blue_L3,
            "Black" => WireColorPreset.Black_N_DCMinus,
            "Green" => WireColorPreset.Green_PE,
            _ => WireColorPreset.Red_L1_DCPlus
        };

        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        var activeBorder = ComponentRenderer.CreateSolid("#FFFFFF");
        var inactiveBorder = ComponentRenderer.CreateSolid(tokens["ButtonBorderBrush"]);
        Button[] dots = [BtnWireRed, BtnWireYellow, BtnWireBlue, BtnWireBlack, BtnWireGreen];
        foreach (var d in dots)
        {
            d.BorderBrush = ReferenceEquals(d, btn) ? activeBorder : inactiveBorder;
        }
    }

    private void OnWireGaugeControlClick(object? sender, RoutedEventArgs e)
    {
        WiringCanvas.ActiveWireStrokeWidth = WireModel.DefaultControlStrokeWidth;
        BtnGaugeControl.Classes.Set("HudAccent", true);
        BtnGaugePower.Classes.Set("HudAccent", false);
    }

    private void OnWireGaugePowerClick(object? sender, RoutedEventArgs e)
    {
        WiringCanvas.ActiveWireStrokeWidth = WireModel.DefaultPowerStrokeWidth;
        BtnGaugeControl.Classes.Set("HudAccent", false);
        BtnGaugePower.Classes.Set("HudAccent", true);
    }

    private void OnWireStyleClick(object? sender, RoutedEventArgs e)
    {
        var next = WiringCanvas.RoutingStyle == WireRoutingStyle.Orthogonal
            ? WireRoutingStyle.Curved
            : WireRoutingStyle.Orthogonal;
        WiringCanvas.SetRoutingStyle(next);
        RefreshWireStyleLabel();
    }

    private void OnToggleThemeClick(object? sender, RoutedEventArgs e)
    {
        int next = ThemeManager.IsEffectiveDark ? AppSettingsService.ThemeLight : AppSettingsService.ThemeDark;
        AppSettingsService.SaveThemePreference(next);
        ThemeManager.ApplyTheme(next, persist: false);
    }

    private void OnToggleLanguageClick(object? sender, RoutedEventArgs e)
    {
        string next = LocalizationManager.CurrentLanguage == "vi" ? "en" : "vi";
        LocalizationManager.SetLanguage(next);
        AppSettingsService.SaveLanguagePreference(next);
        if (LanguageMigrationBanner.IsVisible && string.Equals(next, "vi", StringComparison.OrdinalIgnoreCase))
            LanguageMigrationBanner.IsVisible = false;
    }

    private void ShowLanguageMigrationBanner()
    {
        TxtLangMigrationBanner.Text = LocalizationManager.Get("Str.I18n.MigratedBanner");
        BtnLangMigrationSwitchVi.Content = LocalizationManager.Get("Str.I18n.SwitchToVietnameseBtn");
        LanguageMigrationBanner.IsVisible = true;
    }

    private void OnLangMigrationSwitchViClick(object? sender, RoutedEventArgs e)
    {
        LocalizationManager.SetLanguage("vi");
        AppSettingsService.SaveLanguagePreference("vi");
        LanguageMigrationBanner.IsVisible = false;
    }

    private void OnDismissLangMigrationBannerClick(object? sender, RoutedEventArgs e)
    {
        LanguageMigrationBanner.IsVisible = false;
    }

    // =========================================================================
    // KIỂM TRA CẬP NHẬT TỪ GITHUB RELEASES (TỰ ĐỘNG SAU 3S & THỦ CÔNG TRONG MENU)
    // =========================================================================

    private async Task RunStartupUpdateCheckAsync()
    {
        try
        {
            await Task.Delay(3000);
            await CheckForUpdateInternalAsync(isManual: false);
        }
        catch
        {
        }
    }

    private async void OnCheckUpdateClick(object? sender, RoutedEventArgs e)
    {
        CloseAllDrawers();
        await CheckForUpdateInternalAsync(isManual: true);
    }

    private async Task CheckForUpdateInternalAsync(bool isManual)
    {
        if (_isCheckingUpdates) return;
        _isCheckingUpdates = true;

        try
        {
            if (isManual)
            {
                BtnMenuCheckUpdate.IsEnabled = false;
                SetStatusMessage(LocalizationManager.Get("Str.Av.UpdateChecking"));
            }

            var result = await GitHubUpdateService.CheckForUpdateAsync();
            _latestUpdateResult = result;

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (result.Status == AppUpdateStatus.UpdateAvailable)
                {
                    if (!isManual && GitHubUpdateService.IsVersionDismissed(result.LatestTagName))
                        return;

                    ShowUpdateDialog(result);
                }
                else if (isManual)
                {
                    ShowUpdateDialog(result);
                }
            });
        }
        finally
        {
            _isCheckingUpdates = false;
            await Dispatcher.UIThread.InvokeAsync(() => BtnMenuCheckUpdate.IsEnabled = true);
        }
    }

    private void ShowUpdateDialog(AppUpdateCheckResult result)
    {
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        if (result.Status == AppUpdateStatus.UpdateAvailable)
        {
            var greenBrush = ComponentRenderer.CreateSolid(tokens["AccentGreenBrush"]);
            IconUpdateDialog.Data = AppIcon.ResolveGeometry("Icon.Update");
            IconUpdateDialog.Foreground = greenBrush;
            TxtUpdateTitle.Text = LocalizationManager.Get("Str.Av.UpdateAvailableTitle");
            TxtUpdateTitle.Foreground = greenBrush;
            UpdateCard.BorderBrush = greenBrush;
            TxtUpdateVersionBadge.Text = $"{result.CurrentVersionLabel}  ->  {result.LatestTagName}";

            TxtUpdateMessage.Text = result.HasDirectApkAsset
                ? LocalizationManager.Format("Str.Av.UpdateAvailableApkMsg", result.ApkFileName ?? string.Empty)
                : LocalizationManager.Get("Str.Av.UpdateAvailableReleaseMsg");

            string notes = TextSanitizer.Clean(result.ReleaseNotes);
            UpdateNotesBox.IsVisible = !string.IsNullOrWhiteSpace(notes);
            TxtUpdateNotes.Text = notes;

            BtnUpdateDownload.IsVisible = true;
            TxtUpdateDownload.Text = LocalizationManager.Get("Str.Av.UpdateDownloadBtn");
            TxtUpdateLater.Text = LocalizationManager.Get("Str.Av.UpdateLaterBtn");
        }
        else if (result.Status == AppUpdateStatus.UpToDate)
        {
            var blueBrush = ComponentRenderer.CreateSolid(tokens["AccentBlueBrush"]);
            IconUpdateDialog.Data = AppIcon.ResolveGeometry("Icon.CheckCircle");
            IconUpdateDialog.Foreground = blueBrush;
            TxtUpdateTitle.Text = LocalizationManager.Get("Str.Av.UpdateUpToDateTitle");
            TxtUpdateTitle.Foreground = blueBrush;
            UpdateCard.BorderBrush = blueBrush;
            TxtUpdateVersionBadge.Text = result.CurrentVersionLabel;

            TxtUpdateMessage.Text = LocalizationManager.Format("Str.Av.UpdateUpToDateMsg", result.CurrentVersionLabel);
            UpdateNotesBox.IsVisible = false;

            BtnUpdateDownload.IsVisible = false;
            TxtUpdateLater.Text = LocalizationManager.Get("Str.Dialog.Close");
        }
        else
        {
            var warnBrush = ComponentRenderer.CreateSolid(tokens["AccentWarningBrush"]);
            IconUpdateDialog.Data = AppIcon.ResolveGeometry("Icon.Alert");
            IconUpdateDialog.Foreground = warnBrush;
            TxtUpdateTitle.Text = LocalizationManager.Get("Str.Av.UpdateFailedTitle");
            TxtUpdateTitle.Foreground = warnBrush;
            UpdateCard.BorderBrush = warnBrush;
            TxtUpdateVersionBadge.Text = result.CurrentVersionLabel;

            TxtUpdateMessage.Text = LocalizationManager.Get("Str.Av.UpdateFailedMsg");

            string err = TextSanitizer.Clean(result.ErrorMessage);
            UpdateNotesBox.IsVisible = !string.IsNullOrWhiteSpace(err);
            TxtUpdateNotes.Text = err;

            BtnUpdateDownload.IsVisible = false;
            TxtUpdateLater.Text = LocalizationManager.Get("Str.Dialog.Close");
        }

        UpdateDialogOverlay.IsVisible = true;
    }

    private void OnUpdateLaterClick(object? sender, RoutedEventArgs e)
    {
        if (_latestUpdateResult?.Status == AppUpdateStatus.UpdateAvailable)
        {
            GitHubUpdateService.MarkVersionDismissed(_latestUpdateResult.LatestTagName);
        }
        UpdateDialogOverlay.IsVisible = false;
    }

    private async void OnUpdateDownloadClick(object? sender, RoutedEventArgs e)
    {
        if (_latestUpdateResult is null) return;
        UpdateDialogOverlay.IsVisible = false;

        try
        {
            var launcher = TopLevel.GetTopLevel(this)?.Launcher;
            if (launcher is not null && Uri.TryCreate(_latestUpdateResult.BestDownloadUrl, UriKind.Absolute, out var uri))
            {
                await launcher.LaunchUriAsync(uri);
                SetStatusMessage(LocalizationManager.Get("Str.Av.UpdateBrowserOpened"));
            }
        }
        catch (Exception ex)
        {
            SetStatusMessage(TextSanitizer.Clean(ex.Message));
        }
    }

    private void OnCircuitModified()
    {
        if (!_suppressDirtyTracking)
            _isDirty = true;

        int devCount = WiringCanvas.Components.Count(c => c is not WireJunctionComponent);
        TxtCircuitStats.Text = LocalizationManager.Format("Str.Status.StatsFormat", devCount, WiringCanvas.Wires.Count);
        EmptyCanvasHint.IsVisible = devCount == 0 && WiringCanvas.Wires.Count == 0;
        UpdateHudState();
    }

    // =========================================================================
    // THƯ VIỆN 7 NHÓM THIẾT BỊ (LƯỚI 2/3 CỘT RESPONSIVE + ICON TIÊU ĐỀ NHÓM)
    // =========================================================================

    private void BuildComponentPalette()
    {
        PaletteItemsHost.Children.Clear();

        (ComponentCategory Cat, string Key, string IconKey)[] categories =
        [
            (ComponentCategory.PowerSource, "Str.Cat.PowerSource", "Icon.CatPower"),
            (ComponentCategory.SwitchingAndControl, "Str.Cat.Switching", "Icon.CatSwitch"),
            (ComponentCategory.Relay, "Str.Cat.Relay", "Icon.CatRelay"),
            (ComponentCategory.Sensor, "Str.Cat.Sensor", "Icon.CatSensor"),
            (ComponentCategory.Meter, "Str.Cat.Meter", "Icon.CatMeter"),
            (ComponentCategory.Load, "Str.Cat.Load", "Icon.CatLoad"),
            (ComponentCategory.ProgrammableControl, "Str.Cat.Programmable", "Icon.CatPlc")
        ];

        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        var accentBrush = ComponentRenderer.CreateSolid(tokens["AccentBlueBrush"]);
        var textPrimaryBrush = ComponentRenderer.CreateSolid(tokens["TextPrimaryBrush"]);
        var textSecondaryBrush = ComponentRenderer.CreateSolid(tokens["TextSecondaryBrush"]);
        var cardBgBrush = ComponentRenderer.CreateSolid(tokens["CardBgBrush"]);
        var cardBorderBrush = ComponentRenderer.CreateSolid(tokens["BorderSubtleBrush"]);

        foreach (var (cat, key, iconKey) in categories)
        {
            var items = ComponentRegistry.Items.Where(i => i.Category == cat).ToList();
            if (items.Count == 0) continue;

            // Tiêu đề nhóm có Vector Icon 14x14 màu nhấn theo ThemeTokenCatalog
            var headerRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 7,
                Margin = new Thickness(2, 10, 2, 4),
                VerticalAlignment = VerticalAlignment.Center
            };
            headerRow.Children.Add(AppIcon.FromResource(iconKey, size: 14, foreground: accentBrush));
            headerRow.Children.Add(new TextBlock
            {
                Text = LocalizationManager.Get(key),
                FontSize = 10.6,
                FontWeight = FontWeight.Bold,
                Foreground = accentBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            PaletteItemsHost.Children.Add(headerRow);

            // Lưới Responsive: 2 cột trên điện thoại, 3 cột trên Tablet / màn hình rộng
            var grid = new UniformGrid
            {
                Columns = _paletteColumns,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            foreach (var desc in items)
            {
                var captured = desc;

                var cardStack = new StackPanel { Spacing = 5 };

                var badge = new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Padding = new Thickness(7, 2.5),
                    CornerRadius = new CornerRadius(5),
                    Background = ComponentRenderer.CreateSolid(desc.AccentHex),
                    Child = new TextBlock
                    {
                        Text = desc.BadgeText,
                        FontSize = 9.5,
                        FontWeight = FontWeight.Bold,
                        Foreground = Brushes.White
                    }
                };
                cardStack.Children.Add(badge);

                cardStack.Children.Add(new TextBlock
                {
                    Text = desc.Title,
                    FontSize = 11.4,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = textPrimaryBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });

                cardStack.Children.Add(new TextBlock
                {
                    Text = desc.Subtitle,
                    FontSize = 9.6,
                    Foreground = textSecondaryBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });

                var btn = new Button
                {
                    Content = cardStack,
                    Margin = new Thickness(3),
                    Padding = new Thickness(9, 8),
                    CornerRadius = new CornerRadius(9),
                    Background = cardBgBrush,
                    BorderBrush = cardBorderBrush,
                    BorderThickness = new Thickness(1),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                btn.Click += (_, _) =>
                {
                    if (WiringCanvas.CurrentMode == AppMode.Simulation)
                        SetAppMode(AppMode.Design);
                    var added = WiringCanvas.AddComponentAtViewportCenter(captured);
                    SetStatusMessage($"+ {added.DisplayName} ({captured.Title})");
                    PaletteBackdrop.IsVisible = false;
                };

                grid.Children.Add(btn);
            }

            PaletteItemsHost.Children.Add(grid);
        }
    }

    private void BuildPresetsList()
    {
        PresetsListHost.Children.Clear();
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        var warnBrush = ComponentRenderer.CreateSolid(tokens["AccentWarningBrush"]);
        var titleBrush = ComponentRenderer.CreateSolid(tokens["TextPrimaryBrush"]);
        var subBrush = ComponentRenderer.CreateSolid(tokens["TextSecondaryBrush"]);
        var cardBg = ComponentRenderer.CreateSolid(tokens["CardBgBrush"]);
        var cardBorder = ComponentRenderer.CreateSolid(tokens["BorderSubtleBrush"]);

        foreach (var preset in PresetCircuitFactory.Presets)
        {
            var captured = preset;
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("22,*"),
                ColumnSpacing = 12
            };
            var ico = AppIcon.FromResource("Icon.Presets", size: 17, foreground: warnBrush);
            Grid.SetColumn(ico, 0);

            var content = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(new TextBlock
            {
                Text = preset.Name,
                FontSize = 12.5,
                FontWeight = FontWeight.Bold,
                Foreground = titleBrush,
                TextWrapping = TextWrapping.Wrap
            });
            content.Children.Add(new TextBlock
            {
                Text = TextSanitizer.Clean(preset.GuideSummary),
                FontSize = 11,
                Foreground = subBrush,
                TextWrapping = TextWrapping.Wrap
            });
            Grid.SetColumn(content, 1);

            row.Children.Add(ico);
            row.Children.Add(content);

            var btn = new Button
            {
                Content = row,
                Background = cardBg,
                BorderBrush = cardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 9),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            btn.Click += (_, _) =>
            {
                PresetsOverlay.IsVisible = false;
                ConfirmIfDirtyThen(() =>
                {
                    LoadPreset(captured);
                    return Task.CompletedTask;
                });
            };
            PresetsListHost.Children.Add(btn);
        }
    }

    private void LoadPreset(PresetCircuitDefinition preset)
    {
        SetAppMode(AppMode.Design);
        var (comps, wires, syms, schWires) = preset.BuildWithSchematic();

        _suppressDirtyTracking = true;
        try
        {
            _schematicDoc.ReplaceAll(syms, schWires);
            _currentStorageFile = null;
            _projectTitle = preset.Name;
            _isDirty = false;
            WiringCanvas.LoadCircuit(comps, wires, autoFit: true, clearHistory: true);
            SchematicOverlayView.BindProject(_schematicDoc, () => WiringCanvas.Components, () => WiringCanvas.Wires, WiringCanvas.CurrentMode);
        }
        finally
        {
            _suppressDirtyTracking = false;
        }

        UpdateProjectLabel();
        SetStatusMessage(TextSanitizer.Clean(LocalizationManager.Format("Str.Status.PresetLoaded", preset.Name)));
        UpdateHudState();
    }

    // =========================================================================
    // VFD KEYPAD OVERLAY
    // =========================================================================

    private void OpenVfdOverlay(VfdComponent vfd)
    {
        _activeVfd = vfd;
        SliderVfdFreq.Maximum = Math.Max(10.0, vfd.P03_MaxFreqHz);
        RefreshVfdOverlay();
        VfdOverlay.IsVisible = true;
    }

    private void OnCloseVfdClick(object? sender, RoutedEventArgs e)
    {
        VfdOverlay.IsVisible = false;
        _activeVfd = null;
    }

    private void RefreshVfdOverlay()
    {
        if (_activeVfd is null) return;
        TxtVfdTitle.Text = $"VFD KEYPAD — {_activeVfd.DisplayName}";
        TxtVfdFreqDisplay.Text = $"{_activeVfd.CurrentOutputFreqHz:0.0} Hz";
        TxtVfdCurrentDisplay.Text = $"{_activeVfd.OutputCurrentAmps:0.0} A";

        string dir = _activeVfd.CurrentSignedFreqHz < -0.05 ? "REV" : (_activeVfd.CurrentSignedFreqHz > 0.05 ? "FWD" : "STOP");
        TxtVfdStatusDisplay.Text = !_activeVfd.IsPowered
            ? LocalizationManager.Get("Str.Vis.VfdNoPower")
            : (_activeVfd.HasFault ? "FAULT!" : $"{dir} | P03={_activeVfd.P03_MaxFreqHz:0}Hz");

        _updatingVfdSlider = true;
        SliderVfdFreq.Value = Math.Clamp(_activeVfd.KeypadTargetFreqHz, 0, SliderVfdFreq.Maximum);
        _updatingVfdSlider = false;
        TxtVfdTargetVal.Text = $"{_activeVfd.KeypadTargetFreqHz:0.0} Hz";
        BtnVfdRunSource.Content = _activeVfd.P01_RunSource == 0 ? "P01: Keypad (RUN/STOP)" : "P01: Terminal (FWD/REV)";
    }

    private void OnVfdSliderChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        if (_updatingVfdSlider || _activeVfd is null) return;
        _activeVfd.KeypadTargetFreqHz = Math.Round(e.NewValue * 2.0) / 2.0;
        _activeVfd.DialFreqHz = _activeVfd.KeypadTargetFreqHz;
        TxtVfdTargetVal.Text = $"{_activeVfd.KeypadTargetFreqHz:0.0} Hz";
        OnUserInteractedInSimulation();
    }

    private void OnVfdStepFreqClick(object? sender, RoutedEventArgs e)
    {
        if (_activeVfd is null || sender is not Button btn || btn.Tag is not string tag) return;
        if (!double.TryParse(tag, NumberStyles.Float, CultureInfo.InvariantCulture, out double delta)) return;
        _activeVfd.KeypadTargetFreqHz = Math.Clamp(_activeVfd.KeypadTargetFreqHz + delta, 0.0, _activeVfd.P03_MaxFreqHz);
        _activeVfd.DialFreqHz = _activeVfd.KeypadTargetFreqHz;
        RefreshVfdOverlay();
        OnUserInteractedInSimulation();
    }

    private void OnVfdRunFwdClick(object? sender, RoutedEventArgs e)
    {
        if (_activeVfd is null) return;
        _activeVfd.P01_RunSource = 0;
        _activeVfd.KeypadReverse = false;
        _activeVfd.KeypadRunCommand = true;
        RefreshVfdOverlay();
        OnUserInteractedInSimulation();
    }

    private void OnVfdRunRevClick(object? sender, RoutedEventArgs e)
    {
        if (_activeVfd is null) return;
        _activeVfd.P01_RunSource = 0;
        _activeVfd.KeypadReverse = true;
        _activeVfd.KeypadRunCommand = true;
        RefreshVfdOverlay();
        OnUserInteractedInSimulation();
    }

    private void OnVfdStopClick(object? sender, RoutedEventArgs e)
    {
        if (_activeVfd is null) return;
        _activeVfd.KeypadRunCommand = false;
        RefreshVfdOverlay();
        OnUserInteractedInSimulation();
    }

    private void OnVfdResetClick(object? sender, RoutedEventArgs e)
    {
        if (_activeVfd is null) return;
        _activeVfd.StopAndResetFault();
        RefreshVfdOverlay();
        OnUserInteractedInSimulation();
    }

    private void OnVfdToggleRunSourceClick(object? sender, RoutedEventArgs e)
    {
        if (_activeVfd is null) return;
        _activeVfd.P01_RunSource = _activeVfd.P01_RunSource == 0 ? 1 : 0;
        RefreshVfdOverlay();
        OnUserInteractedInSimulation();
    }

    // =========================================================================
    // BẢNG THUỘC TÍNH & THAO TÁC KHI ẤN GIỮ (POST-FEAT-006 L3a)
    // =========================================================================

    private void OnComponentLongPressed(ElectricalComponent comp)
    {
        CloseAllDrawers();
        _activeSheetComponent = comp;
        _activeSheetWire = null;
        RebuildOpenPropertySheet();
        DevicePropertySheetBackdrop.IsVisible = true;
    }

    private void OnWireLongPressed(WireModel wire, Point canvasPt)
    {
        CloseAllDrawers();
        _activeSheetComponent = null;
        _activeSheetWire = wire;
        _activeSheetCanvasPt = canvasPt;
        RebuildOpenPropertySheet();
        DevicePropertySheetBackdrop.IsVisible = true;
    }

    private void OnPropertySheetBackdropPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ReferenceEquals(e.Source, DevicePropertySheetBackdrop))
        {
            ClosePropertySheet();
            e.Handled = true;
        }
    }

    private void ClosePropertySheet()
    {
        DevicePropertySheetBackdrop.IsVisible = false;
        PropertySheetContent.Children.Clear();
        _activeSheetComponent = null;
        _activeSheetWire = null;
    }

    private PropertySheetCallbacks CreatePropertySheetCallbacks() =>
        new(
            PushUndo: () => WiringCanvas.PushUndoSnapshotForExternalEdit(),
            CommitChange: (statusMsg, rebuildRoutes) =>
            {
                WiringCanvas.CommitExternalCircuitChange(statusMsg, rebuildRoutes: rebuildRoutes, markModified: true);
                if (WiringCanvas.CurrentMode == AppMode.Simulation)
                    OnUserInteractedInSimulation();
                UpdateHudState();
                if (DevicePropertySheetBackdrop.IsVisible)
                    RebuildOpenPropertySheet();
            },
            CloseSheet: ClosePropertySheet,
            DeleteSelected: () =>
            {
                WiringCanvas.DeleteSelected();
                UpdateHudState();
            },
            OpenVfdKeypad: vfd =>
            {
                ClosePropertySheet();
                OpenVfdOverlay(vfd);
            },
            OpenPlcLadder: (plc, openTagTable) =>
            {
                ClosePropertySheet();
                OpenPlcLadderForComponent(plc, openTagTable);
            },
            StartWireBranch: (wire, pt) => WiringCanvas.StartBranchWireFromSheet(wire, pt),
            AddWireWaypoint: (wire, pt) =>
            {
                WiringCanvas.AddWireWaypointAt(wire, pt);
                UpdateHudState();
            },
            RemoveNearestWireWaypoint: (wire, pt) =>
            {
                WiringCanvas.RemoveNearestWireWaypoint(wire, pt);
                UpdateHudState();
            },
            ResetWireAutoRoute: wire =>
            {
                WiringCanvas.ResetWireToAutoRoute(wire);
                UpdateHudState();
            },
            DeleteWire: wire =>
            {
                WiringCanvas.DeleteWire(wire);
                UpdateHudState();
            });

    private void RebuildOpenPropertySheet()
    {
        PropertySheetContent.Children.Clear();
        var callbacks = CreatePropertySheetCallbacks();

        if (_activeSheetComponent is not null && WiringCanvas.Components.Contains(_activeSheetComponent))
        {
            PropertySheetContent.Children.Add(
                AvaloniaPropertySheetBuilder.BuildComponentSheetContent(
                    _activeSheetComponent,
                    WiringCanvas.CurrentMode,
                    callbacks));
            return;
        }

        if (_activeSheetWire is not null && WiringCanvas.Wires.Contains(_activeSheetWire))
        {
            PropertySheetContent.Children.Add(
                AvaloniaPropertySheetBuilder.BuildWireSheetContent(
                    _activeSheetWire,
                    _activeSheetCanvasPt,
                    WiringCanvas.CurrentMode,
                    callbacks));
            return;
        }

        ClosePropertySheet();
    }

    // =========================================================================
    // ĐỒNG BỘ CHỦ ĐỀ, ĐA NGÔN NGỮ & TRẠNG THÁI FLOATING HUD (0 EMOJI)
    // =========================================================================

    private void ApplyUiChromeTheme()
    {
        bool dark = ThemeManager.IsEffectiveDark;
        var tokens = ThemeTokenCatalog.GetChromeTokens(dark);

        Background = ComponentRenderer.CreateSolid(tokens["AppBgBrush"]);
        PaletteDrawer.Background = ComponentRenderer.CreateSolid(tokens["MenuBgBrush"]);
        PaletteDrawer.BorderBrush = ComponentRenderer.CreateSolid(tokens["MenuBorderBrush"]);
        MainMenuDrawer.Background = ComponentRenderer.CreateSolid(tokens["MenuBgBrush"]);
        MainMenuDrawer.BorderBrush = ComponentRenderer.CreateSolid(tokens["AccentBlueBrush"]);
        WireSettingsCard.Background = ComponentRenderer.CreateSolid(tokens["CardBgBrush"]);
        WireSettingsCard.BorderBrush = ComponentRenderer.CreateSolid(tokens["BorderSubtleBrush"]);
        PresetsCard.Background = ComponentRenderer.CreateSolid(tokens["SurfaceBgBrush"]);
        if (DevicePropertySheetBackdrop.IsVisible)
            RebuildOpenPropertySheet();
        PresetsCard.BorderBrush = ComponentRenderer.CreateSolid(tokens["AccentBlueBrush"]);

        var menuBg = ComponentRenderer.CreateSolid(tokens["CardBgBrush"]);
        var menuFg = ComponentRenderer.CreateSolid(tokens["TextPrimaryBrush"]);
        var menuBorder = ComponentRenderer.CreateSolid(tokens["BorderSubtleBrush"]);
        Button[] menuBtns =
        [
            BtnMenuNew, BtnMenuOpen, BtnMenuSave, BtnMenuSaveAs, BtnMenuPresets,
            BtnMenuWireStyle, BtnMenuFit, BtnMenuResetSim,
            BtnMenuSchematic, BtnMenuPlcLadder, BtnMenuTheme, BtnMenuLang, BtnMenuCheckUpdate
        ];
        foreach (var b in menuBtns)
        {
            b.Background = menuBg;
            b.Foreground = menuFg;
            b.BorderBrush = menuBorder;
        }

        IconMenuTheme.Data = AppIcon.ResolveGeometry(dark ? "Icon.ThemeDark" : "Icon.ThemeLight");
        TxtMenuTheme.Text = LocalizationManager.Get(dark ? "Str.Av.ThemeDark" : "Str.Av.ThemeLight");

        BuildComponentPalette();
        BuildPresetsList();
        UpdateHudState();
        WiringCanvas.InvalidateVisual();
    }

    private void RefreshLocalizedTexts()
    {
        TxtToggleLibrary.Text = LocalizationManager.Get("Str.Av.Library");
        TxtBtnRotate.Text = LocalizationManager.Get("Str.Av.Rotate");
        TxtBtnDelete.Text = LocalizationManager.Get("Str.Toolbar.Delete");

        TxtEmptyTitle.Text = LocalizationManager.Get("Str.Av.EmptyTitle");
        TxtEmptySubtitle.Text = LocalizationManager.Get("Str.Av.EmptySubtitle");

        TxtDrawerTitle.Text = LocalizationManager.Get("Str.Palette.Header");
        TxtDrawerSubtitle.Text = LocalizationManager.Get("Str.Av.DrawerSubtitle");
        TxtPresetsHeader.Text = LocalizationManager.Get("Str.Av.PresetsHeader");

        TxtGrpDrawing.Text = LocalizationManager.Get("Str.Av.GrpDrawing");
        TxtMenuNew.Text = LocalizationManager.Get("Str.Av.MenuNew");
        TxtMenuOpen.Text = LocalizationManager.Get("Str.Av.MenuOpen");
        TxtMenuSave.Text = LocalizationManager.Get("Str.Av.MenuSave");
        TxtMenuSaveAs.Text = LocalizationManager.Get("Str.Av.MenuSaveAs");
        TxtMenuPresets.Text = LocalizationManager.Get("Str.Av.MenuPresets");

        TxtGrpWireView.Text = LocalizationManager.Get("Str.Av.GrpWireView");
        TxtWireColorLabel.Text = LocalizationManager.Get("Str.Av.WireColorLabel");
        TxtGaugeControl.Text = LocalizationManager.Get("Str.Av.GaugeControl");
        TxtGaugePower.Text = LocalizationManager.Get("Str.Av.GaugePower");
        TxtMenuFit.Text = LocalizationManager.Get("Str.Av.MenuFit");
        TxtMenuResetSim.Text = LocalizationManager.Get("Str.Av.MenuResetSim");

        TxtGrpTools.Text = LocalizationManager.Get("Str.Av.GrpTools");
        TxtMenuSchematic.Text = LocalizationManager.Get("Str.Av.MenuSchematic");
        TxtMenuPlcLadder.Text = LocalizationManager.Get("Str.Av.MenuPlcLadder");

        TxtGrpSystem.Text = LocalizationManager.Get("Str.Av.GrpSystem");
        TxtMenuLang.Text = LocalizationManager.Get("Str.Av.MenuLang");
        TxtMenuCheckUpdate.Text = LocalizationManager.Get("Str.Update.Title");

        TxtUnsavedTitle.Text = LocalizationManager.Get("Str.Av.UnsavedTitle");
        TxtUnsavedBody.Text = LocalizationManager.Get("Str.Av.UnsavedBody");
        TxtUnsavedCancel.Text = LocalizationManager.Get("Str.Dialog.Cancel");
        TxtUnsavedSaveFirst.Text = LocalizationManager.Get("Str.Av.UnsavedSaveFirst");
        TxtUnsavedDiscard.Text = LocalizationManager.Get("Str.Av.UnsavedDiscard");

        RefreshWireStyleLabel();
        ApplyUiChromeTheme();
        UpdateHudState();
    }

    private void RefreshWireStyleLabel()
    {
        bool ortho = WiringCanvas.RoutingStyle == WireRoutingStyle.Orthogonal;
        IconMenuWireStyle.Data = AppIcon.ResolveGeometry(ortho ? "Icon.WireOrtho" : "Icon.WireCurved");
        TxtMenuWireStyle.Text = LocalizationManager.Get(ortho ? "Str.Av.WireStyleOrtho" : "Str.Av.WireStyleCurved");
    }

    private void UpdateProjectLabel()
    {
        TxtProjectName.Text = _isDirty ? $"{_projectTitle} *" : _projectTitle;
    }

    private void UpdateHudState()
    {
        bool isSim = WiringCanvas.CurrentMode == AppMode.Simulation;

        UpdateProjectLabel();

        IconModeToggle.Data = AppIcon.ResolveGeometry(isSim ? "Icon.Design" : "Icon.Play");
        TxtModeToggle.Text = LocalizationManager.Get(isSim ? "Str.Av.ModeDesign" : "Str.Av.ModeSimulate");
        BtnModeToggle.Classes.Set("HudAccent", isSim);
        BtnModeToggle.Classes.Set("HudSimRun", !isSim);

        BtnSimPauseResume.IsVisible = isSim;
        IconSimPauseResume.Data = AppIcon.ResolveGeometry(_isSimPaused ? "Icon.Play" : "Icon.Pause");
        TxtSimPauseResume.Text = LocalizationManager.Get(_isSimPaused ? "Str.Av.SimResume" : "Str.Av.SimPause");
        BtnSimPauseResume.Classes.Set("HudSimRun", _isSimPaused);
        BtnSimPauseResume.Classes.Set("HudAmber", !_isSimPaused);

        bool hasComp = WiringCanvas.SelectedComponent is not null;
        bool hasAnySel = hasComp || WiringCanvas.SelectedWire is not null;

        BtnUndo.IsEnabled = !isSim && WiringCanvas.CanUndo;
        BtnRedo.IsEnabled = !isSim && WiringCanvas.CanRedo;
        BtnRotate.IsEnabled = !isSim && hasComp;
        BtnDelete.IsEnabled = !isSim && hasAnySel;

        BtnRotate.Classes.Set("HudAccent", !isSim && hasComp);
        BtnDelete.Classes.Set("HudDanger", !isSim && hasAnySel);

        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        TxtModeBadge.Text = isSim
            ? LocalizationManager.Get(_isSimPaused ? "Str.Av.BadgePaused" : "Str.Av.BadgeSimulating")
            : LocalizationManager.Get("Str.Av.BadgeDesign");
        TxtModeBadge.Foreground = ComponentRenderer.CreateSolid(
            isSim ? (_isSimPaused ? tokens["AccentWarningBrush"] : tokens["AccentGreenBrush"]) : tokens["AccentBlueBrush"]);

        int devCount = WiringCanvas.Components.Count(c => c is not WireJunctionComponent);
        TxtCircuitStats.Text = LocalizationManager.Format("Str.Status.StatsFormat", devCount, WiringCanvas.Wires.Count);
        EmptyCanvasHint.IsVisible = devCount == 0 && WiringCanvas.Wires.Count == 0;
    }
}
