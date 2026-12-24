using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WiringSim.Models;
using WiringSim.Models.Enums;
using WiringSim.Models.Schematic;
using WiringSim.Simulation;
using WiringSim.UI.Helpers;
using WiringSim.UI.Services;

namespace WiringSim.UI.Dialogs;

/// <summary>
/// Cửa sổ nổi Mạch nguyên lý (Schematic Editor Window) chuẩn IEC 60617.
/// Hoạt động song song và đồng bộ 2 chiều với Mạch đi dây thực tế trên MainWindow.
/// </summary>
public partial class SchematicWindow : Window
{
    private bool _allowRealClose;
    private bool _isPaletteCollapsed;
    private bool _isUpdatingQuickLink;
    private Point _paletteDragStart;

    private Func<IReadOnlyList<ElectricalComponent>> _wiringComponentsProvider = static () => Array.Empty<ElectricalComponent>();
    private Func<IReadOnlyList<WireModel>> _wiringWiresProvider = static () => Array.Empty<WireModel>();

    public event Action? SchematicModified;
    public event Action? UserInteractedInSimulation;
    public event Action<string?>? CrossProbeComponentRequested;
    public event Action<NetlistIssueItem?>? NetlistIssueSelected;

    public SchematicWindow()
    {
        InitializeComponent();

        WindowChromeHelper.Attach(
            this,
            OuterWindowBorder,
            TitleBarBorder,
            StatusBarBorder,
            BtnMaximizeRestore,
            preferredWidth: 1180,
            preferredHeight: 760,
            nominalMinWidth: 700,
            nominalMinHeight: 480);

        BuildPalette();

        SchematicCanvas.ZoomChanged += z => TxtZoomInfo.Text = $"{Math.Round(z * 100)}%";
        SchematicCanvas.StatusMessageChanged += msg => TxtStatusInfo.Text = msg;
        SchematicCanvas.SchematicModified += () => SchematicModified?.Invoke();
        SchematicCanvas.UserInteractedInSimulation += () => UserInteractedInSimulation?.Invoke();
        SchematicCanvas.SymbolSelected += OnCanvasSymbolSelected;

        ThemeManager.ThemeChanged += OnThemeChanged;
        LocalizationManager.LanguageChanged += OnLanguageChanged;
        OnThemeChanged();
    }

    public void BindProject(
        SchematicDocument document,
        Func<IReadOnlyList<ElectricalComponent>> wiringComponentsProvider,
        Func<IReadOnlyList<WireModel>> wiringWiresProvider,
        AppMode currentMode)
    {
        _wiringComponentsProvider = wiringComponentsProvider;
        _wiringWiresProvider = wiringWiresProvider;
        SchematicCanvas.BindSource(document, wiringComponentsProvider);
        SetMode(currentMode);
        NetlistResultPanel.Visibility = Visibility.Collapsed;
        QuickLinkBar.Visibility = Visibility.Collapsed;
    }

    public void PresentWindow(bool fitView = true)
    {
        bool wasHidden = !IsVisible;
        if (wasHidden) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        WindowChromeHelper.FitWindowToCurrentWorkArea(this, 1180, 760, 700, 480, fillRatio: 0.88, recenter: wasHidden);
        if (fitView)
        {
            Dispatcher.BeginInvoke(new Action(() => SchematicCanvas.ResetOrFitView()),
                System.Windows.Threading.DispatcherPriority.Loaded);
        }
        Activate();
    }

    public void SetMode(AppMode mode)
    {
        SchematicCanvas.SetMode(mode);
        bool isDesign = mode == AppMode.Design;
        BtnRotateCw.IsEnabled = isDesign;
        BtnDelete.IsEnabled = isDesign;
        PaletteContainer.IsEnabled = isDesign;
        if (!isDesign)
            QuickLinkBar.Visibility = Visibility.Collapsed;

        ModeBadge.SetResourceReference(Border.BackgroundProperty, isDesign ? "AccentPrimaryFillBrush" : "AccentSuccessFillBrush");
        TxtModeBadge.Text = LocalizationManager.Get(isDesign ? "Str.Badge.Design" : "Str.Badge.Simulate");
    }

    public void RefreshVisuals()
    {
        if (IsVisible)
            SchematicCanvas.InvalidateVisual();
    }

    public void SetCrossProbedComponent(string? componentId)
    {
        SchematicCanvas.SetCrossProbedComponentId(componentId);
    }

    public NetlistCheckResult RunNetlistCheckAndDisplay()
    {
        var result = WiringNetlistChecker.Check(
            SchematicCanvas.Document.Symbols,
            SchematicCanvas.Document.Wires,
            _wiringComponentsProvider(),
            _wiringWiresProvider());

        DisplayNetlistResult(result);
        return result;
    }

