using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using Xunit;

namespace WiringSim.Tests;

public class PlcGraphAndPinSchemaTests
{
    [Fact]
    public void PinSchema_ClassifiesBooleanFlowAndValueParameterPins_PerTiaPortalStandard()
    {
        // RS: R, S1 -> Q
        Assert.Equal([PlcPinNames.R, PlcPinNames.S1], PlcPinSchema.GetBooleanFlowInputPins(LadderElementKind.FlipFlopRS).Select(p => p.Name));
        Assert.Equal([PlcPinNames.Q], PlcPinSchema.GetBooleanFlowOutputPins(LadderElementKind.FlipFlopRS).Select(p => p.Name));

        // SR: S, R1 -> Q
        Assert.Equal([PlcPinNames.S, PlcPinNames.R1], PlcPinSchema.GetBooleanFlowInputPins(LadderElementKind.FlipFlopSR).Select(p => p.Name));
        Assert.Equal([PlcPinNames.Q], PlcPinSchema.GetBooleanFlowOutputPins(LadderElementKind.FlipFlopSR).Select(p => p.Name));

        // Timers: TON/TOF/TP (IN -> Q; PT, ET) and TONR (IN, R -> Q; PT, ET)
        foreach (var tk in new[] { LadderElementKind.TimerTON, LadderElementKind.TimerTOF, LadderElementKind.TimerTP })
        {
            Assert.Equal([PlcPinNames.In], PlcPinSchema.GetBooleanFlowInputPins(tk).Select(p => p.Name));
            Assert.Equal([PlcPinNames.Q], PlcPinSchema.GetBooleanFlowOutputPins(tk).Select(p => p.Name));
            Assert.Equal([PlcPinNames.Pt, PlcPinNames.Et], PlcPinSchema.GetValueParameterPins(tk).Select(p => p.Name));
        }
        Assert.Equal([PlcPinNames.In, PlcPinNames.R], PlcPinSchema.GetBooleanFlowInputPins(LadderElementKind.TimerTONR).Select(p => p.Name));
        Assert.Equal([PlcPinNames.Q], PlcPinSchema.GetBooleanFlowOutputPins(LadderElementKind.TimerTONR).Select(p => p.Name));

        // Counters: CTU (CU, R -> Q), CTD (CD, LD -> Q), CTUD (CU, CD, R, LD -> QU, QD)
        Assert.Equal([PlcPinNames.Cu, PlcPinNames.R], PlcPinSchema.GetBooleanFlowInputPins(LadderElementKind.CounterCTU).Select(p => p.Name));
        Assert.Equal([PlcPinNames.Q], PlcPinSchema.GetBooleanFlowOutputPins(LadderElementKind.CounterCTU).Select(p => p.Name));
        Assert.Equal([PlcPinNames.Pv, PlcPinNames.Cv], PlcPinSchema.GetValueParameterPins(LadderElementKind.CounterCTU).Select(p => p.Name));

        Assert.Equal([PlcPinNames.Cd, PlcPinNames.Ld], PlcPinSchema.GetBooleanFlowInputPins(LadderElementKind.CounterCTD).Select(p => p.Name));
        Assert.Equal([PlcPinNames.Q], PlcPinSchema.GetBooleanFlowOutputPins(LadderElementKind.CounterCTD).Select(p => p.Name));

        Assert.Equal([PlcPinNames.Cu, PlcPinNames.Cd, PlcPinNames.R, PlcPinNames.Ld], PlcPinSchema.GetBooleanFlowInputPins(LadderElementKind.CounterCTUD).Select(p => p.Name));
        Assert.Equal([PlcPinNames.Qu, PlcPinNames.Qd], PlcPinSchema.GetBooleanFlowOutputPins(LadderElementKind.CounterCTUD).Select(p => p.Name));
        Assert.Equal([PlcPinNames.Pv, PlcPinNames.Cv], PlcPinSchema.GetValueParameterPins(LadderElementKind.CounterCTUD).Select(p => p.Name));

        // Math, Move, Compare: EN -> ENO
        foreach (var mk in new[]
        {
            LadderElementKind.MathAdd, LadderElementKind.MathSub, LadderElementKind.MathMul, LadderElementKind.MathDiv,
            LadderElementKind.Move,
            LadderElementKind.CmpEqual, LadderElementKind.CmpNotEqual, LadderElementKind.CmpGreater,
            LadderElementKind.CmpLess, LadderElementKind.CmpGreaterOrEqual, LadderElementKind.CmpLessOrEqual
        })
        {
            Assert.Equal([PlcPinNames.En], PlcPinSchema.GetBooleanFlowInputPins(mk).Select(p => p.Name));
            Assert.Equal([PlcPinNames.Eno], PlcPinSchema.GetBooleanFlowOutputPins(mk).Select(p => p.Name));
        }
    }

