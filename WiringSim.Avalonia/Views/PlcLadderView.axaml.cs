using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using WiringSim.Avalonia.Controls;
using WiringSim.Avalonia.Helpers;
using WiringSim.Avalonia.Services;
using WiringSim.Core.Services;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Enums;
using WiringSim.Models.Plc;

namespace WiringSim.Avalonia.Views;

public partial class PlcLadderView : UserControl
{
    private PlcControllerComponent? _plc;
    private int _selectedNetworkIndex;
    private bool _onlineMonitoring = true;

    private LadderBranch? _editingBranch;
    private LadderNode? _editingNode;

    private readonly List<Border> _diChips = new();
    private readonly List<Border> _dqChips = new();

    public event Action? CloseRequested;
    public event Action? ProgramModified;
    public event Action? PlcStateChanged;

    public PlcLadderView()
    {
        InitializeComponent();
        BuildIoChips();
        LocalizationManager.LanguageChanged += RefreshLocalizedTexts;
        SafeAreaService.InsetsChanged += ApplySafeAreaInsets;
        ApplySafeAreaInsets(SafeAreaService.Insets);
        RefreshLocalizedTexts();
    }

    private void ApplySafeAreaInsets(Thickness insets)
    {
        PlcHeaderBorder.Padding = new Thickness(10 + insets.Left, 7 + insets.Top, 10 + insets.Right, 7);
        PlcFooterBorder.Padding = new Thickness(12 + insets.Left, 6, 12 + insets.Right, 6 + insets.Bottom);
    }

    public void BindPlc(PlcControllerComponent plc)
    {
        _plc = plc;
        _selectedNetworkIndex = 0;
        TxtPlcHeader.Text = plc.DisplayName;
        NodeEditorOverlay.IsVisible = false;

        ShowTab(0);
        RebuildNetworksUi();
        RebuildTagsUi();
        RefreshLiveState();
        TxtPlcStatusBar.Text = $"{plc.DisplayName} — {plc.DraftProgram.Networks.Count} Networks, {plc.DraftProgram.Tags.Count} Tags";
    }

    public void RefreshLiveState()
    {
        if (_plc is null) return;

        bool powered = _plc.IsPowered;
        bool running = powered && _plc.CpuState == PlcCpuState.Run;

        TxtCpuBadge.Text = !powered ? "OFF" : (running ? "RUN" : "STOP");
        var dotColor = ComponentRenderer.CreateSolid(!powered ? "#94A3B8" : (running ? "#4ADE80" : "#FBBF24"));
        TxtCpuBadge.Foreground = dotColor;
        CpuStateDot.Background = dotColor;
        CpuStateBadge.Background = ComponentRenderer.CreateSolid(!powered ? "#1E293B" : (running ? "#14532D" : "#78350F"));

        for (int i = 0; i < _diChips.Count && i < _plc.Runtime.Di.Length; i++)
            StyleIoChip(_diChips[i], powered && _plc.Runtime.Di[i], "#15803D", "#4ADE80");

        for (int i = 0; i < _dqChips.Count && i < _plc.Runtime.Dq.Length; i++)
            StyleIoChip(_dqChips[i], powered && _plc.Runtime.Dq[i], "#0284C7", "#38BDF8");

        if (_onlineMonitoring && TabLadderPanel.IsVisible && !NodeEditorOverlay.IsVisible)
            RebuildNetworksUi();

        if (_onlineMonitoring && TabTagsPanel.IsVisible)
            RebuildTagsUi();
    }

    private void OnBackClick(object? sender, RoutedEventArgs e) => CloseRequested?.Invoke();

    private void OnTabLadderClick(object? sender, RoutedEventArgs e) => ShowTab(0);
    private void OnTabTagsClick(object? sender, RoutedEventArgs e) => ShowTab(1);
    private void OnTabIoClick(object? sender, RoutedEventArgs e) => ShowTab(2);

