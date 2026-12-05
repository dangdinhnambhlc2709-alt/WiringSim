using WiringSim.Models;
using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using Xunit;

namespace WiringSim.Tests;

public class PlcBranchAndLayoutTests
{
    [Fact]
    public void OpenBranchStub_MetadataPinsAndCompiler_BehavePerWave1Spec()
    {
        // 1. Nằm cuối enum, không làm lệch giá trị số của phần tử cũ
        Assert.Equal(212, (int)LadderElementKind.ModbusTcpClient);
        Assert.True((int)LadderElementKind.OpenBranchStub > (int)LadderElementKind.ModbusTcpClient);

        // 2. Metadata trong PlcInstructionCatalog: có trong Get(), KHÔNG có trong All (cây thư viện lệnh)
        var meta = PlcInstructionCatalog.Get(LadderElementKind.OpenBranchStub);
        Assert.NotNull(meta);
        Assert.Equal("»", meta!.Symbol);
        Assert.Equal("Open Branch", meta.BoxHeader);
        Assert.True(meta.IsInlineGlyph);
        Assert.False(meta.IsOutputOrAction);
        Assert.False(PlcInstructionCatalog.SupportsDataTypeSelector(LadderElementKind.OpenBranchStub));
        Assert.DoesNotContain(PlcInstructionCatalog.All, m => m.Kind == LadderElementKind.OpenBranchStub);

        // 3. Pin Schema: 2 chân BooleanFlow (IN, OUT), AllowBranchWiring = true, RequiresInstanceDb = false
        var pins = PlcPinSchema.GetPins(LadderElementKind.OpenBranchStub);
        Assert.Equal(2, pins.Count);
        Assert.Equal(PlcPinNames.In, PlcPinSchema.GetPrimaryFlowInputPin(LadderElementKind.OpenBranchStub));
        Assert.Equal(PlcPinNames.Out, PlcPinSchema.GetPrimaryFlowOutputPin(LadderElementKind.OpenBranchStub));
        Assert.All(pins, p =>
        {
            Assert.Equal(PlcPinCategory.BooleanFlow, p.Category);
            Assert.True(p.AllowBranchWiring);
        });
        Assert.False(PlcPinSchema.RequiresInstanceDb(LadderElementKind.OpenBranchStub));

        // 4. Compiler bỏ qua OpenBranchStub & cạnh vào IN khi Network có logic hợp lệ (không sinh lỗi dangling)
        var progValid = new PlcProgramModel();
        var nwValid = new LadderNetwork { Title = "ValidWithStub" };
        progValid.Networks.Add(nwValid);
        var c1 = LadderGraphEditorService.AddSeriesNode(nwValid, progValid, LadderElementKind.ContactNO);
        c1.Operand = "%I0.0";
        var q1 = LadderGraphEditorService.AddSeriesNode(nwValid, progValid, LadderElementKind.CoilOut, c1.Id);
        q1.Operand = "%Q0.0";
        LadderGraphEditorService.OpenEmptyBranchAfterPin(nwValid, c1.Id, PlcPinNames.Out);

        var resValid = PlcProgramCompiler.Compile(progValid);
        Assert.True(resValid.Success, string.Join(" | ", resValid.Diagnostics.Select(d => d.Message)));

        // 5. Nếu Network CHỈ có nhánh rỗng -> vẫn báo lỗi nhánh hở không có ngõ ra bình thường
        var progOnlyStub = new PlcProgramModel();
        var nwOnlyStub = new LadderNetwork { Title = "OnlyStub" };
        progOnlyStub.Networks.Add(nwOnlyStub);
        LadderGraphEditorService.OpenEmptyBranchAfterPin(nwOnlyStub, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out);

        var resOnlyStub = PlcProgramCompiler.Compile(progOnlyStub);
        Assert.False(resOnlyStub.Success);
    }

    [Fact]
    public void OpenEmptyBranch_AndInsertRowBelow_ShiftsLowerBranchesAndSetsCoordinates()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork();
        prog.Networks.Add(nw);

