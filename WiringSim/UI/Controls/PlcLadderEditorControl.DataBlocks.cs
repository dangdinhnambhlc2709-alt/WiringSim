using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WiringSim.Models.Plc;
using WiringSim.UI.Dialogs;
using WiringSim.UI.Services;

namespace WiringSim.UI.Controls;

/// <summary>
/// Trình soạn thảo Data Block (Tab Data Blocks) trên Windows WPF (FEAT-002):
/// - Bố cục master-detail (Global DB + Instance DB chỉ đọc hợp nhất qua Core).
/// - Mọi đột biến dữ liệu, kiểm tra hợp lệ, bố cục offset Non-optimized và lan truyền
///   tham chiếu đều đi qua <see cref="PlcDataBlockEditorService"/> (Core-First).
/// - Cập nhật cột Monitor Value tại chỗ 10 Hz không dựng lại Visual Tree.
/// </summary>
public partial class PlcLadderEditorControl
{
    private static readonly Regex DiagDbNumberRegex = new(@"%?DB(\d+)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex DiagQuotedNameRegex = new(@"""([^""]+)""", RegexOptions.Compiled);

    private int? _selectedDbNumber;
    private bool _selectedDbIsInstance;
    private bool _updatingDbHeaderUi;
    private readonly Dictionary<string, TextBlock> _dbFieldLiveTextBlocks = new(StringComparer.OrdinalIgnoreCase);

    private bool IsKeyboardFocusWithinDbInputs() =>
        DataBlockTableContainer.Visibility == Visibility.Visible &&
        DataBlockTableContainer.IsKeyboardFocusWithin;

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
            ShowDbInlineError(ex.Message);
            return false;
        }

        if (!changed)
            return false;

        _undoStack.AddLast(preSnapshot);
        while (_undoStack.Count > MaxUndoSteps)
            _undoStack.RemoveFirst();
        _redoStack.Clear();
        UpdateUndoRedoButtons();
        ClearDbInlineError();
        NotifyProgramChanged();
        return true;
    }

    private void ShowDbInlineError(string message)
    {
        TxtDbInlineError.Text = message;
        TxtDbInlineError.Visibility = Visibility.Visible;
    }

    private void ClearDbInlineError()
    {
        TxtDbInlineError.Text = string.Empty;
        TxtDbInlineError.Visibility = Visibility.Collapsed;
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

    private bool ConfirmSwitchToOptimizedIfNeeded(PlcProgramModel program, PlcDataBlock db)
    {
        var absUsages = PlcDataBlockEditorService.FindAbsoluteOffsetUsages(program, db.Number);
        if (absUsages.Count == 0)
            return true;

        string title = LocalizationManager.Get("Str.Plc.DbWarnToggleOptimizedTitle");
        string body = LocalizationManager.Format(
            "Str.Plc.DbWarnToggleOptimizedBody",
            absUsages.Count,
            db.Number,
            FormatDbUsageList(absUsages));
        return MessageBox.Show(body, title, MessageBoxButton.OKCancel, MessageBoxImage.Warning) == MessageBoxResult.OK;
    }

    private PlcDataBlock? ResolveSelectedGlobalDb()
    {
        if (_plc is null || _selectedDbIsInstance || !_selectedDbNumber.HasValue)
            return null;
        return _plc.DraftProgram.DataBlocks.FirstOrDefault(d =>
            d.Kind == PlcDataBlockKind.Global && d.Number == _selectedDbNumber.Value);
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

        if (RbTabDataBlocks.IsChecked != true)
            RbTabDataBlocks.IsChecked = true;
        else
            RenderDataBlockTab();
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

    private void RenderDataBlockTab()
    {
        DbListStack.Children.Clear();
        DbFieldsRowsStack.Children.Clear();
        _dbFieldLiveTextBlocks.Clear();
        if (_plc is null) return;

        var prog = _plc.DraftProgram;
        var globalDbs = prog.DataBlocks
            .Where(d => d.Kind == PlcDataBlockKind.Global)
            .OrderBy(d => d.Number)
            .ToList();
        var instanceDbs = PlcDataBlockEditorService.GetReadOnlyInstanceDataBlocks(prog);

        // Giữ lựa chọn hợp lệ hoặc tự chọn DB đầu tiên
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

        // 1. Nhóm GLOBAL DB bên trái
        DbListStack.Children.Add(BuildDbGroupHeader(LocalizationManager.Get("Str.Plc.DbGroupGlobal"), "AccentPlcTealBrush"));
        if (globalDbs.Count == 0)
        {
            var emptyTb = new TextBlock
            {
                Text = LocalizationManager.Get("Str.Plc.DbEmptyList"),
                FontSize = 10.8,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(6, 4, 6, 10)
            };
            emptyTb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            DbListStack.Children.Add(emptyTb);
        }
        else
        {
            foreach (var db in globalDbs)
            {
                bool isSel = !_selectedDbIsInstance && _selectedDbNumber == db.Number;
                string badgeText = db.IsOptimized
                    ? LocalizationManager.Get("Str.Plc.DbBadgeOptimized")
                    : LocalizationManager.Get("Str.Plc.DbBadgeStandard");
                int capturedNum = db.Number;
                DbListStack.Children.Add(BuildDbListItem(
                    dbNumber: db.Number,
                    dbName: db.Name,
                    badgeText: badgeText,
                    badgeResourceKey: db.IsOptimized ? "AccentPlcFillBrush" : "AccentPrimaryFillBrush",
                    isSelected: isSel,
                    onClick: () =>
                    {
                        _selectedDbNumber = capturedNum;
                        _selectedDbIsInstance = false;
                        ClearDbInlineError();
                        RenderDataBlockTab();
                    }));
            }
        }

        // 2. Nhóm INSTANCE DB (CHỈ ĐỌC) bên trái (R1 / BH-09)
        DbListStack.Children.Add(BuildDbGroupHeader(LocalizationManager.Get("Str.Plc.DbGroupInstance"), "AccentWarningBrush"));
        if (instanceDbs.Count == 0)
        {
            var emptyInst = new TextBlock
            {
                Text = "—",
                FontSize = 10.8,
                Margin = new Thickness(6, 2, 6, 8)
            };
            emptyInst.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            DbListStack.Children.Add(emptyInst);
        }
        else
        {
            string roBadge = LocalizationManager.Get("Str.Plc.DbBadgeReadOnly");
            foreach (var inst in instanceDbs)
            {
                bool isSel = _selectedDbIsInstance && _selectedDbNumber == inst.DbNumber;
                int capturedNum = inst.DbNumber;
                DbListStack.Children.Add(BuildDbListItem(
                    dbNumber: inst.DbNumber,
                    dbName: $"{inst.Name} ({inst.DataType})",
                    badgeText: roBadge,
                    badgeResourceKey: "AccentWarningFillBrush",
                    isSelected: isSel,
                    onClick: () =>
                    {
                        _selectedDbNumber = capturedNum;
                        _selectedDbIsInstance = true;
                        ClearDbInlineError();
                        RenderDataBlockTab();
                    }));
            }
        }

        // 3. Nội dung chi tiết bên phải
        if (!_selectedDbNumber.HasValue)
        {
            TxtDbSelectedTitle.Text = LocalizationManager.Get("Str.Plc.TabDb");
            DbSelectedBadge.Visibility = Visibility.Collapsed;
            DbGlobalPropsBar.Visibility = Visibility.Collapsed;
            DbInstanceReadOnlyBanner.Visibility = Visibility.Collapsed;
            SetGlobalDbActionButtonsEnabled(false);

            var hint = new TextBlock
            {
                Text = LocalizationManager.Get("Str.Plc.DbEmptyList"),
                FontSize = 11.5,
                Margin = new Thickness(6, 12, 6, 6)
            };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            DbFieldsRowsStack.Children.Add(hint);
            return;
        }

        if (_selectedDbIsInstance)
        {
            var inst = instanceDbs.FirstOrDefault(x => x.DbNumber == _selectedDbNumber.Value);
            if (inst is null) return;
            RenderReadOnlyInstanceDbDetail(inst);
        }
        else
        {
            var db = globalDbs.FirstOrDefault(d => d.Number == _selectedDbNumber.Value);
            if (db is null) return;
            RenderGlobalDbDetail(db);
        }
    }

    private void SetGlobalDbActionButtonsEnabled(bool enabled)
    {
        BtnEditGlobalDb.IsEnabled = enabled;
        BtnAddDbField.IsEnabled = enabled;
        BtnDeleteGlobalDb.IsEnabled = enabled;
        BtnEditGlobalDb.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        BtnAddDbField.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        BtnDeleteGlobalDb.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        TbSelectedDbName.IsEnabled = enabled;
        TbSelectedDbNumber.IsEnabled = enabled;
        ChkSelectedDbOptimized.IsEnabled = enabled;
    }

    private static TextBlock BuildDbGroupHeader(string text, string accentResourceKey)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 10.2,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(4, 8, 4, 4)
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, accentResourceKey);
        return tb;
    }

    private Border BuildDbListItem(
        int dbNumber,
        string dbName,
        string badgeText,
        string badgeResourceKey,
        bool isSelected,
        Action onClick)
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var numTb = new TextBlock
        {
            Text = $"%DB{dbNumber}",
            FontFamily = new FontFamily("Consolas"),
            FontSize = 11,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0)
        };
        numTb.SetResourceReference(TextBlock.ForegroundProperty, "AccentPlcTealBrush");
        Grid.SetColumn(numTb, 0);
        row.Children.Add(numTb);

        var nameTb = new TextBlock
        {
            Text = dbName,
            FontSize = 11.2,
            FontWeight = isSelected ? FontWeights.Bold : FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        };
        nameTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
        Grid.SetColumn(nameTb, 1);
        row.Children.Add(nameTb);

        var badge = new Border
        {
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(4, 1, 4, 1),
            Margin = new Thickness(5, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = badgeText,
                FontSize = 9.2,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White
            }
        };
        badge.SetResourceReference(Border.BackgroundProperty, badgeResourceKey);
        Grid.SetColumn(badge, 2);
        row.Children.Add(badge);

        var card = new Border
        {
            Padding = new Thickness(7, 6, 7, 6),
            Margin = new Thickness(0, 0, 0, 3),
            CornerRadius = new CornerRadius(5),
            BorderThickness = new Thickness(isSelected ? 1.5 : 1),
            Cursor = Cursors.Hand,
            Child = row
        };
        card.SetResourceReference(Border.BackgroundProperty, isSelected ? "MenuHoverBrush" : "AppBgBrush");
        card.SetResourceReference(Border.BorderBrushProperty, isSelected ? "AccentPlcTealBrush" : "BorderSubtleBrush");

        card.MouseLeftButtonDown += (_, e) =>
        {
            onClick();
            e.Handled = true;
        };
        return card;
    }

    private void RenderGlobalDbDetail(PlcDataBlock db)
    {
        if (_plc is null) return;

        TxtDbSelectedTitle.Text = $"\"{db.Name}\" (%DB{db.Number})";
        DbSelectedBadge.Visibility = Visibility.Visible;
        DbSelectedBadge.SetResourceReference(Border.BackgroundProperty, db.IsOptimized ? "AccentPlcFillBrush" : "AccentPrimaryFillBrush");
        TxtDbSelectedBadge.Text = db.IsOptimized
            ? LocalizationManager.Get("Str.Plc.DbBadgeOptimized")
            : LocalizationManager.Get("Str.Plc.DbBadgeStandard");

        DbGlobalPropsBar.Visibility = Visibility.Visible;
        DbInstanceReadOnlyBanner.Visibility = Visibility.Collapsed;
        SetGlobalDbActionButtonsEnabled(true);

        _updatingDbHeaderUi = true;
        TbSelectedDbName.Text = db.Name;
        TbSelectedDbNumber.Text = db.Number.ToString(CultureInfo.InvariantCulture);
        ChkSelectedDbOptimized.IsChecked = db.IsOptimized;
        _updatingDbHeaderUi = false;

        bool showOffset = !db.IsOptimized;
        IReadOnlyList<PlcDbFieldLayoutRow>? layoutRows = showOffset
            ? PlcDataBlockEditorService.ComputeNonOptimizedLayout(db, out _)
            : null;

        DbFieldsRowsStack.Children.Add(BuildGlobalDbFieldHeaderRow(showOffset));

        if (db.Fields.Count == 0)
        {
            var emptyTb = new TextBlock
            {
                Text = LocalizationManager.Get("Str.Plc.DbEmptyFields"),
                FontSize = 11.2,
                Margin = new Thickness(6, 10, 6, 6)
            };
            emptyTb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            DbFieldsRowsStack.Children.Add(emptyTb);
            return;
        }

        bool canMonitor = _isSimulating && _plc.IsPowered;
        for (int i = 0; i < db.Fields.Count; i++)
        {
            var fld = db.Fields[i];
            var layoutRow = layoutRows is not null && i < layoutRows.Count ? layoutRows[i] : null;
            string operand = $"\"{db.Name}\".{fld.Name}";
            string liveVal = ReadDbLiveValue(canMonitor, operand);
            DbFieldsRowsStack.Children.Add(BuildGlobalDbFieldRow(i + 1, db, fld, layoutRow, showOffset, liveVal, out var liveTb));
            _dbFieldLiveTextBlocks[operand] = liveTb;
        }
    }

    private void RenderReadOnlyInstanceDbDetail(PlcReadOnlyInstanceDbInfo inst)
    {
        if (_plc is null) return;

        TxtDbSelectedTitle.Text = $"\"{inst.Name}\" (%DB{inst.DbNumber}) — {inst.DataType}";
        DbSelectedBadge.Visibility = Visibility.Visible;
        DbSelectedBadge.SetResourceReference(Border.BackgroundProperty, "AccentWarningFillBrush");
        TxtDbSelectedBadge.Text = LocalizationManager.Get("Str.Plc.DbBadgeReadOnly");

        DbGlobalPropsBar.Visibility = Visibility.Collapsed;
        DbInstanceReadOnlyBanner.Visibility = Visibility.Visible;
        SetGlobalDbActionButtonsEnabled(false);

        var header = new Border
        {
            Padding = new Thickness(6, 5, 6, 5),
            Margin = new Thickness(0, 0, 0, 4),
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1)
        };
        header.SetResourceReference(Border.BackgroundProperty, "SubtleSurfaceBrush");
        header.SetResourceReference(Border.BorderBrushProperty, "BorderSubtleBrush");

        var hg = new Grid();
        hg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
        hg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
        hg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(105) });
        hg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
        hg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        AddDbHeaderCell(hg, 0, "#");
        AddDbHeaderCell(hg, 1, LocalizationManager.Get("Str.Plc.DbColName"));
        AddDbHeaderCell(hg, 2, LocalizationManager.Get("Str.Plc.DbColDataType"));
        AddDbHeaderCell(hg, 3, LocalizationManager.Get("Str.Plc.DbColMonitorValue"));
        AddDbHeaderCell(hg, 4, LocalizationManager.Get("Str.Plc.DbColComment"));
        header.Child = hg;
        DbFieldsRowsStack.Children.Add(header);

        bool canMonitor = _isSimulating && _plc.IsPowered;
        for (int i = 0; i < inst.Members.Count; i++)
        {
            var mem = inst.Members[i];
            string operand = $"%DB{inst.DbNumber}.{mem.Name}";
            string liveVal = ReadDbLiveValue(canMonitor, operand);

            var rowBorder = new Border
            {
                Padding = new Thickness(6, 4, 6, 4),
                Margin = new Thickness(0, 0, 0, 2),
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Opacity = 0.94
            };
            rowBorder.SetResourceReference(Border.BackgroundProperty, "SurfaceBgBrush");
            rowBorder.SetResourceReference(Border.BorderBrushProperty, "BorderSubtleBrush");

            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(36) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(105) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            AddDbStaticCell(g, 0, (i + 1).ToString(CultureInfo.InvariantCulture), mono: true, muted: true);
            AddDbStaticCell(g, 1, mem.Name, mono: true, bold: true);
            AddDbStaticCell(g, 2, mem.DataType, mono: true);

            var liveTb = new TextBlock
            {
                Text = liveVal,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            liveTb.SetResourceReference(TextBlock.ForegroundProperty,
                liveVal.StartsWith("TRUE", StringComparison.OrdinalIgnoreCase) ? "AccentGreenBrush" : "TextSecondaryBrush");
            Grid.SetColumn(liveTb, 3);
            g.Children.Add(liveTb);
            _dbFieldLiveTextBlocks[operand] = liveTb;

            AddDbStaticCell(g, 4, mem.Description, muted: true);
            rowBorder.Child = g;
            DbFieldsRowsStack.Children.Add(rowBorder);
        }
    }

    private static Grid CreateGlobalDbFieldGrid(bool showOffset)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });      // 0: #
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(145) });     // 1: Name
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(95) });      // 2: DataType
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = showOffset ? new GridLength(122) : new GridLength(0) }); // 3: Offset (ẩn khi Optimized)
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(105) });     // 4: Start value
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });      // 5: Retain
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(108) });     // 6: Monitor value
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); // 7: Comment
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });      // 8: Delete
        return g;
    }

    private Border BuildGlobalDbFieldHeaderRow(bool showOffset)
    {
        var b = new Border
        {
            Padding = new Thickness(6, 5, 6, 5),
            Margin = new Thickness(0, 0, 0, 4),
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1)
        };
        b.SetResourceReference(Border.BackgroundProperty, "SubtleSurfaceBrush");
        b.SetResourceReference(Border.BorderBrushProperty, "BorderSubtleBrush");

        var g = CreateGlobalDbFieldGrid(showOffset);
        AddDbHeaderCell(g, 0, "#");
        AddDbHeaderCell(g, 1, LocalizationManager.Get("Str.Plc.DbColName"));
        AddDbHeaderCell(g, 2, LocalizationManager.Get("Str.Plc.DbColDataType"));
        if (showOffset)
            AddDbHeaderCell(g, 3, LocalizationManager.Get("Str.Plc.DbColOffset"));
        AddDbHeaderCell(g, 4, LocalizationManager.Get("Str.Plc.DbColInitialValue"));
        AddDbHeaderCell(g, 5, LocalizationManager.Get("Str.Plc.DbColRetain"));
        AddDbHeaderCell(g, 6, LocalizationManager.Get("Str.Plc.DbColMonitorValue"));
        AddDbHeaderCell(g, 7, LocalizationManager.Get("Str.Plc.DbColComment"));
        b.Child = g;
        return b;
    }

    private Border BuildGlobalDbFieldRow(
        int rowIndex,
        PlcDataBlock db,
        PlcDbField fld,
        PlcDbFieldLayoutRow? layoutRow,
        bool showOffset,
        string liveVal,
        out TextBlock liveTb)
    {
        var border = new Border
        {
            Padding = new Thickness(6, 3, 6, 3),
            Margin = new Thickness(0, 0, 0, 2),
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1)
        };
        border.SetResourceReference(Border.BackgroundProperty, "SurfaceBgBrush");
        border.SetResourceReference(Border.BorderBrushProperty,
            layoutRow is not null && (layoutRow.HasOverlap || layoutRow.IsOutOfRange) ? "DangerRedBrush" : "BorderSubtleBrush");

        var g = CreateGlobalDbFieldGrid(showOffset);

        // Col 0: #
        AddDbStaticCell(g, 0, rowIndex.ToString(CultureInfo.InvariantCulture), mono: true, muted: true);

        // Col 1: Name (inline edit qua CreateEditableCell -> RenameField)
        var tbName = CreateEditableCell(fld.Name, newVal =>
        {
            if (_plc is null || string.Equals(fld.Name, newVal, StringComparison.Ordinal)) return;
            var check = PlcDataBlockEditorService.ValidateField(
                db, newVal, fld.DataType, fld.InitialValue, fld.ByteOffset, fld.BitOffset, editingField: fld);
            if (!check.IsValid)
            {
                ShowDbInlineError(check.ErrorMessage ?? LocalizationManager.Get(check.ErrorKey ?? "Str.Plc.DbErrInvalidFieldName"));
                RenderDataBlockTab();
                return;
            }
            if (CommitDbMutation(() => PlcDataBlockEditorService.RenameField(_plc.DraftProgram, db, fld, newVal) > 0))
                RenderDataBlockTab();
        }, mono: true);
        Grid.SetColumn(tbName, 1);
        g.Children.Add(tbName);

        // Col 2: DataType ComboBox -> UpdateField
        var cbType = new ComboBox
        {
            ItemsSource = PlcAddressHelper.SupportedDataTypes,
            SelectedItem = PlcAddressHelper.SupportedDataTypes.FirstOrDefault(
                t => t.Equals(fld.DataType, StringComparison.OrdinalIgnoreCase)) ?? "Bool",
            Margin = new Thickness(0, 0, 5, 0),
            Padding = new Thickness(4, 2, 4, 2),
            FontSize = 10.8
        };
        cbType.SelectionChanged += (_, _) =>
        {
            if (_plc is null || cbType.SelectedItem is not string chosen) return;
            if (string.Equals(chosen, fld.DataType, StringComparison.OrdinalIgnoreCase)) return;

            string nextInit = PlcDataBlockEditorService.ValidateInitialValue(chosen, fld.InitialValue).IsValid
                ? fld.InitialValue
                : string.Empty;
            int? nextBit = chosen.Equals("Bool", StringComparison.OrdinalIgnoreCase) ? fld.BitOffset : null;
            var check = PlcDataBlockEditorService.ValidateField(
                db, fld.Name, chosen, nextInit, fld.ByteOffset, nextBit, editingField: fld);
            if (!check.IsValid)
            {
                ShowDbInlineError(check.ErrorMessage ?? LocalizationManager.Get(check.ErrorKey ?? "Str.Plc.DbErrInvalidDataType"));
                RenderDataBlockTab();
                return;
            }
            if (CommitDbMutation(() => PlcDataBlockEditorService.UpdateField(
                _plc.DraftProgram, db, fld, chosen, nextInit, fld.Retain, fld.ByteOffset, nextBit, fld.Comment)))
            {
                RenderDataBlockTab();
            }
        };
        Grid.SetColumn(cbType, 2);
        g.Children.Add(cbType);

        // Col 3: Offset (chỉ hiển thị khi Non-optimized, hỗ trợ chỉnh tay ByteOffset 0..255 & BitOffset 0..7)
        if (showOffset && layoutRow is not null)
        {
            bool isBool = fld.DataType.Equals("Bool", StringComparison.OrdinalIgnoreCase);
            var offsetPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            string byteText = layoutRow.ByteOffset.ToString(CultureInfo.InvariantCulture);
            var tbByte = CreateEditableCell(byteText, rawByte =>
            {
                if (_plc is null) return;
                int? parsedByte;
                int? parsedBit = isBool ? fld.BitOffset : null;
                if (string.IsNullOrWhiteSpace(rawByte))
                {
                    parsedByte = null;
                    parsedBit = null;
                }
                else if (int.TryParse(rawByte, NumberStyles.Integer, CultureInfo.InvariantCulture, out int bVal))
                {
                    parsedByte = bVal;
                    if (isBool && !parsedBit.HasValue) parsedBit = layoutRow.BitOffset;
                }
                else
                {
                    ShowDbInlineError(LocalizationManager.Format("Str.Plc.DbErrOffsetOutOfRange", 0, OperandResolver.MaxDbBytes - 1));
                    RenderDataBlockTab();
                    return;
                }

                if (parsedByte == fld.ByteOffset && parsedBit == fld.BitOffset) return;

                var check = PlcDataBlockEditorService.ValidateField(
                    db, fld.Name, fld.DataType, fld.InitialValue, parsedByte, parsedBit, editingField: fld);
                if (!check.IsValid)
                {
                    ShowDbInlineError(check.ErrorMessage ?? LocalizationManager.Get(check.ErrorKey ?? "Str.Plc.DbErrOffsetOutOfRange"));
                    RenderDataBlockTab();
                    return;
                }
                if (CommitDbMutation(() => PlcDataBlockEditorService.UpdateField(
                    _plc.DraftProgram, db, fld, fld.DataType, fld.InitialValue, fld.Retain, parsedByte, parsedBit, fld.Comment)))
                {
                    RenderDataBlockTab();
                }
            }, mono: true);
            tbByte.Width = isBool ? 48 : 82;
            tbByte.ToolTip = "ByteOffset (0..255)";
            offsetPanel.Children.Add(tbByte);

            if (isBool)
            {
                var dotTb = new TextBlock
                {
                    Text = ".",
                    FontFamily = new FontFamily("Consolas"),
                    FontWeight = FontWeights.Bold,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(-2, 0, 3, 0)
                };
                dotTb.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimaryBrush");
                offsetPanel.Children.Add(dotTb);

                string bitText = layoutRow.BitOffset.ToString(CultureInfo.InvariantCulture);
                var tbBit = CreateEditableCell(bitText, rawBit =>
                {
                    if (_plc is null) return;
                    if (!int.TryParse(rawBit, NumberStyles.Integer, CultureInfo.InvariantCulture, out int bitVal))
                    {
                        ShowDbInlineError(LocalizationManager.Format("Str.Plc.DbErrOffsetOutOfRange", 0, OperandResolver.MaxDbBytes - 1));
                        RenderDataBlockTab();
                        return;
                    }
                    int targetByte = fld.ByteOffset ?? layoutRow.ByteOffset;
                    if (fld.ByteOffset == targetByte && fld.BitOffset == bitVal) return;

                    var check = PlcDataBlockEditorService.ValidateField(
                        db, fld.Name, fld.DataType, fld.InitialValue, targetByte, bitVal, editingField: fld);
                    if (!check.IsValid)
                    {
                        ShowDbInlineError(check.ErrorMessage ?? LocalizationManager.Get(check.ErrorKey ?? "Str.Plc.DbErrOffsetOutOfRange"));
                        RenderDataBlockTab();
                        return;
                    }
                    if (CommitDbMutation(() => PlcDataBlockEditorService.UpdateField(
                        _plc.DraftProgram, db, fld, fld.DataType, fld.InitialValue, fld.Retain, targetByte, bitVal, fld.Comment)))
                    {
                        RenderDataBlockTab();
                    }
                }, mono: true);
                tbBit.Width = 34;
                tbBit.ToolTip = "BitOffset (0..7)";
                offsetPanel.Children.Add(tbBit);
            }

            Grid.SetColumn(offsetPanel, 3);
            g.Children.Add(offsetPanel);
        }

        // Col 4: InitialValue (Start value) -> UpdateField
        var tbInit = CreateEditableCell(fld.InitialValue, newInit =>
        {
            if (_plc is null || string.Equals(fld.InitialValue, newInit, StringComparison.Ordinal)) return;
            var check = PlcDataBlockEditorService.ValidateField(
                db, fld.Name, fld.DataType, newInit, fld.ByteOffset, fld.BitOffset, editingField: fld);
            if (!check.IsValid)
            {
                ShowDbInlineError(check.ErrorMessage ?? LocalizationManager.Get(check.ErrorKey ?? "Str.Plc.DbErrInvalidInitialValue"));
                RenderDataBlockTab();
                return;
            }
            if (CommitDbMutation(() => PlcDataBlockEditorService.UpdateField(
                _plc.DraftProgram, db, fld, fld.DataType, newInit, fld.Retain, fld.ByteOffset, fld.BitOffset, fld.Comment)))
            {
                RenderDataBlockTab();
            }
        }, mono: true);
        Grid.SetColumn(tbInit, 4);
        g.Children.Add(tbInit);

        // Col 5: Retain CheckBox -> UpdateField
        var chkRetain = new CheckBox
        {
            IsChecked = fld.Retain,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        chkRetain.Click += (_, _) =>
        {
            if (_plc is null) return;
            bool nextRetain = chkRetain.IsChecked == true;
            if (nextRetain == fld.Retain) return;
            if (CommitDbMutation(() => PlcDataBlockEditorService.UpdateField(
                _plc.DraftProgram, db, fld, fld.DataType, fld.InitialValue, nextRetain, fld.ByteOffset, fld.BitOffset, fld.Comment)))
            {
                RenderDataBlockTab();
            }
        };
        Grid.SetColumn(chkRetain, 5);
        g.Children.Add(chkRetain);

        // Col 6: Monitor Value (in-place 10 Hz)
        liveTb = new TextBlock
        {
            Text = liveVal,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 4, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        liveTb.SetResourceReference(TextBlock.ForegroundProperty,
            liveVal.StartsWith("TRUE", StringComparison.OrdinalIgnoreCase) ? "AccentGreenBrush" : "TextSecondaryBrush");
        Grid.SetColumn(liveTb, 6);
        g.Children.Add(liveTb);

        // Col 7: Comment -> UpdateField
        var tbComment = CreateEditableCell(fld.Comment, newComment =>
        {
            if (_plc is null || string.Equals(fld.Comment, newComment, StringComparison.Ordinal)) return;
            if (CommitDbMutation(() => PlcDataBlockEditorService.UpdateField(
                _plc.DraftProgram, db, fld, fld.DataType, fld.InitialValue, fld.Retain, fld.ByteOffset, fld.BitOffset, newComment)))
            {
                RenderDataBlockTab();
            }
        }, mono: false);
        Grid.SetColumn(tbComment, 7);
        g.Children.Add(tbComment);

        // Col 8: Delete Field (kiểm tra FindFieldUsages trước khi xóa)
        var btnDel = new Button
        {
            Content = "×",
            Width = 24,
            Height = 22,
            Padding = new Thickness(0),
            FontSize = 12,
            FontWeight = FontWeights.Bold,
            ToolTip = LocalizationManager.Get("Str.Plc.DbDeleteField"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (TryFindResource("DangerToolbarButtonStyle") is Style dangerStyle)
            btnDel.Style = dangerStyle;
        btnDel.Click += (_, _) => OnDeleteDbFieldClick(db, fld);
        Grid.SetColumn(btnDel, 8);
        g.Children.Add(btnDel);

        border.Child = g;
        return border;
    }

    private static void AddDbHeaderCell(Grid g, int col, string text)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 10.6,
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 4, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
        Grid.SetColumn(tb, col);
        g.Children.Add(tb);
    }

    private static void AddDbStaticCell(Grid g, int col, string text, bool mono = false, bool bold = false, bool muted = false)
    {
        var tb = new TextBlock
        {
            Text = text,
            FontSize = 11,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            FontFamily = mono ? new FontFamily("Consolas") : new FontFamily("Segoe UI"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2, 0, 4, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        tb.SetResourceReference(TextBlock.ForegroundProperty, muted ? "TextSecondaryBrush" : "TextPrimaryBrush");
        Grid.SetColumn(tb, col);
        g.Children.Add(tb);
    }

    private string ReadDbLiveValue(bool canMonitor, string operand)
    {
        if (!canMonitor || _plc is null) return "-";
        var (text, ok, _) = _plc.Runtime.ReadWatchFormatted(_plc.DraftProgram, operand, PlcWatchFormat.Auto);
        return ok ? text : "-";
    }

    private void RefreshDbLiveValuesInPlace()
    {
        if (_plc is null || DataBlockTableContainer.Visibility != Visibility.Visible) return;
        if (IsKeyboardFocusWithinDbInputs()) return;

        bool canMonitor = _isSimulating && _plc.IsPowered;
        var tokens = WiringSim.Core.Services.ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        var greenBrush = CreateBrush(tokens["AccentGreenBrush"]);
        var mutedBrush = CreateBrush(tokens["TextSecondaryBrush"]);

        foreach (var (operand, tb) in _dbFieldLiveTextBlocks)
        {
            string liveVal = ReadDbLiveValue(canMonitor, operand);
            if (!string.Equals(tb.Text, liveVal, StringComparison.Ordinal))
                tb.Text = liveVal;
            tb.Foreground = canMonitor && liveVal.StartsWith("TRUE", StringComparison.OrdinalIgnoreCase)
                ? greenBrush
                : mutedBrush;
        }
    }

    private void OnAddGlobalDbClick(object sender, RoutedEventArgs e)
    {
        if (_plc is null) return;
        var dlg = new PlcDataBlockDialog(_plc.DraftProgram);
        var owner = Window.GetWindow(this);
        if (owner is { IsVisible: true })
            dlg.Owner = owner;

        if (dlg.ShowDialog() != true)
            return;

        PlcDataBlock? created = null;
        if (CommitDbMutation(() =>
        {
            created = PlcDataBlockEditorService.AddGlobalDataBlock(
                _plc.DraftProgram,
                dlg.SelectedDbNumber,
                dlg.SelectedDbName,
                dlg.SelectedIsOptimized);
            return created is not null;
        }))
        {
            _selectedDbNumber = created!.Number;
            _selectedDbIsInstance = false;
            RenderDataBlockTab();
        }
    }

    private void OnEditGlobalDbClick(object sender, RoutedEventArgs e)
    {
        if (_plc is null) return;
        var db = ResolveSelectedGlobalDb();
        if (db is null) return;

        var dlg = new PlcDataBlockDialog(_plc.DraftProgram, db);
        var owner = Window.GetWindow(this);
        if (owner is { IsVisible: true })
            dlg.Owner = owner;

        if (dlg.ShowDialog() != true)
            return;

        bool nameChanged = !string.Equals(db.Name, dlg.SelectedDbName, StringComparison.Ordinal);
        bool numChanged = db.Number != dlg.SelectedDbNumber;
        bool optChanged = db.IsOptimized != dlg.SelectedIsOptimized;
        if (!nameChanged && !numChanged && !optChanged)
            return;

        if (!db.IsOptimized && dlg.SelectedIsOptimized && !ConfirmSwitchToOptimizedIfNeeded(_plc.DraftProgram, db))
            return;

        if (CommitDbMutation(() =>
        {
            bool any = false;
            if (nameChanged)
                any |= PlcDataBlockEditorService.RenameDataBlock(_plc.DraftProgram, db, dlg.SelectedDbName) > 0;
            if (numChanged)
                any |= PlcDataBlockEditorService.RenumberDataBlock(_plc.DraftProgram, db, dlg.SelectedDbNumber) > 0;
            if (optChanged)
                any |= PlcDataBlockEditorService.SetOptimizedMode(_plc.DraftProgram, db, dlg.SelectedIsOptimized);
            return any;
        }))
        {
            _selectedDbNumber = db.Number;
            RenderDataBlockTab();
        }
    }

    private void OnDeleteGlobalDbClick(object sender, RoutedEventArgs e)
    {
        if (_plc is null) return;
        var db = ResolveSelectedGlobalDb();
        if (db is null) return;

        var usages = PlcDataBlockEditorService.FindDataBlockUsages(_plc.DraftProgram, db);
        if (usages.Count > 0)
        {
            string title = LocalizationManager.Get("Str.Plc.DbWarnDeleteInUseTitle");
            string body = LocalizationManager.Format(
                "Str.Plc.DbWarnDeleteInUseBody",
                db.Name,
                db.Number,
                usages.Count,
                FormatDbUsageList(usages));
            if (usages.Any(u => u.IsAbsoluteOffset))
                body += "\n\n" + LocalizationManager.Get("Str.Plc.DbWarnDeleteLegacyRawNote");

            if (MessageBox.Show(body, title, MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK)
                return;
        }

        if (CommitDbMutation(() => PlcDataBlockEditorService.DeleteDataBlock(_plc.DraftProgram, db)))
        {
            _selectedDbNumber = null;
            RenderDataBlockTab();
        }
    }

    private void OnAddDbFieldClick(object sender, RoutedEventArgs e)
    {
        if (_plc is null) return;
        var db = ResolveSelectedGlobalDb();
        if (db is null) return;

        int idx = 1;
        string candidate;
        do
        {
            candidate = $"Field_{idx++}";
        } while (db.Fields.Any(f => f.Name.Equals(candidate, StringComparison.OrdinalIgnoreCase)));

        if (CommitDbMutation(() =>
        {
            PlcDataBlockEditorService.AddField(_plc.DraftProgram, db, candidate, "Bool", string.Empty);
            return true;
        }))
        {
            RenderDataBlockTab();
        }
    }

    private void OnDeleteDbFieldClick(PlcDataBlock db, PlcDbField fld)
    {
        if (_plc is null || db.Kind == PlcDataBlockKind.Instance) return;

        var usages = PlcDataBlockEditorService.FindFieldUsages(_plc.DraftProgram, db, fld.Name);
        if (usages.Count > 0)
        {
            string title = LocalizationManager.Get("Str.Plc.DbWarnDeleteInUseTitle");
            string body = LocalizationManager.Format(
                "Str.Plc.DbWarnDeleteFieldInUseBody",
                db.Name,
                fld.Name,
                usages.Count,
                FormatDbUsageList(usages));
            if (MessageBox.Show(body, title, MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK)
                return;
        }

        if (CommitDbMutation(() => PlcDataBlockEditorService.DeleteField(_plc.DraftProgram, db, fld)))
            RenderDataBlockTab();
    }

    private void OnSelectedDbHeaderKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if (ReferenceEquals(sender, TbSelectedDbName))
                OnSelectedDbNameCommit(sender, e);
            else if (ReferenceEquals(sender, TbSelectedDbNumber))
                OnSelectedDbNumberCommit(sender, e);
            e.Handled = true;
        }
    }

    private void OnSelectedDbNameCommit(object sender, RoutedEventArgs e)
    {
        if (_updatingDbHeaderUi || _plc is null) return;
        var db = ResolveSelectedGlobalDb();
        if (db is null) return;

        string newName = PlcAddressHelper.StripQuotes(TbSelectedDbName.Text ?? string.Empty).Trim();
        if (string.Equals(db.Name, newName, StringComparison.Ordinal)) return;

        var check = PlcDataBlockEditorService.ValidateDataBlock(_plc.DraftProgram, db.Number, newName, editingDb: db);
        if (!check.IsValid)
        {
            ShowDbInlineError(check.ErrorMessage ?? LocalizationManager.Get(check.ErrorKey ?? "Str.Plc.DbErrInvalidName"));
            _updatingDbHeaderUi = true;
            TbSelectedDbName.Text = db.Name;
            _updatingDbHeaderUi = false;
            return;
        }

        if (CommitDbMutation(() => PlcDataBlockEditorService.RenameDataBlock(_plc.DraftProgram, db, newName) > 0))
            RenderDataBlockTab();
    }

    private void OnSelectedDbNumberCommit(object sender, RoutedEventArgs e)
    {
        if (_updatingDbHeaderUi || _plc is null) return;
        var db = ResolveSelectedGlobalDb();
        if (db is null) return;

        if (!int.TryParse((TbSelectedDbNumber.Text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int newNum))
        {
            ShowDbInlineError(LocalizationManager.Format("Str.Plc.DbErrNumberRange", 1, OperandResolver.MaxDbCount));
            _updatingDbHeaderUi = true;
            TbSelectedDbNumber.Text = db.Number.ToString(CultureInfo.InvariantCulture);
            _updatingDbHeaderUi = false;
            return;
        }

        if (newNum == db.Number) return;

        var check = PlcDataBlockEditorService.ValidateDataBlock(_plc.DraftProgram, newNum, db.Name, editingDb: db);
        if (!check.IsValid)
        {
            ShowDbInlineError(check.ErrorMessage ?? LocalizationManager.Get(check.ErrorKey ?? "Str.Plc.DbErrNumberDuplicate"));
            _updatingDbHeaderUi = true;
            TbSelectedDbNumber.Text = db.Number.ToString(CultureInfo.InvariantCulture);
            _updatingDbHeaderUi = false;
            return;
        }

        if (CommitDbMutation(() => PlcDataBlockEditorService.RenumberDataBlock(_plc.DraftProgram, db, newNum) > 0))
        {
            _selectedDbNumber = db.Number;
            RenderDataBlockTab();
        }
    }

    private void OnSelectedDbOptimizedClick(object sender, RoutedEventArgs e)
    {
        if (_updatingDbHeaderUi || _plc is null) return;
        var db = ResolveSelectedGlobalDb();
        if (db is null) return;

        bool targetOptimized = ChkSelectedDbOptimized.IsChecked == true;
        if (targetOptimized == db.IsOptimized) return;

        if (targetOptimized && !ConfirmSwitchToOptimizedIfNeeded(_plc.DraftProgram, db))
        {
            _updatingDbHeaderUi = true;
            ChkSelectedDbOptimized.IsChecked = db.IsOptimized;
            _updatingDbHeaderUi = false;
            return;
        }

        if (CommitDbMutation(() => PlcDataBlockEditorService.SetOptimizedMode(_plc.DraftProgram, db, targetOptimized)))
            RenderDataBlockTab();
    }
}
