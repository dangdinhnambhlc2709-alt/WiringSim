using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using WiringSim.Avalonia.Controls;
using WiringSim.Avalonia.Services;
using WiringSim.Core.Services;
using WiringSim.Models;
using WiringSim.Models.Enums;
using WiringSim.Models.Schematic;
using WiringSim.Simulation;

namespace WiringSim.Avalonia.Views;

public partial class SchematicView : UserControl
{
    private SchematicDocument _doc = new();
    private Func<IReadOnlyList<ElectricalComponent>> _componentsProvider = static () => Array.Empty<ElectricalComponent>();
    private Func<IReadOnlyList<WireModel>> _wiresProvider = static () => Array.Empty<WireModel>();

    private bool _updatingLinkCombos;
    private List<ElectricalComponent> _linkCandidates = new();
    private List<SchematicPinMappingPreset> _linkPresets = new();

    public event Action? CloseRequested;
    public event Action? SchematicModified;
    public event Action? UserInteractedInSimulation;

    public SchematicView()
    {
        InitializeComponent();

        SchematicCanvas.SchematicModified += () => SchematicModified?.Invoke();
        SchematicCanvas.SymbolSelected += OnSymbolSelected;
        SchematicCanvas.SelectionChanged += UpdateButtons;
        SchematicCanvas.UserInteractedInSimulation += () => UserInteractedInSimulation?.Invoke();

        SizeChanged += OnViewSizeChanged;

        ApplySafeAreaInsets(SafeAreaService.Insets);
        RefreshLocalizedTexts();
        RefreshTheme();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        LocalizationManager.LanguageChanged -= RefreshLocalizedTexts;
        LocalizationManager.LanguageChanged += RefreshLocalizedTexts;
        ThemeManager.ThemeChanged -= RefreshTheme;
        ThemeManager.ThemeChanged += RefreshTheme;
        SafeAreaService.InsetsChanged -= ApplySafeAreaInsets;
        SafeAreaService.InsetsChanged += ApplySafeAreaInsets;
        ApplySafeAreaInsets(SafeAreaService.Insets);
        RefreshLocalizedTexts();
        RefreshTheme();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        LocalizationManager.LanguageChanged -= RefreshLocalizedTexts;
        ThemeManager.ThemeChanged -= RefreshTheme;
        SafeAreaService.InsetsChanged -= ApplySafeAreaInsets;
    }

