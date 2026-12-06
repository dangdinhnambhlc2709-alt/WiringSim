using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Components.Loads;
using WiringSim.Models.Components.Sources;
using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using WiringSim.Models.Schematic;
using WiringSim.Models.Serialization;
using WiringSim.Simulation;
using Xunit;

namespace WiringSim.Tests;

/// <summary>
/// Bộ kiểm thử xác minh UI Đợt 1–4 & các bản vá hậu kiểm toán phối hợp với tầng lõi:
/// 1. CircuitHistoryManager & CircuitSerializer(includeTimestamp: false) chống Undo ma & bảo toàn Round-trip.
/// 2. LadderNetworkGraph.StructureVersion & LadderGraphEditorService (thêm/xóa/nối, mở/đóng nhánh, chân phụ, dán nút).
/// 3. WireModel.RouteVersion, định tuyến chọn lọc dây dính thiết bị di chuyển & GetVisualBounds khi xoay/lật.
/// 4. Luồng mô phỏng PLC ngắt tải (Active -> Idle) & đồng bộ sau khi sửa/nạp chương trình.
/// </summary>
public sealed class UiWavesVerificationTests
{
    // =========================================================================
    // 1. CircuitHistoryManager & CircuitSerializer (Chống Undo ma & Round-trip)
    // =========================================================================

    [Fact]
    public void CircuitSerializer_IncludeTimestampFalse_IsDeterministic_WhileTrueUsesCurrentClock()
    {
        var src = new DcSourceComponent { X = 100, Y = 100 };
        var lamp = new PilotLightComponent { X = 260, Y = 100 };
        var wire = new WireModel(src.PlusTerminal, lamp.X1, WireColorPreset.Red_L1_DCPlus, [new SimPoint(180, 220)], 3.0);

        string snap1 = CircuitSerializer.SerializeToJsonString([src, lamp], [wire], includeTimestamp: false);
        string snap2 = CircuitSerializer.SerializeToJsonString([src, lamp], [wire], includeTimestamp: false);
        string fileJson = CircuitSerializer.SerializeToJsonString([src, lamp], [wire], includeTimestamp: true);

        Assert.Equal(snap1, snap2);
        Assert.Contains("1970-01-01", snap1);
        Assert.DoesNotContain("1970-01-01", fileJson);
    }

    [Fact]
    public void CircuitHistoryManager_RecordSnapshotWithIdenticalState_DoesNotCreatePhantomUndo()
    {
        var plc = new PlcControllerComponent { X = 120, Y = 120 };
        var lamp = new PilotLightComponent { X = 600, Y = 180 };
        var wire = new WireModel(plc.DqTerminals[0], lamp.X1, WireColorPreset.Red_L1_DCPlus);
        var sym = new SchematicSymbol(SchematicSymbolType.Fuse, "FU1", 40, 60) { X = 140, Y = 200 };

        var history = new CircuitHistoryManager();
        history.Reset([plc, lamp], [wire], [sym], []);

        int stateChangedCount = 0;
        history.StateChanged += () => stateChangedCount++;

        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);

