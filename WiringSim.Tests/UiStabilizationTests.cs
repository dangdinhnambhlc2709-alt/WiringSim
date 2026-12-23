using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Components.Loads;
using WiringSim.Models.Components.Sources;
using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using WiringSim.Models.Schematic;
using WiringSim.Models.Serialization;
using Xunit;
using Xunit.Abstractions;

namespace WiringSim.Tests;

/// <summary>
/// Bộ kiểm thử ổn định hóa giao diện &amp; hiệu năng cho FEAT-004 (S50..S59).
/// Theo DEV-14: kiểm thử logic &amp; parity tĩnh headless trên net8.0.
/// </summary>
public sealed class UiStabilizationTests
{
    private readonly ITestOutputHelper _output;

    public UiStabilizationTests(ITestOutputHelper output)
    {
        _output = output;
    }
    [Fact]
    public void S50_UndoDedup_SavedAtExcluded_AndNoSpuriousUndo()
    {
        // (a) Kiểm chứng CircuitSerializer(includeTimestamp: false) dùng DateTime.UnixEpoch
        //     và CircuitHistoryManager.Reset/RecordSnapshot khử trùng 100%, không sinh undo giả.
        var plc = new PlcControllerComponent { X = 120, Y = 120 };
        var lamp = new PilotLightComponent { X = 560, Y = 160 };
        var wire = new WireModel(plc.DqTerminals[0], lamp.X1, WireColorPreset.Red_L1_DCPlus);
        var sym = new SchematicSymbol(SchematicSymbolType.Fuse, "FU1", 40, 60) { X = 140, Y = 200 };

        string epochJson1 = CircuitSerializer.SerializeToJsonString(
            [plc, lamp], [wire], title: "FEAT004_S50", indented: false, [sym], [], includeTimestamp: false);
        string epochJson2 = CircuitSerializer.SerializeToJsonString(
            [plc, lamp], [wire], title: "FEAT004_S50", indented: false, [sym], [], includeTimestamp: false);

        Assert.Equal(epochJson1, epochJson2);
        var epochDto = JsonSerializer.Deserialize<CircuitDocumentDto>(epochJson1);
        Assert.NotNull(epochDto);
        Assert.Equal(DateTime.UnixEpoch, epochDto!.SavedAt);

        var history = new CircuitHistoryManager();
        history.Reset([plc, lamp], [wire], [sym], []);

        int stateChangedCount = 0;
        history.StateChanged += () => stateChangedCount++;

        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);

        for (int i = 0; i < 4; i++)
        {
            bool recorded = history.RecordSnapshot([plc, lamp], [wire], [sym], []);
            Assert.False(recorded);
        }

        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.Equal(0, stateChangedCount);

        // Thay đổi thật -> RecordSnapshot trả true; gọi lại ngay với cùng trạng thái -> trả false
        plc.DraftProgram.SystemMemoryByte = 15;
        plc.DraftProgram.EnsureTagExists("%M15.0", "SYS_FIRST_SCAN", "Bool");
        Assert.True(history.RecordSnapshot([plc, lamp], [wire], [sym], []));
        Assert.True(history.CanUndo);
        Assert.Equal(1, stateChangedCount);

        Assert.False(history.RecordSnapshot([plc, lamp], [wire], [sym], []));
        Assert.Equal(1, stateChangedCount);

        // (b) SerializeToJsonString(..., includeTimestamp: true) giữ timestamp thực;
        //     Deserialize đọc lại chuẩn cả JSON epoch lẫn JSON có SavedAt thực (tương thích ngược).
        DateTime beforeSave = DateTime.Now.AddSeconds(-5);
        string fileJson = CircuitSerializer.SerializeToJsonString(
            [plc, lamp], [wire], title: "FEAT004_Save", indented: true, [sym], [], includeTimestamp: true);
        DateTime afterSave = DateTime.Now.AddSeconds(5);

        var fileDto = JsonSerializer.Deserialize<CircuitDocumentDto>(fileJson);
        Assert.NotNull(fileDto);
        Assert.NotEqual(DateTime.UnixEpoch, fileDto!.SavedAt);
        Assert.InRange(fileDto.SavedAt, beforeSave, afterSave);

        // Round-trip JSON có SavedAt = UnixEpoch
        var fromEpoch = CircuitSerializer.DeserializeFullFromJsonString(epochJson1);
        Assert.Equal("FEAT004_S50", fromEpoch.Title);
        Assert.Equal(2, fromEpoch.Components.Count);
        Assert.Single(fromEpoch.Wires);
        Assert.Single(fromEpoch.SchematicSymbols);

        // Round-trip JSON có SavedAt hiện hành
        var fromReal = CircuitSerializer.DeserializeFullFromJsonString(fileJson);
        Assert.Equal("FEAT004_Save", fromReal.Title);
        Assert.Equal(2, fromReal.Components.Count);
        Assert.Single(fromReal.Wires);
        Assert.Single(fromReal.SchematicSymbols);
        var restoredPlc = Assert.Single(fromReal.Components.OfType<PlcControllerComponent>());
        Assert.Equal(15, restoredPlc.DraftProgram.SystemMemoryByte);

        // Tương thích ngược với JSON file cũ mang SavedAt thực cố định trong quá khứ
        var legacyNode = JsonNode.Parse(fileJson)!.AsObject();
        legacyNode["SavedAt"] = "2025-06-15T09:30:00";
        string legacyTimestampJson = legacyNode.ToJsonString();
        var legacyDto = JsonSerializer.Deserialize<CircuitDocumentDto>(legacyTimestampJson);
        Assert.NotNull(legacyDto);
        Assert.Equal(new DateTime(2025, 6, 15, 9, 30, 0), legacyDto!.SavedAt);
        var fromLegacy = CircuitSerializer.DeserializeFromJsonString(legacyTimestampJson);
        Assert.Equal("FEAT004_Save", fromLegacy.Title);
        Assert.Equal(2, fromLegacy.Components.Count);
        Assert.Single(fromLegacy.Wires);