    private void OnViewSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        bool wide = e.NewSize.Width >= 800.0;
        IecDrawer.Width = wide ? 340.0 : 290.0;
        NetlistDrawer.Width = wide ? 380.0 : 320.0;
    }

    private void ApplySafeAreaInsets(Thickness insets)
    {
        SchHudGrid.Margin = new Thickness(
            12 + insets.Left,
            10 + insets.Top,
            12 + insets.Right,
            12 + insets.Bottom);

        IecDrawer.Padding = new Thickness(14 + insets.Left, 14 + insets.Top, 10, 14 + insets.Bottom);
        NetlistDrawer.Padding = new Thickness(14, 14 + insets.Top, 10 + insets.Right, 14 + insets.Bottom);
    }

    public void BindProject(
        SchematicDocument document,
        Func<IReadOnlyList<ElectricalComponent>> componentsProvider,
        Func<IReadOnlyList<WireModel>> wiresProvider,
        AppMode mode)
    {
        _doc = document;
        _componentsProvider = componentsProvider;
        _wiresProvider = wiresProvider;
        SchematicCanvas.CurrentMode = mode;
        SchematicCanvas.BindSource(_doc, _componentsProvider);
        NetlistDrawer.IsVisible = false;
        QuickLinkPanel.IsVisible = false;
        UpdateButtons();
    }

    public void SetMode(AppMode mode)
    {
        SchematicCanvas.CurrentMode = mode;
        if (mode == AppMode.Simulation)
            IecDrawer.IsVisible = false;
        UpdateButtons();
        SchematicCanvas.InvalidateVisual();
    }

    public void RefreshVisual() => SchematicCanvas.InvalidateVisual();

    private void OnBackClick(object? sender, RoutedEventArgs e) => CloseRequested?.Invoke();

    private void OnToggleIecDrawerClick(object? sender, RoutedEventArgs e) => IecDrawer.IsVisible = !IecDrawer.IsVisible;

    private void OnCloseIecDrawerClick(object? sender, RoutedEventArgs e) => IecDrawer.IsVisible = false;

    private void OnRotateClick(object? sender, RoutedEventArgs e) => SchematicCanvas.RotateSelected();

    private void OnDeleteClick(object? sender, RoutedEventArgs e) => SchematicCanvas.DeleteSelected();

    private void OnFitClick(object? sender, RoutedEventArgs e) => SchematicCanvas.FitToContent();

    private void OnCloseNetlistClick(object? sender, RoutedEventArgs e)
    {
        NetlistDrawer.IsVisible = false;
        SchematicCanvas.SetHighlightedSymbol(null);
    }

    private void OnRunNetlistCheckClick(object? sender, RoutedEventArgs e)
    {
        RenderNetlistCheckResults();
        NetlistDrawer.IsVisible = true;
    }

    private void RenderNetlistCheckResults()
    {
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        var result = WiringNetlistChecker.Check(_doc.Symbols, _doc.Wires, _componentsProvider(), _wiresProvider());

        TxtNetlistSummary.Text = TextSanitizer.Clean(result.SummaryText);
        if (result.IsPassed)
        {
            NetlistSummaryBanner.Background = ComponentRenderer.CreateSolid(tokens["AccentSuccessFillBrush"]);
            NetlistSummaryBanner.BorderBrush = ComponentRenderer.CreateSolid(tokens["AccentGreenBrush"]);
            TxtNetlistSummary.Foreground = ComponentRenderer.CreateSolid("#FFFFFF");
        }
        else if (result.Status == NetlistCheckStatus.EmptySchematic)
        {
            NetlistSummaryBanner.Background = ComponentRenderer.CreateSolid(tokens["BannerInfoBgBrush"]);
            NetlistSummaryBanner.BorderBrush = ComponentRenderer.CreateSolid(tokens["AccentBlueBrush"]);
            TxtNetlistSummary.Foreground = ComponentRenderer.CreateSolid(tokens["BannerInfoFgBrush"]);
        }
        else
        {
            NetlistSummaryBanner.Background = ComponentRenderer.CreateSolid(tokens["BannerDangerBgBrush"]);
            NetlistSummaryBanner.BorderBrush = ComponentRenderer.CreateSolid(tokens["DangerRedBrush"]);
            TxtNetlistSummary.Foreground = ComponentRenderer.CreateSolid(tokens["BannerDangerFgBrush"]);
        }

        var textBrush = ComponentRenderer.CreateSolid(tokens["TextPrimaryBrush"]);
        var cardBg = ComponentRenderer.CreateSolid(tokens["CardBgBrush"]);
        var cardBorder = ComponentRenderer.CreateSolid(tokens["BorderSubtleBrush"]);

        NetlistIssuesHost.Children.Clear();
        foreach (var issue in result.Issues)
        {
            var captured = issue;
            string badgeHex = issue.Kind switch
            {
                NetlistIssueKind.MissingConnection => tokens["AccentDangerFillBrush"],
                NetlistIssueKind.ExtraConnection => tokens["AccentWarningFillBrush"],
                _ => tokens["AccentPrimaryFillBrush"]
            };

            var stack = new StackPanel { Spacing = 4 };
            stack.Children.Add(new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(7, 2),
                Background = ComponentRenderer.CreateSolid(badgeHex),
                Child = new TextBlock { Text = TextSanitizer.Clean(issue.BadgeText), FontSize = 10, FontWeight = FontWeight.Bold, Foreground = Brushes.White }
            });
            stack.Children.Add(new TextBlock
            {
                Text = TextSanitizer.Clean(issue.Description),
                FontSize = 11.5,
                Foreground = textBrush,
                TextWrapping = TextWrapping.Wrap
            });

            var btn = new Button
            {
                Content = stack,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(10, 8),
                CornerRadius = new CornerRadius(9),
                Background = cardBg,
                BorderBrush = cardBorder,
                BorderThickness = new Thickness(1)
            };
            btn.Click += (_, _) => SchematicCanvas.SetHighlightedSymbol(captured.SchematicSymbolId);
            NetlistIssuesHost.Children.Add(btn);
        }
    }

    private void OnSymbolSelected(SchematicSymbol? sym)
    {
        if (sym is null || sym.IsJunction || SchematicCanvas.CurrentMode != AppMode.Design)
        {
            QuickLinkPanel.IsVisible = false;
            return;
        }

        _updatingLinkCombos = true;
        try
        {
            var comps = _componentsProvider();
            _linkCandidates = SchematicComponentLinkHelper.GetCompatibleComponents(sym.SymbolType, comps);
            TxtQuickLinkTitle.Text = $"{sym.CustomTag}:";

            CboLinkComponent.ItemsSource = _linkCandidates.Select(c => $"{c.DisplayName} ({c.TypeKey})").ToList();
            int idx = _linkCandidates.FindIndex(c => string.Equals(c.Id, sym.LinkedComponentId, StringComparison.OrdinalIgnoreCase));
            CboLinkComponent.SelectedIndex = idx;

            PopulatePresetCombo(sym, idx >= 0 ? _linkCandidates[idx] : null);
            QuickLinkPanel.IsVisible = true;
        }
        finally
        {
            _updatingLinkCombos = false;
        }
    }

    private void PopulatePresetCombo(SchematicSymbol sym, ElectricalComponent? comp)
    {
        if (comp is null)
        {
            _linkPresets = new List<SchematicPinMappingPreset>();
            CboLinkPreset.ItemsSource = Array.Empty<string>();
            CboLinkPreset.SelectedIndex = -1;
            return;
        }

        _linkPresets = SchematicComponentLinkHelper.GetPinMappingPresets(sym.SymbolType, comp);
        CboLinkPreset.ItemsSource = _linkPresets.Select(p => p.Label).ToList();

        int matchedIdx = 0;
        for (int i = 0; i < _linkPresets.Count; i++)
        {
            bool allMatch = _linkPresets[i].PinIdToTerminalId.All(kv =>
                string.Equals(sym.GetPin(kv.Key)?.LinkedTerminalId, kv.Value, StringComparison.OrdinalIgnoreCase));
            if (allMatch) { matchedIdx = i; break; }
        }
        CboLinkPreset.SelectedIndex = _linkPresets.Count > 0 ? matchedIdx : -1;
    }

    private void OnLinkComponentChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_updatingLinkCombos || SchematicCanvas.SelectedSymbol is not { } sym) return;
        int idx = CboLinkComponent.SelectedIndex;
        if (idx < 0 || idx >= _linkCandidates.Count) return;

        var comp = _linkCandidates[idx];
        _updatingLinkCombos = true;
        try
        {
            PopulatePresetCombo(sym, comp);
            if (_linkPresets.Count > 0)
            {
                SchematicComponentLinkHelper.ApplyLink(sym, comp, _linkPresets[0]);
                SchematicModified?.Invoke();
                SchematicCanvas.InvalidateVisual();
            }
        }
        finally
        {
            _updatingLinkCombos = false;
        }
    }

    private void OnLinkPresetChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_updatingLinkCombos || SchematicCanvas.SelectedSymbol is not { } sym) return;
        int cIdx = CboLinkComponent.SelectedIndex;
        int pIdx = CboLinkPreset.SelectedIndex;
        if (cIdx < 0 || cIdx >= _linkCandidates.Count || pIdx < 0 || pIdx >= _linkPresets.Count) return;

        SchematicComponentLinkHelper.ApplyLink(sym, _linkCandidates[cIdx], _linkPresets[pIdx]);
        SchematicModified?.Invoke();
        SchematicCanvas.InvalidateVisual();
    }

    private void OnUnlinkClick(object? sender, RoutedEventArgs e)
    {
        if (SchematicCanvas.SelectedSymbol is not { } sym) return;
        SchematicComponentLinkHelper.ClearLink(sym);
        OnSymbolSelected(sym);
        SchematicModified?.Invoke();
        SchematicCanvas.InvalidateVisual();
    }

    private void BuildIecPalette()
    {
        IecPaletteHost.Children.Clear();
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        var accentBrush = ComponentRenderer.CreateSolid(tokens["AccentBlueBrush"]);
        var textPrimaryBrush = ComponentRenderer.CreateSolid(tokens["TextPrimaryBrush"]);
        var cardBgBrush = ComponentRenderer.CreateSolid(tokens["CardBgBrush"]);
        var cardBorderBrush = ComponentRenderer.CreateSolid(tokens["BorderSubtleBrush"]);

        (SchematicSymbolCategory Cat, string Title, string IconKey)[] groups =
        [
            (SchematicSymbolCategory.PowerAndProtection, LocalizationManager.Get("Str.Sch.AvCatPower"), "Icon.CatPower"),
            (SchematicSymbolCategory.ControlContacts, LocalizationManager.Get("Str.Sch.AvCatControl"), "Icon.CatSwitch"),
            (SchematicSymbolCategory.CoilsAndLoads, LocalizationManager.Get("Str.Sch.AvCatCoils"), "Icon.CatLoad")
        ];

        foreach (var (cat, title, iconKey) in groups)
        {
            var items = SchematicComponentLinkHelper.PaletteItems.Where(p => p.Category == cat).ToList();
            if (items.Count == 0) continue;

            var hdr = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 7,
                Margin = new Thickness(2, 10, 2, 4),
                VerticalAlignment = VerticalAlignment.Center
            };
            hdr.Children.Add(AppIcon.FromResource(iconKey, size: 14, foreground: accentBrush));
            hdr.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 10.6,
                FontWeight = FontWeight.Bold,
                Foreground = accentBrush,
                VerticalAlignment = VerticalAlignment.Center
            });
            IecPaletteHost.Children.Add(hdr);

            foreach (var item in items)
            {
                var captured = item;
                var row = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("52,*"),
                    ColumnSpacing = 10
                };
                var badge = new Border
                {
                    Height = 26,
                    CornerRadius = new CornerRadius(5),
                    Background = ComponentRenderer.CreateSolid(item.AccentHex),
                    Child = new TextBlock
                    {
                        Text = TextSanitizer.Clean(item.BadgeText),
                        FontSize = 9.5,
                        FontWeight = FontWeight.Bold,
                        Foreground = Brushes.White,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                Grid.SetColumn(badge, 0);

                var lbl = new TextBlock
                {
                    Text = item.Title,
                    FontSize = 12,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = textPrimaryBrush,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                Grid.SetColumn(lbl, 1);

                row.Children.Add(badge);
                row.Children.Add(lbl);

                var btn = new Button
                {
                    Content = row,
                    Height = 42,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Padding = new Thickness(10, 0),
                    CornerRadius = new CornerRadius(9),
                    Background = cardBgBrush,
                    BorderBrush = cardBorderBrush,
                    BorderThickness = new Thickness(1)
                };
                btn.Click += (_, _) =>
                {
                    SchematicCanvas.AddSymbolAtViewportCenter(captured.SymbolType);
                    IecDrawer.IsVisible = false;
                };
                IecPaletteHost.Children.Add(btn);
            }
        }
    }

    private void UpdateButtons()
    {
        bool isDesign = SchematicCanvas.CurrentMode == AppMode.Design;
        bool hasSym = SchematicCanvas.SelectedSymbol is not null;
        bool hasAny = hasSym || SchematicCanvas.SelectedWire is not null;

        BtnSchRotate.IsEnabled = isDesign && hasSym;
        BtnSchDelete.IsEnabled = isDesign && hasAny;
        BtnSchRotate.Classes.Set("HudAccent", isDesign && hasSym);
        BtnSchDelete.Classes.Set("HudDanger", isDesign && hasAny);
        BtnToggleIecDrawer.IsEnabled = isDesign;
    }

    private void RefreshTheme()
    {
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        Background = ComponentRenderer.CreateSolid(tokens["AppBgBrush"]);
        IecDrawer.Background = ComponentRenderer.CreateSolid(tokens["MenuBgBrush"]);
        IecDrawer.BorderBrush = ComponentRenderer.CreateSolid(tokens["MenuBorderBrush"]);
        NetlistDrawer.Background = ComponentRenderer.CreateSolid(tokens["MenuBgBrush"]);
        NetlistDrawer.BorderBrush = ComponentRenderer.CreateSolid(tokens["AccentBlueBrush"]);
        QuickLinkPanel.Background = ComponentRenderer.CreateSolid(tokens["SurfaceBgBrush"]);
        QuickLinkPanel.BorderBrush = ComponentRenderer.CreateSolid(tokens["AccentBlueBrush"]);
        TxtQuickLinkTitle.Foreground = ComponentRenderer.CreateSolid(tokens["AccentBlueBrush"]);

        BuildIecPalette();
        if (NetlistDrawer.IsVisible)
            RenderNetlistCheckResults();
        SchematicCanvas.InvalidateVisual();
    }

    private void RefreshLocalizedTexts()
    {
        TxtBtnBack.Text = LocalizationManager.Get("Str.Plc.AvBack");
        TxtToggleIec.Text = LocalizationManager.Get("Str.Sch.AvToggleIec");
        TxtNetlistBtn.Text = LocalizationManager.Get("Str.Sch.AvNetlistBtn");
        TxtSchRotate.Text = LocalizationManager.Get("Str.Av.Rotate");
        TxtSchDelete.Text = LocalizationManager.Get("Str.Toolbar.Delete");
        TxtIecHeader.Text = LocalizationManager.Get("Str.Sch.AvIecHeader");
        TxtIecSub.Text = LocalizationManager.Get("Str.Sch.AvIecSub");
        TxtNetlistTitle.Text = LocalizationManager.Get("Str.Sch.AvNetlistTitle");
        TxtUnlink.Text = LocalizationManager.Get("Str.Sch.AvUnlink");
        BuildIecPalette();
    }
}
