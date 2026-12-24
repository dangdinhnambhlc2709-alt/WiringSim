using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using WiringSim.Models.Presets;
using WiringSim.Models.Schematic;
using WiringSim.Models.Serialization;
using WiringSim.Simulation;
using WiringSim.UI.Dialogs;
using WiringSim.UI.Helpers;
using WiringSim.UI.Services;

namespace WiringSim.UI;

/// <summary>
/// Cửa sổ chính WiringSim (v3.0 Professional):
/// - Khung cửa sổ tùy biến WindowChrome + DwmSetWindowAttribute đồng bộ 100% Sáng/Tối.
/// - Thanh công cụ CAD/EDA (Mới, Mở, Lưu, Mạch mẫu | Undo, Redo, Xóa | Kiểu dây &amp; 5 màu | Thiết kế / Mô phỏng).
/// - Vùng vẽ trống hoàn toàn khi vừa khởi động (không tự nạp mạch mẫu).
/// - Thanh Thư viện bên trái có nút ẩn/hiện (◀/▶) và kéo thả có bóng mờ trực quan.
/// </summary>
public partial class MainWindow : Window
{
    private readonly CircuitSimulationEngine _simEngine = new(new WpfSimulationTimer());
    private readonly CircuitHistoryManager _history = new();
    private readonly SchematicDocument _schematicDoc = new();
    private readonly UserSettingsModel _settings;
    private readonly Dictionary<string, VfdKeypadDialog> _openVfdDialogs = new();
    private PlcLadderWindow? _plcLadderWindow;
    private SchematicWindow? _schematicWindow;
    private DispatcherTimer? _plcEditHistoryDebounceTimer;

    private Point _paletteDragStart;
    private bool _isUiInitialized;
    private bool _isPaletteCollapsed;
    private bool _isApplyingHistory;
    private bool _isDirty;
    private bool _startupUpdateCheckScheduled;
    private int _plcMonitorTickDivider;
    private string? _openedFileName;
    private bool _isShowingLanguageMigrationBanner;

    public PlcLadderWindow? ActivePlcLadderWindow => _plcLadderWindow;

    public MainWindow()
    {
        _settings = AppSettingsStore.LoadWithMigration(out bool showLanguageMigrationBanner);

        InitializeComponent();
        _isUiInitialized = true;
        TxtAppVersionBadge.Text = UpdateService.GetCurrentInformationalVersion();

        // Khởi tạo giao diện & ngôn ngữ theo cấu hình người dùng đã lưu
        ThemeManager.Initialize(_settings.Theme);
        LocalizationManager.SetLanguage(_settings.Language);

        WindowChromeHelper.Attach(
            this,
            OuterWindowBorder,
            TitleBarBorder,
            StatusBarBorder,
            BtnMaximizeWindow,
            preferredWidth: 1440,
            preferredHeight: 860,
            nominalMinWidth: 760,
            nominalMinHeight: 520,
            onDisplayOrDpiChanged: () =>
            {
                UpdateResponsiveToolbarLayout();
                WiringCanvas.InvalidateVisual();
            });
        Loaded += OnMainWindowLoaded;
        SizeChanged += (_, _) => UpdateResponsiveToolbarLayout();

        BuildPaletteItems();
        BuildPresetContextMenu();
        WireUpEvents();
        UpdateCircuitStats();
        UpdateResponsiveToolbarLayout();

        // Khởi động với vùng Canvas TRỐNG HOÀN TOÀN để bắt đầu thiết kế ngay!
        _isDirty = false;
        UpdateProjectTitleDisplay();
        _history.Reset(WiringCanvas.Components, WiringCanvas.Wires, _schematicDoc.Symbols, _schematicDoc.Wires);

        if (showLanguageMigrationBanner)
        {
            ShowLanguageMigrationBanner();
        }
    }