    private void ShowTab(int index)
    {
        TabLadderPanel.IsVisible = index == 0;
        TabTagsPanel.IsVisible = index == 1;
        TabIoPanel.IsVisible = index == 2;

        BtnTabLadder.Classes.Set("PlcBtnActive", index == 0);
        BtnTabTags.Classes.Set("PlcBtnActive", index == 1);
        BtnTabIo.Classes.Set("PlcBtnActive", index == 2);

        if (index == 0) RebuildNetworksUi();
        else if (index == 1) RebuildTagsUi();
        else RefreshLiveState();
    }

    private void OnToggleOnlineClick(object? sender, RoutedEventArgs e)
    {
        _onlineMonitoring = !_onlineMonitoring;
        TxtOnline.Text = _onlineMonitoring ? "Online: ON" : "Online: OFF";
        BtnOnline.Classes.Set("PlcGreen", _onlineMonitoring);
        RebuildNetworksUi();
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
        bool isVi = LocalizationManager.CurrentLanguage == "vi";
        TxtPlcStatusBar.Text = res.Success
            ? (isVi ? $"[OK] Biên dịch thành công: 0 lỗi, {res.WarningCount} cảnh báo." : $"[OK] Compile succeeded: 0 errors, {res.WarningCount} warnings.")
            : (isVi ? $"[ERR] Biên dịch lỗi: {res.ErrorCount} lỗi - {res.Diagnostics.FirstOrDefault()?.Message}" : $"[ERR] Compile failed: {res.ErrorCount} errors - {res.Diagnostics.FirstOrDefault()?.Message}");
    }