        // (c) Kiểm tĩnh mã nguồn Tables.cs & Advanced.cs:
        //     mọi PushUndoSnapshot() trong 4 hàm F1/F2 đều có chốt diff bảo vệ ngay trước đó.
        string root = FindSolutionRoot();
        string tablesPath = Path.Combine(root, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.Tables.cs");
        string advancedPath = Path.Combine(root, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.Advanced.cs");

        string tablesStripped = StripCommentsAndStrings(File.ReadAllText(tablesPath));
        string advancedStripped = StripCommentsAndStrings(File.ReadAllText(advancedPath));

        string applyMemBody = ExtractMethodBody(tablesStripped, "private void ApplyMemConfigFromPopup()");
        string buildTagBody = ExtractMethodBody(tablesStripped, "private Border BuildTagDataRow(");
        string buildWatchBody = ExtractMethodBody(tablesStripped, "private Border BuildWatchDataRow(");
        string buildForceBody = ExtractMethodBody(advancedStripped, "private Border BuildForceDataRow(");
        string stopModeBody = ExtractMethodBody(advancedStripped, "private void OnStopOutputModeChanged(");

        // F1: ApplyMemConfigFromPopup kiểm diff đủ 6 trường trước PushUndoSnapshot() và không gọi UpdateMemConfigPreviews() trước chốt !changed
        int memPushIdx = applyMemBody.IndexOf("PushUndoSnapshot()", StringComparison.Ordinal);
        Assert.True(memPushIdx > 0, "ApplyMemConfigFromPopup must call PushUndoSnapshot()");
        string beforeMemPush = applyMemBody[..memPushIdx];
        Assert.Contains("EnableSystemMemory", beforeMemPush);
        Assert.Contains("SystemMemoryByte", beforeMemPush);
        Assert.Contains("EnableClockMemory", beforeMemPush);
        Assert.Contains("ClockMemoryByte", beforeMemPush);
        Assert.Contains("MaxCycleTimeMs", beforeMemPush);
        Assert.Contains("StopOutputMode", beforeMemPush);
        Assert.Contains("if (!changed)", beforeMemPush);
        Assert.DoesNotContain("UpdateMemConfigPreviews()", beforeMemPush);
        Assert.Contains("UpdateMemConfigPreviews()", applyMemBody[memPushIdx..]);

        // OnStopOutputModeChanged ủy quyền trực tiếp cho ApplyMemConfigFromPopup sau guard _updatingMemConfigUi
        Assert.Contains("_updatingMemConfigUi", stopModeBody);
        Assert.Contains("ApplyMemConfigFromPopup()", stopModeBody);
        Assert.DoesNotContain("PushUndoSnapshot()", stopModeBody);

        // F2: Mọi điểm gọi PushUndoSnapshot() trong cả 4 hàm đều có chốt diff cục bộ bảo vệ
        AssertEveryPushUndoHasDiffGuard("ApplyMemConfigFromPopup", applyMemBody);
        AssertEveryPushUndoHasDiffGuard("BuildTagDataRow", buildTagBody);
        AssertEveryPushUndoHasDiffGuard("BuildWatchDataRow", buildWatchBody);
        AssertEveryPushUndoHasDiffGuard("BuildForceDataRow", buildForceBody);

        // Xác nhận tbAddr trong BuildTagDataRow đã gộp đường commit (không lặp khối diff NormalizeAddress ở onEnter)
        int addrNormalizeCalls = CountOccurrences(buildTagBody, "PlcProgramModel.NormalizeAddress(");
        Assert.Equal(2, addrNormalizeCalls); // 1 lần kiểm isDb đầu hàm + 1 lần trong CommitTagAddress

        // Xác nhận BuildWatchDataRow không gọi PushUndoSnapshot cho IsSelectedForModify / ModifyValue
        Assert.Equal(2, CountOccurrences(buildWatchBody, "PushUndoSnapshot()"));
        Assert.Equal(4, CountOccurrences(buildForceBody, "PushUndoSnapshot()"));

        // B2 (nợ WARN #5 từ Audit B1): nhánh Key.Enter của CreateEditableCell phải gọi onChanged( TRƯỚC onEnter?.Invoke()
        string createEditableCellBody = ExtractMethodBody(tablesStripped, "private TextBox CreateEditableCell(");
        int keyEnterIdx = createEditableCellBody.IndexOf("Key.Enter", StringComparison.Ordinal);
        Assert.True(keyEnterIdx > 0, "CreateEditableCell must handle Key.Enter");
        string enterBranch = createEditableCellBody[keyEnterIdx..];
        int onChangedEnterIdx = enterBranch.IndexOf("onChanged(", StringComparison.Ordinal);
        int onEnterInvokeIdx = enterBranch.IndexOf("onEnter?.Invoke()", StringComparison.Ordinal);
        Assert.True(onChangedEnterIdx > 0, "CreateEditableCell Key.Enter branch must call onChanged(");
        Assert.True(onEnterInvokeIdx > 0, "CreateEditableCell Key.Enter branch must call onEnter?.Invoke()");
        Assert.True(onChangedEnterIdx < onEnterInvokeIdx,
            "CreateEditableCell Key.Enter branch must call onChanged( strictly BEFORE onEnter?.Invoke()");
    }

    [Fact]
    public void S51_UiParity_GraphOverlayInPlace_AndLegacyRemoved()
    {
        string root = FindSolutionRoot();
        string wpfControlsDir = Path.Combine(root, "WiringSim", "UI", "Controls");
        string xamlCsPath = Path.Combine(wpfControlsDir, "PlcLadderEditorControl.xaml.cs");
        string graphCanvasPath = Path.Combine(wpfControlsDir, "PlcLadderEditorControl.GraphCanvas.cs");

        string xamlCsStripped = StripCommentsAndStrings(File.ReadAllText(xamlCsPath));
        string graphCanvasStripped = StripCommentsAndStrings(File.ReadAllText(graphCanvasPath));

        // 1. F4 (BH-03): Overlay in-place (OpenInPlaceContactSwitcher & _closingBranchSource) có 0 RenderNetworks() khi mở/đóng/toggle
        string openSwitcherBody = ExtractMethodBody(graphCanvasStripped, "private void OpenInPlaceContactSwitcher(");
        int switchKindIdx = openSwitcherBody.IndexOf("SwitchContactKind(", StringComparison.Ordinal);
        Assert.True(switchKindIdx > 0, "OpenInPlaceContactSwitcher must invoke SwitchContactKind on kind change.");
        int afterRowClickIdx = openSwitcherBody.IndexOf("listStack.Children.Add(rowBtn)", switchKindIdx, StringComparison.Ordinal);
        Assert.True(afterRowClickIdx > switchKindIdx, "OpenInPlaceContactSwitcher must append switcher option rows.");

        // Mở popup / toggle tắt khi đang mở / click lại cùng loại tiếp điểm / đóng bằng Esc / sự kiện Closed: 0 RenderNetworks()
        Assert.Equal(0, CountOccurrences(openSwitcherBody[..switchKindIdx], "RenderNetworks()"));
        Assert.Equal(0, CountOccurrences(openSwitcherBody[afterRowClickIdx..], "RenderNetworks()"));
        // Duy nhất 1 RenderNetworks() trong nhánh đổi sang loại tiếp điểm khác
        Assert.Equal(1, CountOccurrences(openSwitcherBody, "RenderNetworks()"));
        Assert.Contains("CloseInPlaceContactSwitcherPopup()", openSwitcherBody[..switchKindIdx]);
        Assert.Contains("Key.Escape", openSwitcherBody[afterRowClickIdx..]);
        Assert.Contains("popup.IsOpen = true", openSwitcherBody[afterRowClickIdx..]);

        string closePopupBody = ExtractMethodBody(graphCanvasStripped, "private void CloseInPlaceContactSwitcherPopup()");
        Assert.Equal(0, CountOccurrences(closePopupBody, "RenderNetworks()"));

        string closeBranchGraphBody = ExtractMethodBody(graphCanvasStripped, "private void CloseParallelBranchGraph()");
        Assert.Equal(0, CountOccurrences(closeBranchGraphBody, "RenderNetworks()"));
        Assert.Contains("SetClosingBranchSourceInPlace(", closeBranchGraphBody);

        string setClosingBody = ExtractMethodBody(graphCanvasStripped, "private void SetClosingBranchSourceInPlace(");
        Assert.Equal(0, CountOccurrences(setClosingBody, "RenderNetworks()"));
        Assert.Contains("_closingBranchSource = source", setClosingBody);
        Assert.Contains("UpdateCloseBranchEscapeHook()", setClosingBody);
        Assert.Contains("UpdateCloseBranchOverlayInPlace(", setClosingBody);

        string updateCloseOverlayBody = ExtractMethodBody(graphCanvasStripped, "private void UpdateCloseBranchOverlayInPlace(");
        Assert.Equal(0, CountOccurrences(updateCloseOverlayBody, "RenderNetworks()"));

        string clearOverlaysBody = ExtractMethodBody(graphCanvasStripped, "private void ClearInPlaceGraphOverlays()");
        Assert.Equal(0, CountOccurrences(clearOverlaysBody, "RenderNetworks()"));
        Assert.Contains("CloseInPlaceContactSwitcherPopup()", clearOverlaysBody);
        Assert.Contains("UpdateCloseBranchEscapeHook()", clearOverlaysBody);

        string escHookBody = ExtractMethodBody(graphCanvasStripped, "private void OnWindowPreviewKeyDownForInPlaceOverlay(");
        Assert.Equal(0, CountOccurrences(escHookBody, "RenderNetworks()"));
        Assert.Contains("Key.Escape", escHookBody);
        Assert.Contains("CloseInPlaceContactSwitcherPopup()", escHookBody);
        Assert.Contains("SetClosingBranchSourceInPlace(null)", escHookBody);

        Assert.Contains("cancelBtn.Click += (_, _) => SetClosingBranchSourceInPlace(null)", graphCanvasStripped);
        Assert.Contains("SetClosingBranchSourceInPlace(wasActive ? null :", graphCanvasStripped);

        // 2. IsDoubleClickEvent( trên toàn bộ mã nguồn production:
        //    đúng 1 định nghĩa tại xaml.cs, 0 điểm gọi tại xaml.cs, đúng 6 điểm gọi tại GraphCanvas.cs, 0 ở tệp khác
        string[] productionRoots =
        [
            Path.Combine(root, "WiringSim"),
            Path.Combine(root, "WiringSim.Core"),
            Path.Combine(root, "WiringSim.Avalonia")
        ];
        int totalProdDefs = 0;
        int totalProdCalls = 0;
        int xamlDefs = 0;
        int xamlCalls = 0;
        int graphCalls = 0;

        foreach (string prodRoot in productionRoots)
        {
            foreach (string filePath in Directory.EnumerateFiles(prodRoot, "*.cs", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(root, filePath).Replace('\\', '/');
                if (rel.Contains("/bin/", StringComparison.OrdinalIgnoreCase) ||
                    rel.Contains("/obj/", StringComparison.OrdinalIgnoreCase))
                    continue;

                string stripped = StripCommentsAndStrings(File.ReadAllText(filePath));
                int totalOcc = CountOccurrences(stripped, "IsDoubleClickEvent(");
                if (totalOcc == 0) continue;

                int defOcc = Regex.Matches(stripped, @"\bbool\s+IsDoubleClickEvent\(").Count;
                int callOcc = totalOcc - defOcc;
                totalProdDefs += defOcc;
                totalProdCalls += callOcc;

                if (string.Equals(Path.GetFullPath(filePath), Path.GetFullPath(xamlCsPath), StringComparison.OrdinalIgnoreCase))
                {
                    xamlDefs += defOcc;
                    xamlCalls += callOcc;
                }
                else if (string.Equals(Path.GetFullPath(filePath), Path.GetFullPath(graphCanvasPath), StringComparison.OrdinalIgnoreCase))
                {
                    graphCalls += callOcc;
                }
                else
                {
                    Assert.Fail($"Unexpected IsDoubleClickEvent occurrence in {rel} (defs={defOcc}, calls={callOcc}).");
                }
            }
        }

        Assert.Equal(1, xamlDefs);
        Assert.Equal(0, xamlCalls);
        Assert.Equal(6, graphCalls);
        Assert.Equal(1, totalProdDefs);
        Assert.Equal(6, totalProdCalls);

        // 3. B2-cleanup (BH-04, §4.2): 6 hàm Legacy = 0 định nghĩa/tham chiếu và 2 dict Legacy = 0 khai báo/tham chiếu
        //    trên toàn bộ PlcLadderEditorControl*.cs
        string[] ladderPartialFiles = Directory.GetFiles(wpfControlsDir, "PlcLadderEditorControl*.cs");
        Assert.Equal(5, ladderPartialFiles.Length);

        string[] removedLegacySymbols =
        [
            "RenderNetworksLegacy",
            "BuildElementVisual",
            "NavigateHorizontal",
            "NavigateVertical",
            "UpdateSelectionVisualsInPlace",
            "SelectAndScrollNode",
            "_nodeSelectionBorders",
            "_emptySlotBorders"
        ];

        foreach (string partialPath in ladderPartialFiles)
        {
            string stripped = StripCommentsAndStrings(File.ReadAllText(partialPath));
            string fileName = Path.GetFileName(partialPath);
            foreach (string sym in removedLegacySymbols)
            {
                Assert.Equal(0, CountOccurrences(stripped, sym));
                Assert.False(
                    Regex.IsMatch(stripped, $@"\b{Regex.Escape(sym)}\b"),
                    $"Removed Legacy symbol '{sym}' still found in {fileName}.");
            }
        }

        // 4. Đóng WARN-B2-1(a) & WARN-B2-1(b) trong PlcLadderEditorControl.xaml.cs
        string wpfBindPlcBody = ExtractMethodBody(xamlCsStripped, "public void BindPlc(");
        Assert.Contains("_tagLiveTextBlocks.Clear()", wpfBindPlcBody);
        Assert.Contains("_sysTagLiveEntries.Clear()", wpfBindPlcBody);

        Assert.Contains("Unloaded += OnEditorUnloaded;", xamlCsStripped);
        string unloadedBody = ExtractMethodBody(xamlCsStripped, "private void OnEditorUnloaded(");
        Assert.Contains("ClearInPlaceGraphOverlays()", unloadedBody);
        Assert.Contains("UpdateCloseBranchEscapeHook()", unloadedBody);
    }

    [Fact]
    public void S52_UiParity_BindPlcNoDuplicateRebuild_AndMonitor10Hz()
    {
        string root = FindSolutionRoot();

        string plcViewPath = Path.Combine(root, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml.cs");
        string mainViewPath = Path.Combine(root, "WiringSim.Avalonia", "Views", "MainView.axaml.cs");
        string mainWinPath = Path.Combine(root, "WiringSim", "UI", "MainWindow.xaml.cs");
        string graphCanvasPath = Path.Combine(root, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.GraphCanvas.cs");
        string tablesPath = Path.Combine(root, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.Tables.cs");

        string plcViewRaw = File.ReadAllText(plcViewPath);
        string tablesRaw = File.ReadAllText(tablesPath);

        string plcViewStripped = StripCommentsAndStrings(plcViewRaw);
        string mainViewStripped = StripCommentsAndStrings(File.ReadAllText(mainViewPath));
        string mainWinStripped = StripCommentsAndStrings(File.ReadAllText(mainWinPath));
        string graphCanvasStripped = StripCommentsAndStrings(File.ReadAllText(graphCanvasPath));
        string tablesStripped = StripCommentsAndStrings(tablesRaw);

        // 1. F7 (BH-10): BindPlc chỉ dựng Ladder đúng 1 lần qua ShowTab(0), không gọi trùng RebuildNetworksUi()
        //    và không eager-build tab ẩn Tags / DataBlocks (chỉ đánh dấu dirty cho lazy-build).
        string bindPlcBody = ExtractMethodBody(plcViewStripped, "public void BindPlc(");
        Assert.Contains("ShowTab(0)", bindPlcBody);
        Assert.Equal(0, CountOccurrences(bindPlcBody, "RebuildNetworksUi()"));
        Assert.Equal(0, CountOccurrences(bindPlcBody, "RebuildTagsUi()"));
        Assert.Equal(0, CountOccurrences(bindPlcBody, "RebuildDataBlocksUi()"));
        Assert.Contains("_tagsTabDirty = true", bindPlcBody);
        Assert.Contains("_dataBlocksTabDirty = true", bindPlcBody);

        // ShowTab(int index): tab ẩn Tags (1) và DataBlocks (3) chỉ dựng khi cờ dirty = true
        string showTabBody = ExtractMethodBody(plcViewStripped, "private void ShowTab(");
        Assert.Contains("RebuildNetworksUi()", showTabBody);
        Assert.Contains("_tagsTabDirty", showTabBody);
        Assert.Contains("RebuildTagsUi()", showTabBody);
        Assert.Contains("_dataBlocksTabDirty", showTabBody);
        Assert.Contains("RebuildDataBlocksUi()", showTabBody);

        // Chip tiếp điểm đang active trên Avalonia: kiểm diff _editingGraphNode.Kind == cKind trước PushUndoSnapshot / RebuildNetworksUi
        string openNodeEditorBody = ExtractMethodBody(plcViewStripped, "private void OpenGraphNodeEditor(");
        int switchContactIdx = openNodeEditorBody.IndexOf("SwitchContactKind(", StringComparison.Ordinal);
        Assert.True(switchContactIdx > 0, "OpenGraphNodeEditor must call SwitchContactKind");
        int chipClickStart = openNodeEditorBody.LastIndexOf("chip.Click", switchContactIdx, StringComparison.Ordinal);
        Assert.True(chipClickStart >= 0, "OpenGraphNodeEditor must wire chip.Click");
        string chipClickBeforeSwitch = openNodeEditorBody[chipClickStart..switchContactIdx];
        Assert.True(
            chipClickBeforeSwitch.Contains("_editingGraphNode.Kind == cKind", StringComparison.Ordinal) ||
            chipClickBeforeSwitch.Contains("cKind == _editingGraphNode.Kind", StringComparison.Ordinal),
            "Active contact chip must short-circuit when cKind == _editingGraphNode.Kind before PushUndoSnapshot/RebuildNetworksUi");

        // 2. F7 Parity 10 Hz: cả WPF MainWindow.xaml.cs và Avalonia MainView.axaml.cs đều chia tần số /2 cho PLC monitor
        Assert.Contains("_plcMonitorTickDivider % 2 == 0", mainWinStripped);
        Assert.Contains("RefreshOnlineMonitoring()", mainWinStripped);

        string mainViewTickBody = ExtractMethodBody(mainViewStripped, "private void OnSimulationTickCompleted()");
        Assert.Contains("_plcMonitorTickDivider % 2 == 0", mainViewTickBody);
        Assert.Contains("PlcLadderOverlayView.RefreshLiveState()", mainViewTickBody);

        // 3. F4/F5 WPF: overlay tại chỗ không rebuild, JumpToDiagnostic không gọi SelectAndScrollNode,
        //    RefreshTagLiveValuesInPlace không cấp phát khóa chuỗi và không gọi GetSystemAndClockTags
        string openSwitcherBody = ExtractMethodBody(graphCanvasStripped, "private void OpenInPlaceContactSwitcher(");
        Assert.Contains("new Popup", openSwitcherBody);
        Assert.Contains("Key.Escape", openSwitcherBody);
        int switcherMutationIdx = openSwitcherBody.IndexOf("SwitchContactKind(", StringComparison.Ordinal);
        Assert.True(switcherMutationIdx > 0, "OpenInPlaceContactSwitcher popup must support SwitchContactKind on change");
        Assert.Equal(0, CountOccurrences(openSwitcherBody[..switcherMutationIdx], "RenderNetworks()"));
        Assert.Contains("node.Kind == captured", openSwitcherBody[..switcherMutationIdx]);

        string closeBranchBody = ExtractMethodBody(graphCanvasStripped, "private void CloseParallelBranchGraph()");
        Assert.Equal(0, CountOccurrences(closeBranchBody, "RenderNetworks()"));
        Assert.Contains("SetClosingBranchSourceInPlace(", closeBranchBody);

        Assert.Contains("DragCloseHitRadiusPx", graphCanvasStripped);
        Assert.Equal(6, CountOccurrences(graphCanvasStripped, "IsDoubleClickEvent("));

        string jumpDiagBody = ExtractMethodBody(tablesStripped, "private void JumpToDiagnostic(");
        Assert.Equal(0, CountOccurrences(jumpDiagBody, "SelectAndScrollNode()"));
        Assert.Contains("NavigateToGraphDiagnosticTarget(", jumpDiagBody);

        string refreshTagLiveStripped = ExtractMethodBody(tablesStripped, "private void RefreshTagLiveValuesInPlace()");
        Assert.Equal(0, CountOccurrences(refreshTagLiveStripped, "GetSystemAndClockTags()"));
        string refreshTagLiveRaw = ExtractMethodBody(tablesRaw, "private void RefreshTagLiveValuesInPlace()");
        Assert.DoesNotContain("$\"tag:", refreshTagLiveRaw);
        Assert.DoesNotContain("$\"sys:", refreshTagLiveRaw);
    }

    [Fact]
    public void S53_UiParity_StaticCircuitNoUnconditionalInvalidate()
    {
        string root = FindSolutionRoot();
        string mainWinPath = Path.Combine(root, "WiringSim", "UI", "MainWindow.xaml.cs");
        string wpfCanvasPath = Path.Combine(root, "WiringSim", "UI", "Controls", "WiringCanvasControl.cs");
        string avaCanvasPath = Path.Combine(root, "WiringSim.Avalonia", "Controls", "AvaloniaWiringCanvas.cs");

        string mainWinStripped = StripCommentsAndStrings(File.ReadAllText(mainWinPath));
        string wpfCanvasRaw = File.ReadAllText(wpfCanvasPath);
        string avaCanvasRaw = File.ReadAllText(avaCanvasPath);
        string wpfCanvasStripped = StripCommentsAndStrings(wpfCanvasRaw);
        string avaCanvasStripped = StripCommentsAndStrings(avaCanvasRaw);

        // 1. P2 (REQ-04): MainWindow.xaml.cs không gọi WiringCanvas.InvalidateVisual() vô điều kiện trong SimulationTickCompleted
        string tickHandlerBody = ExtractMethodBody(mainWinStripped, "_simEngine.SimulationTickCompleted +=");
        Assert.Contains("WiringCanvas.NotifySimulationTickCompleted()", tickHandlerBody);
        Assert.DoesNotContain("WiringCanvas.InvalidateVisual()", tickHandlerBody);

        string wpfNotifyBody = ExtractMethodBody(wpfCanvasStripped, "public void NotifySimulationTickCompleted()");
        Assert.Contains("ComputeDiscreteSimVisualHash()", wpfNotifyBody);
        Assert.Contains("if (stateChanged)", wpfNotifyBody);

        // 2. P9 (BH-09, REQ-04): AvaloniaWiringCanvas.DrawGrid dùng DrawingBrush tile cache (1 draw call, 0 DrawRectangle từng chấm)
        Assert.Contains("private const double GridStep = 20.0;", avaCanvasStripped);
        Assert.Contains("GridBrushCache", avaCanvasStripped);

        string getGridBrushBody = ExtractMethodBody(avaCanvasStripped, "private static DrawingBrush GetCachedGridBrush(");
        Assert.Contains("GridBrushCache.TryGetValue(", getGridBrushBody);
        Assert.Contains("new DrawingBrush(", getGridBrushBody);
        Assert.Contains("TileMode.Tile", getGridBrushBody);

        string drawGridBody = ExtractMethodBody(avaCanvasStripped, "private void DrawGrid(");
        Assert.Equal(0, CountOccurrences(drawGridBody, "DrawRectangle("));
        Assert.Equal(1, CountOccurrences(drawGridBody, "dc.FillRectangle("));
        Assert.False(Regex.IsMatch(drawGridBody, @"\b(for|foreach|while)\s*\("),
            "AvaloniaWiringCanvas.DrawGrid must not iterate per-dot in a loop.");
        Assert.Contains("GetCachedGridBrush(", drawGridBody);

        // 3. Đồng bộ ngưỡng ẩn lưới 0.42 & minor 12 px giữa Avalonia DrawGrid và WPF DrawDotGrid
        Assert.Contains("ZoomScale < 0.42", drawGridBody);
        Assert.Contains(">= 12.0", drawGridBody);
        Assert.DoesNotContain("< 8.0", drawGridBody);
        Assert.DoesNotContain(">= 14.0", drawGridBody);

        string wpfDrawDotGridBody = ExtractMethodBody(wpfCanvasStripped, "private void DrawDotGrid(");
        Assert.Contains("ZoomScale < 0.42", wpfDrawDotGridBody);
        Assert.Contains(">= 12.0", wpfDrawDotGridBody);

        // 4. DEV-12: comment xác nhận _hitZones viewport +100px đệm tại Render/OnRender của cả 2 canvas
        const string dev12Comment = "// _hitZones chỉ lưu thiết bị trong viewport +100px đệm (DEV-12, [VERIFY-20](a))";

        int avaRenderIdx = avaCanvasRaw.IndexOf("public override void Render(DrawingContext dc)", StringComparison.Ordinal);
        int avaHitClearIdx = avaCanvasRaw.IndexOf("_hitZones.Clear();", avaRenderIdx, StringComparison.Ordinal);
        Assert.True(avaRenderIdx >= 0 && avaHitClearIdx > avaRenderIdx, "Avalonia Render/_hitZones.Clear not found.");
        string avaRenderBeforeHitClear = avaCanvasRaw[avaRenderIdx..avaHitClearIdx];
        Assert.Contains(dev12Comment, avaRenderBeforeHitClear);

        int wpfOnRenderIdx = wpfCanvasRaw.IndexOf("protected override void OnRender(DrawingContext dc)", StringComparison.Ordinal);
        int wpfHitClearIdx = wpfCanvasRaw.IndexOf("_hitZones.Clear();", wpfOnRenderIdx, StringComparison.Ordinal);
        Assert.True(wpfOnRenderIdx >= 0 && wpfHitClearIdx > wpfOnRenderIdx, "WPF OnRender/_hitZones.Clear not found.");
        string wpfRenderBeforeHitClear = wpfCanvasRaw[wpfOnRenderIdx..wpfHitClearIdx];
        Assert.Contains(dev12Comment, wpfRenderBeforeHitClear);
    }

    [Fact]
    public void S54_WireRouter_AnalyzeWireTopology_AabbPrunedAndParity()
    {
        string root = FindSolutionRoot();

        // =====================================================================
        // 1. KIỂM THỬ CHỨC NĂNG TRỰC TIẾP TRÊN AnalyzeWireTopology (Headless net8.0)
        //    WiringSim.Tests.csproj chỉ tham chiếu trực tiếp WiringSim.Core -> nạp
        //    WiringSim.Avalonia.dll (net8.0) qua AssemblyLoadContext chia sẻ WiringSim.Core
        //    và nạp thêm WiringSim.dll (WPF net8.0-windows) nếu chạy trên Windows có Desktop Runtime.
        // =====================================================================
        MethodInfo avaloniaAnalyze = LoadWireRouterAnalyzeMethod(root, isWpf: false);
        Assert.NotNull(avaloniaAnalyze);

        MethodInfo? wpfAnalyze = TryLoadWpfWireRouterAnalyzeMethod(root);

        VerifyAnalyzeWireTopologyFunctionalAndBenchmark("Avalonia", avaloniaAnalyze);
        if (wpfAnalyze is not null)
        {
            VerifyAnalyzeWireTopologyFunctionalAndBenchmark("WPF", wpfAnalyze);
        }
        else
        {
            _output.WriteLine("[S54] WPF runtime assembly skipped (non-Windows or WindowsDesktop shared framework unavailable); verified via Avalonia functional run + full static parity.");
        }

        // =====================================================================
        // 2. KIỂM TĨNH PARITY & ĐƯỜNG NÓNG TRÊN CẢ 2 NỀN (WPF & AVALONIA)
        // =====================================================================
        string wpfRouterPath = Path.Combine(root, "WiringSim", "UI", "Helpers", "WireRouter.cs");
        string avaRouterPath = Path.Combine(root, "WiringSim.Avalonia", "Helpers", "WireRouter.cs");
        string wpfCanvasPath = Path.Combine(root, "WiringSim", "UI", "Controls", "WiringCanvasControl.cs");
        string mainWinPath = Path.Combine(root, "WiringSim", "UI", "MainWindow.xaml.cs");
        string avaCanvasPath = Path.Combine(root, "WiringSim.Avalonia", "Controls", "AvaloniaWiringCanvas.cs");

        string wpfRouterStripped = StripCommentsAndStrings(File.ReadAllText(wpfRouterPath));
        string avaRouterStripped = StripCommentsAndStrings(File.ReadAllText(avaRouterPath));
        string wpfCanvasStripped = StripCommentsAndStrings(File.ReadAllText(wpfCanvasPath));
        string mainWinStripped = StripCommentsAndStrings(File.ReadAllText(mainWinPath));
        string avaCanvasStripped = StripCommentsAndStrings(File.ReadAllText(avaCanvasPath));

        // 2a. Parity AnalyzeWireTopology trên cả WPF và Avalonia: AABB + tách ngang-đứng + crossSin < 0.34 + Terminal NetRoot
        string wpfTopoBody = ExtractMethodBody(wpfRouterStripped, "public static WireTopologyAnalysis AnalyzeWireTopology(");
        string avaTopoBody = ExtractMethodBody(avaRouterStripped, "public static WireTopologyAnalysis AnalyzeWireTopology(");

        foreach ((string label, string body) in new[] { ("WPF", wpfTopoBody), ("Avalonia", avaTopoBody) })
        {
            Assert.Contains("crossSin < 0.34", body);
            Assert.Contains("Terminal NetRoot", body);
            Assert.Contains("horizSegments", body);
            Assert.Contains("vertSegments", body);
            Assert.Contains("eA.MaxX < eB.MinX", body);
            Assert.Contains("segA.MaxX < segB.MinX", body);
        }

        // 2b. WPF WiringCanvasControl: NotifySimulationTickCompleted, không gọi AnalyzeWireTopology ở OnRender/OnMouseMove,
        //     và cache CubicBezierSpan dùng chung cho vẽ + hit-test
        Assert.Contains("public void NotifySimulationTickCompleted()", wpfCanvasStripped);
        string wpfNotifyTickBody = ExtractMethodBody(wpfCanvasStripped, "public void NotifySimulationTickCompleted()");
        Assert.Contains("ComputeDiscreteSimVisualHash()", wpfNotifyTickBody);

        string wpfSetFaultBody = ExtractMethodBody(wpfCanvasStripped, "public void SetFaultOverlay(");
        Assert.Contains("ReferenceEquals(_activeFault, fault)", wpfSetFaultBody);

        string wpfOnRenderBody = ExtractMethodBody(wpfCanvasStripped, "protected override void OnRender(");
        string wpfOnMouseMoveBody = ExtractMethodBody(wpfCanvasStripped, "protected override void OnMouseMove(");
        Assert.DoesNotContain("AnalyzeWireTopology", wpfOnRenderBody);
        Assert.DoesNotContain("AnalyzeWireTopology", wpfOnMouseMoveBody);

        Assert.Contains("_curvedSpanCache", wpfCanvasStripped);
        string wpfGetGeomBody = ExtractMethodBody(wpfCanvasStripped, "private StreamGeometry GetOrBuildWireGeometry(");
        string wpfDrawHandlesBody = ExtractMethodBody(wpfCanvasStripped, "private void DrawWireControlHandles(");
        string wpfHitHandlesBody = ExtractMethodBody(wpfCanvasStripped, "private bool IsPointNearAnyWireHandle(");
        string wpfDragHandlesBody = ExtractMethodBody(wpfCanvasStripped, "private bool TryBeginDragWireControlHandle(");

        Assert.Contains("GetOrComputeCurvedSpans(", wpfGetGeomBody);
        Assert.Contains("GetOrComputeCurvedSpans(", wpfDrawHandlesBody);
        Assert.Contains("GetOrComputeCurvedSpans(", wpfHitHandlesBody);
        Assert.Contains("GetOrComputeCurvedSpans(", wpfDragHandlesBody);
        Assert.DoesNotContain("ComputeSmoothCurveSpans(", wpfDrawHandlesBody);
        Assert.DoesNotContain("ComputeSmoothCurveSpans(", wpfHitHandlesBody);
        Assert.DoesNotContain("ComputeSmoothCurveSpans(", wpfDragHandlesBody);

        // 2c. MainWindow.xaml.cs: gọi WiringCanvas.NotifySimulationTickCompleted() trong handler SimulationTickCompleted
        int tickHookIdx = mainWinStripped.IndexOf("_simEngine.SimulationTickCompleted +=", StringComparison.Ordinal);
        Assert.True(tickHookIdx >= 0, "MainWindow SimulationTickCompleted subscription not found.");
        string tickHandlerBody = ExtractMethodBody(mainWinStripped, "_simEngine.SimulationTickCompleted +=");
        Assert.Contains("WiringCanvas.NotifySimulationTickCompleted()", tickHandlerBody);
        Assert.DoesNotContain("WiringCanvas.InvalidateVisual()", tickHandlerBody);
        Assert.Contains("_plcMonitorTickDivider % 2 == 0", tickHandlerBody);

        // 2d. AvaloniaWiringCanvas.cs: không gọi AnalyzeWireTopology trong OnPointerMoved/FlushPendingDragMove và không còn .Take(2).ToArray()
        string avaPointerMovedBody = ExtractMethodBody(avaCanvasStripped, "protected override void OnPointerMoved(");
        string avaFlushDragBody = ExtractMethodBody(avaCanvasStripped, "private void FlushPendingDragMove(");
        string avaSchedDragBody = ExtractMethodBody(avaCanvasStripped, "private void ScheduleDragMoveFlush()");

        Assert.DoesNotContain("AnalyzeWireTopology", avaPointerMovedBody);
        Assert.DoesNotContain("AnalyzeWireTopology", avaFlushDragBody);
        Assert.DoesNotContain("Take(2).ToArray()", avaCanvasStripped);
        Assert.Contains("_dragFlushRafCallback", avaSchedDragBody);
    }

    [Fact]
    public void S55_ComponentRenderer_NoRotateTransformAlloc_AndDraftPenCached()
    {
        string root = FindSolutionRoot();
        string wpfControlsDir = Path.Combine(root, "WiringSim", "UI", "Controls");
        string avaControlsDir = Path.Combine(root, "WiringSim.Avalonia", "Controls");

        string[] wpfRendererFiles = Directory.GetFiles(wpfControlsDir, "ComponentRenderer*.cs");
        string[] avaRendererFiles = Directory.GetFiles(avaControlsDir, "ComponentRenderer*.cs");
        Assert.Equal(10, wpfRendererFiles.Length);
        Assert.Equal(10, avaRendererFiles.Length);

        // 1. Đủ 20/20 tệp ComponentRenderer*.cs trên cả 2 nền có 0 `new RotateTransform` (và 0 sử dụng kiểu RotateTransform)
        foreach (string filePath in wpfRendererFiles.Concat(avaRendererFiles))
        {
            string stripped = StripCommentsAndStrings(File.ReadAllText(filePath));
            Assert.DoesNotContain("new RotateTransform", stripped);
            Assert.False(
                Regex.IsMatch(stripped, @"\bRotateTransform\b"),
                $"Unexpected RotateTransform usage in {Path.GetFileName(filePath)}");
        }

        // 2. Xác nhận 8 điểm xoay trên 5 partial WPF đã chuyển sang GetCachedRotateTransform(...) và đóng băng MatrixTransform
        var expectedWpfRotateCounts = new (string FileName, int ExpectedCount)[]
        {
            ("ComponentRenderer.Loads.cs", 2),
            ("ComponentRenderer.Meters.cs", 1),
            ("ComponentRenderer.Relays.cs", 1),
            ("ComponentRenderer.Sensors.cs", 1),
            ("ComponentRenderer.Switches.cs", 3)
        };

        int totalRotateHelperCalls = 0;
        foreach ((string fileName, int expectedCount) in expectedWpfRotateCounts)
        {
            string partialStripped = StripCommentsAndStrings(File.ReadAllText(Path.Combine(wpfControlsDir, fileName)));
            int actualCount = CountOccurrences(partialStripped, "GetCachedRotateTransform(");
            Assert.Equal(expectedCount, actualCount);
            totalRotateHelperCalls += actualCount;
        }
        Assert.Equal(8, totalRotateHelperCalls);

        string wpfRootStripped = StripCommentsAndStrings(File.ReadAllText(Path.Combine(wpfControlsDir, "ComponentRenderer.cs")));
        string rotateHelperBody = ExtractMethodBody(wpfRootStripped, "private static Transform GetCachedRotateTransform(");
        Assert.Contains("PartRotationCache.TryGetValue(", rotateHelperBody);
        Assert.Contains("mt.Freeze()", rotateHelperBody);

        // Xác nhận DashedPenCache đối xứng trên WPF ComponentRenderer.cs với Pen & DashStyle đã Freeze()
        Assert.Contains("static readonly Dictionary<DashPenCacheKey, Pen> DashedPenCache", wpfRootStripped);
        string wpfDashedPenBody = ExtractMethodBody(wpfRootStripped, "internal static Pen CreateDashedPen(");
        Assert.Contains("DashedPenCache.TryGetValue(", wpfDashedPenBody);
        Assert.Contains("p.Freeze()", wpfDashedPenBody);

        // 3. WiringCanvasControl.cs: DrawDraftPolylinePreview dùng DraftDashPenCache (0 new Pen / 0 new DashStyle)
        //    và DrawShortCircuitMarker dùng static readonly Typeface (0 new Typeface)
        string wpfCanvasPath = Path.Combine(wpfControlsDir, "WiringCanvasControl.cs");
        string wpfCanvasStripped = StripCommentsAndStrings(File.ReadAllText(wpfCanvasPath));

        Assert.Contains("static readonly DashStyle DraftWireDashStyle", wpfCanvasStripped);
        Assert.Contains("static readonly Dictionary<(string Hex, int ThicknessTenths), Pen> DraftDashPenCache", wpfCanvasStripped);
        Assert.Contains("static readonly Typeface ShortCircuitBoltTypeface", wpfCanvasStripped);
        Assert.Contains("static readonly Typeface ShortCircuitTagTypeface", wpfCanvasStripped);

        string draftPreviewBody = ExtractMethodBody(wpfCanvasStripped, "private void DrawDraftPolylinePreview(");
        Assert.DoesNotContain("new Pen", draftPreviewBody);
        Assert.DoesNotContain("new DashStyle", draftPreviewBody);
        Assert.Contains("GetCachedDraftDashPen(", draftPreviewBody);

        string cachedDraftPenBody = ExtractMethodBody(wpfCanvasStripped, "private static Pen GetCachedDraftDashPen(");
        Assert.Contains("DraftDashPenCache.TryGetValue(", cachedDraftPenBody);
        Assert.Contains("DraftWireDashStyle", cachedDraftPenBody);
        Assert.Contains("p.Freeze()", cachedDraftPenBody);

        string shortMarkerBody = ExtractMethodBody(wpfCanvasStripped, "private void DrawShortCircuitMarker(");
        Assert.DoesNotContain("new Typeface", shortMarkerBody);
        Assert.Contains("ShortCircuitBoltTypeface", shortMarkerBody);
        Assert.Contains("ShortCircuitTagTypeface", shortMarkerBody);
    }

    [Fact]
    public void S56_ComponentRenderer_NoFlushAllCache_AndZeroAllocStaticHit()
    {
        string root = FindSolutionRoot();
        string wpfCrPath = Path.Combine(root, "WiringSim", "UI", "Controls", "ComponentRenderer.cs");
        string avaCrPath = Path.Combine(root, "WiringSim.Avalonia", "Controls", "ComponentRenderer.cs");
        string wpfMetersPath = Path.Combine(root, "WiringSim", "UI", "Controls", "ComponentRenderer.Meters.cs");

        string wpfStripped = StripCommentsAndStrings(File.ReadAllText(wpfCrPath));
        string avaStripped = StripCommentsAndStrings(File.ReadAllText(avaCrPath));
        string wpfMetersStripped = StripCommentsAndStrings(File.ReadAllText(wpfMetersPath));

        // 1. Nhánh tĩnh / cache-hit và vòng trục xuất Clock không bao giờ gọi .Clear() flush-all
        foreach ((string platform, string src, string format6Prefix) in new[]
        {
            ("WPF", wpfStripped, "public static FormattedText FormatText(string text, double fontSize, Typeface typeface, Brush brush, double dpiScale, bool cacheable)"),
            ("Avalonia", avaStripped, "public static FormattedText FormatText(string text, double fontSize, Typeface typeface, IBrush brush, double dpiScale, bool cacheable)")
        })
        {
            // FormattedTextCache.Clear() chỉ được phép tồn tại duy nhất trong hàm công khai ClearFormattedTextCache()
            Assert.Equal(1, CountOccurrences(src, "FormattedTextCache.Clear()"));
            string clearMethodBody = ExtractMethodBody(src, "public static void ClearFormattedTextCache()");
            Assert.Contains("FormattedTextCache.Clear()", clearMethodBody);

            string formatBody = ExtractMethodBody(src, format6Prefix);
            Assert.DoesNotContain(".Clear()", formatBody);
            Assert.True(formatBody.Contains("FormattedTextCache.TryGetValue(", StringComparison.Ordinal), $"{platform}: FormatText missing cache hit lookup.");
            Assert.True(formatBody.Contains("FormattedTextClock[hitSlot].Referenced = true", StringComparison.Ordinal), $"{platform}: FormatText missing clock reference bit update.");

            string clockBody = ExtractMethodBody(src, "private static int AcquireFormattedTextClockSlot()");
            Assert.DoesNotContain(".Clear()", clockBody);

            // 2. DrawAuxPairColumn không nối chuỗi "#55" + colorHex[1..] mỗi frame, chuyển sang GetOrCreateAuxGlowPen(colorHex)
            string auxBody = ExtractMethodBody(src, "private static void DrawAuxPairColumn(");
            Assert.DoesNotContain("colorHex[1..]", auxBody);
            Assert.DoesNotContain("string.Concat", auxBody);
            Assert.Contains("GetOrCreateAuxGlowPen(colorHex)", auxBody);
        }

        // Các cache transform trên WPF cũng dùng Clock eviction, không gọi .Clear() khi chạm ngưỡng
        string wpfCompTransformBody = ExtractMethodBody(wpfStripped, "private static MatrixTransform GetOrCreateComponentTransform(");
        string wpfRotTransformBody = ExtractMethodBody(wpfStripped, "private static Transform GetCachedRotateTransform(");
        Assert.DoesNotContain(".Clear()", wpfCompTransformBody);
        Assert.DoesNotContain(".Clear()", wpfRotTransformBody);

        // Quầng LED đồng hồ số trên WPF cũng không còn cắt/nối digitColor[1..] mỗi frame
        Assert.DoesNotContain("digitColor[1..]", wpfMetersStripped);
    }

    [Fact]
    public void S57_FormattedTextCache_LruEviction_PreservesHotLabels()
    {
        string root = FindSolutionRoot();
        string wpfControlsDir = Path.Combine(root, "WiringSim", "UI", "Controls");
        string avaControlsDir = Path.Combine(root, "WiringSim.Avalonia", "Controls");

        string wpfStripped = StripCommentsAndStrings(File.ReadAllText(Path.Combine(wpfControlsDir, "ComponentRenderer.cs")));
        string avaStripped = StripCommentsAndStrings(File.ReadAllText(Path.Combine(avaControlsDir, "ComponentRenderer.cs")));

        // 1. Ràng buộc N4 (G4): giữ nguyên overload 5 tham số + thêm đối xứng overload 6 tham số `bool cacheable` KHÔNG có giá trị mặc định
        const string wpfSig5 = "public static FormattedText FormatText(string text, double fontSize, Typeface typeface, Brush brush, double dpiScale)";
        const string wpfSig6 = "public static FormattedText FormatText(string text, double fontSize, Typeface typeface, Brush brush, double dpiScale, bool cacheable)";
        const string avaSig5 = "public static FormattedText FormatText(string text, double fontSize, Typeface typeface, IBrush brush, double dpiScale = 1.0)";
        const string avaSig6 = "public static FormattedText FormatText(string text, double fontSize, Typeface typeface, IBrush brush, double dpiScale, bool cacheable)";

        Assert.Contains(wpfSig5, wpfStripped);
        Assert.Contains(wpfSig6, wpfStripped);
        Assert.DoesNotContain("bool cacheable =", wpfStripped);

        Assert.Contains(avaSig5, avaStripped);
        Assert.Contains(avaSig6, avaStripped);
        Assert.DoesNotContain("bool cacheable =", avaStripped);

        // 2. Xác nhận giới hạn LRU/Clock đúng 1024 entries nóng trên cả 2 nền và trục xuất đơn mục (Remove) thay vì Clear
        foreach (string src in new[] { wpfStripped, avaStripped })
        {
            Assert.Contains("private const int MaxFormattedTextCacheEntries = 1024;", src);
            Assert.DoesNotContain("MaxFormattedTextCacheEntries = 2048", src);
            Assert.Contains("FormattedTextClock = new FormattedTextClockSlot[MaxFormattedTextCacheEntries]", src);
            Assert.Contains("if (!cacheable)", src);
            Assert.Contains("FormattedTextCache.Remove(entry.Key)", src);

            string clockSlotBody = ExtractMethodBody(src, "private static int AcquireFormattedTextClockSlot()");
            Assert.Contains("!slot.Occupied || !slot.Referenced", clockSlotBody);
            Assert.Contains("slot.Referenced = false", clockSlotBody);
        }

        // 3. Xác nhận các điểm vẽ chuỗi số đo / đếm thời gian động trên WPF truyền `cacheable: false` để bảo vệ nhãn tĩnh nóng
        string loadsStripped = StripCommentsAndStrings(File.ReadAllText(Path.Combine(wpfControlsDir, "ComponentRenderer.Loads.cs")));
        string metersStripped = StripCommentsAndStrings(File.ReadAllText(Path.Combine(wpfControlsDir, "ComponentRenderer.Meters.cs")));
        string relaysStripped = StripCommentsAndStrings(File.ReadAllText(Path.Combine(wpfControlsDir, "ComponentRenderer.Relays.cs")));

        Assert.Equal(1, CountOccurrences(loadsStripped, "cacheable: false"));  // CarriagePosition %
        Assert.Equal(4, CountOccurrences(metersStripped, "cacheable: false")); // Digital valStr, Analog subRead, CT Primary & Secondary
        Assert.Equal(3, CountOccurrences(relaysStripped, "cacheable: false")); // Thermal relay Amps, H3CR secStr, AH3-3 timeText

        // Nhãn chân tĩnh và tên thiết bị vẫn dùng đường cacheable mặc định
        string pinLabelBody = ExtractMethodBody(wpfStripped, "private static void DrawPinLabel(");
        string nameTagBody = ExtractMethodBody(wpfStripped, "private static void DrawComponentNameTag(");
        Assert.DoesNotContain("cacheable: false", pinLabelBody);
        Assert.DoesNotContain("cacheable: false", nameTagBody);
    }

    [Fact]
    public void S58_AvaloniaAnimationLoop_StopsWhenIdle_AndReusesDelegate()
    {
        string root = FindSolutionRoot();
        string avaCanvasPath = Path.Combine(root, "WiringSim.Avalonia", "Controls", "AvaloniaWiringCanvas.cs");
        string avaStripped = StripCommentsAndStrings(File.ReadAllText(avaCanvasPath));

        // 1. P5 (BH-08, REQ-07): Tái sử dụng field Action<TimeSpan> delegate cache, không cấp phát closure `=> OnAnimationFrame(`
        Assert.DoesNotContain("=> OnAnimationFrame(", avaStripped);
        Assert.True(
            Regex.IsMatch(avaStripped, @"\bAction<TimeSpan>\??\s+_animationRafCallback\b"),
            "AvaloniaWiringCanvas must cache an Action<TimeSpan> delegate field (_animationRafCallback).");

        string scheduleBody = ExtractMethodBody(avaStripped, "private void ScheduleNextAnimationFrame()");
        Assert.Contains("if (_rafScheduled) return;", scheduleBody);
        Assert.Contains("topLevel.RequestAnimationFrame(_animationRafCallback)", scheduleBody);
        Assert.DoesNotContain("=>", scheduleBody);

        // 2. OnAnimationFrame có chốt idle trước ScheduleNextAnimationFrame() (ngừng re-schedule khi mạch tĩnh)
        string onAnimBody = ExtractMethodBody(avaStripped, "private void OnAnimationFrame(");
        int schedIdx = onAnimBody.IndexOf("ScheduleNextAnimationFrame()", StringComparison.Ordinal);
        Assert.True(schedIdx > 0, "OnAnimationFrame must schedule next frame only when animation is active.");
        string beforeSched = onAnimBody[..schedIdx];
        Assert.Contains("StepAnimationFrame(", beforeSched);
        Assert.True(
            Regex.IsMatch(beforeSched, @"if\s*\([^)]*needsRedraw[^)]*\)\s*$"),
            "OnAnimationFrame must guard ScheduleNextAnimationFrame() behind an idle check on needsRedraw / hasActiveAnimation.");

        // 3. Nhánh fallback timer (_animTimer) cũng dừng khi mạch tĩnh
        string fallbackBody = ExtractMethodBody(avaStripped, "private void OnAnimationFallbackTick(");
        Assert.Contains("StepAnimationFrame(", fallbackBody);
        Assert.True(
            Regex.IsMatch(fallbackBody, @"if\s*\([^)]*!needsRedraw[^)]*\)\s*\{[^}]*_animTimer\.Stop\(\)"),
            "OnAnimationFallbackTick must stop _animTimer when the circuit is idle.");

        // 4. Đánh thức lại vòng RAF từ 4 đường: NotifySimulationTickCompleted, UserInteracted, SetAnimationRunning, đổi CurrentMode
        string wakeBody = ExtractMethodBody(avaStripped, "private void WakeAnimationLoop()");
        Assert.Contains("ScheduleNextAnimationFrame()", wakeBody);

        string notifyTickBody = ExtractMethodBody(avaStripped, "public void NotifySimulationTickCompleted()");
        Assert.Contains("WakeAnimationLoop()", notifyTickBody);

        string notifyInteractBody = ExtractMethodBody(avaStripped, "private void NotifyUserInteractedInSimulation()");
        Assert.Contains("UserInteractedInSimulation?.Invoke()", notifyInteractBody);
        Assert.Contains("WakeAnimationLoop()", notifyInteractBody);
        Assert.True(CountOccurrences(avaStripped, "NotifyUserInteractedInSimulation()") >= 4,
            "All simulation user-interaction sites must route through NotifyUserInteractedInSimulation().");

        string setAnimBody = ExtractMethodBody(avaStripped, "public void SetAnimationRunning(");
        Assert.Contains("WakeAnimationLoop()", setAnimBody);

        string currentModeBody = ExtractMethodBody(avaStripped, "public AppMode CurrentMode");
        Assert.Contains("AppMode.Simulation", currentModeBody);
        Assert.Contains("WakeAnimationLoop()", currentModeBody);
        Assert.Contains("_animTimer.Stop()", currentModeBody);
    }

    [Fact]
    public void S59_PlcEditorStaticInitOrder_BrushCacheLazyInit()
    {
        string root = FindSolutionRoot();
        string wpfControlsDir = Path.Combine(root, "WiringSim", "UI", "Controls");
        string tablesPath = Path.Combine(wpfControlsDir, "PlcLadderEditorControl.Tables.cs");

        string[] ladderPartialFiles = Directory.GetFiles(wpfControlsDir, "PlcLadderEditorControl*.cs");
        Assert.Equal(5, ladderPartialFiles.Length);

        string tablesRaw = File.ReadAllText(tablesPath);
        string tablesStripped = StripCommentsAndStrings(tablesRaw);

        // (a) EditorBrushCache khai báo nullable và KHÔNG có field initializer tại khai báo
        const string expectedFieldDecl = "private static Dictionary<string, SolidColorBrush>? EditorBrushCache;";
        Assert.Contains(expectedFieldDecl, tablesStripped);
        Assert.Equal(1, CountOccurrences(tablesStripped, expectedFieldDecl));
        Assert.DoesNotContain("Dictionary<string, SolidColorBrush> EditorBrushCache = new", tablesStripped);

        // (b) Thân CreateBrush dùng lazy-init 'EditorBrushCache ??= new(' trước mọi truy cập cache
        string createBrushBody = ExtractMethodBody(tablesStripped, "private static SolidColorBrush CreateBrush(");
        int lazyInitIdx = createBrushBody.IndexOf("EditorBrushCache ??= new(", StringComparison.Ordinal);
        Assert.True(lazyInitIdx > 0, "CreateBrush must lazy-initialize EditorBrushCache via 'EditorBrushCache ??= new('.");
        Assert.Equal(1, CountOccurrences(createBrushBody, "EditorBrushCache"));
        Assert.Contains("StringComparer.OrdinalIgnoreCase", createBrushBody);
        Assert.Contains(".Freeze()", createBrushBody);

        string beforeLazyInit = createBrushBody[..lazyInitIdx];
        Assert.DoesNotContain("cache.", beforeLazyInit);
        Assert.DoesNotContain("cache[", beforeLazyInit);

        int tryGetIdx = createBrushBody.IndexOf("cache.TryGetValue(", StringComparison.Ordinal);
        int assignIdx = createBrushBody.IndexOf("cache[", StringComparison.Ordinal);
        Assert.True(tryGetIdx > lazyInitIdx, "CreateBrush must lazy-init EditorBrushCache before cache.TryGetValue.");
        Assert.True(assignIdx > lazyInitIdx, "CreateBrush must lazy-init EditorBrushCache before cache[...] write.");

        // (c) Đếm field brush tĩnh gọi CreateBrush trên cả 5 tệp partial PlcLadderEditorControl*.cs:
        //     GraphCanvas.cs = 13, Tables.cs = 2, 3 tệp còn lại = 0
        var staticBrushCallRegex = new Regex(
            @"\bstatic\s+(?:readonly\s+)?SolidColorBrush\s+\w+\s*=\s*CreateBrush\s*\(",
            RegexOptions.Compiled);

        int graphCanvasBrushCount = 0;
        int tablesBrushCount = 0;
        int otherPartialBrushCount = 0;

        foreach (string partialPath in ladderPartialFiles)
        {
            string fileName = Path.GetFileName(partialPath);
            string stripped = StripCommentsAndStrings(File.ReadAllText(partialPath));
            int count = staticBrushCallRegex.Matches(stripped).Count;

            if (string.Equals(fileName, "PlcLadderEditorControl.GraphCanvas.cs", StringComparison.OrdinalIgnoreCase))
            {
                graphCanvasBrushCount = count;
            }
            else if (string.Equals(fileName, "PlcLadderEditorControl.Tables.cs", StringComparison.OrdinalIgnoreCase))
            {
                tablesBrushCount = count;
            }
            else
            {
                otherPartialBrushCount += count;
            }
        }

        Assert.Equal(13, graphCanvasBrushCount);
        Assert.Equal(2, tablesBrushCount);
        Assert.Equal(0, otherPartialBrushCount);

        // (d) Có comment giả định STA ngay trên field EditorBrushCache
        string[] rawLines = tablesRaw.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        int declLineIdx = -1;
        for (int i = 0; i < rawLines.Length; i++)
        {
            if (rawLines[i].Contains(expectedFieldDecl, StringComparison.Ordinal))
            {
                declLineIdx = i;
                break;
            }
        }
        Assert.True(declLineIdx > 0, "Could not locate EditorBrushCache declaration line in Tables.cs.");

        var adjacentComments = new List<string>();
        for (int i = declLineIdx - 1; i >= 0; i--)
        {
            string trimmed = rawLines[i].Trim();
            if (trimmed.StartsWith("//", StringComparison.Ordinal))
            {
                adjacentComments.Add(trimmed);
            }
            else
            {
                break;
            }
        }

        Assert.NotEmpty(adjacentComments);
        adjacentComments.Reverse();
        string headerComment = string.Join("\n", adjacentComments);
        Assert.Contains("STA", headerComment, StringComparison.Ordinal);
        Assert.Contains("Lazy-init", headerComment, StringComparison.OrdinalIgnoreCase);
    }

    private void VerifyAnalyzeWireTopologyFunctionalAndBenchmark(string platformName, MethodInfo analyzeMethod)
    {
        // Bố trí 5 thiết bị bao quanh vùng trung tâm [200..600] x [200..600] để mọi chân đấu nối nằm xa giao điểm (400, 400)
        var src1 = new DcSourceComponent { X = 20, Y = 300 };     // Plus=(60,400), Minus=(100,400)
        var lamp1 = new PilotLightComponent { X = 700, Y = 300 };
        var src2 = new DcSourceComponent { X = 360, Y = 20 };     // Plus=(400,120), Minus=(440,120)
        var lamp2 = new PilotLightComponent { X = 360, Y = 700 };
        var lamp3 = new PilotLightComponent { X = 700, Y = 650 };
        IReadOnlyList<ElectricalComponent> comps = [src1, lamp1, src2, lamp2, lamp3];

        // (i) Giao cắt gần song song (crossSin < 0.34, khác NetRoot) -> 0 jump arc, 0 implicit junction
        var wHoriz1 = new WireModel(src1.PlusTerminal, lamp1.X1, WireColorPreset.Red_L1_DCPlus)
        {
            RoutedPoints = [new SimPoint(60, 400), new SimPoint(700, 400)]
        };
        var wShallow = new WireModel(src2.PlusTerminal, lamp2.X1, WireColorPreset.Blue_L3)
        {
            // Đoạn (100,385)->(700,415) cắt (60,400)->(700,400) tại (400,400) với góc ~2.86° (crossSin ≈ 0.05 < 0.34)
            RoutedPoints = [new SimPoint(400, 120), new SimPoint(100, 385), new SimPoint(700, 415), new SimPoint(400, 700)]
        };
        var shallowRes = InvokeAnalyzeTopology(analyzeMethod, [wHoriz1, wShallow], comps, WireRoutingStyle.Orthogonal);
        Assert.Equal(0, shallowRes.TotalJumps);
        Assert.Equal(0, shallowRes.ImplicitDotCount);

        // (ii) Giao cắt vuông góc (crossSin = 1.0 >= 0.34, khác NetRoot) -> đúng 1 cầu nhảy trên dây ngang tại (400, 400)
        var wVert = new WireModel(src2.PlusTerminal, lamp2.X1, WireColorPreset.Blue_L3)
        {
            RoutedPoints = [new SimPoint(400, 120), new SimPoint(400, 700)]
        };
        var orthoRes = InvokeAnalyzeTopology(analyzeMethod, [wHoriz1, wVert], comps, WireRoutingStyle.Orthogonal);
        Assert.Equal(1, orthoRes.TotalJumps);
        Assert.Equal(0, orthoRes.ImplicitDotCount);
        Assert.Same(wHoriz1, orthoRes.FirstJumpWire);
        Assert.InRange(orthoRes.FirstJumpX, 399.9, 400.1);
        Assert.InRange(orthoRes.FirstJumpY, 399.9, 400.1);

        // Hợp đồng BH-05: Chế độ Curved bỏ qua topology
        var curvedRes = InvokeAnalyzeTopology(analyzeMethod, [wHoriz1, wVert], comps, WireRoutingStyle.Curved);
        Assert.Equal(0, curvedRes.TotalJumps);
        Assert.Equal(0, curvedRes.ImplicitDotCount);

        // (iii-a) Hai dây CÙNG NetRoot (chia sẻ src1.PlusTerminal) rẽ nhánh chữ T tại (400, 400) -> 0 crossing giả, 1 chấm nối T
        var wSameNetBranch = new WireModel(src1.PlusTerminal, lamp3.X1, WireColorPreset.Red_L1_DCPlus)
        {
            RoutedPoints = [new SimPoint(60, 400), new SimPoint(400, 400), new SimPoint(400, 650), new SimPoint(700, 650)]
        };
        var sameNetRes = InvokeAnalyzeTopology(analyzeMethod, [wHoriz1, wSameNetBranch], comps, WireRoutingStyle.Orthogonal);
        Assert.Equal(0, sameNetRes.TotalJumps);
        Assert.Equal(1, sameNetRes.ImplicitDotCount);
        Assert.InRange(sameNetRes.FirstDotX, 399.9, 400.1);
        Assert.InRange(sameNetRes.FirstDotY, 399.9, 400.1);

        // (iii-b) Hai dây KHÁC NetRoot có chung đỉnh góc nội bộ (400, 400) nhưng không cắt xuyên -> 0 chấm nối giả nhờ khóa Terminal NetRoot
        var wCornerA = new WireModel(src1.PlusTerminal, lamp1.X1, WireColorPreset.Red_L1_DCPlus)
        {
            RoutedPoints = [new SimPoint(60, 400), new SimPoint(400, 400), new SimPoint(400, 220), new SimPoint(700, 220)]
        };
        var wCornerB = new WireModel(src2.PlusTerminal, lamp2.X1, WireColorPreset.Blue_L3)
        {
            RoutedPoints = [new SimPoint(400, 700), new SimPoint(400, 400), new SimPoint(220, 400), new SimPoint(220, 120)]
        };
        var diffNetCornerRes = InvokeAnalyzeTopology(analyzeMethod, [wCornerA, wCornerB], comps, WireRoutingStyle.Orthogonal);
        Assert.Equal(0, diffNetCornerRes.TotalJumps);
        Assert.Equal(0, diffNetCornerRes.ImplicitDotCount);

        // Đo nhanh Stopwatch trên mạch 60 dây (30 ngang + 30 đứng phân bố theo cụm không gian)
        var benchComps = new List<ElectricalComponent>(64);
        var benchWires = new List<WireModel>(60);
        for (int k = 0; k < 30; k++)
        {
            int cluster = k / 10;
            double offset = cluster * 1200.0;
            int local = k % 10;

            var sH = new DcSourceComponent { X = offset + 10, Y = offset + 180 + local * 30 };
            var lH = new PilotLightComponent { X = offset + 800, Y = offset + 180 + local * 30 };
            double y = offset + 220 + local * 30;
            var wH = new WireModel(sH.PlusTerminal, lH.X1, WireColorPreset.Red_L1_DCPlus)
            {
                RoutedPoints = [new SimPoint(offset + 120, y), new SimPoint(offset + 680, y)]
            };

            var sV = new DcSourceComponent { X = offset + 180 + local * 30, Y = offset + 10 };
            var lV = new PilotLightComponent { X = offset + 180 + local * 30, Y = offset + 800 };
            double x = offset + 220 + local * 30;
            var wV = new WireModel(sV.PlusTerminal, lV.X1, WireColorPreset.Blue_L3)
            {
                RoutedPoints = [new SimPoint(x, offset + 120), new SimPoint(x, offset + 680)]
            };

            benchComps.Add(sH);
            benchComps.Add(lH);
            benchComps.Add(sV);
            benchComps.Add(lV);
            benchWires.Add(wH);
            benchWires.Add(wV);
        }

        // Khởi động JIT
        for (int w = 0; w < 3; w++)
        {
            var warm = InvokeAnalyzeTopology(analyzeMethod, benchWires, benchComps, WireRoutingStyle.Orthogonal);
            Assert.Equal(300, warm.TotalJumps); // 3 cụm độc lập x (10 ngang x 10 đứng) = 300 giao điểm
        }

        const int runs = 20;
        var sw = Stopwatch.StartNew();
        int totalJumpsSum = 0;
        for (int r = 0; r < runs; r++)
        {
            var res = InvokeAnalyzeTopology(analyzeMethod, benchWires, benchComps, WireRoutingStyle.Orthogonal);
            totalJumpsSum += res.TotalJumps;
        }
        sw.Stop();
        Assert.Equal(300 * runs, totalJumpsSum);

        double avgMs = sw.Elapsed.TotalMilliseconds / runs;
        _output.WriteLine($"[S54 AnalyzeWireTopology] Platform={platformName}, Wires={benchWires.Count}, Crossings=300, Runs={runs} => Avg={avgMs:F4} ms/call");
    }

    private readonly record struct TopologyInvokeSummary(
        int TotalJumps,
        int ImplicitDotCount,
        WireModel? FirstJumpWire,
        double FirstJumpX,
        double FirstJumpY,
        double FirstDotX,
        double FirstDotY);

    private static TopologyInvokeSummary InvokeAnalyzeTopology(
        MethodInfo analyzeMethod,
        IReadOnlyList<WireModel> wires,
        IReadOnlyList<ElectricalComponent> components,
        WireRoutingStyle style)
    {
        object? analysisObj = analyzeMethod.Invoke(null, [wires, components, style]);
        Assert.NotNull(analysisObj);

        var type = analysisObj!.GetType();
        var jumpsDict = (IDictionary)type.GetProperty("JumpsByWire")!.GetValue(analysisObj)!;
        var dotsList = (IList)type.GetProperty("ImplicitJunctionDots")!.GetValue(analysisObj)!;

        int totalJumps = 0;
        WireModel? firstWire = null;
        double firstJumpX = 0, firstJumpY = 0;

        foreach (DictionaryEntry entry in jumpsDict)
        {
            var wire = (WireModel)entry.Key;
            var list = (IList)entry.Value!;
            if (list.Count > 0 && firstWire is null)
            {
                firstWire = wire;
                object jumpItem = list[0]!;
                object interPt = jumpItem.GetType().GetProperty("Intersection")!.GetValue(jumpItem)!;
                firstJumpX = (double)interPt.GetType().GetProperty("X")!.GetValue(interPt)!;
                firstJumpY = (double)interPt.GetType().GetProperty("Y")!.GetValue(interPt)!;
            }
            totalJumps += list.Count;
        }

        double firstDotX = 0, firstDotY = 0;
        if (dotsList.Count > 0)
        {
            object dotItem = dotsList[0]!;
            object posPt = dotItem.GetType().GetProperty("Position")!.GetValue(dotItem)!;
            firstDotX = (double)posPt.GetType().GetProperty("X")!.GetValue(posPt)!;
            firstDotY = (double)posPt.GetType().GetProperty("Y")!.GetValue(posPt)!;
        }

        return new TopologyInvokeSummary(totalJumps, dotsList.Count, firstWire, firstJumpX, firstJumpY, firstDotX, firstDotY);
    }

    private static MethodInfo LoadWireRouterAnalyzeMethod(string solutionRoot, bool isWpf)
    {
        string preferredConfig = AppContext.BaseDirectory.Contains("Release", StringComparison.OrdinalIgnoreCase)
            ? "Release"
            : "Debug";
        string fallbackConfig = preferredConfig == "Debug" ? "Release" : "Debug";

        string projName = isWpf ? "WiringSim" : "WiringSim.Avalonia";
        string tfm = isWpf ? "net10.0-windows" : "net10.0";
        string dllName = isWpf ? "WiringSim.dll" : "WiringSim.Avalonia.dll";
        string routerTypeName = isWpf ? "WiringSim.UI.Helpers.WireRouter" : "WiringSim.Avalonia.Helpers.WireRouter";

        string dllPath = Path.Combine(solutionRoot, projName, "bin", preferredConfig, tfm, dllName);
        if (!File.Exists(dllPath))
            dllPath = Path.Combine(solutionRoot, projName, "bin", fallbackConfig, tfm, dllName);

        Assert.True(File.Exists(dllPath), $"Expected compiled assembly not found: {dllPath}");

        var alc = new IsolatedUiRouterLoadContext(dllPath, includeWindowsDesktopSharedFramework: isWpf);
        Assembly asm = alc.LoadFromAssemblyPath(dllPath);
        Type? routerType = asm.GetType(routerTypeName, throwOnError: true);
        Assert.NotNull(routerType);

        MethodInfo? method = routerType!.GetMethod("AnalyzeWireTopology", BindingFlags.Public | BindingFlags.Static);
        Assert.NotNull(method);
        return method!;
    }

    private static MethodInfo? TryLoadWpfWireRouterAnalyzeMethod(string solutionRoot)
    {
        if (!OperatingSystem.IsWindows())
            return null;

        try
        {
            if (IsolatedUiRouterLoadContext.FindWindowsDesktopSharedDir() is null)
                return null;
            return LoadWireRouterAnalyzeMethod(solutionRoot, isWpf: true);
        }
        catch
        {
            return null;
        }
    }

    private sealed class IsolatedUiRouterLoadContext : AssemblyLoadContext
    {
        private readonly Dictionary<string, string> _nugetDllPaths = new(StringComparer.OrdinalIgnoreCase);
        private readonly string _baseDir;
        private readonly string? _windowsDesktopDir;

        public IsolatedUiRouterLoadContext(string mainAssemblyPath, bool includeWindowsDesktopSharedFramework)
            : base(isCollectible: false)
        {
            _baseDir = Path.GetDirectoryName(mainAssemblyPath)!;
            _windowsDesktopDir = includeWindowsDesktopSharedFramework ? FindWindowsDesktopSharedDir() : null;

            string depsPath = Path.ChangeExtension(mainAssemblyPath, ".deps.json");
            if (File.Exists(depsPath))
            {
                PopulateNuGetMapFromDepsJson(depsPath);
            }
        }

        public static string? FindWindowsDesktopSharedDir()
        {
            string? coreLibDir = Path.GetDirectoryName(typeof(object).Assembly.Location);
            if (string.IsNullOrWhiteSpace(coreLibDir)) return null;

            DirectoryInfo? netCoreVersionDir = new DirectoryInfo(coreLibDir);
            DirectoryInfo? sharedDir = netCoreVersionDir.Parent?.Parent;
            if (sharedDir is null) return null;

            string desktopRoot = Path.Combine(sharedDir.FullName, "Microsoft.WindowsDesktop.App");
            if (!Directory.Exists(desktopRoot)) return null;

            string exactMatch = Path.Combine(desktopRoot, netCoreVersionDir.Name);
            if (Directory.Exists(exactMatch)) return exactMatch;

            string majorMinorPrefix = "10.0.";
            return Directory.GetDirectories(desktopRoot)
                .Where(d => Path.GetFileName(d).StartsWith(majorMinorPrefix, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }

        private void PopulateNuGetMapFromDepsJson(string depsPath)
        {
            string? nugetRoot = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
            if (string.IsNullOrWhiteSpace(nugetRoot))
                nugetRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
            if (!Directory.Exists(nugetRoot))
                return;

            var rootNode = JsonNode.Parse(File.ReadAllText(depsPath))?.AsObject();
            if (rootNode is null) return;

            var libraries = rootNode["libraries"]?.AsObject();
            var targets = rootNode["targets"]?.AsObject();
            if (libraries is null || targets is null) return;

            var libRelPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in libraries)
            {
                string? type = kv.Value?["type"]?.GetValue<string>();
                string? path = kv.Value?["path"]?.GetValue<string>();
                if (string.Equals(type, "package", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(path))
                    libRelPaths[kv.Key] = path;
            }

            foreach (var targetKv in targets)
            {
                if (targetKv.Value is not JsonObject targetPackages) continue;
                foreach (var pkgKv in targetPackages)
                {
                    if (!libRelPaths.TryGetValue(pkgKv.Key, out string? pkgRelPath)) continue;
                    if (pkgKv.Value?["runtime"] is not JsonObject runtimeObj) continue;

                    foreach (var rtFileKv in runtimeObj)
                    {
                        if (!rtFileKv.Key.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) continue;
                        string asmSimpleName = Path.GetFileNameWithoutExtension(rtFileKv.Key);
                        string candidate = Path.Combine(
                            nugetRoot,
                            pkgRelPath.Replace('/', Path.DirectorySeparatorChar),
                            rtFileKv.Key.Replace('/', Path.DirectorySeparatorChar));
                        if (File.Exists(candidate))
                            _nugetDllPaths.TryAdd(asmSimpleName, candidate);
                    }
                }
            }
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            string? simpleName = assemblyName.Name;
            if (string.IsNullOrWhiteSpace(simpleName))
                return null;

            if (string.Equals(simpleName, "WiringSim.Core", StringComparison.OrdinalIgnoreCase))
                return typeof(WireModel).Assembly;

            string localCandidate = Path.Combine(_baseDir, simpleName + ".dll");
            if (File.Exists(localCandidate))
                return LoadFromAssemblyPath(localCandidate);

            if (_nugetDllPaths.TryGetValue(simpleName, out string? nugetPath) && File.Exists(nugetPath))
                return LoadFromAssemblyPath(nugetPath);

            if (_windowsDesktopDir is not null)
            {
                string desktopCandidate = Path.Combine(_windowsDesktopDir, simpleName + ".dll");
                if (File.Exists(desktopCandidate))
                    return LoadFromAssemblyPath(desktopCandidate);
            }

            return null;
        }
    }

    private static void AssertEveryPushUndoHasDiffGuard(string methodName, string methodBody)
    {
        const string token = "PushUndoSnapshot()";
        int searchFrom = 0;
        int count = 0;

        while (true)
        {
            int idx = methodBody.IndexOf(token, searchFrom, StringComparison.Ordinal);
            if (idx < 0) break;
            count++;

            // Cắt ngữ cảnh cục bộ ngay trước PushUndoSnapshot() (lùi tối đa về ranh giới lambda/callback trước đó)
            int windowStart = Math.Max(0, idx - 600);
            int lambdaBoundary = methodBody.LastIndexOf("=>", idx, idx - windowStart, StringComparison.Ordinal);
            int sliceStart = lambdaBoundary >= 0 ? lambdaBoundary : windowStart;
            string preceding = methodBody[sliceStart..idx];

            bool hasIf = preceding.Contains("if (", StringComparison.Ordinal) ||
                         preceding.Contains("if(", StringComparison.Ordinal);
            bool hasDiffOp = preceding.Contains("!=", StringComparison.Ordinal) ||
                             preceding.Contains("==", StringComparison.Ordinal) ||
                             preceding.Contains(".Equals(", StringComparison.Ordinal) ||
                             preceding.Contains("string.Equals(", StringComparison.Ordinal) ||
                             preceding.Contains("!changed", StringComparison.Ordinal);

            Assert.True(
                hasIf && hasDiffOp,
                $"{methodName}: PushUndoSnapshot() #{count} is missing a local diff guard before it.");

            // Nếu dùng nhánh early-return (==, string.Equals không phủ định, !changed) thì phải có return trước PushUndoSnapshot()
            bool isNegatedIfBlock = preceding.Contains("!=", StringComparison.Ordinal) ||
                                    preceding.Contains("!.Equals(", StringComparison.Ordinal) ||
                                    preceding.Contains("!chosen.Equals(", StringComparison.Ordinal) ||
                                    preceding.Contains("!string.Equals(", StringComparison.Ordinal);
            if (!isNegatedIfBlock)
            {
                Assert.True(
                    preceding.Contains("return;", StringComparison.Ordinal),
                    $"{methodName}: PushUndoSnapshot() #{count} uses equality/!changed guard without early return.");
            }

            searchFrom = idx + token.Length;
        }

        Assert.True(count > 0, $"{methodName}: expected at least one PushUndoSnapshot() call.");
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        int idx = 0;
        while ((idx = text.IndexOf(value, idx, StringComparison.Ordinal)) >= 0)
        {
            count++;
            idx += value.Length;
        }
        return count;
    }

    private static string FindSolutionRoot()
    {
        string? startDir = AppContext.BaseDirectory;
        if (string.IsNullOrWhiteSpace(startDir))
            startDir = Path.GetDirectoryName(typeof(UiStabilizationTests).Assembly.Location);

        var dir = startDir is not null ? new DirectoryInfo(startDir) : null;
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "WiringSim.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate WiringSim.sln from test assembly directory.");
    }

    private static string ExtractMethodBody(string strippedCode, string methodSignaturePrefix)
    {
        int sigIdx = strippedCode.IndexOf(methodSignaturePrefix, StringComparison.Ordinal);
        Assert.True(sigIdx >= 0, $"Method signature not found: {methodSignaturePrefix}");

        int openBrace = strippedCode.IndexOf('{', sigIdx);
        Assert.True(openBrace >= 0, $"Opening brace not found for method: {methodSignaturePrefix}");

        int depth = 0;
        for (int i = openBrace; i < strippedCode.Length; i++)
        {
            char c = strippedCode[i];
            if (c == '{')
            {
                depth++;
            }
            else if (c == '}')
            {
                depth--;
                if (depth == 0)
                    return strippedCode.Substring(openBrace, i - openBrace + 1);
            }
        }

        throw new InvalidOperationException($"Unbalanced braces while extracting method: {methodSignaturePrefix}");
    }

    private static string StripCommentsAndStrings(string source)
    {
        var sb = new StringBuilder(source.Length);
        int i = 0;
        ScanCSharpCode(source, ref i, sb, stopOnClosingBrace: false);
        return sb.ToString();
    }

    private static void ScanCSharpCode(string src, ref int i, StringBuilder sb, bool stopOnClosingBrace)
    {
        int nestedBraces = 0;
        while (i < src.Length)
        {
            char c = src[i];

            if (stopOnClosingBrace)
            {
                if (c == '{')
                {
                    nestedBraces++;
                    sb.Append(c);
                    i++;
                    continue;
                }
                if (c == '}')
                {
                    if (nestedBraces == 0)
                    {
                        i++;
                        return;
                    }
                    nestedBraces--;
                    sb.Append(c);
                    i++;
                    continue;
                }
            }

            if (c == '/' && i + 1 < src.Length && src[i + 1] == '/')
            {
                i += 2;
                while (i < src.Length && src[i] != '\n')
                    i++;
                sb.Append(' ');
                continue;
            }

            if (c == '/' && i + 1 < src.Length && src[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < src.Length && !(src[i] == '*' && src[i + 1] == '/'))
                    i++;
                i = Math.Min(src.Length, i + 2);
                sb.Append(' ');
                continue;
            }

            if (((c == '$' && i + 2 < src.Length && src[i + 1] == '@' && src[i + 2] == '"') ||
                 (c == '@' && i + 2 < src.Length && src[i + 1] == '$' && src[i + 2] == '"')))
            {
                i += 3;
                sb.Append(' ');
                SkipInterpolatedString(src, ref i, sb, isVerbatim: true);
                continue;
            }

            if (c == '$' && i + 1 < src.Length && src[i + 1] == '"')
            {
                i += 2;
                sb.Append(' ');
                SkipInterpolatedString(src, ref i, sb, isVerbatim: false);
                continue;
            }

            if (c == '@' && i + 1 < src.Length && src[i + 1] == '"')
            {
                i += 2;
                sb.Append(' ');
                while (i < src.Length)
                {
                    if (src[i] == '"')
                    {
                        if (i + 1 < src.Length && src[i + 1] == '"')
                        {
                            i += 2;
                            continue;
                        }
                        i++;
                        break;
                    }
                    i++;
                }
                continue;
            }

            if (c == '"')
            {
                i++;
                sb.Append(' ');
                while (i < src.Length)
                {
                    if (src[i] == '\\')
                    {
                        i = Math.Min(src.Length, i + 2);
                        continue;
                    }
                    if (src[i] == '"')
                    {
                        i++;
                        break;
                    }
                    i++;
                }
                continue;
            }

            if (c == '\'')
            {
                i++;
                sb.Append(' ');
                while (i < src.Length)
                {
                    if (src[i] == '\\')
                    {
                        i = Math.Min(src.Length, i + 2);
                        continue;
                    }
                    if (src[i] == '\'')
                    {
                        i++;
                        break;
                    }
                    i++;
                }
                continue;
            }

            sb.Append(c);
            i++;
        }
    }

    private static void SkipInterpolatedString(string src, ref int i, StringBuilder sb, bool isVerbatim)
    {
        while (i < src.Length)
        {
            char c = src[i];
            if (!isVerbatim && c == '\\')
            {
                i = Math.Min(src.Length, i + 2);
                continue;
            }
            if (c == '"')
            {
                if (isVerbatim && i + 1 < src.Length && src[i + 1] == '"')
                {
                    i += 2;
                    continue;
                }
                i++;
                return;
            }
            if (c == '{')
            {
                if (i + 1 < src.Length && src[i + 1] == '{')
                {
                    i += 2;
                    continue;
                }
                i++;
                sb.Append(' ');
                ScanCSharpCode(src, ref i, sb, stopOnClosingBrace: true);
                sb.Append(' ');
                continue;
            }
            if (c == '}' && i + 1 < src.Length && src[i + 1] == '}')
            {
                i += 2;
                continue;
            }
            i++;
        }
    }
}