        var cCu = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        cCu.Operand = "%I0.0";
        var ctu = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CounterCTU, cCu.Id);
        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, ctu.Id, PlcPinNames.Q);
        q.Operand = "%Q0.0";

        // Nhánh Reset ở hàng dưới (Row 1) nối vào CTU.R
        var cReset = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cReset.Operand = "%I0.2";
        LadderGraphEditorService.AttachBranchToPin(nw, ctu.Id, PlcPinNames.R, [cReset]);
        Assert.Equal(0, cCu.LayoutRow);
        Assert.Equal(1, cReset.LayoutRow);

        // Mở nhánh rỗng từ nguồn cấp của cCu (Row 0) -> phải đẩy cReset xuống Row 2 và đặt stub ở Row 1
        var stub1 = LadderGraphEditorService.OpenEmptyBranchFromSourceOf(nw, cCu.Id, null);
        Assert.Equal(LadderElementKind.OpenBranchStub, stub1.Kind);
        Assert.Equal(1, stub1.LayoutRow);
        Assert.Equal(0, stub1.LayoutColumn);
        Assert.Equal(2, cReset.LayoutRow);

        // Mở nhánh rỗng trực tiếp sau chân ra của cCu -> gọi InsertRowBelow(0) đẩy stub1 (1->2) và cReset (2->3)
        var stub2 = LadderGraphEditorService.OpenEmptyBranchAfterPin(nw, cCu.Id, PlcPinNames.Out);
        Assert.Equal(1, stub2.LayoutRow);
        Assert.Equal(cCu.LayoutColumn + 1, stub2.LayoutColumn);
        Assert.Equal(2, stub1.LayoutRow);
        Assert.Equal(3, cReset.LayoutRow);

        // Mở nhánh rỗng trực tiếp từ RAIL -> đặt ở đáy (maxRow + 1 = 4, Column = 0)
        var stubRail = LadderGraphEditorService.OpenEmptyBranchAfterPin(nw, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out);
        Assert.Equal(4, stubRail.LayoutRow);
        Assert.Equal(0, stubRail.LayoutColumn);
    }

    [Fact]
    public void InsertNodeBeforeStub_AndRemoveEmptyStub_MaintainTailStubAndStructureVersion()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork();
        prog.Networks.Add(nw);

        var c1 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        c1.Operand = "%I0.0";
        var stub = LadderGraphEditorService.OpenEmptyBranchAfterPin(nw, c1.Id, PlcPinNames.Out);
        int origCol = stub.LayoutColumn;
        int origRow = stub.LayoutRow;

        var k1 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        k1.Operand = "%I0.1";
        LadderGraphEditorService.InsertNodeBeforeStub(nw, stub.Id, k1);

        var g = nw.ResolveEffectiveGraph();
        Assert.Equal(origCol, k1.LayoutColumn);
        Assert.Equal(origRow, k1.LayoutRow);
        Assert.Equal(origCol + 1, stub.LayoutColumn);
        Assert.Equal(origRow, stub.LayoutRow);
        Assert.True(g.HasConnection(c1.Id, PlcPinNames.Out, k1.Id, PlcPinNames.In));
        Assert.True(g.HasConnection(k1.Id, PlcPinNames.Out, stub.Id, PlcPinNames.In));
        Assert.False(g.HasConnection(c1.Id, PlcPinNames.Out, stub.Id, PlcPinNames.In));

        // Chèn thêm phần tử thứ 2 trước cùng stub -> stub vẫn ở cuối nhánh hở
        var k2 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNC);
        k2.Operand = "%I0.2";
        LadderGraphEditorService.InsertNodeBeforeStub(nw, stub.Id, k2);
        Assert.Equal(origCol + 1, k2.LayoutColumn);
        Assert.Equal(origCol + 2, stub.LayoutColumn);
        Assert.True(g.HasConnection(k1.Id, PlcPinNames.Out, k2.Id, PlcPinNames.In));
        Assert.True(g.HasConnection(k2.Id, PlcPinNames.Out, stub.Id, PlcPinNames.In));

        // Xóa nhánh rỗng -> xóa stub & cạnh vào, tăng StructureVersion
        int verBefore = g.StructureVersion;
        Assert.True(LadderGraphEditorService.RemoveEmptyStub(nw, stub.Id));
        Assert.Null(g.FindNode(stub.Id));
        Assert.DoesNotContain(g.Connections, c => c.ToNodeId == stub.Id || c.FromNodeId == stub.Id);
        Assert.True(g.StructureVersion > verBefore);
        Assert.False(LadderGraphEditorService.RemoveEmptyStub(nw, stub.Id));
    }

    [Fact]
    public void CloseEmptyBranch_OntoInputPin_AndAfterOutputPin_SucceedsAndCompilesCleanly()
    {
        // Trường hợp A: Đóng stub vào chân vào (InputPin)
        var progA = new PlcProgramModel();
        var nwA = new LadderNetwork();
        progA.Networks.Add(nwA);
        var a1 = LadderGraphEditorService.AddSeriesNode(nwA, progA, LadderElementKind.ContactNO);
        a1.Operand = "%I0.0";
        var qA = LadderGraphEditorService.AddSeriesNode(nwA, progA, LadderElementKind.CoilOut, a1.Id);
        qA.Operand = "%Q0.0";

        var stubA = LadderGraphEditorService.OpenEmptyBranchFromSourceOf(nwA, a1.Id, null);
        var a2 = LadderGraphEditorService.CreateNode(progA, LadderElementKind.ContactNO);
        a2.Operand = "%I0.1";
        LadderGraphEditorService.InsertNodeBeforeStub(nwA, stubA.Id, a2);

        Assert.True(LadderGraphEditorService.CloseEmptyBranch(nwA, stubA.Id, qA.Id, PlcPinNames.In, isAfterOutputPin: false));
        var gA = nwA.ResolveEffectiveGraph();
        Assert.Null(gA.FindNode(stubA.Id));
        Assert.True(gA.HasConnection(a2.Id, PlcPinNames.Out, qA.Id, PlcPinNames.In));
        Assert.True(PlcProgramCompiler.Compile(progA).Success);

        // Trường hợp B: Đóng stub vào phía sau chân ra (AfterOutputPin) -> sinh BranchJunction gộp OR
        var progB = new PlcProgramModel();
        var nwB = new LadderNetwork();
        progB.Networks.Add(nwB);
        var b1 = LadderGraphEditorService.AddSeriesNode(nwB, progB, LadderElementKind.ContactNO);
        b1.Operand = "%I0.0";
        var b2 = LadderGraphEditorService.AddSeriesNode(nwB, progB, LadderElementKind.ContactNO, b1.Id);
        b2.Operand = "%I0.1";
        var qB = LadderGraphEditorService.AddSeriesNode(nwB, progB, LadderElementKind.CoilOut, b2.Id);
        qB.Operand = "%Q0.0";

        var stubB = LadderGraphEditorService.OpenEmptyBranchFromSourceOf(nwB, b1.Id, null);
        var bPar = LadderGraphEditorService.CreateNode(progB, LadderElementKind.ContactNO);
        bPar.Operand = "%I0.2";
        LadderGraphEditorService.InsertNodeBeforeStub(nwB, stubB.Id, bPar);

        Assert.True(LadderGraphEditorService.CloseEmptyBranch(nwB, stubB.Id, b2.Id, PlcPinNames.Out, isAfterOutputPin: true));
        var gB = nwB.ResolveEffectiveGraph();
        Assert.Null(gB.FindNode(stubB.Id));
        Assert.Contains(gB.Nodes, n => n.Kind == LadderElementKind.BranchJunction);
        Assert.True(PlcProgramCompiler.Compile(progB).Success);
    }

    [Fact]
    public void CloseOpenBranchOntoConnection_WireSplit_InsertsJunctionAndRejectsRailWire()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork();
        prog.Networks.Add(nw);

        var c1 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        c1.Operand = "%I0.0";
        var c2 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO, c1.Id);
        c2.Operand = "%I0.1";
        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, c2.Id);
        q.Operand = "%Q0.0";

        var cPar = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cPar.Operand = "%I0.2";
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, cPar);

        var g = nw.ResolveEffectiveGraph();
        var railConn = g.Connections.First(c => c.FromNodeId == LadderNetworkGraph.PowerRailNodeId && c.ToNodeId == c1.Id);
        var midConn = g.Connections.First(c => c.FromNodeId == c2.Id && c.ToNodeId == q.Id);

        // Cấm cắt dây xuất phát từ RAIL
        Assert.False(LadderGraphEditorService.CloseOpenBranchOntoConnection(nw, cPar.Id, PlcPinNames.Out, railConn.Id));

        // Cắt giữa dây c2 -> q -> chèn BranchJunction nối c2 và cPar cùng đi vào q
        Assert.True(LadderGraphEditorService.CloseOpenBranchOntoConnection(nw, cPar.Id, PlcPinNames.Out, midConn.Id));
        var junc = g.Nodes.FirstOrDefault(n => n.Kind == LadderElementKind.BranchJunction);
        Assert.NotNull(junc);
        Assert.True(g.HasConnection(c2.Id, PlcPinNames.Out, junc!.Id, PlcPinNames.In));
        Assert.True(g.HasConnection(cPar.Id, PlcPinNames.Out, junc.Id, PlcPinNames.In));
        Assert.True(g.HasConnection(junc.Id, PlcPinNames.Out, q.Id, PlcPinNames.In));
        Assert.True(PlcProgramCompiler.Compile(prog).Success);
    }

    [Fact]
    public void CloseBranch_RejectsCycleAndRailToJunction_SafelyWithoutMutatingGraph()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork();
        prog.Networks.Add(nw);

        var nA = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        nA.Operand = "%I0.0";
        var nB = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO, nA.Id);
        nB.Operand = "%I0.1";
        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, nB.Id);
        q.Operand = "%Q0.0";

        // 1. Thử đóng nhánh rỗng từ nB vòng ngược lại nA.IN (tạo chu trình) -> phải trả false và giữ nguyên đồ thị
        var stubCycle = LadderGraphEditorService.OpenEmptyBranchAfterPin(nw, nB.Id, PlcPinNames.Out);
        var g = nw.ResolveEffectiveGraph();
        int nodesBefore = g.Nodes.Count;
        int connsBefore = g.Connections.Count;

        Assert.False(LadderGraphEditorService.CloseEmptyBranch(nw, stubCycle.Id, nA.Id, PlcPinNames.In, isAfterOutputPin: false));
        Assert.False(LadderGraphEditorService.CloseEmptyBranch(nw, stubCycle.Id, nA.Id, PlcPinNames.Out, isAfterOutputPin: true));
        var edgeAB = g.Connections.First(c => c.FromNodeId == nA.Id && c.ToNodeId == nB.Id);
        Assert.False(LadderGraphEditorService.CloseOpenBranchOntoConnection(nw, stubCycle.Id, PlcPinNames.Out, edgeAB.Id));
        Assert.Equal(nodesBefore, g.Nodes.Count);
        Assert.Equal(connsBefore, g.Connections.Count);
        Assert.True(g.TryTopologicalSort(out _, out _));

        // 2. Cấm nối tắt RAIL -> BranchJunction (nhánh rỗng nối trực tiếp từ RAIL không được đóng vào BranchJunction)
        LadderGraphEditorService.RemoveEmptyStub(nw, stubCycle.Id);
        var cPar = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cPar.Operand = "%I0.2";
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, cPar);
        LadderGraphEditorService.CloseOpenBranchAfterOutputPin(nw, cPar.Id, PlcPinNames.Out, nB.Id, PlcPinNames.Out);
        var junc = g.Nodes.First(n => n.Kind == LadderElementKind.BranchJunction);

        var stubFromRail = LadderGraphEditorService.OpenEmptyBranchAfterPin(nw, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out);
        int nodesBeforeRail = g.Nodes.Count;
        int connsBeforeRail = g.Connections.Count;

        Assert.False(LadderGraphEditorService.CloseEmptyBranch(nw, stubFromRail.Id, junc.Id, PlcPinNames.In, isAfterOutputPin: false));
        Assert.False(LadderGraphEditorService.CloseEmptyBranch(nw, stubFromRail.Id, nA.Id, PlcPinNames.Out, isAfterOutputPin: true));
        Assert.Equal(nodesBeforeRail, g.Nodes.Count);
        Assert.Equal(connsBeforeRail, g.Connections.Count);
    }

    [Fact]
    public void LayoutEngine_KeepsHorizontalPrimaryLineForCoil_AndMeasuresStubZeroSize()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork();
        prog.Networks.Add(nw);

        var c1 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        c1.Operand = "%I0.0";
        var q1 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, c1.Id);
        q1.Operand = "%Q0.0";

        // Nhánh song song sau c1 (ở cột 1 < cột 2 của cuộn dây q1 căn phải!)
        var stub = LadderGraphEditorService.OpenEmptyBranchAfterPin(nw, c1.Id, PlcPinNames.Out);

        var layout = LadderGraphLayoutEngine.ComputeLayout(nw.ResolveEffectiveGraph(), 900.0);

        var nlC1 = layout.NodeMap[c1.Id];
        var nlQ1 = layout.NodeMap[q1.Id];
        var nlStub = layout.NodeMap[stub.Id];

        // Cuộn dây q1 trên Row 0 phải giữ đường ngang chính thẳng hàng với c1
        Assert.Equal(nlC1.PrimaryFlowY, nlQ1.PrimaryFlowY, precision: 2);
        // Nhánh stub nằm phía dưới Row 0
        Assert.True(nlStub.PrimaryFlowY > nlC1.Y + nlC1.Height);

        // Kích thước OpenBranchStub là 0x0, neo IN & OUT tại (X, PrimaryFlowY) và loại trừ khỏi OpenBranches
        Assert.Equal(0.0, nlStub.Width);
        Assert.Equal(0.0, nlStub.Height);
        var stubIn = nlStub.FindPin(PlcPinNames.In)!;
        var stubOut = nlStub.FindPin(PlcPinNames.Out)!;
        Assert.Equal(nlStub.X, stubIn.AnchorX);
        Assert.Equal(nlStub.PrimaryFlowY, stubIn.AnchorY);
        Assert.Equal(nlStub.X, stubOut.AnchorX);
        Assert.Equal(nlStub.PrimaryFlowY, stubOut.AnchorY);
        Assert.DoesNotContain(layout.OpenBranches, ob => ob.TailNodeId == stub.Id);
    }

    [Fact]
    public void LayoutEngine_ParallelBranchOnCtuCu_WithResetBranchOnR_HasZeroWireCrossings()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork();
        prog.Networks.Add(nw);

        var cMain = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        cMain.Operand = "%I0.0";
        var ctu = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CounterCTU, cMain.Id);
        var qOut = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, ctu.Id, PlcPinNames.Q);
        qOut.Operand = "%Q0.0";

        // Nhánh chân R của CTU
        var cReset = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cReset.Operand = "%I0.2";
        LadderGraphEditorService.AttachBranchToPin(nw, ctu.Id, PlcPinNames.R, [cReset]);

        // Mở nhánh song song trên chân CU của CTU qua OpenBranchStub -> chèn cPar -> đóng vào CTU.CU
        var stub = LadderGraphEditorService.OpenEmptyBranchFromSourceOf(nw, cMain.Id, null);
        var cPar = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cPar.Operand = "%I0.1";
        LadderGraphEditorService.InsertNodeBeforeStub(nw, stub.Id, cPar);
        Assert.True(LadderGraphEditorService.CloseEmptyBranch(nw, stub.Id, ctu.Id, PlcPinNames.Cu, isAfterOutputPin: false));

        var graph = nw.ResolveEffectiveGraph();
        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var layout = LadderGraphLayoutEngine.ComputeLayout(graph, 960.0);

        // Thứ tự hàng tăng dần: cMain (Row 0) < cPar (Row 1) < cReset (Row 2)
        var nlMain = layout.NodeMap[cMain.Id];
        var nlPar = layout.NodeMap[cPar.Id];
        var nlReset = layout.NodeMap[cReset.Id];
        var nlCtu = layout.NodeMap[ctu.Id];
        var nlQ = layout.NodeMap[qOut.Id];

        Assert.True(nlMain.PrimaryFlowY < nlPar.PrimaryFlowY);
        Assert.True(nlPar.PrimaryFlowY < nlReset.PrimaryFlowY);

        // Đường ra chính CTU.Q -> Q0.0 nằm ngang thẳng hàng
        var ctuQPin = nlCtu.FindPin(PlcPinNames.Q)!;
        Assert.Equal(ctuQPin.AnchorY, nlQ.PrimaryFlowY, precision: 2);

        // Kiểm tra hình học toàn bộ đoạn thẳng của tất cả dây nối: KHÔNG CÓ BẤT KỲ CẶP ĐOẠN NÀO CẮT CHÉO NHAU
        var segments = new List<(string ConnId, SimPoint A, SimPoint B)>();
        foreach (var wire in layout.Wires)
        {
            for (int i = 0; i < wire.Points.Count - 1; i++)
            {
                var p1 = wire.Points[i];
                var p2 = wire.Points[i + 1];
                if (p1.DistanceTo(p2) > 0.5)
                    segments.Add((wire.Connection.Id, p1, p2));
            }
        }

        for (int i = 0; i < segments.Count; i++)
        {
            for (int j = i + 1; j < segments.Count; j++)
            {
                if (segments[i].ConnId == segments[j].ConnId)
                    continue;

                bool crosses = SegmentsStrictlyCrossOrthogonal(segments[i].A, segments[i].B, segments[j].A, segments[j].B);
                Assert.False(crosses,
                    $"Wire crossing detected between {segments[i].ConnId} [({segments[i].A.X:F1},{segments[i].A.Y:F1})->({segments[i].B.X:F1},{segments[i].B.Y:F1})] " +
                    $"and {segments[j].ConnId} [({segments[j].A.X:F1},{segments[j].A.Y:F1})->({segments[j].B.X:F1},{segments[j].B.Y:F1})].");
            }
        }
    }

    [Fact]
    public void LadderBranchCloseService_CollectValidatePreviewAndApply_WorksEndToEnd()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork();
        prog.Networks.Add(nw);

        var c1 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        c1.Operand = "%I0.0";
        var c2 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO, c1.Id);
        c2.Operand = "%I0.1";
        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, c2.Id);
        q.Operand = "%Q0.0";

        var stub = LadderGraphEditorService.OpenEmptyBranchFromSourceOf(nw, c1.Id, null);
        var cPar = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cPar.Operand = "%I0.2";
        LadderGraphEditorService.InsertNodeBeforeStub(nw, stub.Id, cPar);

        var graph = nw.ResolveEffectiveGraph();
        var layout = LadderGraphLayoutEngine.ComputeLayout(graph, 900.0);

        // 1. CollectTargets tái sử dụng buffer
        var buffer = new List<CloseTarget>(16);
        LadderBranchCloseService.CollectTargets(graph, layout, stub.Id, PlcPinNames.Out, buffer);

        Assert.Contains(buffer, t => t.Kind == CloseTargetKind.InputPin && t.TargetNodeId == q.Id && t.TargetPin == PlcPinNames.In);
        Assert.Contains(buffer, t => t.Kind == CloseTargetKind.AfterOutputPin && t.TargetNodeId == c2.Id && t.TargetPin == PlcPinNames.Out);
        var wireC2ToQ = graph.Connections.First(c => c.FromNodeId == c2.Id && c.ToNodeId == q.Id);
        Assert.Contains(buffer, t => t.Kind == CloseTargetKind.WireSplit && t.ConnectionId == wireC2ToQ.Id);

        // Không bao gồm dây từ RAIL, không bao gồm tự nối vào stub/cPar
        var railWire = graph.Connections.First(c => c.FromNodeId == LadderNetworkGraph.PowerRailNodeId && c.ToNodeId == c1.Id);
        Assert.DoesNotContain(buffer, t => t.Kind == CloseTargetKind.WireSplit && t.ConnectionId == railWire.Id);
        Assert.DoesNotContain(buffer, t => t.TargetNodeId == stub.Id || t.TargetNodeId == cPar.Id);

        // 2. BuildPreviewPoints điền tại chỗ vào mảng 4 phần tử
        var preview4 = new SimPoint[4];
        var anchor = new SimPoint(120, 220);
        var cursor = new SimPoint(300, 110);
        LadderBranchCloseService.BuildPreviewPoints(anchor, cursor, preview4);
        Assert.Equal(anchor, preview4[0]);
        Assert.Equal(210.0, preview4[1].X, precision: 3);
        Assert.Equal(anchor.Y, preview4[1].Y, precision: 3);
        Assert.Equal(210.0, preview4[2].X, precision: 3);
        Assert.Equal(cursor.Y, preview4[2].Y, precision: 3);
        Assert.Equal(cursor, preview4[3]);

        // 3. Validate từ chối tự nối & RAIL -> WireSplit
        var selfTarget = new CloseTarget(CloseTargetKind.InputPin, cPar.Id, PlcPinNames.In, null, SimPoint.Zero);
        Assert.False(LadderBranchCloseService.Validate(graph, stub.Id, PlcPinNames.Out, in selfTarget).IsValid);

        var railSplitTarget = new CloseTarget(CloseTargetKind.WireSplit, c1.Id, PlcPinNames.In, railWire.Id, SimPoint.Zero);
        Assert.False(LadderBranchCloseService.Validate(graph, stub.Id, PlcPinNames.Out, in railSplitTarget).IsValid);

        // 4. ApplyClose với WireSplit trên stub -> tự xóa stub, chèn BranchJunction và biên dịch sạch 0 lỗi
        var splitTarget = buffer.First(t => t.Kind == CloseTargetKind.WireSplit && t.ConnectionId == wireC2ToQ.Id);
        Assert.True(LadderBranchCloseService.ApplyClose(nw, stub.Id, PlcPinNames.Out, in splitTarget));
        Assert.Null(graph.FindNode(stub.Id));
        Assert.Contains(graph.Nodes, n => n.Kind == LadderElementKind.BranchJunction);
        Assert.True(PlcProgramCompiler.Compile(prog).Success);
    }

    private static bool SegmentsStrictlyCrossOrthogonal(SimPoint a1, SimPoint a2, SimPoint b1, SimPoint b2)
    {
        const double eps = 0.5;
        bool aHoriz = Math.Abs(a1.Y - a2.Y) < eps;
        bool aVert = Math.Abs(a1.X - a2.X) < eps;
        bool bHoriz = Math.Abs(b1.Y - b2.Y) < eps;
        bool bVert = Math.Abs(b1.X - b2.X) < eps;

        if (aHoriz && bVert)
        {
            double minX = Math.Min(a1.X, a2.X);
            double maxX = Math.Max(a1.X, a2.X);
            double minY = Math.Min(b1.Y, b2.Y);
            double maxY = Math.Max(b1.Y, b2.Y);
            return b1.X > minX + eps && b1.X < maxX - eps &&
                   a1.Y > minY + eps && a1.Y < maxY - eps;
        }

        if (aVert && bHoriz)
        {
            double minX = Math.Min(b1.X, b2.X);
            double maxX = Math.Max(b1.X, b2.X);
            double minY = Math.Min(a1.Y, a2.Y);
            double maxY = Math.Max(a1.Y, a2.Y);
            return a1.X > minX + eps && a1.X < maxX - eps &&
                   b1.Y > minY + eps && b1.Y < maxY - eps;
        }

        return false;
    }
}
