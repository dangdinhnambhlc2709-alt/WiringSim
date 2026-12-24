using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using WiringSim.Avalonia.Controls;
using WiringSim.Avalonia.Helpers;
using WiringSim.Avalonia.Services;
using WiringSim.Core.Services;
using WiringSim.Models.Plc;

namespace WiringSim.Avalonia.Views;

/// <summary>
/// Trình soạn thảo Data Block trên Mobile / Cross-Platform Avalonia (FEAT-002):
/// - Parity đầy đủ với Windows WPF qua <see cref="PlcDataBlockEditorService"/> (Core-First).
/// - Hỗ trợ Global DB CRUD, Instance DB chỉ đọc (R1/BH-09), cảnh báo danh sách tham chiếu
///   khi bật Optimized (BH-06) hoặc xóa DB/Field đang dùng (BH-07), chỉnh tay ByteOffset/BitOffset
///   khi Non-optimized và ẩn khi Optimized (BH-08/R2).
/// - Cập nhật cột Monitor Value tại chỗ 20 Hz không dựng lại Visual Tree (BH-12).
/// - Điều hướng chạm cho mọi dòng chẩn đoán (R3/BH-13) và localization qua Str.Plc.Db* (BH-15).
/// </summary>
public partial class PlcLadderView
{
    private static readonly Regex DiagDbNumberRegex = new(@"%?DB(\d+)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DiagQuotedNameRegex = new(@"""([^""]+)""", RegexOptions.Compiled);

    private int? _selectedDbNumber;
    private bool _selectedDbIsInstance;
    private PlcDataBlock? _editingGlobalDb;
    private PlcDbField? _editingDbField;
    private Action? _pendingDbConfirmAction;
    private bool _updatingDbUi;
    private readonly Dictionary<string, TextBlock> _dbFieldLiveTextBlocks = new(StringComparer.OrdinalIgnoreCase);

    private bool CommitDbMutation(Func<bool> applyMutation)
    {
        if (_plc is null) return false;
        var preSnapshot = _plc.DraftProgram.Clone();
        bool changed;
        try
        {
            changed = applyMutation();
        }
        catch (ArgumentException ex)
        {
            TxtPlcStatusBar.Text = ex.Message;
            return false;
        }

        if (!changed)
            return false;

        _undoStack.AddLast(preSnapshot);
        while (_undoStack.Count > MaxUndoSteps)
            _undoStack.RemoveFirst();
        _redoStack.Clear();
        UpdateUndoRedoButtons();
        NotifyModified();
        return true;
    }

    private static string FormatDbUsageList(IReadOnlyList<PlcDbUsageReference> usages)
    {
        var sb = new StringBuilder();
        int showCount = Math.Min(usages.Count, 12);
        for (int i = 0; i < showCount; i++)
        {
            var u = usages[i];
            string loc = u.LocationKind == "Network" && u.NetworkNumber > 0
                ? $"NW {u.NetworkNumber}"
                : u.LocationKind;
            sb.AppendLine($"• [{loc}] {u.Expression}");
        }
        if (usages.Count > showCount)
            sb.AppendLine($"… (+{usages.Count - showCount})");
        return sb.ToString().TrimEnd();
    }

    private void ShowDbConfirmOverlay(string title, string body, Action onProceed)
    {
        _pendingDbConfirmAction = onProceed;
        TxtDbConfirmTitle.Text = title;
        TxtDbConfirmBody.Text = body;
        TxtDbConfirmCancel.Text = LocalizationManager.Get("Str.Plc.DbConfirmCancel");
        TxtDbConfirmProceed.Text = LocalizationManager.Get("Str.Plc.DbConfirmProceed");
        DbConfirmOverlay.IsVisible = true;
    }

    private void OnDbConfirmCancelClick(object? sender, RoutedEventArgs e)
    {
        _pendingDbConfirmAction = null;
        DbConfirmOverlay.IsVisible = false;
        RebuildDataBlocksUi();
    }

    private void OnDbConfirmProceedClick(object? sender, RoutedEventArgs e)
    {
        var action = _pendingDbConfirmAction;
        _pendingDbConfirmAction = null;
        DbConfirmOverlay.IsVisible = false;
        action?.Invoke();
    }

    private PlcDataBlock? ResolveSelectedGlobalDb()
    {
        if (_plc is null || _selectedDbIsInstance || !_selectedDbNumber.HasValue)
            return null;
        return _plc.DraftProgram.DataBlocks.FirstOrDefault(d =>
            d.Kind == PlcDataBlockKind.Global && d.Number == _selectedDbNumber.Value);
    }

    private void RefreshDbLocalizedTexts()
    {
        TxtTabDataBlocks.Text = LocalizationManager.Get("Str.Plc.TabDb");
        TxtDbAddBtn.Text = LocalizationManager.Get("Str.Plc.DbAdd");
        TxtDbEditBtn.Text = LocalizationManager.Get("Str.Plc.DbEdit");
        TxtDbAddFieldBtn.Text = LocalizationManager.Get("Str.Plc.DbAddField");
        TxtDbDeleteBtn.Text = LocalizationManager.Get("Str.Plc.DbDelete");
        ChkDbOptimized.Content = LocalizationManager.Get("Str.Plc.DbToggleOptimized");
        TxtDbInstanceReadOnlyNote.Text = LocalizationManager.Get("Str.Plc.DbInstanceReadOnlyNote");

        TxtDbOverlaySubtitle.Text = LocalizationManager.Get("Str.Plc.DbDialogSubtitle");
        TxtDbOverlayNameLabel.Text = LocalizationManager.Get("Str.Plc.DbLabelName");
        TxtDbOverlayNumberLabel.Text = LocalizationManager.Get("Str.Plc.DbLabelNumber");
        ChkDbEditOptimized.Content = LocalizationManager.Get("Str.Plc.DbToggleOptimized");
        TxtDbEditOptimizedHint.Text = LocalizationManager.Get("Str.Plc.DbOptimizedHint");
        TxtDbOverlayCancel.Text = LocalizationManager.Get("Str.Plc.DbConfirmCancel");
        TxtDbOverlaySave.Text = LocalizationManager.Get("Str.Plc.DbSave");

        TxtDbFieldNameLabel.Text = LocalizationManager.Get("Str.Plc.DbColName");
        TxtDbFieldTypeLabel.Text = LocalizationManager.Get("Str.Plc.DbColDataType");
        TxtDbFieldOffsetLabel.Text = LocalizationManager.Get("Str.Plc.DbColOffset");
        TxtDbFieldInitLabel.Text = LocalizationManager.Get("Str.Plc.DbColInitialValue");
        ChkDbFieldRetain.Content = LocalizationManager.Get("Str.Plc.DbColRetain");
        TxtDbFieldCommentLabel.Text = LocalizationManager.Get("Str.Plc.DbColComment");
        TxtDbFieldOverlayDelete.Text = LocalizationManager.Get("Str.Plc.DbDeleteField");
        TxtDbFieldOverlayCancel.Text = LocalizationManager.Get("Str.Plc.DbConfirmCancel");
        TxtDbFieldOverlaySave.Text = LocalizationManager.Get("Str.Plc.DbSave");

        TxtDbConfirmCancel.Text = LocalizationManager.Get("Str.Plc.DbConfirmCancel");
        TxtDbConfirmProceed.Text = LocalizationManager.Get("Str.Plc.DbConfirmProceed");
    }

    private void SelectDataBlockInTab(int? dbNumber, string? dbName = null)
    {
        if (_plc is null) return;
        var prog = _plc.DraftProgram;

        PlcDataBlock? matchedGlobal = null;
        if (dbNumber.HasValue)
            matchedGlobal = prog.DataBlocks.FirstOrDefault(d => d.Kind == PlcDataBlockKind.Global && d.Number == dbNumber.Value);
        if (matchedGlobal is null && !string.IsNullOrWhiteSpace(dbName))
            matchedGlobal = prog.DataBlocks.FirstOrDefault(d => d.Kind == PlcDataBlockKind.Global && d.Name.Equals(dbName, StringComparison.OrdinalIgnoreCase));

        if (matchedGlobal is not null)
        {
            _selectedDbNumber = matchedGlobal.Number;
            _selectedDbIsInstance = false;
        }
        else
        {
            var instances = PlcDataBlockEditorService.GetReadOnlyInstanceDataBlocks(prog);
            PlcReadOnlyInstanceDbInfo? matchedInst = null;
            if (dbNumber.HasValue)
                matchedInst = instances.FirstOrDefault(x => x.DbNumber == dbNumber.Value);
            if (matchedInst is null && !string.IsNullOrWhiteSpace(dbName))
                matchedInst = instances.FirstOrDefault(x => x.Name.Equals(dbName, StringComparison.OrdinalIgnoreCase));

            if (matchedInst is not null)
            {
                _selectedDbNumber = matchedInst.DbNumber;
                _selectedDbIsInstance = true;
            }
        }

        ShowTab(3);
    }

    private void SelectDataBlockFromDiagnostic(PlcDiagnostic diag)
    {
        int? dbNum = null;
        string? dbName = null;
        if (!string.IsNullOrWhiteSpace(diag.Message))
        {
            var mNum = DiagDbNumberRegex.Match(diag.Message);
            if (mNum.Success && int.TryParse(mNum.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                dbNum = parsed;

            var mName = DiagQuotedNameRegex.Match(diag.Message);
            if (mName.Success)
            {
                string raw = mName.Groups[1].Value;
                int dot = raw.IndexOf('.');
                dbName = dot > 0 ? raw[..dot] : raw;
            }
        }

        SelectDataBlockInTab(dbNum, dbName);
    }

    private void JumpToDiagnostic(PlcDiagnostic diag)
    {
        if (_plc is null) return;

        bool isDbCode = !string.IsNullOrWhiteSpace(diag.Code) &&
                        diag.Code.StartsWith("E-DB-", StringComparison.OrdinalIgnoreCase);

        // R3 (BH-13): Lỗi E-DB-* không gắn Network (VD: E-DB-003) chuyển sang tab Data Blocks & chọn DB
        if (isDbCode && diag.NetworkNumber <= 0)
        {
            SelectDataBlockFromDiagnostic(diag);
            return;
        }

        // Tìm theo NodeId trước (ưu tiên vị trí phần tử chính xác)
        if (!string.IsNullOrEmpty(diag.NodeId))
        {
            for (int i = 0; i < _plc.DraftProgram.Networks.Count; i++)
            {
                var gNode = _plc.DraftProgram.Networks[i].ResolveEffectiveGraph().FindNode(diag.NodeId);
                if (gNode is not null)
                {
                    _selectedNetworkIndex = i;
                    ClearGraphSubSelection();
                    _selectedGraphNode = gNode;
                    ShowTab(0);
                    ScrollSelectedNetworkIntoView();
                    UpdateSelectionStatusBar();
                    return;
                }
            }
        }

        if (diag.NetworkNumber > 0 && diag.NetworkNumber <= _plc.DraftProgram.Networks.Count)
        {
            _selectedNetworkIndex = diag.NetworkNumber - 1;
            ClearGraphSubSelection();
            _selectedGraphNode = _plc.DraftProgram.Networks[_selectedNetworkIndex].ResolveEffectiveGraph().Nodes.FirstOrDefault();
            ShowTab(0);
            ScrollSelectedNetworkIntoView();
            UpdateSelectionStatusBar();
            return;
        }

        if (isDbCode || (!string.IsNullOrWhiteSpace(diag.Message) && DiagDbNumberRegex.IsMatch(diag.Message)))
            SelectDataBlockFromDiagnostic(diag);
    }

    private void ScrollSelectedNetworkIntoView()
    {
        var card = _networkCardVisuals.FirstOrDefault(v => v.NetIdx == _selectedNetworkIndex)?.Card;
        card?.BringIntoView();
    }

    private void RebuildDataBlocksUi()
    {
        DbSelectorChipsHost.Children.Clear();
        DbFieldsHost.Children.Clear();
        _dbFieldLiveTextBlocks.Clear();
        if (_plc is null) return;

        var pal = GetPalette();
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        DbToolbarCard.Background = ComponentRenderer.CreateSolid(pal.HeaderBg);
        DbToolbarCard.BorderBrush = ComponentRenderer.CreateSolid(pal.CanvasBorder);
        DbSelectedInfoCard.Background = ComponentRenderer.CreateSolid(pal.HeaderBg);
        DbSelectedInfoCard.BorderBrush = ComponentRenderer.CreateSolid(pal.CanvasBorder);
        ChkDbOptimized.Foreground = ComponentRenderer.CreateSolid(tokens["TextPrimaryBrush"]);

        var prog = _plc.DraftProgram;
        var globalDbs = prog.DataBlocks
            .Where(d => d.Kind == PlcDataBlockKind.Global)
            .OrderBy(d => d.Number)
            .ToList();
        var instanceDbs = PlcDataBlockEditorService.GetReadOnlyInstanceDataBlocks(prog);

        bool selectionValid = _selectedDbNumber.HasValue && (
            (!_selectedDbIsInstance && globalDbs.Any(d => d.Number == _selectedDbNumber.Value)) ||
            (_selectedDbIsInstance && instanceDbs.Any(x => x.DbNumber == _selectedDbNumber.Value)));

        if (!selectionValid)
        {
            if (globalDbs.Count > 0)
            {
                _selectedDbNumber = globalDbs[0].Number;
                _selectedDbIsInstance = false;
            }
            else if (instanceDbs.Count > 0)
            {
                _selectedDbNumber = instanceDbs[0].DbNumber;
                _selectedDbIsInstance = true;
            }
            else
            {
                _selectedDbNumber = null;
                _selectedDbIsInstance = false;
            }
        }

        // Nhóm chip GLOBAL DB
        DbSelectorChipsHost.Children.Add(new TextBlock
        {
            Text = LocalizationManager.Get("Str.Plc.DbGroupGlobal") + ":",
            FontSize = 10.5,
            FontWeight = FontWeight.Bold,
            Foreground = ComponentRenderer.CreateSolid(tokens["AccentPlcTealBrush"]),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 2, 0)
        });

        foreach (var db in globalDbs)
        {
            bool isSel = !_selectedDbIsInstance && _selectedDbNumber == db.Number;
            int capturedNum = db.Number;
            var chip = new Button
            {
                Content = $"%DB{db.Number} {db.Name}",
                Height = 32,
                Padding = new Thickness(10, 0),
                CornerRadius = new CornerRadius(7),
                FontSize = 11.2,
                FontWeight = isSel ? FontWeight.Bold : FontWeight.SemiBold,
                FontFamily = AppFonts.JetBrainsMono,
                Background = ComponentRenderer.CreateSolid(isSel ? tokens["AccentPlcFillBrush"] : tokens["ButtonBgBrush"]),
                Foreground = ComponentRenderer.CreateSolid(isSel ? "#FFFFFF" : tokens["TextPrimaryBrush"]),
                BorderBrush = ComponentRenderer.CreateSolid(isSel ? tokens["AccentPlcTealBrush"] : tokens["ButtonBorderBrush"]),
                BorderThickness = new Thickness(1)
            };
            chip.Click += (_, _) =>
            {
                _selectedDbNumber = capturedNum;
                _selectedDbIsInstance = false;
                RebuildDataBlocksUi();
            };
            DbSelectorChipsHost.Children.Add(chip);
        }

        // Nhóm chip INSTANCE DB (CHỈ ĐỌC) — R1 / BH-09
        if (instanceDbs.Count > 0)
        {
            DbSelectorChipsHost.Children.Add(new Border
            {
                Width = 1,
                Height = 20,
                Background = ComponentRenderer.CreateSolid(pal.CanvasBorder),
                Margin = new Thickness(4, 0)
            });
            DbSelectorChipsHost.Children.Add(new TextBlock
            {
                Text = LocalizationManager.Get("Str.Plc.DbGroupInstance") + ":",
                FontSize = 10.5,
                FontWeight = FontWeight.Bold,
                Foreground = ComponentRenderer.CreateSolid(tokens["AccentWarningBrush"]),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 2, 0)
            });

            foreach (var inst in instanceDbs)
            {
                bool isSel = _selectedDbIsInstance && _selectedDbNumber == inst.DbNumber;
                int capturedNum = inst.DbNumber;
                var chip = new Button
                {
                    Content = $"%DB{inst.DbNumber} {inst.Name}",
                    Height = 32,
                    Padding = new Thickness(10, 0),
                    CornerRadius = new CornerRadius(7),
                    FontSize = 11.2,
                    FontWeight = isSel ? FontWeight.Bold : FontWeight.SemiBold,
                    FontFamily = AppFonts.JetBrainsMono,
                    Background = ComponentRenderer.CreateSolid(isSel ? tokens["AccentWarningFillBrush"] : tokens["SubtleSurfaceBrush"]),
                    Foreground = ComponentRenderer.CreateSolid(isSel ? "#FFFFFF" : tokens["AccentWarningBrush"]),
                    BorderBrush = ComponentRenderer.CreateSolid(tokens["AccentWarningBrush"]),
                    BorderThickness = new Thickness(1)
                };
                chip.Click += (_, _) =>
                {
                    _selectedDbNumber = capturedNum;
                    _selectedDbIsInstance = true;
                    RebuildDataBlocksUi();
                };
                DbSelectorChipsHost.Children.Add(chip);
            }
        }

        // Chi tiết DB đang chọn
        if (!_selectedDbNumber.HasValue)
        {
            TxtDbSelectedTitle.Text = LocalizationManager.Get("Str.Plc.TabDb");
            DbSelectedBadge.IsVisible = false;
            ChkDbOptimized.IsVisible = false;
            DbInstanceReadOnlyBanner.IsVisible = false;
            SetGlobalDbButtonsState(false);

            DbFieldsHost.Children.Add(new TextBlock
            {
                Text = LocalizationManager.Get("Str.Plc.DbEmptyList"),
                FontSize = 12,
                Foreground = ComponentRenderer.CreateSolid(tokens["TextMutedBrush"]),
                Margin = new Thickness(4, 8)
            });
            return;
        }

        if (_selectedDbIsInstance)
        {
            var inst = instanceDbs.FirstOrDefault(x => x.DbNumber == _selectedDbNumber.Value);
            if (inst is null) return;
            RenderAvaloniaInstanceDbDetail(inst, pal);
        }
        else
        {
            var db = globalDbs.FirstOrDefault(d => d.Number == _selectedDbNumber.Value);
            if (db is null) return;
            RenderAvaloniaGlobalDbDetail(db, pal);
        }
    }

    private void SetGlobalDbButtonsState(bool enabled)
    {
        BtnDbEdit.IsEnabled = enabled;
        BtnDbAddField.IsEnabled = enabled;
        BtnDbDelete.IsEnabled = enabled;
        BtnDbEdit.IsVisible = enabled;
        BtnDbAddField.IsVisible = enabled;
        BtnDbDelete.IsVisible = enabled;
        ChkDbOptimized.IsEnabled = enabled;
    }

    private void RenderAvaloniaGlobalDbDetail(PlcDataBlock db, MobileTiaPalette pal)
    {
        if (_plc is null) return;
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);

        TxtDbSelectedTitle.Text = $"\"{db.Name}\" (%DB{db.Number})";
        DbSelectedBadge.IsVisible = true;
        DbSelectedBadge.Background = ComponentRenderer.CreateSolid(db.IsOptimized ? tokens["AccentPlcFillBrush"] : tokens["AccentPrimaryFillBrush"]);
        TxtDbSelectedBadge.Text = db.IsOptimized
            ? LocalizationManager.Get("Str.Plc.DbBadgeOptimized")
            : LocalizationManager.Get("Str.Plc.DbBadgeStandard");

        ChkDbOptimized.IsVisible = true;
        _updatingDbUi = true;
        ChkDbOptimized.IsChecked = db.IsOptimized;
        _updatingDbUi = false;

        DbInstanceReadOnlyBanner.IsVisible = false;
        SetGlobalDbButtonsState(true);

        if (db.Fields.Count == 0)
        {
            DbFieldsHost.Children.Add(new TextBlock
            {
                Text = LocalizationManager.Get("Str.Plc.DbEmptyFields"),
                FontSize = 12,
                Foreground = ComponentRenderer.CreateSolid(tokens["TextMutedBrush"]),
                Margin = new Thickness(4, 8)
            });
            return;
        }

        bool showOffset = !db.IsOptimized;
        IReadOnlyList<PlcDbFieldLayoutRow>? layoutRows = showOffset
            ? PlcDataBlockEditorService.ComputeNonOptimizedLayout(db, out _)
            : null;
        bool live = _onlineMonitoring && _plc.IsPowered;

        for (int i = 0; i < db.Fields.Count; i++)
        {
            var fld = db.Fields[i];
            var layoutRow = layoutRows is not null && i < layoutRows.Count ? layoutRows[i] : null;
            string operand = $"\"{db.Name}\".{fld.Name}";
            string liveVal = ReadDbLiveValue(live, operand);

            var rowGrid = new Grid
            {
                ColumnDefinitions = showOffset
                    ? new ColumnDefinitions("130,72,72,82,56,92,*,Auto")
                    : new ColumnDefinitions("140,78,88,58,96,*,Auto"),
                ColumnSpacing = 6
            };

            int col = 0;
            rowGrid.Children.Add(MakeCell(fld.Name, tokens["TextPrimaryBrush"], FontWeight.Bold, col++, mono: true));
            rowGrid.Children.Add(MakeCell(fld.DataType, pal.AddrTeal, FontWeight.SemiBold, col++, mono: true));

            if (showOffset && layoutRow is not null)
            {
                bool isBool = fld.DataType.Equals("Bool", StringComparison.OrdinalIgnoreCase);
                string offsetDisp = isBool
                    ? $"{layoutRow.ByteOffset}.{layoutRow.BitOffset}"
                    : $"{layoutRow.ByteOffset}.0";
                string offsetHex = (layoutRow.HasOverlap || layoutRow.IsOutOfRange)
                    ? tokens["DangerRedBrush"]
                    : tokens["AccentBlueBrush"];
                rowGrid.Children.Add(MakeCell(offsetDisp, offsetHex, FontWeight.SemiBold, col++, mono: true));
            }

            rowGrid.Children.Add(MakeCell(string.IsNullOrEmpty(fld.InitialValue) ? "—" : fld.InitialValue, tokens["TextSecondaryBrush"], FontWeight.Normal, col++, mono: true));
            rowGrid.Children.Add(MakeCell(fld.Retain ? "Retain" : "", tokens["AccentWarningBrush"], FontWeight.SemiBold, col++));

            var liveCell = MakeCell(
                liveVal,
                live && liveVal.StartsWith("TRUE", StringComparison.OrdinalIgnoreCase) ? tokens["AccentGreenBrush"] : tokens["AccentWarningBrush"],
                FontWeight.Bold,
                col++,
                mono: true);
            _dbFieldLiveTextBlocks[operand] = liveCell;
            rowGrid.Children.Add(liveCell);

            rowGrid.Children.Add(MakeCell(fld.Comment, tokens["TextMutedBrush"], FontWeight.Normal, col++));

            var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            var editBtn = new Button
            {
                Content = AppIcon.FromResource("Icon.Design", size: 14, foreground: Brushes.White),
                Width = 30,
                Height = 30,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(7),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = ComponentRenderer.CreateSolid(tokens["AccentPrimaryFillBrush"]),
                Foreground = Brushes.White
            };
            var capturedDb = db;
            var capturedFld = fld;
            editBtn.Click += (_, _) => OpenDbFieldEditorOverlay(capturedDb, capturedFld);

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
            delBtn.Click += (_, _) => RequestDeleteDbField(capturedDb, capturedFld);

            actions.Children.Add(editBtn);
            actions.Children.Add(delBtn);
            Grid.SetColumn(actions, col);
            rowGrid.Children.Add(actions);

            bool hasOffsetErr = layoutRow is not null && (layoutRow.HasOverlap || layoutRow.IsOutOfRange);
            DbFieldsHost.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = ComponentRenderer.CreateSolid(pal.CanvasBg),
                BorderBrush = ComponentRenderer.CreateSolid(hasOffsetErr ? tokens["DangerRedBrush"] : pal.CanvasBorder),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7),
                Child = rowGrid
            });
        }
    }

    private void RenderAvaloniaInstanceDbDetail(PlcReadOnlyInstanceDbInfo inst, MobileTiaPalette pal)
    {
        if (_plc is null) return;
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);

        TxtDbSelectedTitle.Text = $"\"{inst.Name}\" (%DB{inst.DbNumber}) — {inst.DataType}";
        DbSelectedBadge.IsVisible = true;
        DbSelectedBadge.Background = ComponentRenderer.CreateSolid(tokens["AccentWarningFillBrush"]);
        TxtDbSelectedBadge.Text = LocalizationManager.Get("Str.Plc.DbBadgeReadOnly");

        ChkDbOptimized.IsVisible = false;
        DbInstanceReadOnlyBanner.IsVisible = true;
        SetGlobalDbButtonsState(false);

        bool live = _onlineMonitoring && _plc.IsPowered;
        for (int i = 0; i < inst.Members.Count; i++)
        {
            var mem = inst.Members[i];
            string operand = $"%DB{inst.DbNumber}.{mem.Name}";
            string liveVal = ReadDbLiveValue(live, operand);

            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("120,90,110,*"),
                ColumnSpacing = 8
            };
            row.Children.Add(MakeCell(mem.Name, tokens["TextPrimaryBrush"], FontWeight.Bold, 0, mono: true));
            row.Children.Add(MakeCell(mem.DataType, pal.AddrTeal, FontWeight.SemiBold, 1, mono: true));

            var liveCell = MakeCell(
                liveVal,
                live && liveVal.StartsWith("TRUE", StringComparison.OrdinalIgnoreCase) ? tokens["AccentGreenBrush"] : tokens["AccentWarningBrush"],
                FontWeight.Bold,
                2,
                mono: true);
            _dbFieldLiveTextBlocks[operand] = liveCell;
            row.Children.Add(liveCell);

            row.Children.Add(MakeCell(mem.Description, tokens["TextMutedBrush"], FontWeight.Normal, 3));

            DbFieldsHost.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = ComponentRenderer.CreateSolid(pal.CanvasBg),
                BorderBrush = ComponentRenderer.CreateSolid(pal.CanvasBorder),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7),
                Opacity = 0.94,
                Child = row
            });
        }
    }

    private string ReadDbLiveValue(bool live, string operand)
    {
        if (!live || _plc is null) return "-";
        var (text, ok, _) = _plc.Runtime.ReadWatchFormatted(_plc.DraftProgram, operand, PlcWatchFormat.Auto);
        return ok ? text : "-";
    }

    private void RefreshDbLiveValuesInPlace()
    {
        if (_plc is null || !TabDataBlocksPanel.IsVisible) return;
        if (DbEditorOverlay.IsVisible || DbFieldEditorOverlay.IsVisible || DbConfirmOverlay.IsVisible) return;

        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        bool live = _onlineMonitoring && _plc.IsPowered;
        var greenBrush = ComponentRenderer.CreateSolid(tokens["AccentGreenBrush"]);
        var normalBrush = ComponentRenderer.CreateSolid(tokens["AccentWarningBrush"]);

        foreach (var (operand, tb) in _dbFieldLiveTextBlocks)
        {
            string liveVal = ReadDbLiveValue(live, operand);
            if (!string.Equals(tb.Text, liveVal, StringComparison.Ordinal))
                tb.Text = liveVal;
            tb.Foreground = live && liveVal.StartsWith("TRUE", StringComparison.OrdinalIgnoreCase)
                ? greenBrush
                : normalBrush;
        }
    }

    private void OnAddGlobalDbClick(object? sender, RoutedEventArgs e) => OpenDbCreateEditOverlay(null);

    private void OnEditGlobalDbClick(object? sender, RoutedEventArgs e)
    {
        var db = ResolveSelectedGlobalDb();
        if (db is null) return;
        OpenDbCreateEditOverlay(db);
    }

    private void OpenDbCreateEditOverlay(PlcDataBlock? editingDb)
    {
        if (_plc is null) return;
        if (editingDb is not null && editingDb.Kind == PlcDataBlockKind.Instance) return;

        _editingGlobalDb = editingDb;
        TxtDbOverlayError.IsVisible = false;
        TxtDbOverlayError.Text = string.Empty;

        if (editingDb is not null)
        {
            TxtDbOverlayTitle.Text = LocalizationManager.Get("Str.Plc.DbDialogTitleEdit");
            TbDbEditName.Text = editingDb.Name;
            TbDbEditNumber.Text = editingDb.Number.ToString(CultureInfo.InvariantCulture);
            ChkDbEditOptimized.IsChecked = editingDb.IsOptimized;
        }
        else
        {
            TxtDbOverlayTitle.Text = LocalizationManager.Get("Str.Plc.DbDialogTitleNew");
            bool ok = PlcDataBlockEditorService.TryAllocateNextGlobalDbNumber(_plc.DraftProgram, out int nextNum);
            TbDbEditNumber.Text = (ok ? nextNum : 1).ToString(CultureInfo.InvariantCulture);
            TbDbEditName.Text = PlcDataBlockEditorService.SuggestNextGlobalDbName(_plc.DraftProgram, ok ? nextNum : null);
            ChkDbEditOptimized.IsChecked = true;
        }

        DbEditorOverlay.IsVisible = true;
    }

    private void OnCloseDbEditorOverlayClick(object? sender, RoutedEventArgs e)
    {
        DbEditorOverlay.IsVisible = false;
        _editingGlobalDb = null;
    }

    private void OnSaveDbEditorOverlayClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null) return;
        string rawName = (TbDbEditName.Text ?? string.Empty).Trim();
        if (!int.TryParse((TbDbEditNumber.Text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int dbNum))
        {
            TxtDbOverlayError.Text = LocalizationManager.Format("Str.Plc.DbErrNumberRange", 1, OperandResolver.MaxDbCount);
            TxtDbOverlayError.IsVisible = true;
            return;
        }

        var check = PlcDataBlockEditorService.ValidateDataBlock(_plc.DraftProgram, dbNum, rawName, _editingGlobalDb);
        if (!check.IsValid)
        {
            TxtDbOverlayError.Text = check.ErrorMessage ?? LocalizationManager.Get(check.ErrorKey ?? "Str.Plc.DbErrInvalidName");
            TxtDbOverlayError.IsVisible = true;
            return;
        }

        bool isOpt = ChkDbEditOptimized.IsChecked == true;
        string cleanName = PlcAddressHelper.StripQuotes(rawName).Trim();

        if (_editingGlobalDb is null)
        {
            PlcDataBlock? created = null;
            if (CommitDbMutation(() =>
            {
                created = PlcDataBlockEditorService.AddGlobalDataBlock(_plc.DraftProgram, dbNum, cleanName, isOpt);
                return created is not null;
            }))
            {
                _selectedDbNumber = created!.Number;
                _selectedDbIsInstance = false;
                DbEditorOverlay.IsVisible = false;
                RebuildDataBlocksUi();
            }
            return;
        }

        var targetDb = _editingGlobalDb;
        bool nameChanged = !string.Equals(targetDb.Name, cleanName, StringComparison.Ordinal);
        bool numChanged = targetDb.Number != dbNum;
        bool optChanged = targetDb.IsOptimized != isOpt;

        if (!nameChanged && !numChanged && !optChanged)
        {
            DbEditorOverlay.IsVisible = false;
            _editingGlobalDb = null;
            return;
        }

        void ExecuteEdit()
        {
            if (CommitDbMutation(() =>
            {
                bool any = false;
                if (nameChanged)
                    any |= PlcDataBlockEditorService.RenameDataBlock(_plc.DraftProgram, targetDb, cleanName) > 0;
                if (numChanged)
                    any |= PlcDataBlockEditorService.RenumberDataBlock(_plc.DraftProgram, targetDb, dbNum) > 0;
                if (optChanged)
                    any |= PlcDataBlockEditorService.SetOptimizedMode(_plc.DraftProgram, targetDb, isOpt);
                return any;
            }))
            {
                _selectedDbNumber = targetDb.Number;
                RebuildDataBlocksUi();
            }
        }

        DbEditorOverlay.IsVisible = false;
        _editingGlobalDb = null;

        if (!targetDb.IsOptimized && isOpt)
        {
            var absUsages = PlcDataBlockEditorService.FindAbsoluteOffsetUsages(_plc.DraftProgram, targetDb.Number);
            if (absUsages.Count > 0)
            {
                ShowDbConfirmOverlay(
                    LocalizationManager.Get("Str.Plc.DbWarnToggleOptimizedTitle"),
                    LocalizationManager.Format("Str.Plc.DbWarnToggleOptimizedBody", absUsages.Count, targetDb.Number, FormatDbUsageList(absUsages)),
                    ExecuteEdit);
                return;
            }
        }

        ExecuteEdit();
    }

    private void OnDbOptimizedToggleClick(object? sender, RoutedEventArgs e)
    {
        if (_updatingDbUi || _plc is null) return;
        var db = ResolveSelectedGlobalDb();
        if (db is null) return;

        bool targetOpt = ChkDbOptimized.IsChecked == true;
        if (targetOpt == db.IsOptimized) return;

        void ApplyToggle()
        {
            if (CommitDbMutation(() => PlcDataBlockEditorService.SetOptimizedMode(_plc.DraftProgram, db, targetOpt)))
                RebuildDataBlocksUi();
        }

        if (targetOpt)
        {
            var absUsages = PlcDataBlockEditorService.FindAbsoluteOffsetUsages(_plc.DraftProgram, db.Number);
            if (absUsages.Count > 0)
            {
                _updatingDbUi = true;
                ChkDbOptimized.IsChecked = db.IsOptimized;
                _updatingDbUi = false;

                ShowDbConfirmOverlay(
                    LocalizationManager.Get("Str.Plc.DbWarnToggleOptimizedTitle"),
                    LocalizationManager.Format("Str.Plc.DbWarnToggleOptimizedBody", absUsages.Count, db.Number, FormatDbUsageList(absUsages)),
                    ApplyToggle);
                return;
            }
        }

        ApplyToggle();
    }

    private void OnDeleteGlobalDbClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null) return;
        var db = ResolveSelectedGlobalDb();
        if (db is null) return;

        void ExecuteDelete()
        {
            if (CommitDbMutation(() => PlcDataBlockEditorService.DeleteDataBlock(_plc.DraftProgram, db)))
            {
                _selectedDbNumber = null;
                RebuildDataBlocksUi();
            }
        }

        var usages = PlcDataBlockEditorService.FindDataBlockUsages(_plc.DraftProgram, db);
        if (usages.Count > 0)
        {
            string body = LocalizationManager.Format(
                "Str.Plc.DbWarnDeleteInUseBody",
                db.Name,
                db.Number,
                usages.Count,
                FormatDbUsageList(usages));
            if (usages.Any(u => u.IsAbsoluteOffset))
                body += "\n\n" + LocalizationManager.Get("Str.Plc.DbWarnDeleteLegacyRawNote");

            ShowDbConfirmOverlay(LocalizationManager.Get("Str.Plc.DbWarnDeleteInUseTitle"), body, ExecuteDelete);
            return;
        }

        ExecuteDelete();
    }

    private void OnAddDbFieldClick(object? sender, RoutedEventArgs e)
    {
        var db = ResolveSelectedGlobalDb();
        if (db is null) return;
        OpenDbFieldEditorOverlay(db, null);
    }

    private void OpenDbFieldEditorOverlay(PlcDataBlock db, PlcDbField? editingField)
    {
        if (_plc is null || db.Kind == PlcDataBlockKind.Instance) return;

        _editingGlobalDb = db;
        _editingDbField = editingField;
        TxtDbFieldOverlayError.IsVisible = false;
        TxtDbFieldOverlayError.Text = string.Empty;

        CboDbFieldDataType.ItemsSource = PlcAddressHelper.SupportedDataTypes;
        bool isNew = editingField is null;
        TxtDbFieldOverlayTitle.Text = LocalizationManager.Get(isNew ? "Str.Plc.DbFieldDialogTitleNew" : "Str.Plc.DbFieldDialogTitleEdit");
        BtnDbFieldOverlayDelete.IsVisible = !isNew;

        if (editingField is not null)
        {
            TbDbFieldName.Text = editingField.Name;
            CboDbFieldDataType.SelectedItem = PlcAddressHelper.SupportedDataTypes.FirstOrDefault(
                t => t.Equals(editingField.DataType, StringComparison.OrdinalIgnoreCase)) ?? "Bool";
            TbDbFieldInitialValue.Text = editingField.InitialValue;
            ChkDbFieldRetain.IsChecked = editingField.Retain;
            TbDbFieldComment.Text = editingField.Comment;

            if (!db.IsOptimized)
            {
                var layout = PlcDataBlockEditorService.ComputeNonOptimizedLayout(db, out _);
                int idx = db.Fields.IndexOf(editingField);
                var row = idx >= 0 && idx < layout.Count ? layout[idx] : null;
                TbDbFieldByteOffset.Text = editingField.ByteOffset.HasValue
                    ? editingField.ByteOffset.Value.ToString(CultureInfo.InvariantCulture)
                    : (row is not null ? row.ByteOffset.ToString(CultureInfo.InvariantCulture) : string.Empty);
                TbDbFieldBitOffset.Text = editingField.BitOffset.HasValue
                    ? editingField.BitOffset.Value.ToString(CultureInfo.InvariantCulture)
                    : (row is not null ? row.BitOffset.ToString(CultureInfo.InvariantCulture) : "0");
            }
            else
            {
                TbDbFieldByteOffset.Text = string.Empty;
                TbDbFieldBitOffset.Text = string.Empty;
            }
        }
        else
        {
            int idx = 1;
            string candidate;
            do
            {
                candidate = $"Field_{idx++}";
            } while (db.Fields.Any(f => f.Name.Equals(candidate, StringComparison.OrdinalIgnoreCase)));

            TbDbFieldName.Text = candidate;
            CboDbFieldDataType.SelectedItem = "Bool";
            TbDbFieldInitialValue.Text = string.Empty;
            ChkDbFieldRetain.IsChecked = false;
            TbDbFieldComment.Text = string.Empty;
            TbDbFieldByteOffset.Text = string.Empty;
            TbDbFieldBitOffset.Text = string.Empty;
        }

        UpdateDbFieldOffsetInputsVisibility(db);
        DbFieldEditorOverlay.IsVisible = true;
    }

    private void OnDbFieldDataTypeChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_editingGlobalDb is not null)
            UpdateDbFieldOffsetInputsVisibility(_editingGlobalDb);
    }

    private void UpdateDbFieldOffsetInputsVisibility(PlcDataBlock db)
    {
        bool showOffset = !db.IsOptimized;
        DbFieldOffsetRow.IsVisible = showOffset;
        if (!showOffset) return;

        string chosenType = CboDbFieldDataType.SelectedItem as string ?? "Bool";
        bool isBool = chosenType.Equals("Bool", StringComparison.OrdinalIgnoreCase);
        TxtDbFieldOffsetDot.IsVisible = isBool;
        TbDbFieldBitOffset.IsVisible = isBool;
    }

    private void OnCloseDbFieldOverlayClick(object? sender, RoutedEventArgs e)
    {
        DbFieldEditorOverlay.IsVisible = false;
        _editingDbField = null;
    }

    private void OnSaveDbFieldOverlayClick(object? sender, RoutedEventArgs e)
    {
        if (_plc is null || _editingGlobalDb is null || _editingGlobalDb.Kind == PlcDataBlockKind.Instance)
            return;

        var db = _editingGlobalDb;
        string name = (TbDbFieldName.Text ?? string.Empty).Trim();
        string dataType = CboDbFieldDataType.SelectedItem as string ?? "Bool";
        string initVal = (TbDbFieldInitialValue.Text ?? string.Empty).Trim();
        bool retain = ChkDbFieldRetain.IsChecked == true;
        string comment = TbDbFieldComment.Text ?? string.Empty;

        int? manualByte = _editingDbField?.ByteOffset;
        int? manualBit = _editingDbField?.BitOffset;

        if (!db.IsOptimized)
        {
            bool isBool = dataType.Equals("Bool", StringComparison.OrdinalIgnoreCase);
            string rawByte = (TbDbFieldByteOffset.Text ?? string.Empty).Trim();
            string rawBit = (TbDbFieldBitOffset.Text ?? string.Empty).Trim();

            if (string.IsNullOrEmpty(rawByte))
            {
                manualByte = null;
                manualBit = null;
            }
            else if (int.TryParse(rawByte, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedByte))
            {
                manualByte = parsedByte;
                if (isBool)
                {
                    if (string.IsNullOrEmpty(rawBit))
                    {
                        manualBit = 0;
                    }
                    else if (int.TryParse(rawBit, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedBit))
                    {
                        manualBit = parsedBit;
                    }
                    else
                    {
                        TxtDbFieldOverlayError.Text = LocalizationManager.Format("Str.Plc.DbErrOffsetOutOfRange", 0, OperandResolver.MaxDbBytes - 1);
                        TxtDbFieldOverlayError.IsVisible = true;
                        return;
                    }
                }
                else
                {
                    manualBit = null;
                }
            }
            else
            {
                TxtDbFieldOverlayError.Text = LocalizationManager.Format("Str.Plc.DbErrOffsetOutOfRange", 0, OperandResolver.MaxDbBytes - 1);
                TxtDbFieldOverlayError.IsVisible = true;
                return;
            }
        }

        var check = PlcDataBlockEditorService.ValidateField(
            db, name, dataType, initVal, manualByte, manualBit, editingField: _editingDbField);
        if (!check.IsValid)
        {
            TxtDbFieldOverlayError.Text = check.ErrorMessage ?? LocalizationManager.Get(check.ErrorKey ?? "Str.Plc.DbErrInvalidFieldName");
            TxtDbFieldOverlayError.IsVisible = true;
            return;
        }

        if (_editingDbField is null)
        {
            if (CommitDbMutation(() =>
            {
                var added = PlcDataBlockEditorService.AddField(_plc.DraftProgram, db, name, dataType, initVal, retain, comment);
                if (!db.IsOptimized && (manualByte.HasValue || manualBit.HasValue))
                    PlcDataBlockEditorService.UpdateField(_plc.DraftProgram, db, added, dataType, initVal, retain, manualByte, manualBit, comment);
                return true;
            }))
            {
                DbFieldEditorOverlay.IsVisible = false;
                RebuildDataBlocksUi();
            }
            return;
        }

        var fld = _editingDbField;
        bool nameChanged = !string.Equals(fld.Name, name, StringComparison.Ordinal);

        bool changed = CommitDbMutation(() =>
        {
            bool any = false;
            if (nameChanged)
                any |= PlcDataBlockEditorService.RenameField(_plc.DraftProgram, db, fld, name) > 0;
            any |= PlcDataBlockEditorService.UpdateField(_plc.DraftProgram, db, fld, dataType, initVal, retain, manualByte, manualBit, comment);
            return any;
        });

        DbFieldEditorOverlay.IsVisible = false;
        _editingDbField = null;
        if (changed)
            RebuildDataBlocksUi();
    }

    private void OnDeleteDbFieldFromOverlayClick(object? sender, RoutedEventArgs e)
    {
        if (_editingGlobalDb is null || _editingDbField is null) return;
        var db = _editingGlobalDb;
        var fld = _editingDbField;
        DbFieldEditorOverlay.IsVisible = false;
        _editingDbField = null;
        RequestDeleteDbField(db, fld);
    }

    private void RequestDeleteDbField(PlcDataBlock db, PlcDbField fld)
    {
        if (_plc is null || db.Kind == PlcDataBlockKind.Instance) return;

        void ExecuteDelete()
        {
            if (CommitDbMutation(() => PlcDataBlockEditorService.DeleteField(_plc.DraftProgram, db, fld)))
                RebuildDataBlocksUi();
        }

        var usages = PlcDataBlockEditorService.FindFieldUsages(_plc.DraftProgram, db, fld.Name);
        if (usages.Count > 0)
        {
            string body = LocalizationManager.Format(
                "Str.Plc.DbWarnDeleteFieldInUseBody",
                db.Name,
                fld.Name,
                usages.Count,
                FormatDbUsageList(usages));
            ShowDbConfirmOverlay(LocalizationManager.Get("Str.Plc.DbWarnDeleteInUseTitle"), body, ExecuteDelete);
            return;
        }

        ExecuteDelete();
    }
}