    private void WireUpEvents()
    {
        WiringCanvas.StatusMessageChanged += msg => TxtStatusMessage.Text = msg;
        WiringCanvas.ZoomChanged += z => BtnZoomReset.Content = $"{Math.Round(z * 100)}%";
        WiringCanvas.SelectionChanged += () =>
        {
            BtnDeleteSelected.IsEnabled = WiringCanvas.CurrentMode == AppMode.Design && WiringCanvas.HasSelection;
            _schematicWindow?.SetCrossProbedComponent(WiringCanvas.SelectedComponent?.Id);
        };

        WiringCanvas.CircuitModified += () =>
        {
            UpdateCircuitStats();
            if (!_isApplyingHistory)
            {
                CloseStaleVfdDialogs(closeAll: false);
                if (_plcLadderWindow is { IsVisible: true } &&
                    _plcLadderWindow.LadderEditor.ActivePlc is not null &&
                    !WiringCanvas.Components.Contains(_plcLadderWindow.LadderEditor.ActivePlc))
                {
                    var fallbackPlc = WiringCanvas.Components.OfType<PlcControllerComponent>().FirstOrDefault();
                    _plcLadderWindow.LadderEditor.BindPlc(fallbackPlc);
                    _plcLadderWindow.UpdateWindowHeaderText();
                }
                FlushPendingPlcHistorySnapshot();
                if (_history.RecordSnapshot(WiringCanvas.Components, WiringCanvas.Wires, _schematicDoc.Symbols, _schematicDoc.Wires))
                {
                    _isDirty = true;
                    UpdateProjectTitleDisplay();
                }
                _schematicWindow?.RefreshVisuals();
            }
        };

        WiringCanvas.OpenVfdKeypadRequested += OpenVfdKeypadDialog;
        WiringCanvas.OpenPlcLadderRequested += (plc, openTags) => OpenPlcLadderWindow(plc, openTags);

        _history.StateChanged += () =>
        {
            bool canEdit = WiringCanvas.CurrentMode == AppMode.Design;
            BtnUndo.IsEnabled = canEdit && _history.CanUndo;
            BtnRedo.IsEnabled = canEdit && _history.CanRedo;
        };

        WiringCanvas.UserInteractedInSimulation += () =>
        {
            _simEngine.StepSimulation(0.0);
            _schematicWindow?.RefreshVisuals();
            if (_plcLadderWindow is { IsVisible: true })
                _plcLadderWindow.LadderEditor.RefreshOnlineMonitoring();
        };

        _simEngine.SimulationTickCompleted += () =>
        {
            WiringCanvas.SetFaultOverlay(_simEngine.ActiveFault);
            WiringCanvas.NotifySimulationTickCompleted();
            _schematicWindow?.RefreshVisuals();
            if (_plcLadderWindow is { IsVisible: true } && (++_plcMonitorTickDivider % 2 == 0))
            {
                _plcLadderWindow.LadderEditor.RefreshOnlineMonitoring();
            }
        };

        _simEngine.ShortCircuitDetected += ShowShortCircuitBanner;
        _simEngine.ComponentFaultAlert += reason =>
        {
            GuideBanner.Visibility = Visibility.Collapsed;
            TxtAlertBannerTitle.Text = LocalizationManager.Get("Str.Fault.BurnoutHeader");
            TxtFaultReason.Text = reason;
            TxtFaultLocation.Text = LocalizationManager.Get("Str.Fault.BurnoutHint");
            ShortCircuitBanner.Visibility = Visibility.Visible;
            TxtStatusMessage.Text = reason;
        };

        ThemeManager.ThemeChanged += () =>
        {
            _settings.Theme = ThemeManager.CurrentPreference;
            ThemeManager.ApplyWindowDwmDarkMode(this, ThemeManager.IsEffectiveDark);
            WiringCanvas.InvalidateVisual();
        };

        LocalizationManager.LanguageChanged += OnLanguageChanged;
        PreviewKeyDown += OnMainWindowPreviewKeyDown;
    }

    private void OnLanguageChanged()
    {
        BuildPaletteItems();
        BuildPresetContextMenu();
        UpdateWireStyleButtonText();
        UpdateProjectTitleDisplay();
        UpdateCircuitStats();
        UpdateResponsiveToolbarLayout();

        TxtModeBadge.Text = WiringCanvas.CurrentMode == AppMode.Simulation
            ? LocalizationManager.Get("Str.Badge.Simulate")
            : LocalizationManager.Get("Str.Badge.Design");

        if (_isShowingLanguageMigrationBanner)
        {
            if (string.Equals(LocalizationManager.CurrentLanguage, "vi", StringComparison.OrdinalIgnoreCase))
            {
                HideGuideBanner();
            }
            else
            {
                TxtGuideBanner.Text = LocalizationManager.Get("Str.I18n.MigratedBanner");
                BtnGuideSwitchVi.Content = LocalizationManager.Get("Str.I18n.SwitchToVietnameseBtn");
            }
        }

        WiringCanvas.InvalidateVisual();
    }

    /// <summary>
    /// Tự động điều chỉnh bề rộng cột Thư viện theo kích thước cửa sổ hiện tại (thanh công cụ Icon-only cuộn ngang mượt nên không cần ẩn nút).
    /// </summary>
    private void UpdateResponsiveToolbarLayout()
    {
        if (!_isUiInitialized) return;
        double w = ActualWidth > 100 ? ActualWidth : Width;

        if (!_isPaletteCollapsed)
        {
            double targetPaletteW = w < 1020 ? 228 : (w < 1240 ? 256 : 290);
            if (Math.Abs(PaletteColumn.Width.Value - targetPaletteW) > 1.0)
                PaletteColumn.Width = new GridLength(targetPaletteW);
        }
    }

