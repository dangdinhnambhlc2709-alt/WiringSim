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
    private string _projectTitle = "Mạch mới";
    private IStorageFile? _currentStorageFile;
    private Func<Task>? _pendingDiscardAction;

    private VfdComponent? _activeVfd;
    private bool _updatingVfdSlider;
    private int _paletteColumns = 2;
    private int _plcMonitorTickDivider;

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
        WiringCanvas.StatusMessageChanged += msg => TxtStatusMessage.Text = msg;
        WiringCanvas.ZoomChanged += z => TxtZoomInfo.Text = $"{Math.Round(z * 100)}%";
        WiringCanvas.VfdControlRequested += OpenVfdOverlay;
        WiringCanvas.PlcControlRequested += OpenPlcLadderForComponent;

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

    private void ApplyResponsiveLayout(double width, double height)
    {
        if (width < 100) return;

        bool isWideOrTablet = width >= 800.0;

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

        // 3. Thanh trạng thái đáy tự thu gọn để không bị cắt chữ trên màn hình nhỏ
        TxtStatusMessage.IsVisible = isWideOrTablet;
        TxtProjectName.MaxWidth = isWideOrTablet ? 200.0 : 120.0;

        // 4. Giới hạn chiều cao modal hợp lý trên màn hình ngang
        PresetsCard.MaxHeight = Math.Max(260.0, height - 48.0);
        UpdateCard.MaxHeight = Math.Max(250.0, height - 48.0);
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
            _projectTitle = LocalizationManager.CurrentLanguage == "vi" ? "Mạch mới" : "New Circuit";
            _isDirty = false;
            WiringCanvas.LoadCircuit(Array.Empty<ElectricalComponent>(), Array.Empty<WireModel>(), autoFit: false, clearHistory: true);
            SchematicOverlayView.BindProject(_schematicDoc, () => WiringCanvas.Components, () => WiringCanvas.Wires, WiringCanvas.CurrentMode);
        }
        finally
        {
            _suppressDirtyTracking = false;
        }

        TxtStatusMessage.Text = LocalizationManager.Get("Str.Status.NewCanvas");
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
            TxtStatusMessage.Text = "StorageProvider unavailable.";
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

            TxtStatusMessage.Text = LocalizationManager.Format("Str.Status.LoadedFile", _projectTitle, comps.Count, wires.Count);
            UpdateHudState();
        }
        catch (Exception ex)
        {
            TxtStatusMessage.Text = LocalizationManager.Format("Str.Dialog.FileError", ex.Message);
        }
    }

    private async Task<bool> SaveProjectAsync(bool forceSaveAs)
    {
        var storage = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storage is null || !storage.CanSave)
        {
            TxtStatusMessage.Text = "StorageProvider unavailable.";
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
            TxtStatusMessage.Text = LocalizationManager.Format("Str.Status.SavedFile", target.Name);
            UpdateHudState();
            return true;
        }
        catch (Exception ex)
        {
            TxtStatusMessage.Text = LocalizationManager.Format("Str.Dialog.FileError", ex.Message);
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
            TxtStatusMessage.Text = LocalizationManager.Get("Str.Status.ModeSim");
        }
        else
        {
            _isSimPaused = false;
            _simEngine.Stop();
            WiringCanvas.SetAnimationRunning(false);
            TxtStatusMessage.Text = LocalizationManager.Get("Str.Status.ModeDesign");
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
            bool isVi = LocalizationManager.CurrentLanguage == "vi";
            TxtStatusMessage.Text = isVi
                ? "Chưa có khối PLC trong mạch — hãy thêm PLC từ Thư viện hoặc mở Mạch mẫu PLC!"
                : "No PLC in circuit — add a PLC from Library or load a PLC preset!";
            PaletteBackdrop.IsVisible = true;
            return;
        }

        OpenPlcLadderForComponent(plc);
    }

    private void OpenPlcLadderForComponent(PlcControllerComponent plc)
    {
        CloseAllDrawers();
        PlcLadderOverlayView.BindPlc(plc);
        PlcLadderOverlayView.IsVisible = true;
    }

    // =========================================================================
    // THAO TÁC NHANH DƯỚI-TRÁI & CÀI ĐẶT DÂY / THEME / NGÔN NGỮ
    // =========================================================================

    private void OnUndoClick(object? sender, RoutedEventArgs e)
    {
        WiringCanvas.Undo();
        TxtStatusMessage.Text = LocalizationManager.Get("Str.Status.Undone");
        UpdateHudState();
    }

    private void OnRedoClick(object? sender, RoutedEventArgs e)
    {
        WiringCanvas.Redo();
        TxtStatusMessage.Text = LocalizationManager.Get("Str.Status.Redone");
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

        Button[] dots = [BtnWireRed, BtnWireYellow, BtnWireBlue, BtnWireBlack, BtnWireGreen];
        foreach (var d in dots)
        {
            d.BorderBrush = ReferenceEquals(d, btn)
                ? ComponentRenderer.CreateSolid("#FFFFFF")
                : ComponentRenderer.CreateSolid("#334155");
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

    private void OnToggleThemeClick(object? sender, RoutedEventArgs e) => ThemeManager.ToggleTheme();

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
        bool isVi = LocalizationManager.CurrentLanguage == "vi";

        try
        {
            if (isManual)
            {
                BtnMenuCheckUpdate.IsEnabled = false;
                TxtStatusMessage.Text = isVi
                    ? "Đang kiểm tra cập nhật từ GitHub Releases..."
                    : "Checking for updates on GitHub Releases...";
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
        bool isVi = LocalizationManager.CurrentLanguage == "vi";

        if (result.Status == AppUpdateStatus.UpdateAvailable)
        {
            IconUpdateDialog.Data = AppIcon.ResolveGeometry("Icon.Update");
            IconUpdateDialog.Foreground = ComponentRenderer.CreateSolid("#4ADE80");
            TxtUpdateTitle.Text = isVi ? "Đã có bản cập nhật mới!" : "New Update Available!";
            TxtUpdateTitle.Foreground = ComponentRenderer.CreateSolid("#4ADE80");
            UpdateCard.BorderBrush = ComponentRenderer.CreateSolid("#22C55E");
            TxtUpdateVersionBadge.Text = $"{result.CurrentVersionLabel}  ->  {result.LatestTagName}";

            TxtUpdateMessage.Text = result.HasDirectApkAsset
                ? (isVi
                    ? $"Đã có tệp cài đặt mới ({result.ApkFileName}). Nhấn \"Tải bản cập nhật\" để tải trực tiếp bằng trình duyệt."
                    : $"A new APK package ({result.ApkFileName}) is ready. Tap \"Download Update\" to download via browser.")
                : (isVi
                    ? "Đã có phiên bản mới trên GitHub Releases. Nhấn \"Tải bản cập nhật\" để mở trang phát hành."
                    : "A new release is available on GitHub Releases. Tap \"Download Update\" to open the release page.");

            string notes = TextSanitizer.Clean(result.ReleaseNotes);
            UpdateNotesBox.IsVisible = !string.IsNullOrWhiteSpace(notes);
            TxtUpdateNotes.Text = notes;

            BtnUpdateDownload.IsVisible = true;
            TxtUpdateDownload.Text = isVi ? "Tải bản cập nhật" : "Download Update";
            TxtUpdateLater.Text = isVi ? "Để sau" : "Later";
        }
        else if (result.Status == AppUpdateStatus.UpToDate)
        {
            IconUpdateDialog.Data = AppIcon.ResolveGeometry("Icon.CheckCircle");
            IconUpdateDialog.Foreground = ComponentRenderer.CreateSolid("#38BDF8");
            TxtUpdateTitle.Text = isVi ? "Đang ở phiên bản mới nhất" : "You Are Up to Date";
            TxtUpdateTitle.Foreground = ComponentRenderer.CreateSolid("#38BDF8");
            UpdateCard.BorderBrush = ComponentRenderer.CreateSolid("#38BDF8");
            TxtUpdateVersionBadge.Text = result.CurrentVersionLabel;

            TxtUpdateMessage.Text = isVi
                ? $"WiringSim ({result.CurrentVersionLabel}) đã là phiên bản mới nhất trên GitHub Releases."
                : $"WiringSim ({result.CurrentVersionLabel}) is already the latest version on GitHub Releases.";
            UpdateNotesBox.IsVisible = false;

            BtnUpdateDownload.IsVisible = false;
            TxtUpdateLater.Text = isVi ? "Đóng" : "Close";
        }
        else
        {
            IconUpdateDialog.Data = AppIcon.ResolveGeometry("Icon.Alert");
            IconUpdateDialog.Foreground = ComponentRenderer.CreateSolid("#FBBF24");
            TxtUpdateTitle.Text = isVi ? "Không thể kiểm tra cập nhật" : "Update Check Failed";
            TxtUpdateTitle.Foreground = ComponentRenderer.CreateSolid("#FBBF24");
            UpdateCard.BorderBrush = ComponentRenderer.CreateSolid("#FBBF24");
            TxtUpdateVersionBadge.Text = result.CurrentVersionLabel;

            TxtUpdateMessage.Text = isVi
                ? "Không thể kết nối tới GitHub Releases. Vui lòng kiểm tra kết nối Internet và thử lại sau."
                : "Could not reach GitHub Releases. Please check your Internet connection and try again.";

            string err = TextSanitizer.Clean(result.ErrorMessage);
            UpdateNotesBox.IsVisible = !string.IsNullOrWhiteSpace(err);
            TxtUpdateNotes.Text = err;

            BtnUpdateDownload.IsVisible = false;
            TxtUpdateLater.Text = isVi ? "Đóng" : "Close";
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
                TxtStatusMessage.Text = LocalizationManager.CurrentLanguage == "vi"
                    ? "Đã mở trình duyệt để tải bản cập nhật."
                    : "Opened browser to download update.";
            }
        }
        catch (Exception ex)
        {
            TxtStatusMessage.Text = TextSanitizer.Clean(ex.Message);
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

        bool isDark = ThemeManager.IsEffectiveDark;
        var accentBrush = ComponentRenderer.CreateSolid("#38BDF8");

        foreach (var (cat, key, iconKey) in categories)
        {
            var items = ComponentRegistry.Items.Where(i => i.Category == cat).ToList();
            if (items.Count == 0) continue;

            // Tiêu đề nhóm có Vector Icon 14x14 màu xanh dương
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
                    Foreground = ComponentRenderer.CreateSolid(isDark ? "#F1F5F9" : "#0F172A"),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });

                cardStack.Children.Add(new TextBlock
                {
                    Text = desc.Subtitle,
                    FontSize = 9.6,
                    Foreground = ComponentRenderer.CreateSolid(isDark ? "#94A3B8" : "#475569"),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });

                var btn = new Button
                {
                    Content = cardStack,
                    Margin = new Thickness(3),
                    Padding = new Thickness(9, 8),
                    CornerRadius = new CornerRadius(9),
                    Background = ComponentRenderer.CreateSolid(isDark ? "#151D2B" : "#FFFFFF"),
                    BorderBrush = ComponentRenderer.CreateSolid(isDark ? "#273449" : "#CBD5E1"),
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
                    TxtStatusMessage.Text = $"+ {added.DisplayName} ({captured.Title})";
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
        bool isDark = ThemeManager.IsEffectiveDark;

        foreach (var preset in PresetCircuitFactory.Presets)
        {
            var captured = preset;
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("22,*"),
                ColumnSpacing = 12
            };
            var ico = AppIcon.FromResource("Icon.Presets", size: 17, foreground: ComponentRenderer.CreateSolid("#FACC15"));
            Grid.SetColumn(ico, 0);

            var content = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(new TextBlock
            {
                Text = preset.Name,
                FontSize = 12.5,
                FontWeight = FontWeight.Bold,
                Foreground = ComponentRenderer.CreateSolid(isDark ? "#F8FAFC" : "#0F172A"),
                TextWrapping = TextWrapping.Wrap
            });
            content.Children.Add(new TextBlock
            {
                Text = TextSanitizer.Clean(preset.GuideSummary),
                FontSize = 11,
                Foreground = ComponentRenderer.CreateSolid(isDark ? "#94A3B8" : "#475569"),
                TextWrapping = TextWrapping.Wrap
            });
            Grid.SetColumn(content, 1);

            row.Children.Add(ico);
            row.Children.Add(content);

            var btn = new Button
            {
                Content = row,
                Background = ComponentRenderer.CreateSolid(isDark ? "#151D2B" : "#F1F5F9"),
                BorderBrush = ComponentRenderer.CreateSolid(isDark ? "#273449" : "#CBD5E1"),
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

        TxtStatusMessage.Text = TextSanitizer.Clean(LocalizationManager.Format("Str.Status.PresetLoaded", preset.Name));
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
    // ĐỒNG BỘ CHỦ ĐỀ, ĐA NGÔN NGỮ & TRẠNG THÁI FLOATING HUD (0 EMOJI)
    // =========================================================================

    private void ApplyUiChromeTheme()
    {
        bool dark = ThemeManager.IsEffectiveDark;
        bool isVi = LocalizationManager.CurrentLanguage == "vi";
        Background = ComponentRenderer.CreateSolid(dark ? "#0B0F17" : "#EDF2F7");
        PaletteDrawer.Background = ComponentRenderer.CreateSolid(dark ? "#FA0F172A" : "#FAF8FAFC");
        PaletteDrawer.BorderBrush = ComponentRenderer.CreateSolid(dark ? "#334155" : "#CBD5E1");
        MainMenuDrawer.Background = ComponentRenderer.CreateSolid(dark ? "#FA0F172A" : "#FAF8FAFC");
        WireSettingsCard.Background = ComponentRenderer.CreateSolid(dark ? "#151D2B" : "#FFFFFF");
        WireSettingsCard.BorderBrush = ComponentRenderer.CreateSolid(dark ? "#273449" : "#CBD5E1");
        PresetsCard.Background = ComponentRenderer.CreateSolid(dark ? "#111827" : "#FFFFFF");

        var menuBg = ComponentRenderer.CreateSolid(dark ? "#151D2B" : "#FFFFFF");
        var menuFg = ComponentRenderer.CreateSolid(dark ? "#F1F5F9" : "#0F172A");
        var menuBorder = ComponentRenderer.CreateSolid(dark ? "#273449" : "#CBD5E1");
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
        TxtMenuTheme.Text = dark
            ? (isVi ? "Giao diện: Tối (Dark)" : "Theme: Dark")
            : (isVi ? "Giao diện: Sáng (Light)" : "Theme: Light");

        BuildComponentPalette();
        BuildPresetsList();
        WiringCanvas.InvalidateVisual();
    }

    private void RefreshLocalizedTexts()
    {
        bool isVi = LocalizationManager.CurrentLanguage == "vi";

        TxtToggleLibrary.Text = isVi ? "Thư viện" : "Library";
        TxtBtnRotate.Text = isVi ? "Xoay" : "Rotate";
        TxtBtnDelete.Text = isVi ? "Xóa" : "Delete";

        TxtEmptyTitle.Text = isVi ? "Mạch mới (Trống)" : "New Circuit (Empty)";
        TxtEmptySubtitle.Text = isVi
            ? "Chạm Thư viện để thêm thiết bị hoặc Menu để mở bản vẽ / mạch mẫu"
            : "Tap Library to add components or Menu to open a file / preset";

        TxtDrawerTitle.Text = LocalizationManager.Get("Str.Palette.Header");
        TxtDrawerSubtitle.Text = isVi ? "Chạm thiết bị để đặt vào mạch" : "Tap a device to add to canvas";
        TxtPresetsHeader.Text = isVi ? "MẠCH MẪU TIÊU CHUẨN (7)" : "STANDARD PRESET CIRCUITS (7)";

        TxtGrpDrawing.Text = isVi ? "BẢN VẼ & TỆP (.JSON)" : "PROJECT & FILES (.JSON)";
        TxtMenuNew.Text = isVi ? "Tạo bản vẽ mới" : "New Circuit";
        TxtMenuOpen.Text = isVi ? "Mở bản vẽ (.json)" : "Open Circuit (.json)";
        TxtMenuSave.Text = isVi ? "Lưu bản vẽ (.json)" : "Save Circuit (.json)";
        TxtMenuSaveAs.Text = isVi ? "Lưu thành bản mới (Save As)" : "Save As (.json)";
        TxtMenuPresets.Text = isVi ? "Mạch mẫu tiêu chuẩn (7)" : "Standard Presets (7)";

        TxtGrpWireView.Text = isVi ? "DÂY DẪN & GÓC NHÌN" : "WIRING & VIEW";
        TxtWireColorLabel.Text = isVi ? "Màu dây (L1 / L2 / L3 / N / PE)" : "Wire Color (L1 / L2 / L3 / N / PE)";
        TxtGaugeControl.Text = isVi ? "Điều khiển (2px)" : "Control (2px)";
        TxtGaugePower.Text = isVi ? "Động lực (4px)" : "Power (4px)";
        TxtMenuFit.Text = isVi ? "Fit toàn mạch" : "Fit to Screen";
        TxtMenuResetSim.Text = isVi ? "Reset trạng thái mô phỏng" : "Reset Simulation";

        TxtGrpTools.Text = isVi ? "CÔNG CỤ CHUYÊN SÂU" : "ADVANCED TOOLS";
        TxtMenuSchematic.Text = isVi ? "Mạch nguyên lý (IEC 60617)" : "Schematic Diagram (IEC 60617)";
        TxtMenuPlcLadder.Text = isVi ? "Lập trình PLC Ladder" : "PLC Ladder Editor";

        TxtGrpSystem.Text = isVi ? "HỆ THỐNG" : "SYSTEM";
        TxtMenuLang.Text = isVi ? "Ngôn ngữ: Tiếng Việt" : "Language: English";
        TxtMenuCheckUpdate.Text = isVi ? "Kiểm tra cập nhật" : "Check for Updates";

        TxtUnsavedTitle.Text = isVi ? "Thay đổi chưa được lưu" : "Unsaved Changes";
        TxtUnsavedBody.Text = isVi
            ? "Bản vẽ hiện tại đang có thay đổi chưa lưu. Bạn muốn lưu trước hay bỏ qua thay đổi?"
            : "Your current circuit has unsaved changes. Would you like to save first or discard them?";
        TxtUnsavedCancel.Text = isVi ? "Hủy" : "Cancel";
        TxtUnsavedSaveFirst.Text = isVi ? "Lưu trước" : "Save First";
        TxtUnsavedDiscard.Text = isVi ? "Bỏ qua & Tiếp tục" : "Discard & Continue";

        RefreshWireStyleLabel();
        ApplyUiChromeTheme();
        UpdateHudState();
    }

    private void RefreshWireStyleLabel()
    {
        bool isVi = LocalizationManager.CurrentLanguage == "vi";
        bool ortho = WiringCanvas.RoutingStyle == WireRoutingStyle.Orthogonal;
        IconMenuWireStyle.Data = AppIcon.ResolveGeometry(ortho ? "Icon.WireOrtho" : "Icon.WireCurved");
        TxtMenuWireStyle.Text = ortho
            ? (isVi ? "Kiểu dây: Vuông góc" : "Wire Style: Orthogonal")
            : (isVi ? "Kiểu dây: Đường cong" : "Wire Style: Curved");
    }

    private void UpdateProjectLabel()
    {
        TxtProjectName.Text = _isDirty ? $"{_projectTitle} *" : _projectTitle;
    }

    private void UpdateHudState()
    {
        bool isSim = WiringCanvas.CurrentMode == AppMode.Simulation;
        bool isVi = LocalizationManager.CurrentLanguage == "vi";

        UpdateProjectLabel();

        IconModeToggle.Data = AppIcon.ResolveGeometry(isSim ? "Icon.Design" : "Icon.Play");
        TxtModeToggle.Text = isSim
            ? (isVi ? "Thiết kế" : "Design")
            : (isVi ? "Mô phỏng" : "Simulate");
        BtnModeToggle.Classes.Set("HudAccent", isSim);
        BtnModeToggle.Classes.Set("HudSimRun", !isSim);

        BtnSimPauseResume.IsVisible = isSim;
        IconSimPauseResume.Data = AppIcon.ResolveGeometry(_isSimPaused ? "Icon.Play" : "Icon.Pause");
        TxtSimPauseResume.Text = _isSimPaused
            ? (isVi ? "Tiếp tục" : "Resume")
            : (isVi ? "Tạm dừng" : "Pause");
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

        TxtModeBadge.Text = isSim
            ? (_isSimPaused ? (isVi ? "TẠM DỪNG" : "PAUSED") : (isVi ? "MÔ PHỎNG (50ms)" : "SIMULATING"))
            : (isVi ? "THIẾT KẾ" : "DESIGN");
        TxtModeBadge.Foreground = ComponentRenderer.CreateSolid(isSim ? (_isSimPaused ? "#FBBF24" : "#4ADE80") : "#38BDF8");

        int devCount = WiringCanvas.Components.Count(c => c is not WireJunctionComponent);
        TxtCircuitStats.Text = LocalizationManager.Format("Str.Status.StatsFormat", devCount, WiringCanvas.Wires.Count);
        EmptyCanvasHint.IsVisible = devCount == 0 && WiringCanvas.Wires.Count == 0;
    }
}
