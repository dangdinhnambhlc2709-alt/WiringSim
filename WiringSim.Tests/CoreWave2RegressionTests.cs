using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using Xunit;

namespace WiringSim.Tests;

/// <summary>
/// Bộ Unit Test hồi quy Đợt 2 (TDD):
/// Chuẩn hóa DAG Graph, LadderGraphEditorService, LadderGraphMigration, PlcGraphCompiler,
/// luồng điều khiển JMP / CALL FB (cách ly Instance DB), SimaticMlImporter và PlcStructuredTextSerializer V2.
/// </summary>
public sealed class CoreWave2RegressionTests
{
    // =========================================================================
    // 1. LadderGraphEditorService.RemoveNode — cấm nối tắt RAIL -> BranchJunction & tự rút gọn Junction 1 đầu vào
    // =========================================================================

    [Fact]
    public void RemoveNode_OnParallelBranchFromRailToJunction_DoesNotShortCircuitRail_AndCollapsesJunction()
    {
        var prog = new PlcProgramModel { SchemaVersion = "2.0" };
        var net = new LadderNetwork { Title = "Parallel RemoveNode" };
        var graph = new LadderNetworkGraph();
        net.Graph = graph;
        prog.Networks.Add(net);

        var c1 = new LadderGraphNode { Id = "c1", Kind = LadderElementKind.ContactNO, Operand = "%I0.0", LayoutColumn = 0, LayoutRow = 0 };
        var c2 = new LadderGraphNode { Id = "c2", Kind = LadderElementKind.ContactNO, Operand = "%I0.1", LayoutColumn = 0, LayoutRow = 1 };
        var junc = new LadderGraphNode { Id = "j1", Kind = LadderElementKind.BranchJunction, LayoutColumn = 1, LayoutRow = 0 };
        var coil = new LadderGraphNode { Id = "q1", Kind = LadderElementKind.CoilOut, Operand = "%Q0.0", LayoutColumn = 2, LayoutRow = 0 };

        graph.Nodes.AddRange([c1, c2, junc, coil]);
        graph.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, c1.Id, PlcPinNames.In);
        graph.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, c2.Id, PlcPinNames.In);
        graph.AddConnection(c1.Id, PlcPinNames.Out, junc.Id, PlcPinNames.In);
        graph.AddConnection(c2.Id, PlcPinNames.Out, junc.Id, PlcPinNames.In);
        graph.AddConnection(junc.Id, PlcPinNames.Out, coil.Id, PlcPinNames.In);

        // Xóa tiếp điểm c1 trên nhánh song song 1
        Assert.True(LadderGraphEditorService.RemoveNode(net, c1.Id, bridgeSeries: true));

        // 1) Không được tồn tại dây nối tắt trực tiếp RAIL -> BranchJunction hoặc RAIL -> Coil
        Assert.DoesNotContain(graph.Connections, c =>
            c.FromNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase) &&
            (c.ToNodeId.Equals(junc.Id, StringComparison.OrdinalIgnoreCase) ||
             c.ToNodeId.Equals(coil.Id, StringComparison.OrdinalIgnoreCase)));

        // 2) BranchJunction chỉ còn 1 nhánh vào nên phải tự rút gọn sạch sẽ (xóa j1, nối thẳng c2 -> q1)
        Assert.Null(graph.FindNode(junc.Id));
        Assert.Contains(graph.Connections, c =>
            c.FromNodeId == c2.Id && c.FromPin == PlcPinNames.Out &&
            c.ToNodeId == coil.Id && c.ToPin == PlcPinNames.In);

        // 3) Kiểm chứng mô phỏng: %I0.1 = false => %Q0.0 PHẢI = false (không bị nối tắt nguồn)
        var rt = new PlcRuntimeEngine();
        rt.Di[1] = false;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.False(rt.ReadBit("%Q0.0"));

        rt.Di[1] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.True(rt.ReadBit("%Q0.0"));
    }

    // =========================================================================
    // 2. LadderGraphEditorService.CloseOpenBranchAfterOutputPin — nguyên tử khi phát hiện chu trình
    // =========================================================================

    [Fact]
    public void CloseOpenBranchAfterOutputPin_WhenCreatesCycle_ThrowsAndLeavesGraphUntouched()
    {
        var net = new LadderNetwork { Title = "Atomic Cycle Guard" };
        var graph = new LadderNetworkGraph();
        net.Graph = graph;

        var nA = new LadderGraphNode { Id = "A", Kind = LadderElementKind.ContactNO, Operand = "%I0.0", LayoutColumn = 0, LayoutRow = 0 };
        var nB = new LadderGraphNode { Id = "B", Kind = LadderElementKind.ContactNO, Operand = "%I0.1", LayoutColumn = 1, LayoutRow = 0 };
        var nC = new LadderGraphNode { Id = "C", Kind = LadderElementKind.ContactNO, Operand = "%I0.2", LayoutColumn = 2, LayoutRow = 0 };
        var nQ = new LadderGraphNode { Id = "Q", Kind = LadderElementKind.CoilOut, Operand = "%Q0.0", LayoutColumn = 3, LayoutRow = 0 };

        graph.Nodes.AddRange([nA, nB, nC, nQ]);
        graph.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, nA.Id, PlcPinNames.In);
        graph.AddConnection(nA.Id, PlcPinNames.Out, nB.Id, PlcPinNames.In);
        graph.AddConnection(nB.Id, PlcPinNames.Out, nC.Id, PlcPinNames.In);
        graph.AddConnection(nC.Id, PlcPinNames.Out, nQ.Id, PlcPinNames.In);

        var origNodeIds = graph.Nodes.Select(n => n.Id).ToList();
        var origEdges = graph.Connections.Select(c => $"{c.FromNodeId}:{c.FromPin}->{c.ToNodeId}:{c.ToPin}").ToList();

        // Đóng nhánh từ C.OUT quay ngược về sau A.OUT sẽ tạo chu trình (Junction -> B -> C -> Junction)
        Assert.Throws<InvalidOperationException>(() =>
            LadderGraphEditorService.CloseOpenBranchAfterOutputPin(net, nC.Id, PlcPinNames.Out, nA.Id, PlcPinNames.Out));

        // Đồ thị phải giữ nguyên 100% số nút và số dây nối ban đầu, không sót BranchJunction rác
        Assert.Equal(origNodeIds, graph.Nodes.Select(n => n.Id).ToList());
        Assert.Equal(origEdges, graph.Connections.Select(c => $"{c.FromNodeId}:{c.FromPin}->{c.ToNodeId}:{c.ToPin}").ToList());
    }

    // =========================================================================
    // 3. LadderGraphEditorService.SwitchContactKind — tự động cấp phát bit %M riêng, tránh System/Clock
    // =========================================================================

    [Fact]
    public void SwitchContactKind_ToEdgePositive_AllocatesUniqueFreeMemoryBits_AvoidingSysClkAndUsedTags()
    {
        var prog = new PlcProgramModel
        {
            SchemaVersion = "2.0",
            EnableSystemMemory = true,
            SystemMemoryByte = 10,
            EnableClockMemory = true,
            ClockMemoryByte = 11
        };
        prog.Tags.Add(new PlcTagEntry { Name = "OccupiedEdge", Address = "%M12.0", DataType = "Bool" });

        var net = new LadderNetwork { Title = "Edge Switch" };
        var graph = new LadderNetworkGraph();
        net.Graph = graph;
        prog.Networks.Add(net);

        var c1 = new LadderGraphNode { Id = "c1", Kind = LadderElementKind.ContactNO, Operand = "%I0.0" };
        var c2 = new LadderGraphNode { Id = "c2", Kind = LadderElementKind.ContactNO, Operand = "%I0.1" };
        graph.Nodes.AddRange([c1, c2]);

        Assert.True(LadderGraphEditorService.SwitchContactKind(c1, LadderElementKind.EdgePositive, prog));
        Assert.True(LadderGraphEditorService.SwitchContactKind(c2, LadderElementKind.EdgePositive, prog));

        string m1 = c1.GetPinExpression(PlcPinNames.MBit);
        string m2 = c2.GetPinExpression(PlcPinNames.MBit);

        Assert.False(string.IsNullOrWhiteSpace(m1));
        Assert.False(string.IsNullOrWhiteSpace(m2));
        Assert.NotEqual(m1, m2, StringComparer.OrdinalIgnoreCase);
        Assert.NotEqual("%M12.0", m1, StringComparer.OrdinalIgnoreCase);
        Assert.NotEqual("%M12.0", m2, StringComparer.OrdinalIgnoreCase);

        // Không được nằm trong byte System Memory (MB10) hoặc Clock Memory (MB11)
        Assert.DoesNotContain("%M10.", m1, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("%M11.", m1, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("%M10.", m2, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("%M11.", m2, StringComparison.OrdinalIgnoreCase);
    }

    // =========================================================================
    // 4. PlcGraphCompiler & LadderGraphMigration & TryTopologicalSort
    // =========================================================================

    [Fact]
    public void GraphCompiler_AllowsPTrigAfterTonQ_AndAfterRsQ()
    {
        var prog = new PlcProgramModel { SchemaVersion = "2.0" };

        // Network 1: RAIL -> TON(%DB1).Q -> P_TRIG(%M20.0) -> %Q0.0 (không có tiếp điểm phía trước TON)
        var nw1 = new LadderNetwork { Title = "TON.Q -> P_TRIG" };
        var g1 = new LadderNetworkGraph();
        var ton = new LadderGraphNode { Id = "t1", Kind = LadderElementKind.TimerTON, Operand = "%DB1" };
        ton.SetPin(PlcPinNames.Pt, "T#1s");
        var pt1 = new LadderGraphNode { Id = "p1", Kind = LadderElementKind.PTrig, Operand = "%M20.0" };
        var q1 = new LadderGraphNode { Id = "q1", Kind = LadderElementKind.CoilOut, Operand = "%Q0.0" };
        g1.Nodes.AddRange([ton, pt1, q1]);
        g1.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, ton.Id, PlcPinNames.In);
        g1.AddConnection(ton.Id, PlcPinNames.Q, pt1.Id, PlcPinNames.In);
        g1.AddConnection(pt1.Id, PlcPinNames.Out, q1.Id, PlcPinNames.In);
        nw1.Graph = g1;
        prog.Networks.Add(nw1);

        // Network 2: RS(%M21.0, R=%I0.2, S1=%I0.1).Q -> P_TRIG(%M20.1) -> %Q0.1 (RS nối trực tiếp toán hạng chân)
        var nw2 = new LadderNetwork { Title = "RS.Q -> P_TRIG" };
        var g2 = new LadderNetworkGraph();
        var rs = new LadderGraphNode { Id = "rs1", Kind = LadderElementKind.FlipFlopRS, Operand = "%M21.0" };
        rs.SetPin(PlcPinNames.R, "%I0.2");
        rs.SetPin(PlcPinNames.S1, "%I0.1");
        var pt2 = new LadderGraphNode { Id = "p2", Kind = LadderElementKind.PTrig, Operand = "%M20.1" };
        var q2 = new LadderGraphNode { Id = "q2", Kind = LadderElementKind.CoilOut, Operand = "%Q0.1" };
        g2.Nodes.AddRange([rs, pt2, q2]);
        g2.AddConnection(rs.Id, PlcPinNames.Q, pt2.Id, PlcPinNames.In);
        g2.AddConnection(pt2.Id, PlcPinNames.Out, q2.Id, PlcPinNames.In);
        nw2.Graph = g2;
        prog.Networks.Add(nw2);

        var compile = PlcProgramCompiler.Compile(prog);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics.Select(d => d.Message)));
    }

    [Fact]
    public void Migration_TerminalParallelBlockWithSetBfAndResetBf_DoesNotCreateTrailingJunction_AndCompilesCleanly()
    {
        var prog = new PlcProgramModel { SchemaVersion = "1.0" };
        var nw = new LadderNetwork { Title = "Terminal SET_BF Parallel" };
        nw.MainBranch.Nodes.Add(new LadderNode { Kind = LadderElementKind.ContactNO, Address = "%I0.0" });
        nw.MainBranch.Nodes.Add(new LadderNode
        {
            Kind = LadderElementKind.ParallelBlock,
            Branches =
            [
                new LadderBranch
                {
                    Nodes = [new LadderNode { Kind = LadderElementKind.SetBitField, Address = "%M30.0", Param1 = "4" }]
                },
                new LadderBranch
                {
                    Nodes = [new LadderNode { Kind = LadderElementKind.ResetBitField, Address = "%M31.0", Param1 = "4" }]
                }
            ]
        });
        prog.Networks.Add(nw);

        var migrated = nw.ResolveEffectiveGraph();
        // Không được sinh BranchJunction thừa ở đuôi sau SET_BF / RESET_BF
        Assert.DoesNotContain(migrated.Nodes, n => n.Kind == LadderElementKind.BranchJunction);

        var compile = PlcProgramCompiler.Compile(prog);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics.Select(d => d.Message)));
    }

    [Fact]
    public void GraphTopologyAndCompiler_RejectDuplicateOrEmptyIds_PruneCycleNodeIds_AndWarnDoubleCoil()
    {
        // 4A. Trùng Id
        var dupProg = new PlcProgramModel { SchemaVersion = "2.0" };
        var dupNet = new LadderNetwork { Title = "Dup Id" };
        var dupGraph = new LadderNetworkGraph();
        dupGraph.Nodes.Add(new LadderGraphNode { Id = "same", Kind = LadderElementKind.ContactNO, Operand = "%I0.0" });
        dupGraph.Nodes.Add(new LadderGraphNode { Id = "same", Kind = LadderElementKind.CoilOut, Operand = "%Q0.0" });
        dupGraph.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, "same", PlcPinNames.In);
        dupNet.Graph = dupGraph;
        dupProg.Networks.Add(dupNet);

        Assert.False(dupGraph.TryTopologicalSort(out _, out _));
        var dupCompile = PlcProgramCompiler.Compile(dupProg);
        Assert.False(dupCompile.Success);

        // 4B. Id rỗng
        var emptyIdProg = new PlcProgramModel { SchemaVersion = "2.0" };
        var emptyIdNet = new LadderNetwork { Title = "Empty Id" };
        var emptyIdGraph = new LadderNetworkGraph();
        emptyIdGraph.Nodes.Add(new LadderGraphNode { Id = "   ", Kind = LadderElementKind.CoilOut, Operand = "%Q0.0" });
        emptyIdNet.Graph = emptyIdGraph;
        emptyIdProg.Networks.Add(emptyIdNet);

        Assert.False(emptyIdGraph.TryTopologicalSort(out _, out _));
        var emptyIdCompile = PlcProgramCompiler.Compile(emptyIdProg);
        Assert.False(emptyIdCompile.Success);

        // 4C. Chu trình A <-> B nối tiếp ra C: cycleNodeIds chỉ được chứa A và B, KHÔNG chứa C
        var cycGraph = new LadderNetworkGraph();
        cycGraph.Nodes.AddRange([
            new LadderGraphNode { Id = "A", Kind = LadderElementKind.ContactNO, Operand = "%I0.0" },
            new LadderGraphNode { Id = "B", Kind = LadderElementKind.ContactNO, Operand = "%I0.1" },
            new LadderGraphNode { Id = "C", Kind = LadderElementKind.CoilOut, Operand = "%Q0.0" }
        ]);
        cycGraph.AddConnection("A", PlcPinNames.Out, "B", PlcPinNames.In);
        cycGraph.AddConnection("B", PlcPinNames.Out, "A", PlcPinNames.In);
        cycGraph.AddConnection("B", PlcPinNames.Out, "C", PlcPinNames.In);

        Assert.False(cycGraph.TryTopologicalSort(out _, out var cycleIds));
        Assert.Contains("A", cycleIds);
        Assert.Contains("B", cycleIds);
        Assert.DoesNotContain("C", cycleIds);

        // 4D. Trùng cuộn hút (Double-Coil) trên %Q0.0 -> Compiler thành công nhưng phát Warning (IsError = false)
        var dcProg = new PlcProgramModel { SchemaVersion = "2.0" };
        for (int i = 0; i < 2; i++)
        {
            var net = new LadderNetwork { Title = $"DC {i + 1}" };
            var g = new LadderNetworkGraph();
            var c = new LadderGraphNode { Id = $"c{i}", Kind = LadderElementKind.ContactNO, Operand = $"%I0.{i}" };
            var q = new LadderGraphNode { Id = $"q{i}", Kind = LadderElementKind.CoilOut, Operand = "%Q0.0" };
            g.Nodes.AddRange([c, q]);
            g.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, c.Id, PlcPinNames.In);
            g.AddConnection(c.Id, PlcPinNames.Out, q.Id, PlcPinNames.In);
            net.Graph = g;
            dcProg.Networks.Add(net);
        }

        var dcCompile = PlcProgramCompiler.Compile(dcProg);
        Assert.True(dcCompile.Success, string.Join(" | ", dcCompile.Diagnostics.Select(d => d.Message)));
        Assert.Contains(dcCompile.Diagnostics, d => !d.IsError && d.Message.Contains("%Q0.0", StringComparison.OrdinalIgnoreCase));
    }

    // =========================================================================
    // 5. Luồng điều khiển JMP (hoàn tất nhánh song song cùng Network) & CALL FB (cách ly Instance DB)
    // =========================================================================

    [Fact]
    public void Runtime_JmpFinishesParallelBranchInSameNetwork_AndMissingLabelStopsCpu()
    {
        var prog = new PlcProgramModel { SchemaVersion = "2.0" };

        // NW1: Nhánh 1 (đặt trước) gọi JMP "LBL_END", Nhánh 2 (song song cùng NW1) bật %Q0.1
        var nw1 = new LadderNetwork { Title = "NW1 Parallel JMP" };
        var g1 = new LadderNetworkGraph();
        var cJmp = new LadderGraphNode { Id = "cJmp", Kind = LadderElementKind.ContactNO, Operand = "%I0.0", LayoutRow = 0, LayoutColumn = 0 };
        var jmp = new LadderGraphNode { Id = "jmp1", Kind = LadderElementKind.Jump, Operand = "LBL_END", LayoutRow = 0, LayoutColumn = 1 };
        var cSib = new LadderGraphNode { Id = "cSib", Kind = LadderElementKind.ContactNO, Operand = "%I0.0", LayoutRow = 1, LayoutColumn = 0 };
        var qSib = new LadderGraphNode { Id = "qSib", Kind = LadderElementKind.CoilOut, Operand = "%Q0.1", LayoutRow = 1, LayoutColumn = 1 };
        g1.Nodes.AddRange([cJmp, jmp, cSib, qSib]);
        g1.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, cJmp.Id, PlcPinNames.In);
        g1.AddConnection(cJmp.Id, PlcPinNames.Out, jmp.Id, PlcPinNames.In);
        g1.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, cSib.Id, PlcPinNames.In);
        g1.AddConnection(cSib.Id, PlcPinNames.Out, qSib.Id, PlcPinNames.In);
        nw1.Graph = g1;
        prog.Networks.Add(nw1);

        // NW2: Bị bỏ qua khi JMP thực thi
        var nw2 = new LadderNetwork { Title = "NW2 Skipped" };
        var g2 = new LadderNetworkGraph();
        var qSkip = new LadderGraphNode { Id = "qSkip", Kind = LadderElementKind.CoilOut, Operand = "%Q0.2" };
        g2.Nodes.Add(qSkip);
        g2.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, qSkip.Id, PlcPinNames.In);
        nw2.Graph = g2;
        prog.Networks.Add(nw2);

        // NW3: LBL_END -> %Q0.3
        var nw3 = new LadderNetwork { Title = "NW3 Target" };
        var g3 = new LadderNetworkGraph();
        var lbl = new LadderGraphNode { Id = "lbl", Kind = LadderElementKind.Label, Operand = "LBL_END" };
        var qEnd = new LadderGraphNode { Id = "qEnd", Kind = LadderElementKind.CoilOut, Operand = "%Q0.3" };
        g3.Nodes.AddRange([lbl, qEnd]);
        g3.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, lbl.Id, PlcPinNames.In);
        g3.AddConnection(lbl.Id, PlcPinNames.Out, qEnd.Id, PlcPinNames.In);
        nw3.Graph = g3;
        prog.Networks.Add(nw3);

        var rt = new PlcRuntimeEngine();
        rt.Di[0] = true;
        rt.ExecuteScanCycle(prog, 0.05);

        Assert.False(rt.CpuStopRequested);
        Assert.True(rt.ReadBit("%Q0.1"));  // Nhánh song song trong NW1 phải hoàn tất
        Assert.False(rt.ReadBit("%Q0.2")); // NW2 bị nhảy qua
        Assert.True(rt.ReadBit("%Q0.3"));  // NW3 đích nhảy được thực thi

        // Nhảy tới nhãn không tồn tại ở runtime -> báo lỗi và dừng CPU
        jmp.Operand = "LBL_NOT_FOUND";
        var rt2 = new PlcRuntimeEngine();
        rt2.Di[0] = true;
        rt2.ExecuteScanCycle(prog, 0.05);
        Assert.True(rt2.CpuStopRequested);
        Assert.Equal(0x8090, rt2.LastErrorCode);
    }

    [Fact]
    public void Runtime_CallFbWithDistinctInstanceDbs_IsolatesTimerAndCounterState()
    {
        var prog = new PlcProgramModel { SchemaVersion = "2.0" };

        // FB1 chứa 1 TON (%DB1, PT=T#1s) chạy theo %M20.0 -> xuất %M20.1
        // và 1 CTU (%DB2, PV=2) đếm theo %M20.0 -> xuất CV ra %MW22
        var fb1 = new PlcCodeBlock { Name = "FB1", Kind = PlcBlockKind.FB, Number = 1 };

        var fbNw1 = new LadderNetwork { Title = "FB1 TON" };
        var fg1 = new LadderNetworkGraph();
        var fbIn = new LadderGraphNode { Id = "fbIn", Kind = LadderElementKind.ContactNO, Operand = "%M20.0" };
        var fbTon = new LadderGraphNode { Id = "fbTon", Kind = LadderElementKind.TimerTON, Operand = "%DB1" };
        fbTon.SetPin(PlcPinNames.Pt, "T#1s");
        var fbOut = new LadderGraphNode { Id = "fbOut", Kind = LadderElementKind.CoilOut, Operand = "%M20.1" };
        fg1.Nodes.AddRange([fbIn, fbTon, fbOut]);
        fg1.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, fbIn.Id, PlcPinNames.In);
        fg1.AddConnection(fbIn.Id, PlcPinNames.Out, fbTon.Id, PlcPinNames.In);
        fg1.AddConnection(fbTon.Id, PlcPinNames.Q, fbOut.Id, PlcPinNames.In);
        fbNw1.Graph = fg1;
        fb1.Networks.Add(fbNw1);

        var fbNw2 = new LadderNetwork { Title = "FB1 CTU" };
        var fg2 = new LadderNetworkGraph();
        var fbCu = new LadderGraphNode { Id = "fbCu", Kind = LadderElementKind.ContactNO, Operand = "%M20.0" };
        var fbCtu = new LadderGraphNode { Id = "fbCtu", Kind = LadderElementKind.CounterCTU, Operand = "%DB2", DataType = "Int" };
        fbCtu.SetPin(PlcPinNames.Pv, "2");
        fbCtu.SetPin(PlcPinNames.Cv, "%MW22");
        fg2.Nodes.AddRange([fbCu, fbCtu]);
        fg2.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, fbCu.Id, PlcPinNames.In);
        fg2.AddConnection(fbCu.Id, PlcPinNames.Out, fbCtu.Id, PlcPinNames.Cu);
        fbNw2.Graph = fg2;
        fb1.Networks.Add(fbNw2);
        prog.AdditionalBlocks.Add(fb1);

        // OB1:
        // NW1: %I0.0 -> %M20.0
        // NW2: CALL FB1 (DB=%DB10)
        // NW3: %M20.1 -> %Q0.0 & MOVE %MW22 -> %MW30
        // NW4: %I0.1 -> %M20.0
        // NW5: CALL FB1 (DB=%DB11)
        // NW6: %M20.1 -> %Q0.1 & MOVE %MW22 -> %MW32
        void AddCopyBit(string src, string dst)
        {
            var nw = new LadderNetwork();
            var g = new LadderNetworkGraph();
            var c = new LadderGraphNode { Id = Guid.NewGuid().ToString("N")[..8], Kind = LadderElementKind.ContactNO, Operand = src };
            var q = new LadderGraphNode { Id = Guid.NewGuid().ToString("N")[..8], Kind = LadderElementKind.CoilOut, Operand = dst };
            g.Nodes.AddRange([c, q]);
            g.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, c.Id, PlcPinNames.In);
            g.AddConnection(c.Id, PlcPinNames.Out, q.Id, PlcPinNames.In);
            nw.Graph = g;
            prog.Networks.Add(nw);
        }

        void AddCallFb(string instDb)
        {
            var nw = new LadderNetwork();
            var g = new LadderNetworkGraph();
            var call = new LadderGraphNode { Id = Guid.NewGuid().ToString("N")[..8], Kind = LadderElementKind.CallBlock, Operand = "FB1" };
            call.SetPin(PlcPinNames.Db, instDb);
            g.Nodes.Add(call);
            g.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, call.Id, PlcPinNames.En);
            nw.Graph = g;
            prog.Networks.Add(nw);
        }

        void AddMoveWord(string src, string dst)
        {
            var nw = new LadderNetwork();
            var g = new LadderNetworkGraph();
            var mv = new LadderGraphNode { Id = Guid.NewGuid().ToString("N")[..8], Kind = LadderElementKind.Move, DataType = "Int" };
            mv.SetPin(PlcPinNames.In, src);
            mv.SetPin(PlcPinNames.Out1, dst);
            g.Nodes.Add(mv);
            g.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, mv.Id, PlcPinNames.En);
            nw.Graph = g;
            prog.Networks.Add(nw);
        }

        AddCopyBit("%I0.0", "%M20.0");
        AddCallFb("%DB10");
        AddCopyBit("%M20.1", "%Q0.0");
        AddMoveWord("%MW22", "%MW30");

        AddCopyBit("%I0.1", "%M20.0");
        AddCallFb("%DB11");
        AddCopyBit("%M20.1", "%Q0.1");
        AddMoveWord("%MW22", "%MW32");

        var rt = new PlcRuntimeEngine();
        // Kích %I0.0 = true (cho instance %DB10), giữ %I0.1 = false (cho instance %DB11)
        rt.Di[0] = true;
        rt.Di[1] = false;
        rt.ExecuteScanCycle(prog, 0.6);
        Assert.False(rt.ReadBit("%Q0.0"));
        Assert.False(rt.ReadBit("%Q0.1"));
        Assert.Equal(1, (int)rt.ReadNumber("%MW30")); // %DB10 đã đếm lên 1
        Assert.Equal(0, (int)rt.ReadNumber("%MW32")); // %DB11 vẫn là 0 (không bị ghi đè!)

        // Scan 2: thêm 0.6s nữa -> %DB10 đạt 1.2s >= 1.0s => %Q0.0 = true; %DB11 vẫn false & CV=0
        rt.ExecuteScanCycle(prog, 0.6);
        Assert.True(rt.ReadBit("%Q0.0"));
        Assert.False(rt.ReadBit("%Q0.1"));
        Assert.Equal(1, (int)rt.ReadNumber("%MW30"));
        Assert.Equal(0, (int)rt.ReadNumber("%MW32"));
    }

    // =========================================================================
    // 6. SimaticMlImporter — Negated pins, FC/FB Number, Call/CallInfo V15+, Warnings & No Duplicate DBs
    // =========================================================================

    [Fact]
    public void SimaticMlImporter_HandlesNegatedPins_BlockNumbers_CallInfoV15_Warnings_AndNoDuplicateDbTags()
    {
        const string xml = """
            <?xml version="1.0" encoding="utf-8"?>
            <Document>
              <SW.Blocks.OB ID="0">
                <AttributeList>
                  <Name>Main</Name>
                  <Number>1</Number>
                </AttributeList>
                <ObjectList>
                  <SW.Blocks.CompileUnit ID="1">
                    <AttributeList>
                      <ProgrammingLanguage>LAD</ProgrammingLanguage>
                      <NetworkSource>
                        <FlgNet xmlns="http://www.siemens.com/automation/Openness/SW/NetworkSource/FlgNet/v4">
                          <Parts>
                            <Access Scope="GlobalVariable" UId="10">
                              <Address Area="Input" Type="Bool" BitOffset="0" />
                            </Access>
                            <Access Scope="LiteralConstant" UId="11">
                              <Constant><ConstantValue>T#500ms</ConstantValue></Constant>
                            </Access>
                            <Access Scope="GlobalVariable" UId="12">
                              <Address Area="Output" Type="Bool" BitOffset="0" />
                            </Access>
                            <Access Scope="GlobalVariable" UId="13">
                              <Address Area="Input" Type="Bool" BitOffset="1" />
                            </Access>
                            <Access Scope="GlobalVariable" UId="14">
                              <Address Area="Output" Type="Bool" BitOffset="1" />
                            </Access>
                            <Part Name="Contact" UId="20" />
                            <Part Name="TON" UId="21">
                              <Negated Name="in" />
                              <Instance Scope="GlobalVariable">
                                <Component Name="T_NegIn_DB" />
                              </Instance>
                            </Part>
                            <Part Name="Coil" UId="22" />
                            <Part Name="UnsupportedCustomVendorOp" UId="23" />
                            <Call UId="24">
                              <CallInfo Name="TON" BlockType="FB">
                                <Instance Scope="GlobalVariable">
                                  <Component Name="T_V15_Call_DB" />
                                </Instance>
                              </CallInfo>
                            </Call>
                            <Part Name="Coil" UId="25" />
                          </Parts>
                          <Wires>
                            <Wire UId="30"><Powerrail /><NameCon UId="20" Name="in" /></Wire>
                            <Wire UId="31"><IdentCon UId="10" /><NameCon UId="20" Name="operand" /></Wire>
                            <Wire UId="32"><NameCon UId="20" Name="out" /><NameCon UId="21" Name="in" /></Wire>
                            <Wire UId="33"><IdentCon UId="11" /><NameCon UId="21" Name="pt" /></Wire>
                            <Wire UId="34"><NameCon UId="21" Name="q" /><NameCon UId="22" Name="in" /></Wire>
                            <Wire UId="35"><IdentCon UId="12" /><NameCon UId="22" Name="operand" /></Wire>
                            <Wire UId="36"><IdentCon UId="13" /><NameCon UId="24" Name="in" /></Wire>
                            <Wire UId="37"><IdentCon UId="11" /><NameCon UId="24" Name="pt" /></Wire>
                            <Wire UId="38"><NameCon UId="24" Name="q" /><NameCon UId="25" Name="in" /></Wire>
                            <Wire UId="39"><IdentCon UId="14" /><NameCon UId="25" Name="operand" /></Wire>
                          </Wires>
                        </FlgNet>
                      </NetworkSource>
                    </AttributeList>
                  </SW.Blocks.CompileUnit>
                </ObjectList>
              </SW.Blocks.OB>
              <SW.Blocks.FC ID="2">
                <AttributeList>
                  <Name>MotorCalc</Name>
                  <Number>2</Number>
                </AttributeList>
                <ObjectList />
              </SW.Blocks.FC>
              <SW.Blocks.FB ID="3">
                <AttributeList>
                  <Name>ConveyorCtrl</Name>
                  <Number>3</Number>
                </AttributeList>
                <ObjectList />
              </SW.Blocks.FB>
            </Document>
            """;

        var res = SimaticMlImporter.ImportSimaticXmlString(xml);
        Assert.True(res.Success, res.ErrorMessage);

        // 1) MainBranch phải rỗng sạch sẽ (chỉ dựng Graph v2.0 làm nguồn chính)
        var nw1 = res.Program.Networks[0];
        Assert.Empty(nw1.MainBranch.Nodes);
        Assert.NotNull(nw1.Graph);

        // 2) Part không hỗ trợ phải ghi cảnh báo trong result.Warnings
        Assert.Contains(res.Warnings, w => w.Contains("UnsupportedCustomVendorOp", StringComparison.OrdinalIgnoreCase));

        // 3) FC2 và FB3 giữ đúng thuộc tính Number = 2 và Number = 3
        var fc2 = res.Program.AdditionalBlocks.FirstOrDefault(b => b.Kind == PlcBlockKind.FC);
        var fb3 = res.Program.AdditionalBlocks.FirstOrDefault(b => b.Kind == PlcBlockKind.FB);
        Assert.NotNull(fc2);
        Assert.NotNull(fb3);
        Assert.Equal(2, fc2!.Number);
        Assert.Equal(3, fb3!.Number);

        // 4) <Negated Name="in"/> trên TON phải set Negated=true ở chân IN và chạy đúng logic đảo
        var tonNeg = nw1.Graph!.Nodes.FirstOrDefault(n => n.Kind == LadderElementKind.TimerTON && n.SymbolName == "T_NegIn_DB");
        Assert.NotNull(tonNeg);
        Assert.True(tonNeg!.GetPinBinding(PlcPinNames.In)?.Negated == true);

        // 5) Thẻ <Call><CallInfo Name="TON"> V15+ được nhập thành TimerTON với IdentCon gắn thẳng chân IN và không tạo DB trùng
        var tonV15 = nw1.Graph.Nodes.FirstOrDefault(n => n.Kind == LadderElementKind.TimerTON && n.SymbolName == "T_V15_Call_DB");
        Assert.NotNull(tonV15);
        Assert.Equal("%I0.1", tonV15!.GetPinExpression(PlcPinNames.In));
        Assert.Equal(1, res.Program.Tags.Count(t => t.Name.Equals("T_NegIn_DB", StringComparison.OrdinalIgnoreCase)));
        Assert.Equal(1, res.Program.Tags.Count(t => t.Name.Equals("T_V15_Call_DB", StringComparison.OrdinalIgnoreCase)));

        // 6) Chạy mô phỏng kiểm chứng cả TON đảo chân IN (%I0.0=false -> IN thực = true -> sau 0.6s %Q0.0=true)
        //    và TON từ <CallInfo> (%I0.1=true -> sau 0.6s %Q0.1=true)
        var rt = new PlcRuntimeEngine();
        rt.Di[0] = false; // đảo thành true cho T_NegIn_DB
        rt.Di[1] = true;  // IdentCon trực tiếp cho T_V15_Call_DB
        rt.ExecuteScanCycle(res.Program, 0.6);
        Assert.True(rt.ReadBit("%Q0.0"));
        Assert.True(rt.ReadBit("%Q0.1"));
    }

    // =========================================================================
    // 7. PlcStructuredTextSerializer — Export/Import V2 cho chương trình chỉ có Graph
    // =========================================================================

    [Fact]
    public void StructuredTextSerializer_V2RoundTrip_PreservesGraphOnlyNetworkWithSecondaryPinsAndSimulatesIdentically()
    {
        var prog = new PlcProgramModel { SchemaVersion = "2.0" };
        prog.Tags.Add(new PlcTagEntry { Name = "BTN_SET", Address = "%I0.0", DataType = "Bool" });
        prog.Tags.Add(new PlcTagEntry { Name = "BTN_RST", Address = "%I0.1", DataType = "Bool" });

        var nw = new LadderNetwork { Title = "RS + CTU Graph V2", Comment = "Multi-pin graph network" };
        var g = new LadderNetworkGraph();

        var cSet = new LadderGraphNode { Id = "cSet", Kind = LadderElementKind.ContactNO, Operand = "%I0.0", LayoutRow = 0, LayoutColumn = 0 };
        var cRst = new LadderGraphNode { Id = "cRst", Kind = LadderElementKind.ContactNO, Operand = "%I0.1", LayoutRow = 1, LayoutColumn = 0 };
        var rs = new LadderGraphNode { Id = "rs1", Kind = LadderElementKind.FlipFlopRS, Operand = "%M40.0", LayoutRow = 0, LayoutColumn = 1 };
        var ctu = new LadderGraphNode { Id = "ctu1", Kind = LadderElementKind.CounterCTU, Operand = "%DB5", DataType = "Int", LayoutRow = 0, LayoutColumn = 2 };
        ctu.SetPin(PlcPinNames.Pv, "2");
        ctu.SetPin(PlcPinNames.Cv, "%MW42");
        ctu.SetPin(PlcPinNames.R, "%I0.2", negated: false);
        var qOut = new LadderGraphNode { Id = "qOut", Kind = LadderElementKind.CoilOut, Operand = "%Q0.0", LayoutRow = 0, LayoutColumn = 3 };

        g.Nodes.AddRange([cSet, cRst, rs, ctu, qOut]);
        g.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, cSet.Id, PlcPinNames.In);
        g.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, cRst.Id, PlcPinNames.In);
        g.AddConnection(cSet.Id, PlcPinNames.Out, rs.Id, PlcPinNames.S1);
        g.AddConnection(cRst.Id, PlcPinNames.Out, rs.Id, PlcPinNames.R);
        g.AddConnection(rs.Id, PlcPinNames.Q, ctu.Id, PlcPinNames.Cu);
        g.AddConnection(ctu.Id, PlcPinNames.Q, qOut.Id, PlcPinNames.In);

        nw.Graph = g;
        prog.Networks.Add(nw);

        string exported = PlcStructuredTextSerializer.ExportToText(prog);
        Assert.Contains("PLC_PROGRAM_TEXT V2", exported);

        Assert.True(PlcStructuredTextSerializer.TryImportFromText(exported, out var imported, out string err), err);
        Assert.NotNull(imported);
        Assert.Single(imported!.Networks);
        Assert.NotNull(imported.Networks[0].Graph);
        Assert.Equal(g.Nodes.Count, imported.Networks[0].Graph!.Nodes.Count);
        Assert.Equal(g.Connections.Count, imported.Networks[0].Graph!.Connections.Count);

        // Chạy mô phỏng đối chiếu giữa bản gốc và bản import lại
        var rtOrig = new PlcRuntimeEngine();
        var rtImp = new PlcRuntimeEngine();

        void StepBoth(bool i0, bool i1, bool i2)
        {
            rtOrig.Di[0] = i0; rtOrig.Di[1] = i1; rtOrig.Di[2] = i2;
            rtImp.Di[0] = i0; rtImp.Di[1] = i1; rtImp.Di[2] = i2;
            rtOrig.ExecuteScanCycle(prog, 0.05);
            rtImp.ExecuteScanCycle(imported, 0.05);
            Assert.Equal(rtOrig.ReadBit("%M40.0"), rtImp.ReadBit("%M40.0"));
            Assert.Equal((int)rtOrig.ReadNumber("%MW42"), (int)rtImp.ReadNumber("%MW42"));
            Assert.Equal(rtOrig.ReadBit("%Q0.0"), rtImp.ReadBit("%Q0.0"));
        }

        StepBoth(true, false, false);  // RS=1 -> CTU CV=1, Q=0
        Assert.Equal(1, (int)rtImp.ReadNumber("%MW42"));
        Assert.False(rtImp.ReadBit("%Q0.0"));

        StepBoth(false, true, false);  // RS=0
        StepBoth(true, false, false);  // RS=1 -> CTU CV=2, Q=1
        Assert.Equal(2, (int)rtImp.ReadNumber("%MW42"));
        Assert.True(rtImp.ReadBit("%Q0.0"));

        StepBoth(false, false, true);  // CTU R=1 -> CV=0, Q=0
        Assert.Equal(0, (int)rtImp.ReadNumber("%MW42"));
        Assert.False(rtImp.ReadBit("%Q0.0"));
    }
}