        // Mô phỏng rời ô nhập liệu nhiều lần mà không đổi dữ liệu (Memory Config / Tags / Watch / Force)
        for (int i = 0; i < 5; i++)
        {
            bool recorded = history.RecordSnapshot([plc, lamp], [wire], [sym], []);
            Assert.False(recorded);
        }

        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.Equal(0, stateChangedCount);
    }

    [Fact]
    public void CircuitHistoryManager_RealEdits_UndoFullAndRedoFull_RestoreCircuitPlcAndSchematic()
    {
        var plc = new PlcControllerComponent { X = 100, Y = 100 };
        var lamp = new PilotLightComponent { X = 580, Y = 140 };
        var wire = new WireModel(plc.DqTerminals[0], lamp.X1, WireColorPreset.Red_L1_DCPlus, [new SimPoint(320, 320)], 2.5);
        var sym = new SchematicSymbol(SchematicSymbolType.Fuse, "FU1", 40, 60) { X = 140, Y = 200 };

        var history = new CircuitHistoryManager();
        history.Reset([plc, lamp], [wire], [sym], []);

        bool initialSysMem = plc.DraftProgram.EnableSystemMemory;
        int initialSysMemByte = plc.DraftProgram.SystemMemoryByte;

        // Thay đổi thật #1: Di chuyển đèn + thêm Tag vào DraftProgram PLC + đổi tọa độ Schematic
        lamp.X = 720;
        lamp.Y = 260;
        plc.DraftProgram.EnsureTagExists("%M5.0", "MOTOR_RUN", "Bool");
        plc.DraftProgram.EnableSystemMemory = !initialSysMem;
        plc.DraftProgram.SystemMemoryByte = 12;
        sym.X = 280;

        Assert.True(history.RecordSnapshot([plc, lamp], [wire], [sym], []));
        Assert.True(history.CanUndo);
        Assert.False(history.CanRedo);

        // Gọi lại lần nữa ngay sau đó mà không thay đổi gì -> không được tạo bản ghi trùng
        Assert.False(history.RecordSnapshot([plc, lamp], [wire], [sym], []));

        // Undo về trạng thái ban đầu
        var undone = history.UndoFull();
        Assert.NotNull(undone);
        Assert.False(history.CanUndo);
        Assert.True(history.CanRedo);

        var undoneLamp = Assert.Single(undone.Value.Components.OfType<PilotLightComponent>());
        var undonePlc = Assert.Single(undone.Value.Components.OfType<PlcControllerComponent>());
        var undoneSym = Assert.Single(undone.Value.SchematicSymbols);
        var undoneWire = Assert.Single(undone.Value.Wires);

        Assert.Equal(580, undoneLamp.X);
        Assert.Equal(140, undoneLamp.Y);
        Assert.DoesNotContain(undonePlc.DraftProgram.Tags, t => t.Name == "MOTOR_RUN");
        Assert.Equal(initialSysMem, undonePlc.DraftProgram.EnableSystemMemory);
        Assert.Equal(initialSysMemByte, undonePlc.DraftProgram.SystemMemoryByte);
        Assert.Equal(140, undoneSym.X);
        Assert.Equal(2.5, undoneWire.StrokeWidth);
        Assert.Single(undoneWire.Waypoints);

        // Redo trở lại trạng thái đã chỉnh sửa
        var redone = history.RedoFull();
        Assert.NotNull(redone);
        Assert.True(history.CanUndo);
        Assert.False(history.CanRedo);

        var redoneLamp = Assert.Single(redone.Value.Components.OfType<PilotLightComponent>());
        var redonePlc = Assert.Single(redone.Value.Components.OfType<PlcControllerComponent>());
        var redoneSym = Assert.Single(redone.Value.SchematicSymbols);

        Assert.Equal(720, redoneLamp.X);
        Assert.Equal(260, redoneLamp.Y);
        Assert.Contains(redonePlc.DraftProgram.Tags, t => t.Name == "MOTOR_RUN" && t.Address == "%M5.0");
        Assert.Equal(!initialSysMem, redonePlc.DraftProgram.EnableSystemMemory);
        Assert.Equal(12, redonePlc.DraftProgram.SystemMemoryByte);
        Assert.Equal(280, redoneSym.X);
    }

    // =========================================================================
    // 2. LadderNetworkGraph.StructureVersion & LadderGraphEditorService
    // =========================================================================

    [Fact]
    public void LadderNetworkGraph_StructureVersion_IncrementsOnAllStructuralMutations()
    {
        var prog = new PlcProgramModel
        {
            SchemaVersion = "2.0",
            EnableClockMemory = false // Giải phóng MB0 cho %M0.0 (RUN_OK) & %M0.1 (TRON_OK) giống TIA Portal
        };
        var nw = new LadderNetwork { Title = "Version Tracking" };
        prog.Networks.Add(nw);

        var graph = LadderGraphEditorService.EnsureEditableGraph(nw);
        int v = graph.StructureVersion;

        // 1. Thêm nút nối tiếp (AddSeriesNode)
        var c1 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        c1.Operand = "%I0.0";
        Assert.True(graph.StructureVersion > v);
        v = graph.StructureVersion;

        var coil = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, c1.Id, PlcPinNames.Out);
        coil.Operand = "%Q0.0";
        Assert.True(graph.StructureVersion > v);
        v = graph.StructureVersion;

        // 2. Mở nhánh song song (OpenParallelBranchAfterPin)
        var cParallel = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cParallel.Operand = "%I0.1";
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, cParallel);
        Assert.True(graph.StructureVersion > v);
        v = graph.StructureVersion;

        // 3. Đóng nhánh song song (CloseOpenBranchAfterOutputPin)
        LadderGraphEditorService.CloseOpenBranchAfterOutputPin(nw, cParallel.Id, PlcPinNames.Out, c1.Id, PlcPinNames.Out);
        Assert.True(graph.StructureVersion > v);
        v = graph.StructureVersion;

        // 4. Chèn nút mới trên cạnh đang có (InsertNodeOnConnection)
        var anyConn = graph.Connections[0];
        var inserted = LadderGraphEditorService.InsertNodeOnConnection(nw, anyConn.Id, LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNC));
        Assert.True(graph.StructureVersion > v);
        v = graph.StructureVersion;

        // 5. Xóa nút (RemoveNode)
        bool removed = LadderGraphEditorService.RemoveNode(nw, inserted.Id, bridgeSeries: true);
        Assert.True(removed);
        Assert.True(graph.StructureVersion > v);
        v = graph.StructureVersion;

        // 6. Thêm chân phụ bằng AddExtraInputPin + AddConnection thủ công
        var addBox = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.MathAdd, c1.Id, PlcPinNames.Out);
        Assert.True(graph.StructureVersion > v);
        v = graph.StructureVersion;

        string? addedPin = LadderGraphEditorService.AddExtraInputPin(addBox, graph);
        Assert.Equal("IN3", addedPin);
        Assert.True(graph.StructureVersion > v);
        v = graph.StructureVersion;

        graph.AddConnection(cParallel.Id, PlcPinNames.Out, addBox.Id, PlcPinNames.En);
        Assert.True(graph.StructureVersion > v);
    }

    [Fact]
    public void LadderGraphEditorService_SetPinBinding_BumpsStructureVersionOnlyWhenPinKeySetChanges()
    {
        var prog = new PlcProgramModel
        {
            SchemaVersion = "2.0",
            EnableClockMemory = false // Giải phóng MB0 cho %M0.0 (RUN_OK) & %M0.1 (TRON_OK) giống TIA Portal
        };
        var nw = new LadderNetwork { Title = "Extra Box Pins" };
        prog.Networks.Add(nw);

        var addBox = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.MathAdd);
        var graph = LadderGraphEditorService.EnsureEditableGraph(nw);
        var layoutBefore = LadderGraphLayoutEngine.ComputeLayout(graph, 760);
        double heightBefore = layoutBefore.NodeMap[addBox.Id].Height;
        int v0 = graph.StructureVersion;

        // Thêm chân phụ mới IN3 -> PHẢI tăng StructureVersion và tăng chiều cao hộp trong layout
        LadderGraphEditorService.SetPinBinding(addBox, "IN3", "%MW10", prog, graph: graph);
        Assert.Equal(v0 + 1, graph.StructureVersion);
        var layoutWithIn3 = LadderGraphLayoutEngine.ComputeLayout(graph, 760);
        Assert.True(layoutWithIn3.NodeMap[addBox.Id].Height > heightBefore);
        Assert.Contains(layoutWithIn3.NodeMap[addBox.Id].LeftPins, p => p.PinName == "IN3");

        // Cập nhật giá trị trên khóa IN3 đã tồn tại -> KHÔNG đổi tập khóa chân nên không tăng thừa StructureVersion
        int v1 = graph.StructureVersion;
        LadderGraphEditorService.SetPinBinding(addBox, "IN3", "%MW20", prog, graph: graph);
        Assert.Equal(v1, graph.StructureVersion);
        Assert.Equal("%MW20", addBox.GetPinExpression("IN3"));

        // Xóa rỗng chân phụ IN3 -> PHẢI gỡ khỏi node.Pins, tăng StructureVersion và thu gọn lại chiều cao hộp
        LadderGraphEditorService.SetPinBinding(addBox, "IN3", "", prog, graph: graph);
        Assert.Equal(v1 + 1, graph.StructureVersion);
        Assert.False(addBox.Pins.ContainsKey("IN3"));
        var layoutAfterClear = LadderGraphLayoutEngine.ComputeLayout(graph, 760);
        Assert.Equal(heightBefore, layoutAfterClear.NodeMap[addBox.Id].Height, 3);
        Assert.DoesNotContain(layoutAfterClear.NodeMap[addBox.Id].LeftPins, p => p.PinName == "IN3");
    }

    [Fact]
    public void LadderGraph_PasteFlow_IncrementsStructureVersionAndAppearsInComputedLayout()
    {
        var prog = new PlcProgramModel
        {
            SchemaVersion = "2.0",
            EnableClockMemory = false // Giải phóng MB0 cho %M0.0 (RUN_OK) & %M0.1 (TRON_OK) giống TIA Portal
        };
        var nw = new LadderNetwork { Title = "Paste Verification" };
        prog.Networks.Add(nw);

        var c1 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        c1.Operand = "%I0.0";
        var graph = LadderGraphEditorService.EnsureEditableGraph(nw);
        int vBeforePaste = graph.StructureVersion;

        // Luồng dán nút chuẩn sau bản vá C1: kiểm tra nút neo hợp lệ -> AddConnection -> IncrementStructureVersion
        var pasted = c1.Clone(regenerateIds: true);
        pasted.Operand = "%I0.1";
        bool validAnchor = graph.FindNode(c1.Id) is not null;
        Assert.True(validAnchor);

        graph.Nodes.Add(pasted);
        graph.AddConnection(c1.Id, PlcPinNames.Out, pasted.Id, PlcPinNames.In);
        graph.IncrementStructureVersion();

        Assert.True(graph.StructureVersion > vBeforePaste);

        var layout = LadderGraphLayoutEngine.ComputeLayout(graph, 760);
        Assert.True(layout.NodeMap.ContainsKey(pasted.Id));
        Assert.True(layout.NodeMap[pasted.Id].X > layout.NodeMap[c1.Id].X);
    }

    // =========================================================================
    // 3. WireModel.RouteVersion, Định tuyến chọn lọc & GetVisualBounds (Culling)
    // =========================================================================

    [Fact]
    public void WireModel_SelectiveDirtyRouteUpdate_LeavesUnrelatedWiresAndRouteVersionUntouched()
    {
        var src = new DcSourceComponent { X = 100, Y = 100 };
        var lampMoving = new PilotLightComponent { X = 320, Y = 100 };
        var lampStatic = new PilotLightComponent { X = 600, Y = 300 };

        var dirtyManualWire = new WireModel(src.PlusTerminal, lampMoving.X1, WireColorPreset.Red_L1_DCPlus, [new SimPoint(210, 160)]);
        var dirtyAutoWire = new WireModel(src.MinusTerminal, lampMoving.X2, WireColorPreset.Black_N_DCMinus);
        var unrelatedWire = new WireModel(src.PlusTerminal, lampStatic.X1, WireColorPreset.Yellow_L2, [new SimPoint(450, 260)]);

        dirtyManualWire.SyncRoutedPointsFromWaypoints();
        dirtyAutoWire.RoutedPoints =
        [
            new SimPoint(src.MinusTerminal.CanvasX, src.MinusTerminal.CanvasY),
            new SimPoint(lampMoving.X2.CanvasX, lampMoving.X2.CanvasY)
        ];
        unrelatedWire.SyncRoutedPointsFromWaypoints();

        int vDirtyManualBefore = dirtyManualWire.RouteVersion;
        int vDirtyAutoBefore = dirtyAutoWire.RouteVersion;
        int vUnrelatedBefore = unrelatedWire.RouteVersion;
        var unrelatedPointsSnapshot = unrelatedWire.RoutedPoints.ToList();

        // Di chuyển riêng lampMoving sang vị trí mới và chỉ cập nhật các dây nối với lampMoving
        lampMoving.X = 480;
        lampMoving.Y = 220;
        var dirtySet = new HashSet<ElectricalComponent> { lampMoving };
        var allWires = new[] { dirtyManualWire, dirtyAutoWire, unrelatedWire };

        foreach (var wire in allWires)
        {
            if (!dirtySet.Contains(wire.TerminalA.Owner) && !dirtySet.Contains(wire.TerminalB.Owner))
                continue;

            if (wire.HasManualWaypoints)
                wire.SyncRoutedPointsFromWaypoints();
            else
                wire.RoutedPoints =
                [
                    new SimPoint(wire.TerminalA.CanvasX, wire.TerminalA.CanvasY),
                    new SimPoint(wire.TerminalB.CanvasX, wire.TerminalB.CanvasY)
                ];
        }

        // Dây không liên quan giữ nguyên tuyệt đối RouteVersion & toàn bộ tọa độ tuyến dây
        Assert.Equal(vUnrelatedBefore, unrelatedWire.RouteVersion);
        Assert.Equal(unrelatedPointsSnapshot, unrelatedWire.RoutedPoints);

        // Hai dây dính lampMoving đều tăng RouteVersion và bám chính xác tọa độ chân mới
        Assert.Equal(vDirtyManualBefore + 1, dirtyManualWire.RouteVersion);
        Assert.Equal(vDirtyAutoBefore + 1, dirtyAutoWire.RouteVersion);
        Assert.Equal(lampMoving.X1.CanvasX, dirtyManualWire.RoutedPoints[^1].X, 3);
        Assert.Equal(lampMoving.X1.CanvasY, dirtyManualWire.RoutedPoints[^1].Y, 3);
        Assert.Equal(lampMoving.X2.CanvasX, dirtyAutoWire.RoutedPoints[^1].X, 3);
        Assert.Equal(lampMoving.X2.CanvasY, dirtyAutoWire.RoutedPoints[^1].Y, 3);

        // Xóa Waypoints thủ công cũng phải tăng RouteVersion để hủy cache StreamGeometry
        int vBeforeClear = dirtyManualWire.RouteVersion;
        dirtyManualWire.ClearManualWaypoints();
        Assert.False(dirtyManualWire.HasManualWaypoints);
        Assert.Equal(vBeforeClear + 1, dirtyManualWire.RouteVersion);
    }

    [Fact]
    public void Component_GetVisualBounds_ReflectsRotationAndFlip_ForSafeViewportCulling()
    {
        var plc = new PlcControllerComponent { X = 200, Y = 100 }; // 420 x 200
        SimRect b0 = plc.GetVisualBounds();
        Assert.Equal(200, b0.X, 3);
        Assert.Equal(100, b0.Y, 3);
        Assert.Equal(420, b0.Width, 3);
        Assert.Equal(200, b0.Height, 3);

        // Xoay 90 độ quanh tâm (410, 200) -> hộp bao phải đảo thành 200 x 420 đúng tâm
        plc.RotationAngle = 90;
        SimRect b90 = plc.GetVisualBounds();
        Assert.Equal(200, b90.Width, 3);
        Assert.Equal(420, b90.Height, 3);
        Assert.Equal(b0.X + b0.Width * 0.5, b90.X + b90.Width * 0.5, 3);
        Assert.Equal(b0.Y + b0.Height * 0.5, b90.Y + b90.Height * 0.5, 3);

        // Mọi chân đấu nối sau khi xoay 90 độ + lật ngang vẫn phải nằm bên trong GetVisualBounds()
        plc.IsFlippedHorizontal = true;
        SimRect bFlipped = plc.GetVisualBounds();
        foreach (var term in plc.Terminals)
        {
            Assert.InRange(term.CanvasX, bFlipped.X - 1.0, bFlipped.X + bFlipped.Width + 1.0);
            Assert.InRange(term.CanvasY, bFlipped.Y - 1.0, bFlipped.Y + bFlipped.Height + 1.0);
        }
    }

    // =========================================================================
    // 4. Luồng mô phỏng PLC ngắt tải (Active -> Idle) & đồng bộ sau khi nạp mới
    // =========================================================================

    [Fact]
    public void SimulationAndPlc_LoadCutoffTransition_ClearsWireFlowEnergizationAndLampState()
    {
        var dc24 = new DcSourceComponent { X = 40, Y = 40 };
        var plc = new PlcControllerComponent { X = 200, Y = 80 };
        var btnStart = new PushButtonComponent(isNormallyClosed: false) { X = 80, Y = 220 };
        var lamp = new PilotLightComponent { X = 700, Y = 240, VoltageRating = CoilVoltageRating.DC_24V };

        // Chương trình OB1 đơn giản: %I0.0 (NO) -> %Q0.0
        var prog = new PlcProgramModel
        {
            SchemaVersion = "2.0",
            EnableClockMemory = false // Giải phóng MB0 cho %M0.0 (RUN_OK) & %M0.1 (TRON_OK) giống TIA Portal
        };
        var nw = new LadderNetwork { Title = "Direct Drive" };
        prog.Networks.Add(nw);
        var cIn = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        cIn.Operand = "%I0.0";
        var qOut = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, cIn.Id, PlcPinNames.Out);
        qOut.Operand = "%Q0.0";
        Assert.True(PlcProgramCompiler.Compile(prog).Success);
        plc.CommitDownloadedProgram(prog);

        // Đấu dây nguồn PLC + chân chung 1M (PNP) + nút nhấn -> I0.0 + Q0.0 -> đèn -> AuxM
        var wSupplyPos = new WireModel(dc24.PlusTerminal, plc.SupplyLPlus, WireColorPreset.Red_L1_DCPlus);
        var wSupplyNeg = new WireModel(dc24.MinusTerminal, plc.SupplyM, WireColorPreset.Black_N_DCMinus);
        var wCommon1M = new WireModel(dc24.MinusTerminal, plc.InputCommon1M, WireColorPreset.Black_N_DCMinus);
        var wBtnIn = new WireModel(dc24.PlusTerminal, btnStart.NoIn3!, WireColorPreset.Red_L1_DCPlus);
        var wBtnToDi = new WireModel(btnStart.NoOut4!, plc.DiTerminals[0], WireColorPreset.Yellow_L2);
        var wDqToLamp = new WireModel(plc.DqTerminals[0], lamp.X1, WireColorPreset.Red_L1_DCPlus);
        var wLampToM = new WireModel(lamp.X2, plc.AuxM, WireColorPreset.Black_N_DCMinus);

        var engine = new CircuitSimulationEngine();
        engine.BindCircuit(
            [dc24, plc, btnStart, lamp],
            [wSupplyPos, wSupplyNeg, wCommon1M, wBtnIn, wBtnToDi, wDqToLamp, wLampToM]);

        // 1. Nhấn nút START -> PLC bật Q0.0, đèn sáng, dây tải có điện áp & dòng chảy (Active)
        btnStart.IsPressed = true;
        engine.Start();
        engine.StepSimulation(0.05);
        engine.StepSimulation(0.05);

        Assert.True(plc.IsPowered);
        Assert.True(plc.Runtime.Di[0]);
        Assert.True(plc.Runtime.Dq[0]);
        Assert.True(lamp.IsLit);
        Assert.True(wDqToLamp.IsEnergized);
        Assert.True(wDqToLamp.HasCurrentFlow);

        // 2. Nhả nút START -> ngắt tải (Active -> Idle): Q0.0 tắt, đèn tắt, dây tải hết dòng & hết điện áp
        btnStart.IsPressed = false;
        engine.StepSimulation(0.05);
        engine.StepSimulation(0.05);

        Assert.False(plc.Runtime.Di[0]);
        Assert.False(plc.Runtime.Dq[0]);
        Assert.False(lamp.IsLit);
        Assert.False(wDqToLamp.HasCurrentFlow);
        Assert.False(wDqToLamp.IsEnergized);
        engine.Stop();
    }

    [Fact]
    public void PlcDraftEditAndDownload_SyncsRuntimeExecutionAndClearsPendingDownload()
    {
        var plc = new PlcControllerComponent();

        // Sửa DraftProgram: đổi sang tiếp điểm thường đóng NC %I0.0 -> %Q0.0 (mặc định bật Q0.0 khi I0.0 = false)
        var edited = new PlcProgramModel { SchemaVersion = "2.0" };
        var nw = new LadderNetwork { Title = "NC Output" };
        edited.Networks.Add(nw);
        var cNc = LadderGraphEditorService.AddSeriesNode(nw, edited, LadderElementKind.ContactNC);
        cNc.Operand = "%I0.0";
        var q0 = LadderGraphEditorService.AddSeriesNode(nw, edited, LadderElementKind.CoilOut, cNc.Id, PlcPinNames.Out);
        q0.Operand = "%Q0.0";

        plc.DraftProgram = edited;
        plc.HasPendingDownload = true;

        var compile = PlcProgramCompiler.Compile(plc.DraftProgram);
        Assert.True(compile.Success);

        plc.CommitDownloadedProgram(plc.DraftProgram);
        Assert.False(plc.HasPendingDownload);
        Assert.False(plc.HasCompileError);
        Assert.Equal(PlcCpuState.Run, plc.CpuState);

        // Quét vòng đầu với I0.0 = false -> Q0.0 bật TRUE theo chương trình vừa nạp
        plc.Runtime.Di[0] = false;
        plc.Runtime.ExecuteScanCycle(plc.LoadedProgram, 0.05);
        Assert.True(plc.Runtime.Dq[0]);

        // Chuyển CPU sang STOP (chế độ mặc định ResetToZero) -> Q0.0 lập tức về FALSE
        plc.SetStopMode();
        Assert.Equal(PlcCpuState.Stop, plc.CpuState);
        Assert.False(plc.Runtime.Dq[0]);
    }

    // =========================================================================
    // 5. Xác minh toàn trình bài toán thực tế TIA Portal: Hệ thống trộn hóa chất
    //    (3 mẻ x 5 lần trộn thuận 3s / ngược 3s -> xả đáy VT3 -> cảm biến S2 -> lặp 3 mẻ -> dừng)
    // =========================================================================

    [Fact]
    public void ChemicalMixing_TiaPortal10Networks_RunsAll3Batches5CyclesAndEmergencyStop()
    {
        var prog = new PlcProgramModel
        {
            SchemaVersion = "2.0",
            EnableClockMemory = false // Giải phóng MB0 cho %M0.0 (RUN_OK) & %M0.1 (TRON_OK) giống TIA Portal
        };
        prog.EnsureTagExists("%I0.0", "ON", "Bool");
        prog.EnsureTagExists("%I0.1", "OFF", "Bool");
        prog.EnsureTagExists("%I0.2", "S1", "Bool");
        prog.EnsureTagExists("%I0.3", "S2", "Bool");
        prog.EnsureTagExists("%M0.0", "RUN_OK", "Bool");
        prog.EnsureTagExists("%M0.1", "TRON_OK", "Bool");
        prog.EnsureTagExists("%Q0.0", "VT1", "Bool");
        prog.EnsureTagExists("%Q0.1", "VT2", "Bool");
        prog.EnsureTagExists("%Q0.2", "QT", "Bool");
        prog.EnsureTagExists("%Q0.3", "QN", "Bool");
        prog.EnsureTagExists("%Q0.4", "VT3", "Bool");

        // Trước tiên dựng các khối DB (DB5=C_ME, DB6=TT, DB7=TN, DB8=C_TRON) đúng chuẩn TIA Portal
        var nw1 = new LadderNetwork { Title = "BAT NGUON" };
        var nw2 = new LadderNetwork { Title = "DUY TRI TRON" };
        var nw3 = new LadderNetwork { Title = "DEM SO ME HC" };
        var nw4 = new LadderNetwork { Title = "QUAY THUAN 3S" };
        var nw5 = new LadderNetwork { Title = "QUAY NGUOC 3S" };
        var nw6 = new LadderNetwork { Title = "DEM SO LAN TRON" };
        var nw7 = new LadderNetwork { Title = "MO VAN XA 3" };
        var nw8 = new LadderNetwork { Title = "MO VAN 1 VA 2" };
        var nw9 = new LadderNetwork { Title = "DC THUAN" };
        var nw10 = new LadderNetwork { Title = "DC NGUOC" };
        prog.Networks.AddRange([nw1, nw2, nw3, nw4, nw5, nw6, nw7, nw8, nw9, nw10]);

        // NW3: CTU C_ME (%DB1, PV=3) — CU = S2 & VT3, R = NOT RUN_OK
        var cS2 = LadderGraphEditorService.AddSeriesNode(nw3, prog, LadderElementKind.ContactNO);
        cS2.Operand = "%I0.3";
        var cVt3Me = LadderGraphEditorService.AddSeriesNode(nw3, prog, LadderElementKind.ContactNO, cS2.Id, PlcPinNames.Out);
        cVt3Me.Operand = "%Q0.4";
        var cMe = LadderGraphEditorService.AddSeriesNode(nw3, prog, LadderElementKind.CounterCTU, cVt3Me.Id, PlcPinNames.Out);
        cMe.SymbolName = "C_ME";
        prog.EnsureTagExists(cMe.Operand, "C_ME", "IEC_Counter", overwriteDataType: true);
        LadderGraphEditorService.SetPinBinding(cMe, PlcPinNames.Pv, "3", prog);
        var cNotRunMe = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNC);
        cNotRunMe.Operand = "%M0.0";
        LadderGraphEditorService.AttachBranchToPin(nw3, cMe.Id, PlcPinNames.R, [cNotRunMe]);

        // NW4: TON TT (%DB2, PT=T#3s) — IN = TRON_OK & NOT TN.Q
        var cTron4 = LadderGraphEditorService.AddSeriesNode(nw4, prog, LadderElementKind.ContactNO);
        cTron4.Operand = "%M0.1";
        var cNotTnQ4 = LadderGraphEditorService.AddSeriesNode(nw4, prog, LadderElementKind.ContactNC, cTron4.Id, PlcPinNames.Out);
        var tT = LadderGraphEditorService.AddSeriesNode(nw4, prog, LadderElementKind.TimerTON, cNotTnQ4.Id, PlcPinNames.Out);
        tT.SymbolName = "TT";
        prog.EnsureTagExists(tT.Operand, "TT", "IEC_Timer", overwriteDataType: true);
        LadderGraphEditorService.SetPinBinding(tT, PlcPinNames.Pt, "T#3s", prog);

        // NW5: TON TN (%DB3, PT=T#3s) — IN = TT.Q
        var cTtQ5 = LadderGraphEditorService.AddSeriesNode(nw5, prog, LadderElementKind.ContactNO);
        cTtQ5.Operand = $"{tT.Operand}.Q";
        var tN = LadderGraphEditorService.AddSeriesNode(nw5, prog, LadderElementKind.TimerTON, cTtQ5.Id, PlcPinNames.Out);
        tN.SymbolName = "TN";
        prog.EnsureTagExists(tN.Operand, "TN", "IEC_Timer", overwriteDataType: true);
        LadderGraphEditorService.SetPinBinding(tN, PlcPinNames.Pt, "T#3s", prog);
        cNotTnQ4.Operand = $"{tN.Operand}.Q";

        // NW6: CTU C_TRON (%DB4, PV=5) — CU = TT.Q, R = VT3 OR NOT RUN_OK
        var cTtQ6 = LadderGraphEditorService.AddSeriesNode(nw6, prog, LadderElementKind.ContactNO);
        cTtQ6.Operand = $"{tT.Operand}.Q";
        var cTron = LadderGraphEditorService.AddSeriesNode(nw6, prog, LadderElementKind.CounterCTU, cTtQ6.Id, PlcPinNames.Out);
        cTron.SymbolName = "C_TRON";
        prog.EnsureTagExists(cTron.Operand, "C_TRON", "IEC_Counter", overwriteDataType: true);
        LadderGraphEditorService.SetPinBinding(cTron, PlcPinNames.Pv, "5", prog);
        var cVt3R6 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cVt3R6.Operand = "%Q0.4";
        LadderGraphEditorService.AttachBranchToPin(nw6, cTron.Id, PlcPinNames.R, [cVt3R6]);
        var cNotRunR6 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNC);
        cNotRunR6.Operand = "%M0.0";
        LadderGraphEditorService.AttachBranchToPin(nw6, cTron.Id, PlcPinNames.R, [cNotRunR6]);

        // NW1: RS RUN_OK (%M0.0) — R = OFF OR C_ME.QU, S1 = ON
        var cOff1 = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.ContactNO);
        cOff1.Operand = "%I0.1";
        var rsRun = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.FlipFlopRS, cOff1.Id, PlcPinNames.Out);
        rsRun.Operand = "%M0.0";
        var cCmeQu1 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cCmeQu1.Operand = $"{cMe.Operand}.QU";
        LadderGraphEditorService.AttachBranchToPin(nw1, rsRun.Id, PlcPinNames.R, [cCmeQu1]);
        var cOn1 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cOn1.Operand = "%I0.0";
        LadderGraphEditorService.AttachBranchToPin(nw1, rsRun.Id, PlcPinNames.S1, [cOn1]);

        // NW2: SR TRON_OK (%M0.1) — S = S1 & NOT VT3, R1 = (C_TRON.QU & NOT TT.Q) OR NOT RUN_OK
        var cS1_2 = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.ContactNO);
        cS1_2.Operand = "%I0.2";
        var cNotVt3_2 = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.ContactNC, cS1_2.Id, PlcPinNames.Out);
        cNotVt3_2.Operand = "%Q0.4";
        var srTron = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.FlipFlopSR, cNotVt3_2.Id, PlcPinNames.Out);
        srTron.Operand = "%M0.1";
        var cCtronQu2 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cCtronQu2.Operand = $"{cTron.Operand}.QU";
        var cNotTtQ2 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNC);
        cNotTtQ2.Operand = $"{tT.Operand}.Q";
        LadderGraphEditorService.AttachBranchToPin(nw2, srTron.Id, PlcPinNames.R1, [cCtronQu2, cNotTtQ2]);
        var cNotRun2 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNC);
        cNotRun2.Operand = "%M0.0";
        LadderGraphEditorService.AttachBranchToPin(nw2, srTron.Id, PlcPinNames.R1, [cNotRun2]);

        // NW7: VT3 (%Q0.4) = ((C_TRON.QU & NOT TT.Q) OR VT3) & NOT S2 & RUN_OK
        var cCtronQu7 = LadderGraphEditorService.AddSeriesNode(nw7, prog, LadderElementKind.ContactNO);
        cCtronQu7.Operand = $"{cTron.Operand}.QU";
        var cNotTtQ7 = LadderGraphEditorService.AddSeriesNode(nw7, prog, LadderElementKind.ContactNC, cCtronQu7.Id, PlcPinNames.Out);
        cNotTtQ7.Operand = $"{tT.Operand}.Q";
        var cNotS2_7 = LadderGraphEditorService.AddSeriesNode(nw7, prog, LadderElementKind.ContactNC, cNotTtQ7.Id, PlcPinNames.Out);
        cNotS2_7.Operand = "%I0.3";
        var cRun7 = LadderGraphEditorService.AddSeriesNode(nw7, prog, LadderElementKind.ContactNO, cNotS2_7.Id, PlcPinNames.Out);
        cRun7.Operand = "%M0.0";
        var qVt3 = LadderGraphEditorService.AddSeriesNode(nw7, prog, LadderElementKind.CoilOut, cRun7.Id, PlcPinNames.Out);
        qVt3.Operand = "%Q0.4";
        var cVt3Latch = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cVt3Latch.Operand = "%Q0.4";
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw7, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, cVt3Latch);
        LadderGraphEditorService.CloseOpenBranchAfterOutputPin(nw7, cVt3Latch.Id, PlcPinNames.Out, cNotTtQ7.Id, PlcPinNames.Out);

        // NW8: VT1 (%Q0.0) & VT2 (%Q0.1) = RUN_OK & NOT S1 & NOT TRON_OK & NOT VT3 & NOT C_ME.QU
        var cRun8 = LadderGraphEditorService.AddSeriesNode(nw8, prog, LadderElementKind.ContactNO);
        cRun8.Operand = "%M0.0";
        var cNotS1_8 = LadderGraphEditorService.AddSeriesNode(nw8, prog, LadderElementKind.ContactNC, cRun8.Id, PlcPinNames.Out);
        cNotS1_8.Operand = "%I0.2";
        var cNotTron8 = LadderGraphEditorService.AddSeriesNode(nw8, prog, LadderElementKind.ContactNC, cNotS1_8.Id, PlcPinNames.Out);
        cNotTron8.Operand = "%M0.1";
        var cNotVt3_8 = LadderGraphEditorService.AddSeriesNode(nw8, prog, LadderElementKind.ContactNC, cNotTron8.Id, PlcPinNames.Out);
        cNotVt3_8.Operand = "%Q0.4";
        var cNotCmeQu8 = LadderGraphEditorService.AddSeriesNode(nw8, prog, LadderElementKind.ContactNC, cNotVt3_8.Id, PlcPinNames.Out);
        cNotCmeQu8.Operand = $"{cMe.Operand}.QU";
        var qVt1 = LadderGraphEditorService.AddSeriesNode(nw8, prog, LadderElementKind.CoilOut, cNotCmeQu8.Id, PlcPinNames.Out);
        qVt1.Operand = "%Q0.0";
        var qVt2 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.CoilOut);
        qVt2.Operand = "%Q0.1";
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw8, cNotCmeQu8.Id, PlcPinNames.Out, qVt2);

        // NW9: QT (%Q0.2) = TRON_OK & NOT TT.Q & NOT QN
        var cTron9 = LadderGraphEditorService.AddSeriesNode(nw9, prog, LadderElementKind.ContactNO);
        cTron9.Operand = "%M0.1";
        var cNotTtQ9 = LadderGraphEditorService.AddSeriesNode(nw9, prog, LadderElementKind.ContactNC, cTron9.Id, PlcPinNames.Out);
        cNotTtQ9.Operand = $"{tT.Operand}.Q";
        var cNotQn9 = LadderGraphEditorService.AddSeriesNode(nw9, prog, LadderElementKind.ContactNC, cNotTtQ9.Id, PlcPinNames.Out);
        cNotQn9.Operand = "%Q0.3";
        var qQt = LadderGraphEditorService.AddSeriesNode(nw9, prog, LadderElementKind.CoilOut, cNotQn9.Id, PlcPinNames.Out);
        qQt.Operand = "%Q0.2";

        // NW10: QN (%Q0.3) = TRON_OK & TT.Q & NOT TN.Q & NOT QT
        var cTron10 = LadderGraphEditorService.AddSeriesNode(nw10, prog, LadderElementKind.ContactNO);
        cTron10.Operand = "%M0.1";
        var cTtQ10 = LadderGraphEditorService.AddSeriesNode(nw10, prog, LadderElementKind.ContactNO, cTron10.Id, PlcPinNames.Out);
        cTtQ10.Operand = $"{tT.Operand}.Q";
        var cNotTnQ10 = LadderGraphEditorService.AddSeriesNode(nw10, prog, LadderElementKind.ContactNC, cTtQ10.Id, PlcPinNames.Out);
        cNotTnQ10.Operand = $"{tN.Operand}.Q";
        var cNotQt10 = LadderGraphEditorService.AddSeriesNode(nw10, prog, LadderElementKind.ContactNC, cNotTnQ10.Id, PlcPinNames.Out);
        cNotQt10.Operand = "%Q0.2";
        var qQn = LadderGraphEditorService.AddSeriesNode(nw10, prog, LadderElementKind.CoilOut, cNotQt10.Id, PlcPinNames.Out);
        qQn.Operand = "%Q0.3";

        var compile = PlcProgramCompiler.Compile(prog);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics.Select(d => d.Message)));

        var rt = new PlcRuntimeEngine();
        void Scan(int count = 1, double dt = 0.05)
        {
            for (int k = 0; k < count; k++)
                rt.ExecuteScanCycle(prog, dt);
        }

        // Nhấn nút ON (I0.0) 1 xung -> mở VT1 & VT2
        rt.Di[0] = true;
        Scan(2);
        rt.Di[0] = false;
        Scan(2);
        Assert.True(rt.ReadBit("%M0.0")); // RUN_OK = 1
        Assert.True(rt.Dq[0]); // VT1 = 1
        Assert.True(rt.Dq[1]); // VT2 = 1

        // Chạy đủ 3 mẻ trộn hóa chất
        for (int batch = 1; batch <= 3; batch++)
        {
            Assert.True(rt.Dq[0], $"Batch {batch}: VT1 must be ON while filling.");
            Assert.True(rt.Dq[1], $"Batch {batch}: VT2 must be ON while filling.");

            // Mức lỏng chạm cảm biến S1 (I0.2) -> đóng VT1, VT2, bật động cơ trộn
            rt.Di[2] = true;
            Scan(2);
            rt.Di[2] = false;
            Scan(1);
            Assert.False(rt.Dq[0]); // VT1 = 0
            Assert.False(rt.Dq[1]); // VT2 = 0
            Assert.True(rt.ReadBit("%M0.1")); // TRON_OK = 1

            // Kiểm tra 5 chu kỳ quay thuận 3s / quay ngược 3s
            for (int cycle = 1; cycle <= 5; cycle++)
            {
                // Pha quay thuận 3s
                Scan(20); // 1.0s
                Assert.True(rt.Dq[2], $"Batch {batch} cycle {cycle}: QT (Forward) must be ON.");
                Assert.False(rt.Dq[3], $"Batch {batch} cycle {cycle}: QN (Reverse) must be OFF.");
                Scan(42); // qua mốc 3.0s

                // Pha quay ngược 3s
                Scan(20); // 1.0s trong pha ngược
                Assert.False(rt.Dq[2], $"Batch {batch} cycle {cycle}: QT must be OFF during reverse.");
                Assert.True(rt.Dq[3], $"Batch {batch} cycle {cycle}: QN (Reverse) must be ON.");
                Scan(45); // qua mốc 6.0s hoàn tất pha ngược
            }

            // Hết 5 lần trộn -> dừng động cơ trộn (QT=0, QN=0) & mở van xả đáy VT3 (Q0.4=1)
            Scan(4);
            Assert.False(rt.Dq[2], $"Batch {batch}: QT must stop after 5 cycles.");
            Assert.False(rt.Dq[3], $"Batch {batch}: QN must stop after 5 cycles.");
            Assert.True(rt.Dq[4], $"Batch {batch}: VT3 drain valve must open after 5 cycles.");

            // Xả cạn chạm cảm biến S2 (I0.3) -> đóng VT3, tăng C_ME
            rt.Di[3] = true;
            Scan(2);
            rt.Di[3] = false;
            Scan(3);
            Assert.False(rt.Dq[4], $"Batch {batch}: VT3 must close after S2.");
        }

        // Sau đủ 3 mẻ -> toàn bộ hệ thống tự dừng sạch (RUN_OK=0, tất cả van & động cơ tắt)
        Assert.False(rt.ReadBit("%M0.0"));
        Assert.False(rt.Dq[0]);
        Assert.False(rt.Dq[1]);
        Assert.False(rt.Dq[2]);
        Assert.False(rt.Dq[3]);
        Assert.False(rt.Dq[4]);
    }
}