    [Fact]
    public void EditorService_AutoAllocatesDbAndRegistersInTagTable_Consistently()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "Auto DB Allocation" };
        prog.Networks.Add(nw);

        var ton = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.TimerTON);
        var ctu = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CounterCTU);
        var ctud = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CounterCTUD);
        var trig = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.RTrig);
        var qTrig = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, trig.Id, PlcPinNames.Q);
        qTrig.Operand = "%Q0.0";

        Assert.Equal("%DB1", ton.Operand);
        Assert.Equal("%DB2", ctu.Operand);
        Assert.Equal("%DB3", ctud.Operand);
        Assert.Equal("%DB4", trig.Operand);

        Assert.Contains(prog.Tags, t => t.Address == "%DB1" && t.DataType == "IEC_Timer" && t.Name == ton.SymbolName);
        Assert.Contains(prog.Tags, t => t.Address == "%DB2" && t.DataType == "IEC_Counter" && t.Name == ctu.SymbolName);
        Assert.Contains(prog.Tags, t => t.Address == "%DB3" && t.DataType == "IEC_Counter" && t.Name == ctud.SymbolName);
        Assert.Contains(prog.Tags, t => t.Address == "%DB4" && t.DataType == "IEC_Trig" && t.Name == trig.SymbolName);

        var compile = PlcProgramCompiler.Compile(prog);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics.Select(d => d.Message)));
    }

    [Fact]
    public void Graph_SupportsParallelBranchesAtAllPositions_BeforeContact_BeforeBlockPin_AndAfterQ_ENO()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "All Parallel Positions" };
        prog.Networks.Add(nw);

        // 1. Parallel branch BEFORE a contact: (%I0.0 OR %I0.1) -> %I0.2(NC) -> RS.R
        var cStartA = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cStartA.Operand = "%I0.0";
        var cStartB = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cStartB.Operand = "%I0.1";
        var cStopNc = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNC);
        cStopNc.Operand = "%I0.2";

        LadderGraphEditorService.AddSeriesNode(nw, cStartA);
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, cStartB);
        var jOr = LadderGraphEditorService.InsertMergeJunction(nw, [(cStartA.Id, PlcPinNames.Out), (cStartB.Id, PlcPinNames.Out)]);
        LadderGraphEditorService.AddSeriesNode(nw, cStopNc, jOr.Id, PlcPinNames.Out);

        // RS block: R driven by cStopNc, S1 driven by parallel branch (%I0.3 OR %I0.4)
        var rs = LadderGraphEditorService.CreateNode(prog, LadderElementKind.FlipFlopRS);
        rs.Operand = "%M2.0";
        LadderGraphEditorService.AddSeriesNode(nw, rs, cStopNc.Id, PlcPinNames.Out);

        var cSetA = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cSetA.Operand = "%I0.3";
        var cSetB = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cSetB.Operand = "%I0.4";
        LadderGraphEditorService.AttachBranchToPin(nw, rs.Id, PlcPinNames.S1, [cSetA]);
        LadderGraphEditorService.AttachBranchToPin(nw, rs.Id, PlcPinNames.S1, [cSetB]);

        // 3. Parallel branches AFTER RS.Q: -> Coil %Q0.0 AND -> MOVE (EN -> ENO) -> Coil %Q0.1 + Coil %Q0.2
        var q0 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.CoilOut);
        q0.Operand = "%Q0.0";
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw, rs.Id, PlcPinNames.Q, q0);

        var move = LadderGraphEditorService.CreateNode(prog, LadderElementKind.Move);
        LadderGraphEditorService.SetPinBinding(move, PlcPinNames.In, "42");
        LadderGraphEditorService.SetPinBinding(move, PlcPinNames.Out1, "%MW10");
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw, rs.Id, PlcPinNames.Q, move);

        var q1 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.CoilOut);
        q1.Operand = "%Q0.1";
        var q2 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.CoilOut);
        q2.Operand = "%Q0.2";
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw, move.Id, PlcPinNames.Eno, q1);
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw, move.Id, PlcPinNames.Eno, q2);

        var res = PlcProgramCompiler.Compile(prog);
        Assert.True(res.Success, string.Join(" | ", res.Diagnostics.Select(d => d.Message)));

        var rt = new PlcRuntimeEngine();

        // Kích nhánh song song thứ 2 vào RS.S1 (%I0.4 = 1) -> Q = 1 -> Q0.0, Q0.1, Q0.2 = 1 và %MW10 = 42
        rt.Di[4] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.True(rt.ReadBit("%M2.0"));
        Assert.True(rt.Dq[0]);
        Assert.True(rt.Dq[1]);
        Assert.True(rt.Dq[2]);
        Assert.Equal(42, rt.ReadWordOrConstant("%MW10"));
        Assert.True(rt.GetLivePinState(rs.Id, PlcPinNames.S1));
        Assert.True(rt.GetLivePinState(move.Id, PlcPinNames.Eno));

        // Nhả S1, kích nhánh song song vào R (%I0.1 = 1, %I0.2 = 0) -> RS reset -> Q = 0
        rt.Di[4] = false;
        rt.Di[1] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.False(rt.ReadBit("%M2.0"));
        Assert.False(rt.Dq[0]);
        Assert.False(rt.Dq[1]);
        Assert.False(rt.Dq[2]);
    }

    [Fact]
    public void Graph_DetectsCyclesAndOpenBranches()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "Cycle & Open Branch" };
        prog.Networks.Add(nw);

        var c1 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        c1.Operand = "%I0.0";
        var c2 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO, c1.Id);
        c2.Operand = "%I0.1";

        // EditorService chặn nối tạo chu trình
        Assert.Throws<InvalidOperationException>(() =>
            LadderGraphEditorService.ConnectPins(nw, c2.Id, PlcPinNames.Out, c1.Id, PlcPinNames.In));

        // Nhánh hở không có cuộn hút -> Compiler phải báo lỗi
        var openRes = PlcProgramCompiler.Compile(prog);
        Assert.False(openRes.Success);

        // Nếu dữ liệu JSON bị chèn chu trình thủ công -> Compiler phát hiện cycle
        nw.Graph!.Connections.Add(new LadderConnection(c2.Id, PlcPinNames.Out, c1.Id, PlcPinNames.In));
        var cycleRes = PlcProgramCompiler.Compile(prog);
        Assert.False(cycleRes.Success);
        Assert.Contains(cycleRes.Diagnostics, d => d.IsError && d.Message.Contains("Cycle", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void EditorService_MidRungOpenAndCloseBranchAfterOutputPin_SimulatesCorrectly()
    {
        // Kịch bản Ảnh 5 & 6 TIA Portal: mở nhánh song song từ nguồn cấp của TON, nối tiếp điểm %M0.5,
        // sau đó đóng nhánh vào phía SAU chân Q của TON -> tạo BranchJunction gộp OR cấp cho Coil %Q0.0.
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "Close Branch After TON.Q" };
        prog.Networks.Add(nw);

        var cStart = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        cStart.Operand = "%I0.0";

        var ton = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.TimerTON, cStart.Id, PlcPinNames.Out);
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Pt, "T#5s");

        var coil = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, ton.Id, PlcPinNames.Q);
        coil.Operand = "%Q0.0";

        // Mở nhánh song song ngay từ cùng nguồn cấp của TON (sau %I0.0)
        var bypass = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        bypass.Operand = "%I0.1";
        LadderGraphEditorService.OpenParallelBranchFromSourceOf(nw, ton.Id, null, bypass);

        // Kiểm tra Layout Engine nhận diện đúng nhánh hở (hiển thị nút mũi tên » đóng nhánh)
        var layoutOpen = LadderGraphLayoutEngine.ComputeLayout(nw.ResolveEffectiveGraph(), 640);
        Assert.Contains(layoutOpen.OpenBranches, a => a.TailNodeId == bypass.Id && a.TailPin == PlcPinNames.Out);

        // Đóng nhánh hở vào phía sau chân Q của TON
        LadderGraphEditorService.CloseOpenBranchAfterOutputPin(nw, bypass.Id, PlcPinNames.Out, ton.Id, PlcPinNames.Q);

        var layoutClosed = LadderGraphLayoutEngine.ComputeLayout(nw.ResolveEffectiveGraph(), 640);
        Assert.Empty(layoutClosed.OpenBranches);
        Assert.True(layoutClosed.Wires.Count >= 5);

        var compile = PlcProgramCompiler.Compile(prog);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics.Select(d => d.Message)));

        // Chạy mô phỏng: bật %I0.0 + %I0.1 (bypass TON khi chưa hết 5s) -> %Q0.0 phải bật ngay lập tức
        var rt = new PlcRuntimeEngine();
        rt.Di[0] = true;
        rt.Di[1] = true;
        rt.ExecuteScanCycle(prog, 0.1);
        Assert.True(rt.Dq[0]);

        // Tắt %I0.1 khi TON chưa đủ 5s -> %Q0.0 tắt
        rt.Di[1] = false;
        rt.ExecuteScanCycle(prog, 0.1);
        Assert.False(rt.Dq[0]);
    }

    [Fact]
    public void EditorService_InsertOnConnection_And_InPlaceContactSwitcher_PreserveWiring()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "Insert & Switch Contact" };
        prog.Networks.Add(nw);

        var c1 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        c1.Operand = "%I0.0";
        c1.SymbolName = "ON";
        var q0 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, c1.Id, PlcPinNames.Out);
        q0.Operand = "%Q0.0";

        // Chèn tiếp điểm NC vào giữa dây nối c1 -> q0
        var connId = nw.Graph!.Connections.First(c => c.FromNodeId == c1.Id && c.ToNodeId == q0.Id).Id;
        var cMid = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNC);
        cMid.Operand = "%I0.1";
        LadderGraphEditorService.InsertNodeOnConnection(nw, connId, cMid);

        // Đổi nhanh loại tiếp điểm c1 tại chỗ: NO -> NC -> P -> N -> NO (giống Ảnh 7 TIA Portal)
        Assert.True(LadderGraphEditorService.SwitchContactKind(c1, LadderElementKind.ContactNC));
        Assert.Equal("%I0.0", c1.Operand);
        Assert.Equal("ON", c1.SymbolName);

        Assert.True(LadderGraphEditorService.SwitchContactKind(c1, LadderElementKind.EdgePositive));
        Assert.False(string.IsNullOrWhiteSpace(c1.GetPinExpression(PlcPinNames.MBit)));

        Assert.True(LadderGraphEditorService.SwitchContactKind(c1, LadderElementKind.ContactNO));
        Assert.Equal(string.Empty, c1.GetPinExpression(PlcPinNames.MBit));

        var compile = PlcProgramCompiler.Compile(prog);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics.Select(d => d.Message)));
    }

    [Fact]
    public void LayoutEngine_ComputesNonOverlappingCoordinatesAndPinAnchors_ForMultiBlockNetwork()
    {
        // Kịch bản Ảnh 2: 2 khối MUL mắc song song từ thanh nguồn trái
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "Parallel MUL" };
        prog.Networks.Add(nw);

        var mul1 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.MathMul);
        LadderGraphEditorService.SetPinBinding(mul1, PlcPinNames.In1, "%MD4");
        LadderGraphEditorService.SetPinBinding(mul1, PlcPinNames.In2, "1000");
        LadderGraphEditorService.SetPinBinding(mul1, PlcPinNames.Out, "%MD12");

        var mul2 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.MathMul);
        LadderGraphEditorService.SetPinBinding(mul2, PlcPinNames.In1, "%MD8");
        LadderGraphEditorService.SetPinBinding(mul2, PlcPinNames.In2, "1000");
        LadderGraphEditorService.SetPinBinding(mul2, PlcPinNames.Out, "%MD16");

        var layout = LadderGraphLayoutEngine.ComputeLayout(nw.ResolveEffectiveGraph(), 700);
        Assert.Equal(2, layout.Nodes.Count);
        Assert.True(layout.Width >= 700);
        Assert.True(layout.Height > 180);

        var n1 = layout.NodeMap[mul1.Id];
        var n2 = layout.NodeMap[mul2.Id];
        Assert.True(n2.Y >= n1.Y + n1.Height, "Two parallel MUL boxes must not overlap vertically.");
        Assert.NotNull(n1.FindPin(PlcPinNames.En));
        Assert.NotNull(n1.FindPin(PlcPinNames.Eno));
        Assert.NotNull(n1.FindPin(PlcPinNames.In1));
        Assert.NotNull(n1.FindPin(PlcPinNames.In2));
        Assert.NotNull(n1.FindPin(PlcPinNames.Out));
    }
}
