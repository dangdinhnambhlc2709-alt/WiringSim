using System.Text;
using System.Text.Json;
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

    [Fact]
    public void S47_UiParity_WpfAndAvalonia_DragCloseFlowAndZeroRebuildHotPath()
    {
        string root = FindSolutionRoot();
        string wpfPath = Path.Combine(root, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.GraphCanvas.cs");
        string avaloniaPath = Path.Combine(root, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml.cs");

        Assert.True(File.Exists(wpfPath), $"WPF GraphCanvas file not found: {wpfPath}");
        Assert.True(File.Exists(avaloniaPath), $"Avalonia PlcLadderView file not found: {avaloniaPath}");

        string wpfCode = StripCommentsAndStrings(File.ReadAllText(wpfPath));
        string avaloniaCode = StripCommentsAndStrings(File.ReadAllText(avaloniaPath));

        string[] requiredSharedTokens =
        [
            "List<CloseTarget> _dragCloseTargets",
            "SimPoint[] _dragPreviewPoints4",
            "AttachDragCloseBehavior",
            "BeginActiveDragCloseSession",
            "UpdateDragClosePreview",
            "TryFindDragCloseCandidate",
            "CancelDragCloseSession",
            "LadderBranchCloseService.CollectTargets(",
            "LadderBranchCloseService.Validate(",
            "LadderBranchCloseService.BuildPreviewPoints(",
            "LadderBranchCloseService.ApplyClose("
        ];

        foreach (string token in requiredSharedTokens)
        {
            Assert.Contains(token, wpfCode);
            Assert.Contains(token, avaloniaCode);
        }

        string wpfUpdateBody = ExtractMethodBody(wpfCode, "private void UpdateDragClosePreview(");
        Assert.Contains("LadderBranchCloseService.BuildPreviewPoints(", wpfUpdateBody);
        Assert.DoesNotContain("LadderBranchCloseService.CollectTargets(", wpfUpdateBody);
        Assert.DoesNotContain("RenderNetworks(", wpfUpdateBody);

        string avaloniaUpdateBody = ExtractMethodBody(avaloniaCode, "private void UpdateDragClosePreview(");
        Assert.Contains("LadderBranchCloseService.BuildPreviewPoints(", avaloniaUpdateBody);
        Assert.DoesNotContain("LadderBranchCloseService.CollectTargets(", avaloniaUpdateBody);
        Assert.DoesNotContain("RebuildNetworksUi(", avaloniaUpdateBody);

        string wpfBeginBody = ExtractMethodBody(wpfCode, "private void BeginActiveDragCloseSession(");
        Assert.Contains("LadderBranchCloseService.CollectTargets(", wpfBeginBody);

        string avaloniaBeginBody = ExtractMethodBody(avaloniaCode, "private void BeginActiveDragCloseSession(");
        Assert.Contains("LadderBranchCloseService.CollectTargets(", avaloniaBeginBody);
    }

    [Fact]
    public void S48_UiParity_WpfAndAvalonia_StubRenderingLifecycleAndOpenBranchLocalization()
    {
        string root = FindSolutionRoot();
        string wpfPath = Path.Combine(root, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.GraphCanvas.cs");
        string avaloniaPath = Path.Combine(root, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml.cs");
        string viPath = Path.Combine(root, "WiringSim.Core", "Resources", "Strings.vi.json");
        string enPath = Path.Combine(root, "WiringSim.Core", "Resources", "Strings.en.json");

        string wpfRaw = File.ReadAllText(wpfPath);
        string avaloniaRaw = File.ReadAllText(avaloniaPath);
        string wpfCode = StripCommentsAndStrings(wpfRaw);
        string avaloniaCode = StripCommentsAndStrings(avaloniaRaw);

        // WPF Stub UI & Property Bar guard
        Assert.Contains("RenderStubOnCanvas(", wpfCode);
        Assert.Contains("CreateCloseBranchArrowVisual(", wpfCode);
        Assert.Contains("BuildStubContextMenu(", wpfCode);
        Assert.Contains("UpdatePropertyBarForGraphNode(", wpfCode);
        string wpfPropBody = ExtractMethodBody(wpfCode, "private void UpdatePropertyBarForGraphNode()");
        Assert.Contains("OpenBranchStub", wpfPropBody);

        // Avalonia Stub UI & Node Editor guard
        Assert.Contains("RenderStubNode(", avaloniaCode);
        Assert.Contains("CreateCloseBranchArrowVisual(", avaloniaCode);
        Assert.Contains("UpdateSelectionStatusBar(", avaloniaCode);
        Assert.Contains("OpenGraphNodeEditor(", avaloniaCode);
        string avaloniaEditorBody = ExtractMethodBody(avaloniaCode, "private void OpenGraphNodeEditor(");
        Assert.Contains("OpenBranchStub", avaloniaEditorBody);

        // Glyph » và đủ 4 API nhánh rỗng trên cả 2 nền tảng
        Assert.Contains("»", wpfRaw);
        Assert.Contains("»", avaloniaRaw);

        string[] requiredBranchApis =
        [
            "OpenEmptyBranchAfterPin(",
            "OpenEmptyBranchFromSourceOf(",
            "InsertNodeBeforeStub(",
            "RemoveEmptyStub("
        ];
        foreach (string api in requiredBranchApis)
        {
            Assert.Contains(api, wpfCode);
            Assert.Contains(api, avaloniaCode);
        }

        // Đồng bộ hóa Localization Str.Plc.OpenBranch (U+00BB) & bảo toàn 3 khóa Branch bất biến
        string viRaw = File.ReadAllText(viPath);
        string enRaw = File.ReadAllText(enPath);
        Assert.DoesNotContain("Mở nhánh //", viRaw);
        Assert.DoesNotContain("Open Branch //", viRaw);
        Assert.DoesNotContain("Mở nhánh //", enRaw);
        Assert.DoesNotContain("Open Branch //", enRaw);

        using var viDoc = JsonDocument.Parse(viRaw);
        using var enDoc = JsonDocument.Parse(enRaw);
        var viRoot = viDoc.RootElement;
        var enRoot = enDoc.RootElement;

        string? viOpenBranch = viRoot.GetProperty("Str.Plc.OpenBranch").GetString();
        string? enOpenBranch = enRoot.GetProperty("Str.Plc.OpenBranch").GetString();
        Assert.Equal("Mở nhánh »", viOpenBranch);
        Assert.Equal("Open Branch »", enOpenBranch);
        Assert.DoesNotContain("//", viOpenBranch!);
        Assert.DoesNotContain("//", enOpenBranch!);

        string[] invariantBranchKeys =
        [
            "Str.Plc.CloseBranch",
            "Str.Plc.ErrOpenBranchNoOutput",
            "Str.Plc.ErrEmptyParallel"
        ];
        foreach (string key in invariantBranchKeys)
        {
            Assert.True(viRoot.TryGetProperty(key, out var viVal) && !string.IsNullOrWhiteSpace(viVal.GetString()),
                $"Missing or empty VI key: {key}");
            Assert.True(enRoot.TryGetProperty(key, out var enVal) && !string.IsNullOrWhiteSpace(enVal.GetString()),
                $"Missing or empty EN key: {key}");
        }

        var meta = PlcInstructionCatalog.Get(LadderElementKind.OpenBranchStub);
        Assert.NotNull(meta);
        Assert.Equal("»", meta!.Symbol);
        Assert.Equal("Str.Plc.OpenBranch", meta.DescKey);
    }

    [Fact]
    public void S49_DragCloseHotPath_ZeroGcAllocationAcross1000FramesAndBufferReuse()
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
        var stubOutPin = layout.NodeMap[stub.Id].FindPin(PlcPinNames.Out);
        Assert.NotNull(stubOutPin);
        var anchor = new SimPoint(stubOutPin!.AnchorX, stubOutPin.AnchorY);

        var targetBuffer = new List<CloseTarget>(32);
        var preview4 = new SimPoint[4];

        // 1. Pha Drag-Start: CollectTargets tái sử dụng buffer List<CloseTarget> không tăng Capacity
        LadderBranchCloseService.CollectTargets(graph, layout, stub.Id, PlcPinNames.Out, targetBuffer);
        Assert.True(targetBuffer.Count >= 3);
        Assert.Contains(targetBuffer, t => t.Kind == CloseTargetKind.InputPin);
        Assert.Contains(targetBuffer, t => t.Kind == CloseTargetKind.AfterOutputPin);
        Assert.Contains(targetBuffer, t => t.Kind == CloseTargetKind.WireSplit);

        int countAfterFirst = targetBuffer.Count;
        int capAfterFirst = targetBuffer.Capacity;
        LadderBranchCloseService.CollectTargets(graph, layout, stub.Id, PlcPinNames.Out, targetBuffer);
        Assert.Equal(capAfterFirst, targetBuffer.Capacity);
        Assert.Equal(countAfterFirst, targetBuffer.Count);

        // 2. Warm-up 100 khung hình (cùng thân vòng đo, không LINQ/lambda/Assert)
        double warmupChecksum = 0;
        for (int f = 0; f < 100; f++)
        {
            var cursor = new SimPoint(100.0 + (f % 250), 80.0 + ((f * 3) % 160));
            double bestD2 = double.MaxValue;
            SimPoint bestAnchor = default;
            for (int i = 0; i < targetBuffer.Count; i++)
            {
                var t = targetBuffer[i];
                double dx = cursor.X - t.AnchorPoint.X;
                double dy = cursor.Y - t.AnchorPoint.Y;
                double d2 = dx * dx + dy * dy;
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    bestAnchor = t.AnchorPoint;
                }
            }

            SimPoint endPt = bestD2 <= 144.0 ? bestAnchor : cursor;
            LadderBranchCloseService.BuildPreviewPoints(anchor, endPt, preview4);
            warmupChecksum += preview4[1].X + preview4[2].Y;
        }
        Assert.True(double.IsFinite(warmupChecksum));

        // 3. Vùng đo thực nghiệm Zero-GC 1.000 khung hình (tuyệt đối không Assert/interpolation/lambda bên trong)
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        double checksum = 0;
        for (int f = 0; f < 1000; f++)
        {
            var cursor = new SimPoint(100.0 + (f % 250), 80.0 + ((f * 3) % 160));
            double bestD2 = double.MaxValue;
            SimPoint bestAnchor = default;
            for (int i = 0; i < targetBuffer.Count; i++)
            {
                var t = targetBuffer[i];
                double dx = cursor.X - t.AnchorPoint.X;
                double dy = cursor.Y - t.AnchorPoint.Y;
                double d2 = dx * dx + dy * dy;
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    bestAnchor = t.AnchorPoint;
                }
            }

            SimPoint endPt = bestD2 <= 144.0 ? bestAnchor : cursor;
            LadderBranchCloseService.BuildPreviewPoints(anchor, endPt, preview4);
            checksum += preview4[1].X + preview4[2].Y;
        }
        long totalAlloc = GC.GetAllocatedBytesForCurrentThread() - allocBefore;

        Assert.Equal(0L, totalAlloc);
        Assert.True(double.IsFinite(checksum));
        Assert.Equal(anchor.X, preview4[0].X);
        Assert.Equal(anchor.Y, preview4[0].Y);
        Assert.Equal(anchor.Y, preview4[1].Y);
        Assert.Equal(preview4[2].X, preview4[1].X);
        Assert.Equal(preview4[3].Y, preview4[2].Y);
    }

    private static string FindSolutionRoot()
    {
        string? startDir = AppContext.BaseDirectory;
        if (string.IsNullOrWhiteSpace(startDir))
            startDir = Path.GetDirectoryName(typeof(PlcBranchAndLayoutTests).Assembly.Location);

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

            // Single-line comment //
            if (c == '/' && i + 1 < src.Length && src[i + 1] == '/')
            {
                i += 2;
                while (i < src.Length && src[i] != '\n')
                    i++;
                sb.Append(' ');
                continue;
            }

            // Multi-line comment /* */
            if (c == '/' && i + 1 < src.Length && src[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < src.Length && !(src[i] == '*' && src[i + 1] == '/'))
                    i++;
                i = Math.Min(src.Length, i + 2);
                sb.Append(' ');
                continue;
            }

            // Interpolated verbatim string $@"..." or @$"..."
            if (((c == '$' && i + 2 < src.Length && src[i + 1] == '@' && src[i + 2] == '"') ||
                 (c == '@' && i + 2 < src.Length && src[i + 1] == '$' && src[i + 2] == '"')))
            {
                i += 3;
                sb.Append(' ');
                SkipInterpolatedString(src, ref i, sb, isVerbatim: true);
                continue;
            }

            // Interpolated regular string $"..."
            if (c == '$' && i + 1 < src.Length && src[i + 1] == '"')
            {
                i += 2;
                sb.Append(' ');
                SkipInterpolatedString(src, ref i, sb, isVerbatim: false);
                continue;
            }

            // Verbatim string @"..."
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

            // Regular string "..."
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

            // Char literal '...'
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