    public void DisplayNetlistResult(NetlistCheckResult result)
    {
        NetlistResultPanel.Visibility = Visibility.Visible;
        TxtNetlistSummary.Text = result.SummaryText;

        if (result.Status == NetlistCheckStatus.Passed)
        {
            NetlistBanner.SetResourceReference(Border.BackgroundProperty, "AccentSuccessFillBrush");
            TxtNetlistSummary.Foreground = Brushes.White;
        }
        else if (result.Status == NetlistCheckStatus.EmptySchematic)
        {
            NetlistBanner.SetResourceReference(Border.BackgroundProperty, "SubtleSurfaceBrush");
            TxtNetlistSummary.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        }
        else
        {
            NetlistBanner.SetResourceReference(Border.BackgroundProperty, "AccentDangerFillBrush");
            TxtNetlistSummary.Foreground = Brushes.White;
        }

        LstNetlistIssues.Items.Clear();
        if (result.IsPassed)
        {
            var okRow = new TextBlock
            {
                Text = LocalizationManager.Get("Str.Sch.Netlist.AllMatchHint"),
                FontSize = 11.5,
                Margin = new Thickness(6, 6, 6, 6)
            };
            okRow.SetResourceReference(TextBlock.ForegroundProperty, "AccentGreenBrush");
            LstNetlistIssues.Items.Add(okRow);
            SchematicCanvas.HighlightNetlistIssue(null);
            NetlistIssueSelected?.Invoke(null);
            return;
        }

        foreach (var issue in result.Issues)
        {
            string badgeResourceKey = issue.Kind switch
            {
                NetlistIssueKind.MissingConnection => "AccentDangerFillBrush",
                NetlistIssueKind.ExtraConnection => "AccentWarningFillBrush",
                _ => "AccentPrimaryFillBrush"
            };

            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2) };
            var badge = new Border
            {
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6, 1.5, 6, 1.5),
                Margin = new Thickness(0, 0, 8, 0),
                Child = new TextBlock
                {
                    Text = issue.BadgeText,
                    FontSize = 9.8,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White
                }
            };
            badge.SetResourceReference(Border.BackgroundProperty, badgeResourceKey);
            var desc = new TextBlock
            {
                Text = issue.Description,
                FontSize = 11.4,
                VerticalAlignment = VerticalAlignment.Center
            };
            desc.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");

            sp.Children.Add(badge);
            sp.Children.Add(desc);
            LstNetlistIssues.Items.Add(new ListBoxItem { Content = sp, Tag = issue });
        }
    }

    public void ForceClose()
    {
        _allowRealClose = true;
        ThemeManager.ThemeChanged -= OnThemeChanged;
        LocalizationManager.LanguageChanged -= OnLanguageChanged;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowRealClose)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    // =========================================================================
    // THANH THƯ VIỆN KÝ HIỆU IEC 60617 & THANH LIÊN KẾT NHANH
    // =========================================================================

    private void BuildPalette()
    {
        PaletteContainer.Children.Clear();
        (SchematicSymbolCategory Cat, string Key)[] groups =
        [
            (SchematicSymbolCategory.PowerAndProtection, "Str.Sch.Cat.Power"),
            (SchematicSymbolCategory.ControlContacts, "Str.Sch.Cat.Contacts"),
            (SchematicSymbolCategory.CoilsAndLoads, "Str.Sch.Cat.CoilsLoads")
        ];

        foreach (var (cat, key) in groups)
        {
            var hdr = new TextBlock
            {
                Text = LocalizationManager.Get(key),
                FontSize = 10.2,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(4, 8, 4, 4)
            };
            hdr.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            PaletteContainer.Children.Add(hdr);

            foreach (var item in SchematicComponentLinkHelper.PaletteItems.Where(i => i.Category == cat))
                PaletteContainer.Children.Add(CreatePaletteCard(item));
        }
    }

    private UIElement CreatePaletteCard(SchematicPaletteDescriptor item)
    {
        var accent = Controls.SchematicRenderer.Solid(item.AccentHex);
        var card = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(7, 5, 7, 5),
            Margin = new Thickness(0, 0, 0, 4),
            Cursor = Cursors.Hand
        };
        card.SetResourceReference(Border.BackgroundProperty, "CardBgBrush");
        card.SetResourceReference(Border.BorderBrushProperty, "BorderSubtleBrush");

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var badge = new Border
        {
            BorderBrush = accent,
            BorderThickness = new Thickness(1.2),
            CornerRadius = new CornerRadius(4),
            Height = 24,
            Margin = new Thickness(0, 0, 7, 0),
            Child = new TextBlock
            {
                Text = item.BadgeText,
                Foreground = accent,
                FontSize = 8.8,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        badge.SetResourceReference(Border.BackgroundProperty, "SubtleSurfaceBrush");
        Grid.SetColumn(badge, 0);

        var title = new TextBlock
        {
            Text = item.Title,
            FontSize = 10.8,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        Grid.SetColumn(title, 1);

        var addBtn = new Button
        {
            Content = "+",
            Width = 22, Height = 22, Padding = new Thickness(0),
            Margin = new Thickness(4, 0, 0, 0)
        };
        addBtn.SetResourceReference(StyleProperty, "ToolbarButtonStyle");
        addBtn.Click += (_, e) =>
        {
            e.Handled = true;
            SchematicCanvas.AddSymbolAtScreenPoint(item.SymbolType, new Point(SchematicCanvas.ActualWidth / 2.0, SchematicCanvas.ActualHeight / 2.0));
        };
        Grid.SetColumn(addBtn, 2);

        grid.Children.Add(badge);
        grid.Children.Add(title);
        grid.Children.Add(addBtn);
        card.Child = grid;

        card.PreviewMouseLeftButtonDown += (_, e) =>
        {
            _paletteDragStart = e.GetPosition(this);
            if (e.ClickCount == 2)
            {
                SchematicCanvas.AddSymbolAtScreenPoint(item.SymbolType, new Point(SchematicCanvas.ActualWidth / 2.0, SchematicCanvas.ActualHeight / 2.0));
                e.Handled = true;
            }
        };
        card.MouseMove += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed && SchematicCanvas.CurrentMode == AppMode.Design)
            {
                Vector diff = e.GetPosition(this) - _paletteDragStart;
                if (Math.Abs(diff.X) > SystemParameters.MinimumHorizontalDragDistance ||
                    Math.Abs(diff.Y) > SystemParameters.MinimumVerticalDragDistance)
                {
                    var data = new DataObject("WiringSim.SchematicSymbolType", item.SymbolType);
                    DragDrop.DoDragDrop(card, data, DragDropEffects.Copy);
                }
            }
        };

        return card;
    }

    private void OnCanvasSymbolSelected(SchematicSymbol? sym)
    {
        CrossProbeComponentRequested?.Invoke(sym?.LinkedComponentId);

        if (SchematicCanvas.CurrentMode != AppMode.Design || sym is null || sym.IsJunction)
        {
            QuickLinkBar.Visibility = Visibility.Collapsed;
            return;
        }

        _isUpdatingQuickLink = true;
        try
        {
            QuickLinkBar.Visibility = Visibility.Visible;
            CboLinkComponent.Items.Clear();
            CboLinkPins.Items.Clear();

            var compatible = SchematicComponentLinkHelper.GetCompatibleComponents(sym.SymbolType, _wiringComponentsProvider());
            int selectedCompIdx = -1;
            for (int i = 0; i < compatible.Count; i++)
            {
                var c = compatible[i];
                CboLinkComponent.Items.Add(new ComboBoxItem { Content = $"{c.DisplayName} ({c.TypeKey})", Tag = c });
                if (string.Equals(c.Id, sym.LinkedComponentId, StringComparison.OrdinalIgnoreCase))
                    selectedCompIdx = i;
            }
            CboLinkComponent.SelectedIndex = selectedCompIdx;

            if (selectedCompIdx >= 0)
                PopulateQuickLinkPins(sym, compatible[selectedCompIdx]);
        }
        finally
        {
            _isUpdatingQuickLink = false;
        }
    }

    private void PopulateQuickLinkPins(SchematicSymbol sym, ElectricalComponent comp)
    {
        CboLinkPins.Items.Clear();
        var presets = SchematicComponentLinkHelper.GetPinMappingPresets(sym.SymbolType, comp);
        int selectedPinIdx = 0;
        for (int i = 0; i < presets.Count; i++)
        {
            var pr = presets[i];
            CboLinkPins.Items.Add(new ComboBoxItem { Content = pr.Label, Tag = pr });
            bool match = sym.Pins.All(p =>
                pr.PinIdToTerminalId.TryGetValue(p.Id, out var tid) &&
                string.Equals(p.LinkedTerminalId, tid, StringComparison.OrdinalIgnoreCase));
            if (match) selectedPinIdx = i;
        }
        if (CboLinkPins.Items.Count > 0)
            CboLinkPins.SelectedIndex = selectedPinIdx;
    }

    private void OnQuickLinkComponentChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingQuickLink || SchematicCanvas.SelectedSymbol is not { } sym) return;
        if (CboLinkComponent.SelectedItem is ComboBoxItem { Tag: ElectricalComponent comp })
        {
            _isUpdatingQuickLink = true;
            try
            {
                PopulateQuickLinkPins(sym, comp);
                if (CboLinkPins.SelectedItem is ComboBoxItem { Tag: SchematicPinMappingPreset preset })
                {
                    SchematicComponentLinkHelper.ApplyLink(sym, comp, preset);
                    CrossProbeComponentRequested?.Invoke(comp.Id);
                    SchematicModified?.Invoke();
                    SchematicCanvas.InvalidateVisual();
                }
            }
            finally { _isUpdatingQuickLink = false; }
        }
    }

    private void OnQuickLinkPinsChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingQuickLink || SchematicCanvas.SelectedSymbol is not { } sym) return;
        if (CboLinkComponent.SelectedItem is ComboBoxItem { Tag: ElectricalComponent comp } &&
            CboLinkPins.SelectedItem is ComboBoxItem { Tag: SchematicPinMappingPreset preset })
        {
            SchematicComponentLinkHelper.ApplyLink(sym, comp, preset);
            SchematicModified?.Invoke();
            SchematicCanvas.InvalidateVisual();
        }
    }

    private void OnQuickUnlinkClick(object sender, RoutedEventArgs e)
    {
        if (SchematicCanvas.SelectedSymbol is not { } sym) return;
        SchematicComponentLinkHelper.ClearLink(sym);
        OnCanvasSymbolSelected(sym);
        SchematicModified?.Invoke();
        SchematicCanvas.InvalidateVisual();
    }

    // =========================================================================
    // SỰ KIỆN NÚT ĐIỀU KHIỂN
    // =========================================================================

    private void OnNetlistCheckClick(object sender, RoutedEventArgs e) => RunNetlistCheckAndDisplay();

    private void OnCloseNetlistPanelClick(object sender, RoutedEventArgs e)
    {
        NetlistResultPanel.Visibility = Visibility.Collapsed;
        SchematicCanvas.HighlightNetlistIssue(null);
        NetlistIssueSelected?.Invoke(null);
    }

    private void OnNetlistIssueSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var issue = (LstNetlistIssues.SelectedItem as ListBoxItem)?.Tag as NetlistIssueItem;
        SchematicCanvas.HighlightNetlistIssue(issue);
        NetlistIssueSelected?.Invoke(issue);
    }

    private void OnTogglePaletteClick(object sender, RoutedEventArgs e)
    {
        _isPaletteCollapsed = !_isPaletteCollapsed;
        if (_isPaletteCollapsed)
        {
            PaletteCol.Width = new GridLength(36);
            TxtPaletteHeader.Visibility = Visibility.Collapsed;
            PaletteScroll.Visibility = Visibility.Collapsed;
            BtnTogglePalette.Content = "▶";
        }
        else
        {
            PaletteCol.Width = new GridLength(236);
            TxtPaletteHeader.Visibility = Visibility.Visible;
            PaletteScroll.Visibility = Visibility.Visible;
            BtnTogglePalette.Content = "◀";
        }
    }

    private void OnWireColorChecked(object sender, RoutedEventArgs e)
    {
        if (SchematicCanvas is null) return;
        if (RbSchRed.IsChecked == true) SchematicCanvas.ActiveWireColor = WireColorPreset.Red_L1_DCPlus;
        else if (RbSchYellow.IsChecked == true) SchematicCanvas.ActiveWireColor = WireColorPreset.Yellow_L2;
        else if (RbSchBlue.IsChecked == true) SchematicCanvas.ActiveWireColor = WireColorPreset.Blue_L3;
        else if (RbSchBlack.IsChecked == true) SchematicCanvas.ActiveWireColor = WireColorPreset.Black_N_DCMinus;
        else if (RbSchGreen.IsChecked == true) SchematicCanvas.ActiveWireColor = WireColorPreset.Green_PE;
    }

    private void OnRotateCwClick(object sender, RoutedEventArgs e) => SchematicCanvas.RotateSelected(clockwise: true);
    private void OnDeleteClick(object sender, RoutedEventArgs e) => SchematicCanvas.DeleteSelected();
    private void OnFitViewClick(object sender, RoutedEventArgs e) => SchematicCanvas.ResetOrFitView();
    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximizeRestoreClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnThemeChanged()
    {
        ThemeManager.ApplyWindowDwmDarkMode(this, ThemeManager.IsEffectiveDark);
        SchematicCanvas.InvalidateVisual();
    }

    private void OnLanguageChanged()
    {
        BuildPalette();
        SetMode(SchematicCanvas.CurrentMode);
        SchematicCanvas.InvalidateVisual();
    }
}