    private void OnDownloadClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null) return;
        var res = PlcProgramCompiler.Compile(_plc.DraftProgram);
        _plc.HasCompileError = !res.Success;
        RenderDiagnostics(res);

        bool isVi = LocalizationManager.CurrentLanguage == "vi";
        if (!res.Success)
        {
            TxtPlcStatusBar.Text = isVi
                ? $"[ERR] Không thể nạp vì có {res.ErrorCount} lỗi: {res.Diagnostics.FirstOrDefault()?.Message}"
                : $"[ERR] Download blocked ({res.ErrorCount} errors): {res.Diagnostics.FirstOrDefault()?.Message}";
            ShowTab(2);
            return;
        }

        _plc.CommitDownloadedProgram(_plc.DraftProgram);
        ProgramModified?.Invoke();
        PlcStateChanged?.Invoke();
        RefreshLiveState();
        TxtPlcStatusBar.Text = isVi
            ? $"[OK] Đã nạp {_plc.LoadedProgram.Networks.Count} Network xuống {_plc.DisplayName} (CPU RUN)."
            : $"[OK] Downloaded {_plc.LoadedProgram.Networks.Count} networks to {_plc.DisplayName} (CPU RUN).";
    }

    private void RenderDiagnostics(PlcCompileResult res)
    {
        DiagnosticsHost.Children.Clear();
        if (res.Diagnostics.Count == 0)
        {
            DiagnosticsHost.Children.Add(new TextBlock
            {
                Text = "OK - 0 errors, 0 warnings.",
                FontSize = 11.5,
                Foreground = ComponentRenderer.CreateSolid("#4ADE80")
            });
            return;
        }

        foreach (var d in res.Diagnostics)
        {
            DiagnosticsHost.Children.Add(new TextBlock
            {
                Text = $"{(d.IsError ? "[ERR]" : "[WARN]")} [NW {d.NetworkNumber}] {d.Message}",
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Foreground = ComponentRenderer.CreateSolid(d.IsError ? "#F87171" : "#FBBF24")
            });
        }
    }

    // =========================================================================
    // DỰNG & CHỈNH SỬA LADDER NETWORKS (KÈM ONLINE POWER FLOW XANH LÁ)
    // =========================================================================

    private void OnAddNetworkClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null) return;
        int num = _plc.DraftProgram.Networks.Count + 1;
        _plc.DraftProgram.Networks.Add(new LadderNetwork { Title = $"Network {num}" });
        _selectedNetworkIndex = _plc.DraftProgram.Networks.Count - 1;
        _plc.HasPendingDownload = true;
        ProgramModified?.Invoke();
        RebuildNetworksUi();
    }

    private void OnInsertInstructionClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null || sender is not Button btn || btn.Tag is not string tag) return;
        if (!Enum.TryParse<LadderElementKind>(tag, out var kind)) return;

        if (_plc.DraftProgram.Networks.Count == 0)
            _plc.DraftProgram.Networks.Add(new LadderNetwork { Title = "Network 1" });

        _selectedNetworkIndex = Math.Clamp(_selectedNetworkIndex, 0, _plc.DraftProgram.Networks.Count - 1);
        var nw = _plc.DraftProgram.Networks[_selectedNetworkIndex];

        var node = CreateDefaultNode(kind, _plc.DraftProgram);
        nw.MainBranch.Nodes.Add(node);
        _plc.HasPendingDownload = true;
        ProgramModified?.Invoke();
        RebuildNetworksUi();
    }

    private static LadderNode CreateDefaultNode(LadderElementKind kind, PlcProgramModel prog) => kind switch
    {
        LadderElementKind.ContactNO or LadderElementKind.ContactNC => new LadderNode { Kind = kind, Address = "%I0.0" },
        LadderElementKind.CoilOut or LadderElementKind.CoilSet or LadderElementKind.CoilReset => new LadderNode { Kind = kind, Address = "%Q0.0" },
        LadderElementKind.TimerTON or LadderElementKind.TimerTOF or LadderElementKind.TimerTP =>
            new LadderNode { Kind = kind, Address = prog.AllocateNextDbAddress(), Param1 = "T#3s" },
        LadderElementKind.CounterCTU or LadderElementKind.CounterCTD =>
            new LadderNode { Kind = kind, Address = prog.AllocateNextDbAddress(), Param1 = "5" },
        LadderElementKind.Move => new LadderNode { Kind = kind, DataType = "Int", Param1 = "1", OutputAddress = "%MW2" },
        LadderElementKind.MathAdd => new LadderNode { Kind = kind, DataType = "Int", Param1 = "%MW2", Param2 = "1", OutputAddress = "%MW2" },
        LadderElementKind.CmpEqual or LadderElementKind.CmpGreater =>
            new LadderNode { Kind = kind, DataType = "Int", Param1 = "%MW2", Param2 = "1" },
        _ => new LadderNode { Kind = kind, Address = "%M0.0" }
    };

    private void RebuildNetworksUi()
    {
        NetworksHost.Children.Clear();
        if (_plc is null) return;

        bool live = _onlineMonitoring && _plc.IsPowered && _plc.CpuState == PlcCpuState.Run;

        for (int idx = 0; idx < _plc.DraftProgram.Networks.Count; idx++)
        {
            int capturedIdx = idx;
            var nw = _plc.DraftProgram.Networks[idx];
            bool isSel = idx == _selectedNetworkIndex;

            var card = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = ComponentRenderer.CreateSolid("#111827"),
                BorderBrush = ComponentRenderer.CreateSolid(isSel ? "#38BDF8" : "#273449"),
                BorderThickness = new Thickness(isSel ? 1.8 : 1.0),
                Padding = new Thickness(12, 9)
            };

            var vbox = new StackPanel { Spacing = 8 };

            var hdr = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };
            var selectBtn = new Button
            {
                Content = $"NW {idx + 1}",
                Height = 30,
                Padding = new Thickness(10, 0),
                CornerRadius = new CornerRadius(7),
                FontSize = 11.5,
                FontWeight = FontWeight.Bold,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = ComponentRenderer.CreateSolid(isSel ? "#0284C7" : "#1E293B"),
                Foreground = Brushes.White
            };
            selectBtn.Click += (_, _) => { _selectedNetworkIndex = capturedIdx; RebuildNetworksUi(); };
            Grid.SetColumn(selectBtn, 0);

            var titleBox = new TextBlock
            {
                Text = nw.Title,
                FontSize = 12.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = ComponentRenderer.CreateSolid("#E2E8F0"),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(titleBox, 1);

            var delNwBtn = new Button
            {
                Content = AppIcon.FromResource("Icon.Trash", size: 15, foreground: Brushes.White),
                Height = 30,
                Width = 32,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(7),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = ComponentRenderer.CreateSolid("#7F1D1D"),
                Foreground = Brushes.White
            };
            delNwBtn.Click += (_, _) =>
            {
                if (_plc.DraftProgram.Networks.Count > 1)
                {
                    _plc.DraftProgram.Networks.RemoveAt(capturedIdx);
                    _selectedNetworkIndex = Math.Clamp(_selectedNetworkIndex, 0, _plc.DraftProgram.Networks.Count - 1);
                    _plc.HasPendingDownload = true;
                    ProgramModified?.Invoke();
                    RebuildNetworksUi();
                }
            };
            Grid.SetColumn(delNwBtn, 2);

            hdr.Children.Add(selectBtn);
            hdr.Children.Add(titleBox);
            hdr.Children.Add(delNwBtn);
            vbox.Children.Add(hdr);

            var rungScroll = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            var rungRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            rungRow.Children.Add(new Border
            {
                Width = 4,
                Height = 52,
                CornerRadius = new CornerRadius(2),
                Background = ComponentRenderer.CreateSolid(live ? "#22C55E" : "#38BDF8"),
                Margin = new Thickness(0, 0, 4, 0)
            });

            BuildBranchUi(rungRow, nw.MainBranch, live);

            if (nw.MainBranch.Nodes.Count == 0)
            {
                rungRow.Children.Add(new TextBlock
                {
                    Text = "-- (Chọn NW rồi chạm lệnh phía trên để chèn) --",
                    FontSize = 11.5,
                    Foreground = ComponentRenderer.CreateSolid("#64748B"),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0)
                });
            }

            rungScroll.Content = rungRow;
            vbox.Children.Add(rungScroll);
            card.Child = vbox;
            NetworksHost.Children.Add(card);
        }
    }

    private void BuildBranchUi(StackPanel host, LadderBranch branch, bool live)
    {
        if (_plc is null) return;

        foreach (var node in branch.Nodes)
        {
            if (node.Kind == LadderElementKind.ParallelBlock && node.Branches is { Count: > 0 })
            {
                var parBorder = new Border
                {
                    BorderBrush = ComponentRenderer.CreateSolid("#475569"),
                    BorderThickness = new Thickness(2, 0, 2, 0),
                    Padding = new Thickness(4, 2),
                    Margin = new Thickness(2, 0)
                };
                var parStack = new StackPanel { Spacing = 4 };
                foreach (var sub in node.Branches)
                {
                    var subRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                    BuildBranchUi(subRow, sub, live);
                    parStack.Children.Add(subRow);
                }
                parBorder.Child = parStack;
                host.Children.Add(parBorder);
                continue;
            }

            bool pIn = live && _plc.Runtime.LiveNodePowerIn.TryGetValue(node.Id, out bool vi) && vi;
            bool pOut = live && _plc.Runtime.LiveNodePowerOut.TryGetValue(node.Id, out bool vo) && vo;
            _plc.Runtime.LiveNodeStatusText.TryGetValue(node.Id, out string? liveTxt);

            host.Children.Add(new Border
            {
                Width = 14,
                Height = 2.5,
                Background = ComponentRenderer.CreateSolid(pIn ? "#22C55E" : "#475569"),
                VerticalAlignment = VerticalAlignment.Center
            });

            var capturedBranch = branch;
            var capturedNode = node;
            var (glyph, accent) = FormatNodeGlyph(node);
            var (abs, sym) = _plc.DraftProgram.FormatDisplayPair(node.Address, node.SymbolName);
            string topLabel = !string.IsNullOrWhiteSpace(sym) ? sym : (!string.IsNullOrWhiteSpace(abs) ? abs : node.Param1);
            string subLabel = !string.IsNullOrWhiteSpace(liveTxt) && live
                ? liveTxt!
                : (!string.IsNullOrWhiteSpace(node.OutputAddress) ? $"OUT: {node.OutputAddress}" : node.Param1);

            var boxContent = new StackPanel { Spacing = 1, HorizontalAlignment = HorizontalAlignment.Center };
            if (!string.IsNullOrWhiteSpace(topLabel))
            {
                boxContent.Children.Add(new TextBlock
                {
                    Text = topLabel,
                    FontSize = 10,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = ComponentRenderer.CreateSolid("#93C5FD"),
                    HorizontalAlignment = HorizontalAlignment.Center
                });
            }
            boxContent.Children.Add(new TextBlock
            {
                Text = glyph,
                FontSize = 13,
                FontWeight = FontWeight.Bold,
                FontFamily = AppFonts.JetBrainsMono,
                Foreground = ComponentRenderer.CreateSolid(pOut ? "#4ADE80" : accent),
                HorizontalAlignment = HorizontalAlignment.Center
            });
            if (!string.IsNullOrWhiteSpace(subLabel) && subLabel != topLabel)
            {
                boxContent.Children.Add(new TextBlock
                {
                    Text = subLabel,
                    FontSize = 9.5,
                    FontFamily = AppFonts.JetBrainsMono,
                    Foreground = ComponentRenderer.CreateSolid(pOut ? "#86EFAC" : "#94A3B8"),
                    HorizontalAlignment = HorizontalAlignment.Center
                });
            }

            var nodeBtn = new Button
            {
                Content = boxContent,
                MinWidth = 76,
                Padding = new Thickness(9, 6),
                CornerRadius = new CornerRadius(8),
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = ComponentRenderer.CreateSolid(pOut ? "#14532D" : "#182234"),
                BorderBrush = ComponentRenderer.CreateSolid(pOut ? "#4ADE80" : "#334155"),
                BorderThickness = new Thickness(pOut ? 1.8 : 1.0)
            };
            nodeBtn.Click += (_, _) => OpenNodeEditor(capturedBranch, capturedNode);
            host.Children.Add(nodeBtn);

            host.Children.Add(new Border
            {
                Width = 14,
                Height = 2.5,
                Background = ComponentRenderer.CreateSolid(pOut ? "#22C55E" : "#475569"),
                VerticalAlignment = VerticalAlignment.Center
            });
        }
    }

    private static (string Glyph, string AccentHex) FormatNodeGlyph(LadderNode node) => node.Kind switch
    {
        LadderElementKind.ContactNO => ("-| |-", "#38BDF8"),
        LadderElementKind.ContactNC => ("-|/|-", "#FB923C"),
        LadderElementKind.CoilOut => ("-( )-", "#4ADE80"),
        LadderElementKind.CoilSet => ("-(S)-", "#22C55E"),
        LadderElementKind.CoilReset => ("-(R)-", "#EF4444"),
        LadderElementKind.TimerTON => ("TON", "#D946EF"),
        LadderElementKind.TimerTOF => ("TOF", "#C026D3"),
        LadderElementKind.TimerTP => ("TP", "#E879F9"),
        LadderElementKind.CounterCTU => ("CTU", "#F59E0B"),
        LadderElementKind.CounterCTD => ("CTD", "#F97316"),
        LadderElementKind.Move => ("MOV", "#38BDF8"),
        LadderElementKind.MathAdd => ("ADD", "#60A5FA"),
        LadderElementKind.MathSub => ("SUB", "#60A5FA"),
        LadderElementKind.CmpEqual => ("==", "#FACC15"),
        LadderElementKind.CmpNotEqual => ("<>", "#FACC15"),
        LadderElementKind.CmpGreater => (">", "#FACC15"),
        LadderElementKind.CmpLess => ("<", "#FACC15"),
        _ => (PlcInstructionCatalog.Get(node.Kind)?.Symbol ?? node.Kind.ToString(), "#E2E8F0")
    };

    private void OpenNodeEditor(LadderBranch branch, LadderNode node)
    {
        if (_plc is null) return;
        _editingBranch = branch;
        _editingNode = node;

        TxtNodeEditTitle.Text = $"{PlcInstructionCatalog.Get(node.Kind)?.Symbol ?? node.Kind.ToString()} - Edit";
        TxtEditNodeAddr.Text = node.Address;
        TxtEditNodeP1.Text = node.Param1;
        TxtEditNodeP2.Text = node.Param2;
        TxtEditNodeOut.Text = node.OutputAddress;

        QuickTagChipsHost.Children.Clear();
        foreach (var tag in _plc.DraftProgram.Tags)
        {
            string addr = tag.Address;
            var chip = new Button
            {
                Content = $"{tag.Name} ({addr})",
                Height = 28,
                Padding = new Thickness(8, 0),
                CornerRadius = new CornerRadius(6),
                FontSize = 10.5,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = ComponentRenderer.CreateSolid("#1E293B"),
                Foreground = ComponentRenderer.CreateSolid("#93C5FD")
            };
            chip.Click += (_, _) => TxtEditNodeAddr.Text = addr;
            QuickTagChipsHost.Children.Add(chip);
        }

        NodeEditorOverlay.IsVisible = true;
    }

    private void OnCloseNodeEditClick(object? sender, RoutedEventArgs e)
    {
        NodeEditorOverlay.IsVisible = false;
        _editingBranch = null;
        _editingNode = null;
    }

    private void OnSaveNodeEditClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null || _editingNode is null) return;
        _editingNode.Address = PlcAddressHelper.NormalizeAddress(TxtEditNodeAddr.Text);
        _editingNode.Param1 = (TxtEditNodeP1.Text ?? string.Empty).Trim();
        _editingNode.Param2 = (TxtEditNodeP2.Text ?? string.Empty).Trim();
        _editingNode.OutputAddress = PlcAddressHelper.NormalizeAddress(TxtEditNodeOut.Text);

        var matchTag = _plc.DraftProgram.Tags.FirstOrDefault(t =>
            string.Equals(t.Address, _editingNode.Address, StringComparison.OrdinalIgnoreCase));
        _editingNode.SymbolName = matchTag?.Name ?? string.Empty;

        _plc.HasPendingDownload = true;
        NodeEditorOverlay.IsVisible = false;
        ProgramModified?.Invoke();
        RebuildNetworksUi();
    }

    private void OnDeleteNodeClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null || _editingBranch is null || _editingNode is null) return;
        _editingBranch.Nodes.Remove(_editingNode);
        _plc.HasPendingDownload = true;
        NodeEditorOverlay.IsVisible = false;
        ProgramModified?.Invoke();
        RebuildNetworksUi();
    }

    // =========================================================================
    // QUẢN LÝ BẢNG PLC TAGS
    // =========================================================================

    private void OnAddTagClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null) return;
        string name = (TxtNewTagName.Text ?? string.Empty).Trim();
        string dt = (CboNewTagType.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "Bool";
        string addr = PlcAddressHelper.NormalizeAddress(TxtNewTagAddr.Text);

        if (string.IsNullOrWhiteSpace(addr))
        {
            string? lastAddr = _plc.DraftProgram.Tags.LastOrDefault()?.Address;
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

        _plc.HasPendingDownload = true;
        ProgramModified?.Invoke();
        RebuildTagsUi();
    }

    private void RebuildTagsUi()
    {
        TagsHost.Children.Clear();
        if (_plc is null) return;

        bool live = _onlineMonitoring && _plc.IsPowered;

        for (int i = 0; i < _plc.DraftProgram.Tags.Count; i++)
        {
            int capturedIdx = i;
            var tag = _plc.DraftProgram.Tags[i];
            string liveVal = live ? _plc.Runtime.FormatLiveValueForAddress(_plc.LoadedProgram, tag.Address) : "-";

            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("150,95,70,100,*,Auto"),
                ColumnSpacing = 8
            };

            row.Children.Add(MakeCell(tag.Name, "#F8FAFC", FontWeight.Bold, 0));
            row.Children.Add(MakeCell(tag.Address, "#38BDF8", FontWeight.SemiBold, 1, mono: true));
            row.Children.Add(MakeCell(tag.DataType, "#94A3B8", FontWeight.Normal, 2));
            row.Children.Add(MakeCell(liveVal, live && liveVal == "TRUE" ? "#4ADE80" : "#FACC15", FontWeight.Bold, 3, mono: true));
            row.Children.Add(MakeCell(tag.Comment, "#94A3B8", FontWeight.Normal, 4));

            var delBtn = new Button
            {
                Content = AppIcon.FromResource("Icon.Close", size: 14, foreground: Brushes.White),
                Width = 30,
                Height = 30,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(7),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = ComponentRenderer.CreateSolid("#7F1D1D"),
                Foreground = Brushes.White
            };
            delBtn.Click += (_, _) =>
            {
                _plc.DraftProgram.Tags.RemoveAt(capturedIdx);
                _plc.HasPendingDownload = true;
                ProgramModified?.Invoke();
                RebuildTagsUi();
            };
            Grid.SetColumn(delBtn, 5);
            row.Children.Add(delBtn);

            TagsHost.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = ComponentRenderer.CreateSolid("#111827"),
                BorderBrush = ComponentRenderer.CreateSolid("#273449"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7),
                Child = row
            });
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

    private static Border CreateIoChip(string label) => new()
    {
        Width = 54,
        Height = 32,
        Margin = new Thickness(3),
        CornerRadius = new CornerRadius(7),
        Background = ComponentRenderer.CreateSolid("#1E293B"),
        BorderBrush = ComponentRenderer.CreateSolid("#334155"),
        BorderThickness = new Thickness(1),
        Child = new TextBlock
        {
            Text = label,
            FontSize = 11,
            FontWeight = FontWeight.Bold,
            FontFamily = AppFonts.JetBrainsMono,
            Foreground = ComponentRenderer.CreateSolid("#94A3B8"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        }
    };

    private static void StyleIoChip(Border chip, bool active, string bgHex, string borderHex)
    {
        chip.Background = ComponentRenderer.CreateSolid(active ? bgHex : "#1E293B");
        chip.BorderBrush = ComponentRenderer.CreateSolid(active ? borderHex : "#334155");
        if (chip.Child is TextBlock tb)
            tb.Foreground = ComponentRenderer.CreateSolid(active ? "#FFFFFF" : "#94A3B8");
    }

    private void RefreshLocalizedTexts()
    {
        bool isVi = LocalizationManager.CurrentLanguage == "vi";
        TxtBack.Text = isVi ? "Mạch đi dây" : "Wiring";
        TxtCompile.Text = isVi ? "Biên dịch" : "Compile";
        TxtDownload.Text = isVi ? "Nạp PLC" : "Download";
        TxtAddTag.Text = isVi ? "Thêm Tag" : "Add Tag";
        TxtDelNode.Text = isVi ? "Xóa lệnh" : "Delete";
        TxtCancelNode.Text = isVi ? "Hủy" : "Cancel";
        TxtSaveNode.Text = isVi ? "Lưu" : "Save";
        TxtDiagTitle.Text = isVi ? "NHẬT KÝ BIÊN DỊCH (COMPILER DIAGNOSTICS)" : "COMPILER DIAGNOSTICS";
    }
}