    private void OnMainWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete &&
            Keyboard.Modifiers == ModifierKeys.None &&
            WiringCanvas.CurrentMode == AppMode.Design &&
            WiringCanvas.HasSelection &&
            Keyboard.FocusedElement is not System.Windows.Controls.Primitives.TextBoxBase)
        {
            WiringCanvas.DeleteSelected();
            e.Handled = true;
            return;
        }

        if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.Z when WiringCanvas.CurrentMode == AppMode.Design:
                    PerformUndo();
                    e.Handled = true;
                    break;
                case Key.Y when WiringCanvas.CurrentMode == AppMode.Design:
                    PerformRedo();
                    e.Handled = true;
                    break;
                case Key.N:
                    OnNewCircuitClick(sender, e);
                    e.Handled = true;
                    break;
                case Key.O:
                    OnOpenJsonClick(sender, e);
                    e.Handled = true;
                    break;
                case Key.S:
                    OnSaveJsonClick(sender, e);
                    e.Handled = true;
                    break;
            }
        }
    }

    // =========================================================================
    // ĐIỀU KHIỂN CỬA SỔ TÙY BIẾN (CUSTOM WINDOWCHROME) & CÀI ĐẶT / CẬP NHẬT
    // =========================================================================

    protected override void OnClosing(CancelEventArgs e)
    {
        FlushPendingPlcHistorySnapshot();
        if (_isDirty && IsVisible)
        {
            var choice = ConfirmSaveDialog.ShowPrompt(this);
            if (choice == UnsavedExitChoice.Cancel)
            {
                e.Cancel = true;
                return;
            }
            if (choice == UnsavedExitChoice.Save && !TrySaveCircuit())
            {
                e.Cancel = true;
                return;
            }
        }

        foreach (var dlg in _openVfdDialogs.Values.ToList())
        {
            try { dlg.Close(); } catch { }
        }
        _openVfdDialogs.Clear();

        if (_plcLadderWindow is not null)
        {
            try { _plcLadderWindow.ForceClose(); } catch { }
            _plcLadderWindow = null;
        }

        if (_schematicWindow is not null)
        {
            try { _schematicWindow.ForceClose(); } catch { }
            _schematicWindow = null;
        }

        base.OnClosing(e);
    }

    private void OpenVfdKeypadDialog(VfdComponent vfd)
    {
        if (_openVfdDialogs.TryGetValue(vfd.Id, out var existing) && existing.IsLoaded)
        {
            existing.Activate();
            return;
        }

        var dlg = new VfdKeypadDialog(this, vfd, () =>
        {
            if (WiringCanvas.CurrentMode == AppMode.Simulation)
            {
                _simEngine.StepSimulation(0.0);
            }
            else
            {
                FlushPendingPlcHistorySnapshot();
                if (_history.RecordSnapshot(WiringCanvas.Components, WiringCanvas.Wires, _schematicDoc.Symbols, _schematicDoc.Wires))
                {
                    _isDirty = true;
                    UpdateProjectTitleDisplay();
                }
            }
            WiringCanvas.InvalidateVisual();
        });

        dlg.Closed += (_, _) => _openVfdDialogs.Remove(vfd.Id);
        _openVfdDialogs[vfd.Id] = dlg;
        dlg.Show();
    }

    public PlcLadderWindow EnsurePlcLadderWindow()
    {
        if (_plcLadderWindow is not null)
            return _plcLadderWindow;

        _plcLadderWindow = new PlcLadderWindow();
        _plcLadderWindow.LadderEditor.PlcHardwareVisualChanged += () => WiringCanvas.InvalidateVisual();
        _plcLadderWindow.LadderEditor.StatusMessageChanged += msg => TxtStatusMessage.Text = msg;
        _plcLadderWindow.LadderEditor.ProgramEdited += () =>
        {
            if (!_isApplyingHistory)
            {
                SchedulePlcEditHistorySnapshot();
            }
        };
        return _plcLadderWindow;
    }

    private void SchedulePlcEditHistorySnapshot()
    {
        if (_plcEditHistoryDebounceTimer is null)
        {
            _plcEditHistoryDebounceTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(300)
            };
            _plcEditHistoryDebounceTimer.Tick += (_, _) => CommitDebouncedPlcHistorySnapshot();
        }
        _plcEditHistoryDebounceTimer.Stop();
        _plcEditHistoryDebounceTimer.Start();
    }

    private void CommitDebouncedPlcHistorySnapshot()
    {
        _plcEditHistoryDebounceTimer?.Stop();
        if (_isApplyingHistory) return;
        if (_history.RecordSnapshot(WiringCanvas.Components, WiringCanvas.Wires, _schematicDoc.Symbols, _schematicDoc.Wires))
        {
            _isDirty = true;
            UpdateProjectTitleDisplay();
        }
    }

    private void FlushPendingPlcHistorySnapshot()
    {
        if (_plcEditHistoryDebounceTimer?.IsEnabled == true)
        {
            CommitDebouncedPlcHistorySnapshot();
        }
    }

    private void CancelPendingPlcHistorySnapshot()
    {
        _plcEditHistoryDebounceTimer?.Stop();
    }

    public void OpenPlcLadderWindow(PlcControllerComponent? plc, bool openTagTable = false)
    {
        var win = EnsurePlcLadderWindow();
        win.BindAndPresent(plc, openTagTable, WiringCanvas.CurrentMode == AppMode.Simulation);
    }

    private void OnTogglePlcLadderClick(object sender, RoutedEventArgs e)
    {
        var plc = WiringCanvas.Components.OfType<PlcControllerComponent>().FirstOrDefault();
        OpenPlcLadderWindow(plc, openTagTable: false);
    }

    public SchematicWindow EnsureSchematicWindow()
    {
        if (_schematicWindow is not null)
            return _schematicWindow;

        _schematicWindow = new SchematicWindow();
        _schematicWindow.BindProject(_schematicDoc, () => WiringCanvas.Components, () => WiringCanvas.Wires, WiringCanvas.CurrentMode);
        _schematicWindow.SchematicModified += () =>
        {
            if (!_isApplyingHistory)
            {
                FlushPendingPlcHistorySnapshot();
                if (_history.RecordSnapshot(WiringCanvas.Components, WiringCanvas.Wires, _schematicDoc.Symbols, _schematicDoc.Wires))
                {
                    _isDirty = true;
                    UpdateProjectTitleDisplay();
                }
            }
        };
        _schematicWindow.UserInteractedInSimulation += () =>
        {
            if (WiringCanvas.CurrentMode == AppMode.Simulation)
            {
                _simEngine.StepSimulation(0.0);
                WiringCanvas.InvalidateVisual();
                _schematicWindow?.RefreshVisuals();
            }
        };
        _schematicWindow.CrossProbeComponentRequested += compId => WiringCanvas.SetCrossProbeHighlight(compId);
        _schematicWindow.NetlistIssueSelected += issue => WiringCanvas.SetNetlistIssueHighlight(issue);
        return _schematicWindow;
    }

    public void OpenSchematicWindow(bool fitView = true)
    {
        var win = EnsureSchematicWindow();
        win.SetMode(WiringCanvas.CurrentMode);
        win.PresentWindow(fitView);
    }

    private void OnToggleSchematicClick(object sender, RoutedEventArgs e)
    {
        if (_schematicWindow is { IsVisible: true })
        {
            _schematicWindow.Activate();
            return;
        }
        OpenSchematicWindow(fitView: true);
    }

    private void OnMinimizeWindowClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximizeRestoreClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnCloseWindowClick(object sender, RoutedEventArgs e) => Close();

    private void OnOpenSettingsClick(object sender, RoutedEventArgs e)
    {
        new SettingsDialog(this, _settings, PrepareForUpdateExit).ShowDialog();
    }

    private async void OnOpenUpdatesClick(object sender, RoutedEventArgs e)
    {
        await CheckForUpdatesAsync(isSilent: false);
    }

    private async void OnMainWindowLoaded(object sender, RoutedEventArgs e)
    {
        if (_startupUpdateCheckScheduled) return;
        _startupUpdateCheckScheduled = true;

        // Bản cài đặt Microsoft Store (MSIX) được Store tự động cập nhật ngầm — không kiểm tra GitHub Releases.
        if (UpdateService.IsRunningAsUwpOrMsix())
            return;

        try
        {
            // Chờ đúng 3 giây sau khi giao diện chính hiển thị ổn định rồi kiểm tra cập nhật im lặng
            await Task.Delay(3000);
            if (!IsLoaded || !IsVisible) return;

            await CheckForUpdatesAsync(isSilent: true);
        }
        catch
        {
            // Im lặng hoàn toàn khi chạy nền khởi động
        }
    }

    public async Task CheckForUpdatesAsync(bool isSilent)
    {
        if (UpdateService.IsRunningAsUwpOrMsix())
        {
            if (!isSilent)
            {
                UpdateService.OpenMicrosoftStorePage();
            }
            return;
        }

        if (!isSilent)
        {
            new UpdateDialog(this, _settings, preloadedResult: null, prepareForUpdateExit: PrepareForUpdateExit).ShowDialog();
            return;
        }

        var result = await UpdateService.CheckForUpdateAsync(_settings.UpdateFeedUrl);
        if (result.Status != UpdateCheckStatus.UpdateAvailable)
            return;

        if (UpdateService.IsVersionSkipped(_settings.SkippedUpdateVersion, result.LatestTagName))
            return;

        if (!IsLoaded || !IsVisible)
            return;

        new UpdateDialog(this, _settings, preloadedResult: result, prepareForUpdateExit: PrepareForUpdateExit).ShowDialog();
    }

    /// <summary>
    /// Hỏi lưu dự án (nếu IsDirty == true) trước khi thoát ứng dụng để cài đặt bản cập nhật mới.
    /// Trả về true nếu sẵn sàng đóng ứng dụng cài đặt, false nếu người dùng bấm Hủy.
    /// </summary>
    private bool PrepareForUpdateExit()
    {
        FlushPendingPlcHistorySnapshot();
        if (!_isDirty) return true;

        var choice = ConfirmSaveDialog.ShowPrompt(this);
        if (choice == UnsavedExitChoice.Cancel)
            return false;

        if (choice == UnsavedExitChoice.Save && !TrySaveCircuit())
            return false;

        _isDirty = false;
        UpdateProjectTitleDisplay();
        return true;
    }

    private void UpdateProjectTitleDisplay()
    {
        string baseTitle = string.IsNullOrWhiteSpace(_openedFileName)
            ? LocalizationManager.Get("Str.Project.Untitled")
            : _openedFileName;
        TxtProjectName.Text = _isDirty ? $"{baseTitle} *" : baseTitle;
    }

    // =========================================================================
    // THƯ VIỆN THIẾT BỊ BÊN TRÁI (6 NHÓM + NÚT THU GỌN ◀ / ▶)
    // =========================================================================

    private void OnTogglePaletteClick(object sender, RoutedEventArgs e)
    {
        _isPaletteCollapsed = !_isPaletteCollapsed;
        if (_isPaletteCollapsed)
        {
            PaletteColumn.Width = new GridLength(38);
            PaletteExpandedPanel.Visibility = Visibility.Collapsed;
            PaletteCollapsedRail.Visibility = Visibility.Visible;
        }
        else
        {
            double w = ActualWidth > 100 ? ActualWidth : Width;
            double targetPaletteW = w < 1020 ? 228 : (w < 1240 ? 256 : 290);
            PaletteColumn.Width = new GridLength(targetPaletteW);
            PaletteExpandedPanel.Visibility = Visibility.Visible;
            PaletteCollapsedRail.Visibility = Visibility.Collapsed;
        }
    }

    private void BuildPaletteItems()
    {
        PaletteContainer.Children.Clear();

        (ComponentCategory Cat, string HeaderKey)[] groups =
        [
            (ComponentCategory.PowerSource, "Str.Cat.PowerSource"),
            (ComponentCategory.SwitchingAndControl, "Str.Cat.Switching"),
            (ComponentCategory.Relay, "Str.Cat.Relay"),
            (ComponentCategory.Sensor, "Str.Cat.Sensor"),
            (ComponentCategory.Meter, "Str.Cat.Meter"),
            (ComponentCategory.Load, "Str.Cat.Load"),
            (ComponentCategory.ProgrammableControl, "Str.Cat.Programmable")
        ];

        foreach (var (cat, headerKey) in groups)
        {
            var sectionHeader = new TextBlock
            {
                Text = LocalizationManager.Get(headerKey),
                FontSize = 10.6,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(4, 10, 4, 5)
            };
            sectionHeader.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            PaletteContainer.Children.Add(sectionHeader);

            foreach (var item in ComponentRegistry.Items.Where(x => x.Category == cat))
            {
                PaletteContainer.Children.Add(CreatePaletteCard(item));
            }
        }
    }

    private UIElement CreatePaletteCard(PaletteItemDescriptor item)
    {
        var accentBrush = (Brush)new BrushConverter().ConvertFromString(item.AccentHex)!;

        var card = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(0, 0, 0, 5),
            Cursor = Cursors.Hand,
            Tag = item
        };
        card.SetResourceReference(Border.BackgroundProperty, "CardBgBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "BorderSubtleBrush");

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var badge = new Border
        {
            BorderBrush = accentBrush,
            BorderThickness = new Thickness(1.3),
            CornerRadius = new CornerRadius(5),
            Height = 30,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = item.BadgeText,
                Foreground = accentBrush,
                FontSize = 9.2,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        badge.SetResourceReference(Border.BackgroundProperty, "SubtleSurfaceBrush");
        Grid.SetColumn(badge, 0);

        var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var titleTb = new TextBlock { Text = item.Title, FontSize = 11.6, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        titleTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        var subTb = new TextBlock { Text = item.Subtitle, FontSize = 9.9, TextTrimming = TextTrimming.CharacterEllipsis };
        subTb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        textStack.Children.Add(titleTb);
        textStack.Children.Add(subTb);
        Grid.SetColumn(textStack, 1);

        var quickAddBtn = new Button
        {
            Content = "+",
            Width = 24,
            Height = 24,
            Padding = new Thickness(0),
            Margin = new Thickness(5, 0, 0, 0),
            ToolTip = LocalizationManager.Get("Str.Palette.QuickAddTip")
        };
        quickAddBtn.SetResourceReference(StyleProperty, "ToolbarButtonStyle");
        quickAddBtn.Click += (_, e) =>
        {
            e.Handled = true;
            PlaceComponentInCenter(item.TypeKey);
        };
        Grid.SetColumn(quickAddBtn, 2);

        grid.Children.Add(badge);
        grid.Children.Add(textStack);
        grid.Children.Add(quickAddBtn);
        card.Child = grid;

        card.MouseEnter += (_, _) =>
        {
            card.SetResourceReference(Border.BackgroundProperty, "CardHoverBrush");
            card.BorderBrush = accentBrush;
        };
        card.MouseLeave += (_, _) =>
        {
            card.SetResourceReference(Border.BackgroundProperty, "CardBgBrush");
            card.SetResourceReference(Border.BorderBrushProperty, "BorderSubtleBrush");
        };

        card.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _paletteDragStart = e.GetPosition(this);
            if (e.ClickCount == 2)
            {
                PlaceComponentInCenter(item.TypeKey);
                e.Handled = true;
            }
        };

        card.MouseMove += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                Vector diff = e.GetPosition(this) - _paletteDragStart;
                if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                    Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
                {
                    var data = new DataObject("WiringSim.ComponentTypeKey", item.TypeKey);
                    DragDrop.DoDragDrop(card, data, DragDropEffects.Copy);
                }
            }
        };

        return card;
    }

    private void PlaceComponentInCenter(string typeKey)
    {
        if (WiringCanvas.CurrentMode != AppMode.Design)
            RbDesignMode.IsChecked = true;

        Point centerScreen = new(WiringCanvas.ActualWidth / 2.0, WiringCanvas.ActualHeight / 2.0);
        WiringCanvas.AddComponentAtScreenPoint(typeKey, centerScreen);
    }

    // =========================================================================
    // TỆP (.JSON), MẠCH MẪU, HOÀN TÁC (UNDO) / LÀM LẠI (REDO) & XÓA
    // =========================================================================

    private void BuildPresetContextMenu()
    {
        PresetContextMenu.Items.Clear();
        foreach (var preset in PresetCircuitFactory.Presets)
        {
            var menuItem = new MenuItem { Header = preset.Name };
            menuItem.Click += (_, _) => LoadPresetCircuit(preset);
            PresetContextMenu.Items.Add(menuItem);
        }
    }

    private void OnPresetMenuButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.ContextMenu is not null)
        {
            btn.ContextMenu.PlacementTarget = btn;
            btn.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            btn.ContextMenu.IsOpen = true;
        }
    }

    private void LoadPresetCircuit(PresetCircuitDefinition preset)
    {
        RbDesignMode.IsChecked = true;
        HideShortCircuitBanner();

        var (comps, wires, schSyms, schWires) = preset.BuildWithSchematic();
        _isApplyingHistory = true;
        WiringCanvas.LoadCircuit(comps, wires, autoFit: true, raiseModified: false);
        _schematicDoc.ReplaceAll(schSyms, schWires);
        WiringCanvas.SetCrossProbeHighlight(null);
        WiringCanvas.SetNetlistIssueHighlight(null);
        _isApplyingHistory = false;
        CloseStaleVfdDialogs(closeAll: true);

        _openedFileName = preset.Name;
        _isDirty = false;
        UpdateProjectTitleDisplay();
        UpdateCircuitStats();
        CancelPendingPlcHistorySnapshot();
        _history.Reset(WiringCanvas.Components, WiringCanvas.Wires, _schematicDoc.Symbols, _schematicDoc.Wires);
        _simEngine.BindCircuit(WiringCanvas.Components, WiringCanvas.Wires);

        if (_schematicWindow is not null)
        {
            _schematicWindow.BindProject(_schematicDoc, () => WiringCanvas.Components, () => WiringCanvas.Wires, WiringCanvas.CurrentMode);
            if (schSyms.Count == 0 && _schematicWindow.IsVisible)
                _schematicWindow.Hide();
            else if (_schematicWindow.IsVisible)
                _schematicWindow.SchematicCanvas.ResetOrFitView();
        }

        _isShowingLanguageMigrationBanner = false;
        BtnGuideSwitchVi.Visibility = Visibility.Collapsed;
        TxtGuideBanner.Text = $"📘 {preset.Name}: {preset.GuideSummary}";
        GuideBanner.Visibility = Visibility.Visible;
        TxtStatusMessage.Text = LocalizationManager.Format("Str.Status.PresetLoaded", preset.Name);

        var presetPlc = WiringCanvas.Components.OfType<PlcControllerComponent>().FirstOrDefault();
        if (presetPlc is not null)
            OpenPlcLadderWindow(presetPlc, openTagTable: false);
        else
            _plcLadderWindow?.Hide();
    }

    private void OnNewCircuitClick(object sender, RoutedEventArgs e)
    {
        if (WiringCanvas.Components.Count > 0 || WiringCanvas.Wires.Count > 0)
        {
            var confirm = MessageBox.Show(
                this,
                LocalizationManager.Get("Str.Dialog.ConfirmNew"),
                LocalizationManager.Get("Str.Dialog.ConfirmTitle"),
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;
        }

        RbDesignMode.IsChecked = true;
        HideShortCircuitBanner();
        GuideBanner.Visibility = Visibility.Collapsed;

        _isApplyingHistory = true;
        WiringCanvas.ClearAll(raiseModified: false);
        _schematicDoc.Clear();
        WiringCanvas.SetCrossProbeHighlight(null);
        WiringCanvas.SetNetlistIssueHighlight(null);
        _isApplyingHistory = false;
        CloseStaleVfdDialogs(closeAll: true);

        _openedFileName = null;
        _isDirty = false;
        UpdateProjectTitleDisplay();
        UpdateCircuitStats();
        CancelPendingPlcHistorySnapshot();
        _history.Reset(WiringCanvas.Components, WiringCanvas.Wires, _schematicDoc.Symbols, _schematicDoc.Wires);
        _schematicWindow?.BindProject(_schematicDoc, () => WiringCanvas.Components, () => WiringCanvas.Wires, WiringCanvas.CurrentMode);
        if (_plcLadderWindow is not null)
        {
            _plcLadderWindow.LadderEditor.BindPlc(null);
            _plcLadderWindow.Hide();
        }
        TxtStatusMessage.Text = LocalizationManager.Get("Str.Status.NewCanvas");
    }

    private void OnSaveJsonClick(object sender, RoutedEventArgs e)
    {
        TrySaveCircuit();
    }

    private bool TrySaveCircuit()
    {
        FlushPendingPlcHistorySnapshot();
        var dlg = new SaveFileDialog
        {
            Title = LocalizationManager.Get("Str.Dialog.SaveTitle"),
            Filter = "WiringSim Circuit (*.json)|*.json",
            FileName = string.IsNullOrWhiteSpace(_openedFileName) ? "Circuit_WiringSim.json" : _openedFileName
        };

        if (dlg.ShowDialog(this) == true)
        {
            try
            {
                string title = Path.GetFileNameWithoutExtension(dlg.FileName);
                CircuitSerializer.SaveToFile(dlg.FileName, WiringCanvas.Components, WiringCanvas.Wires, title, _schematicDoc.Symbols, _schematicDoc.Wires);
                _openedFileName = Path.GetFileName(dlg.FileName);
                _isDirty = false;
                UpdateProjectTitleDisplay();
                TxtStatusMessage.Text = LocalizationManager.Format("Str.Status.SavedFile", dlg.FileName);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, LocalizationManager.Format("Str.Dialog.FileError", ex.Message),
                    LocalizationManager.Get("Str.App.Title"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        return false;
    }

    private void OnOpenJsonClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = LocalizationManager.Get("Str.Dialog.OpenTitle"),
            Filter = "WiringSim Circuit (*.json)|*.json|*.*|*.*"
        };

        if (dlg.ShowDialog(this) == true)
        {
            try
            {
                RbDesignMode.IsChecked = true;
                HideShortCircuitBanner();
                GuideBanner.Visibility = Visibility.Collapsed;

                var (comps, wires, schSyms, schWires, title) = CircuitSerializer.LoadFullFromFile(dlg.FileName);
                _isApplyingHistory = true;
                WiringCanvas.LoadCircuit(comps, wires, autoFit: true, raiseModified: false);
                _schematicDoc.ReplaceAll(schSyms, schWires);
                WiringCanvas.SetCrossProbeHighlight(null);
                WiringCanvas.SetNetlistIssueHighlight(null);
                _isApplyingHistory = false;
                CloseStaleVfdDialogs(closeAll: true);

                _openedFileName = Path.GetFileName(dlg.FileName);
                _isDirty = false;
                UpdateProjectTitleDisplay();
                UpdateCircuitStats();
                CancelPendingPlcHistorySnapshot();
                _history.Reset(WiringCanvas.Components, WiringCanvas.Wires, _schematicDoc.Symbols, _schematicDoc.Wires);
                _simEngine.BindCircuit(WiringCanvas.Components, WiringCanvas.Wires);
                _schematicWindow?.BindProject(_schematicDoc, () => WiringCanvas.Components, () => WiringCanvas.Wires, WiringCanvas.CurrentMode);

                var loadedPlc = WiringCanvas.Components.OfType<PlcControllerComponent>().FirstOrDefault();
                if (loadedPlc is not null)
                    OpenPlcLadderWindow(loadedPlc, openTagTable: false);
                else
                    _plcLadderWindow?.LadderEditor.BindPlc(null);

                TxtStatusMessage.Text = LocalizationManager.Format("Str.Status.LoadedFile", title, comps.Count, wires.Count);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, LocalizationManager.Format("Str.Dialog.FileError", ex.Message),
                    LocalizationManager.Get("Str.App.Title"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }

    private void OnUndoClick(object sender, RoutedEventArgs e) => PerformUndo();
    private void OnRedoClick(object sender, RoutedEventArgs e) => PerformRedo();
    private void OnDeleteSelectedClick(object sender, RoutedEventArgs e) => WiringCanvas.DeleteSelected();

    private void PerformUndo()
    {
        if (WiringCanvas.CurrentMode != AppMode.Design) return;
        FlushPendingPlcHistorySnapshot();
        var prev = _history.UndoFull();
        if (prev is null) return;

        _isApplyingHistory = true;
        WiringCanvas.LoadCircuit(prev.Value.Components, prev.Value.Wires, autoFit: false, raiseModified: false);
        _schematicDoc.ReplaceAll(prev.Value.SchematicSymbols, prev.Value.SchematicWires);
        _isApplyingHistory = false;
        ResyncFloatingWindowsAfterCircuitReplace();
        _isDirty = true;
        UpdateProjectTitleDisplay();
        UpdateCircuitStats();
        TxtStatusMessage.Text = LocalizationManager.Get("Str.Status.Undone");
    }

    private void PerformRedo()
    {
        if (WiringCanvas.CurrentMode != AppMode.Design) return;
        FlushPendingPlcHistorySnapshot();
        var next = _history.RedoFull();
        if (next is null) return;

        _isApplyingHistory = true;
        WiringCanvas.LoadCircuit(next.Value.Components, next.Value.Wires, autoFit: false, raiseModified: false);
        _schematicDoc.ReplaceAll(next.Value.SchematicSymbols, next.Value.SchematicWires);
        _isApplyingHistory = false;
        ResyncFloatingWindowsAfterCircuitReplace();
        _isDirty = true;
        UpdateProjectTitleDisplay();
        UpdateCircuitStats();
        TxtStatusMessage.Text = LocalizationManager.Get("Str.Status.Redone");
    }

    private void CloseStaleVfdDialogs(bool closeAll)
    {
        var liveIds = closeAll
            ? new HashSet<string>()
            : WiringCanvas.Components.OfType<VfdComponent>().Select(v => v.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var kv in _openVfdDialogs.ToList())
        {
            if (closeAll || !liveIds.Contains(kv.Key) || !ReferenceEquals(kv.Value.TargetVfd, WiringCanvas.Components.FirstOrDefault(c => c.Id == kv.Key)))
            {
                try { kv.Value.Close(); } catch { }
                _openVfdDialogs.Remove(kv.Key);
            }
        }
    }

    private void ResyncFloatingWindowsAfterCircuitReplace()
    {
        CloseStaleVfdDialogs(closeAll: false);
        if (_plcLadderWindow is not null)
        {
            string? oldId = _plcLadderWindow.LadderEditor.ActivePlc?.Id;
            var matched = (!string.IsNullOrEmpty(oldId)
                ? WiringCanvas.Components.OfType<PlcControllerComponent>().FirstOrDefault(p => p.Id == oldId)
                : null) ?? WiringCanvas.Components.OfType<PlcControllerComponent>().FirstOrDefault();

            _plcLadderWindow.LadderEditor.BindPlc(matched);
            _plcLadderWindow.UpdateWindowHeaderText();
        }
        _schematicWindow?.BindProject(_schematicDoc, () => WiringCanvas.Components, () => WiringCanvas.Wires, WiringCanvas.CurrentMode);
    }

    // =========================================================================
    // CHẾ ĐỘ, MÀU DÂY, KIỂU DÂY & CẢNH BÁO
    // =========================================================================

    private void OnModeRadioChecked(object sender, RoutedEventArgs e)
    {
        if (!_isUiInitialized) return;

        if (RbSimulationMode.IsChecked == true)
        {
            FlushPendingPlcHistorySnapshot();
            WiringCanvas.SetMode(AppMode.Simulation);
            _simEngine.BindCircuit(WiringCanvas.Components, WiringCanvas.Wires);
            _simEngine.Start();

            ModeStatusBadge.SetResourceReference(Border.BackgroundProperty, "AccentSuccessFillBrush");
            TxtModeBadge.Text = LocalizationManager.Get("Str.Badge.Simulate");
            PaletteContainer.IsEnabled = false;
            PaletteContainer.Opacity = 0.45;
            BtnUndo.IsEnabled = false;
            BtnRedo.IsEnabled = false;
            BtnDeleteSelected.IsEnabled = false;
            _plcLadderWindow?.LadderEditor.SetSimulationMode(true);
            _schematicWindow?.SetMode(AppMode.Simulation);
            TxtStatusMessage.Text = LocalizationManager.Get("Str.Status.ModeSim");
        }
        else
        {
            _simEngine.Stop();
            HideShortCircuitBanner();
            WiringCanvas.SetMode(AppMode.Design);

            ModeStatusBadge.SetResourceReference(Border.BackgroundProperty, "AccentPrimaryFillBrush");
            TxtModeBadge.Text = LocalizationManager.Get("Str.Badge.Design");
            PaletteContainer.IsEnabled = true;
            PaletteContainer.Opacity = 1.0;
            BtnUndo.IsEnabled = _history.CanUndo;
            BtnRedo.IsEnabled = _history.CanRedo;
            BtnDeleteSelected.IsEnabled = WiringCanvas.HasSelection;
            _plcLadderWindow?.LadderEditor.SetSimulationMode(false);
            _schematicWindow?.SetMode(AppMode.Design);
            TxtStatusMessage.Text = LocalizationManager.Get("Str.Status.ModeDesign");
        }
    }

    private void OnWireGaugeChecked(object sender, RoutedEventArgs e)
    {
        if (!_isUiInitialized) return;
        WiringCanvas.ActiveWireStrokeWidth = RbWirePower.IsChecked == true
            ? WireModel.DefaultPowerStrokeWidth
            : WireModel.DefaultControlStrokeWidth;
    }

    private void OnWireColorChecked(object sender, RoutedEventArgs e)
    {
        if (!_isUiInitialized) return;

        if (RbWireRed.IsChecked == true) WiringCanvas.ActiveWireColor = WireColorPreset.Red_L1_DCPlus;
        else if (RbWireYellow.IsChecked == true) WiringCanvas.ActiveWireColor = WireColorPreset.Yellow_L2;
        else if (RbWireBlue.IsChecked == true) WiringCanvas.ActiveWireColor = WireColorPreset.Blue_L3;
        else if (RbWireBlack.IsChecked == true) WiringCanvas.ActiveWireColor = WireColorPreset.Black_N_DCMinus;
        else if (RbWireGreen.IsChecked == true) WiringCanvas.ActiveWireColor = WireColorPreset.Green_PE;
    }

    private void OnToggleWireStyleClick(object sender, RoutedEventArgs e)
    {
        var next = WiringCanvas.RoutingStyle == WireRoutingStyle.Orthogonal
            ? WireRoutingStyle.Curved
            : WireRoutingStyle.Orthogonal;

        WiringCanvas.SetRoutingStyle(next);
        UpdateWireStyleButtonText();
    }

    private void UpdateWireStyleButtonText()
    {
        bool isOrtho = WiringCanvas.RoutingStyle == WireRoutingStyle.Orthogonal;
        if (IconWireStylePath is not null && TryFindResource(isOrtho ? "Icon.WireOrtho" : "Icon.WireCurved") is Geometry geo)
        {
            IconWireStylePath.Data = geo;
        }
        string modeName = LocalizationManager.Get(isOrtho ? "Str.Toolbar.WireOrthogonal" : "Str.Toolbar.WireCurved");
        BtnWireStyle.ToolTip = $"{modeName} — {LocalizationManager.Get("Str.Toolbar.WireStyleTip")}";
    }

    private void ShowShortCircuitBanner(ShortCircuitFaultInfo fault)
    {
        GuideBanner.Visibility = Visibility.Collapsed;
        TxtAlertBannerTitle.Text = fault.Title;
        TxtFaultReason.Text = fault.DetailMessage;
        TxtFaultLocation.Text = fault.LocationDescription;
        ShortCircuitBanner.Visibility = Visibility.Visible;
        WiringCanvas.SetFaultOverlay(fault);
        TxtStatusMessage.Text = $"{fault.Title} {fault.DetailMessage}";
    }

    private void HideShortCircuitBanner()
    {
        ShortCircuitBanner.Visibility = Visibility.Collapsed;
        _simEngine.ClearFaultAlert();
        WiringCanvas.SetFaultOverlay(null);
    }

    private void ShowLanguageMigrationBanner()
    {
        _isShowingLanguageMigrationBanner = true;
        TxtGuideBanner.Text = LocalizationManager.Get("Str.I18n.MigratedBanner");
        BtnGuideSwitchVi.Content = LocalizationManager.Get("Str.I18n.SwitchToVietnameseBtn");
        BtnGuideSwitchVi.Visibility = Visibility.Visible;
        GuideBanner.Visibility = Visibility.Visible;
    }

    private void HideGuideBanner()
    {
        _isShowingLanguageMigrationBanner = false;
        BtnGuideSwitchVi.Visibility = Visibility.Collapsed;
        GuideBanner.Visibility = Visibility.Collapsed;
    }

    private void OnGuideSwitchToVietnameseClick(object sender, RoutedEventArgs e)
    {
        _settings.Language = "vi";
        _settings.LanguageSchemaVersion = WiringSim.Core.Services.AppSettingsData.CurrentLanguageSchemaVersion;
        LocalizationManager.SetLanguage("vi");
        AppSettingsStore.Save(_settings);
        HideGuideBanner();
    }

    private void OnDismissFaultClick(object sender, RoutedEventArgs e) => HideShortCircuitBanner();
    private void OnCloseGuideBannerClick(object sender, RoutedEventArgs e) => HideGuideBanner();

    private void OnSnapGridChanged(object sender, RoutedEventArgs e)
    {
        if (!_isUiInitialized) return;
        WiringCanvas.SnapToGridEnabled = ChkSnapGrid.IsChecked == true;
    }

    private void OnZoomInClick(object sender, RoutedEventArgs e) => WiringCanvas.ZoomByStep(1.18);
    private void OnZoomOutClick(object sender, RoutedEventArgs e) => WiringCanvas.ZoomByStep(1.0 / 1.18);
    private void OnZoomFitClick(object sender, RoutedEventArgs e) => WiringCanvas.ResetOrFitView();

    private void UpdateCircuitStats()
    {
        int deviceCount = WiringCanvas.Components.Count(c => c is not WireJunctionComponent);
        TxtCircuitStats.Text = LocalizationManager.Format("Str.Status.StatsFormat", deviceCount, WiringCanvas.Wires.Count);
    }
}
