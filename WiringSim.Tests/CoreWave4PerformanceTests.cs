using System.Diagnostics;
using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Components.Loads;
using WiringSim.Models.Components.Sources;
using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using WiringSim.Simulation;
using Xunit;
using Xunit.Abstractions;

namespace WiringSim.Tests;

/// <summary>
/// Bộ Unit Test Đợt 4: Kiểm chứng vô hiệu hóa Cache an toàn, chế độ CollectLiveOverlay = false,
/// và đo lường cấp phát bộ nhớ (bytes/scan, bytes/step) + tốc độ thực thi (ms) của PlcRuntimeEngine &amp; CircuitSimulationEngine.
/// </summary>
public sealed class CoreWave4PerformanceTests
{
    private readonly ITestOutputHelper _output;

    public CoreWave4PerformanceTests(ITestOutputHelper output)
    {
        _output = output;
    }

    // =========================================================================
    // 1. Vô hiệu hóa Cache an toàn khi sửa trực tiếp trên Graph, Node, Pins và Tags
    // =========================================================================

    [Fact]
    public void CacheInvalidation_DirectGraphNodePinAndTagMutations_TakeEffectImmediately()
    {
        var prog = new PlcProgramModel { SchemaVersion = "2.0" };
        prog.Tags.Add(new PlcTagEntry { Name = "START_BTN", Address = "%I0.0", DataType = "Bool" });

        var nw = new LadderNetwork { Title = "Dynamic Edit Net" };
        var g = new LadderNetworkGraph();
        var c1 = new LadderGraphNode { Id = "c1", Kind = LadderElementKind.ContactNO, Operand = "\"START_BTN\"" };
        var add = new LadderGraphNode { Id = "add1", Kind = LadderElementKind.MathAdd, DataType = "Int" };
        add.SetPin(PlcPinNames.In1, "10");
        add.SetPin(PlcPinNames.In2, "5");
        add.SetPin(PlcPinNames.Out, "%MW10");
        var q1 = new LadderGraphNode { Id = "q1", Kind = LadderElementKind.CoilOut, Operand = "%Q0.0" };

        g.Nodes.AddRange([c1, add, q1]);
        g.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, c1.Id, PlcPinNames.In);
        g.AddConnection(c1.Id, PlcPinNames.Out, add.Id, PlcPinNames.En);
        g.AddConnection(add.Id, PlcPinNames.Eno, q1.Id, PlcPinNames.In);
        nw.Graph = g;
        prog.Networks.Add(nw);

        var rt = new PlcRuntimeEngine();
        // Lần chạy 1: START_BTN (%I0.0) = true -> %MW10 = 15, %Q0.0 = true
        rt.Di[0] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(15, (int)rt.ReadNumber("%MW10"));
        Assert.True(rt.ReadBit("%Q0.0"));

        // Đột biến A: Sửa trực tiếp bảng Tags ("START_BTN" đổi sang %I0.3) -> phải mất hiệu lực ngay với %I0.0 và ăn theo %I0.3
        prog.Tags[0].Address = "%I0.3";
        rt.Di[3] = false;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.False(rt.ReadBit("%Q0.0"));

        rt.Di[3] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.True(rt.ReadBit("%Q0.0"));

        // Đột biến B: Sửa trực tiếp giá trị chân Pin (IN2: 5 -> 50) -> LegacyProxy phải đồng bộ ngay
        add.SetPin(PlcPinNames.In2, "50");
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(60, (int)rt.ReadNumber("%MW10"));

        // Đột biến C: Sửa trực tiếp Operand của c1 sang %I0.1
        c1.Operand = "%I0.1";
        rt.Di[1] = false;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.False(rt.ReadBit("%Q0.0"));

        // Đột biến D: Thêm trực tiếp nhánh song song vào Graph (%I0.2 -> BranchJunction -> add.EN)
        var c2 = new LadderGraphNode { Id = "c2", Kind = LadderElementKind.ContactNO, Operand = "%I0.2" };
        var junc = new LadderGraphNode { Id = "j1", Kind = LadderElementKind.BranchJunction };
        g.Nodes.AddRange([c2, junc]);
        g.Connections.RemoveAll(c => c.FromNodeId == c1.Id && c.ToNodeId == add.Id);
        g.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, c2.Id, PlcPinNames.In);
        g.AddConnection(c1.Id, PlcPinNames.Out, junc.Id, PlcPinNames.In);
        g.AddConnection(c2.Id, PlcPinNames.Out, junc.Id, PlcPinNames.In);
        g.AddConnection(junc.Id, PlcPinNames.Out, add.Id, PlcPinNames.En);

        rt.Di[1] = false;
        rt.Di[2] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.True(rt.ReadBit("%Q0.0"));
        Assert.Equal(60, (int)rt.ReadNumber("%MW10"));
    }

    // =========================================================================
    // 2. CollectLiveOverlay = false: chạy đúng 100% logic nhưng 5 Dictionary Overlay rỗng
    // =========================================================================

    [Fact]
    public void CollectLiveOverlayFalse_MatchesExactOutputs_AndLeavesAllOverlayDictionariesEmpty()
    {
        var prog = BuildLargeBenchmarkProgram(nodeTarget: 60);

        var rtOn = new PlcRuntimeEngine { CollectLiveOverlay = true };
        var rtOff = new PlcRuntimeEngine { CollectLiveOverlay = false };

        for (int step = 0; step < 15; step++)
        {
            bool pulse = (step % 2) == 0;
            rtOn.Di[0] = true; rtOn.Di[1] = pulse; rtOn.Di[2] = false;
            rtOff.Di[0] = true; rtOff.Di[1] = pulse; rtOff.Di[2] = false;

            rtOn.ExecuteScanCycle(prog, 0.1);
            rtOff.ExecuteScanCycle(prog, 0.1);
        }

        // Kết quả đầu ra Q, M, Timer ET, Counter CV, Math MW phải khớp 100%
        Assert.Equal(rtOn.ReadBit("%Q0.0"), rtOff.ReadBit("%Q0.0"));
        Assert.Equal(rtOn.ReadBit("%M20.0"), rtOff.ReadBit("%M20.0"));
        Assert.Equal((int)rtOn.ReadNumber("%MW40"), (int)rtOff.ReadNumber("%MW40"));
        Assert.Equal((int)rtOn.ReadNumber("%MD60"), (int)rtOff.ReadNumber("%MD60"));
        Assert.Equal((int)rtOn.ReadNumber("%MW80"), (int)rtOff.ReadNumber("%MW80"));
        Assert.True(rtOff.ReadBit("%Q0.0"));
        Assert.True((int)rtOff.ReadNumber("%MW80") > 0);

        // rtOn có dữ liệu Overlay; rtOff có tất cả 5 Dictionary Overlay hoàn toàn rỗng
        Assert.NotEmpty(rtOn.LiveNodePowerIn);
        Assert.NotEmpty(rtOn.LiveNodePowerOut);
        Assert.NotEmpty(rtOn.LiveNodeStatusText);
        Assert.NotEmpty(rtOn.LivePinStates);
        Assert.NotEmpty(rtOn.LiveConnectionStates);

        Assert.Empty(rtOff.LiveNodePowerIn);
        Assert.Empty(rtOff.LiveNodePowerOut);
        Assert.Empty(rtOff.LiveNodeStatusText);
        Assert.Empty(rtOff.LivePinStates);
        Assert.Empty(rtOff.LiveConnectionStates);
    }

    // =========================================================================
    // 3. Benchmark cấp phát bộ nhớ & thời gian PlcRuntimeEngine (~100 nodes, CollectLiveOverlay = false)
    // =========================================================================

    [Fact]
    public void PlcRuntimeEngine_Large100NodeProgram_AllocatesLessThan2048BytesPerScan()
    {
        var prog = BuildLargeBenchmarkProgram(nodeTarget: 100);
        int totalNodes = prog.Networks.Sum(n => n.Graph!.Nodes.Count);
        Assert.True(totalNodes >= 100, $"Expected >= 100 nodes, got {totalNodes}.");

        var rt = new PlcRuntimeEngine { CollectLiveOverlay = false };
        rt.Di[0] = true;
        rt.Di[1] = true;

        // Warm-up 20 vòng quét để biên dịch CompiledNetwork & làm nóng toàn bộ OperandCache / JIT
        for (int i = 0; i < 20; i++)
        {
            rt.Di[1] = (i % 2) == 0;
            rt.ExecuteScanCycle(prog, 0.02);
        }

        const int measuredScans = 200;
        long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < measuredScans; i++)
        {
            rt.Di[1] = (i % 2) == 0;
            rt.ExecuteScanCycle(prog, 0.02);
        }
        sw.Stop();
        long afterBytes = GC.GetAllocatedBytesForCurrentThread();

        double bytesPerScan = (afterBytes - beforeBytes) / (double)measuredScans;
        double msPerScan = sw.Elapsed.TotalMilliseconds / measuredScans;

        _output.WriteLine($"[PLC Benchmark] Nodes={totalNodes}, Scans={measuredScans} => {bytesPerScan:F1} bytes/scan | {msPerScan:F4} ms/scan");

        Assert.True(bytesPerScan < 2048.0,
            $"PLC scan allocated {bytesPerScan:F1} bytes/scan (expected < 2048 bytes/scan).");
    }

    // =========================================================================
    // 4. Benchmark cấp phát bộ nhớ & thời gian CircuitSimulationEngine (~45 linh kiện, ~85 dây)
    // =========================================================================

    [Fact]
    public void CircuitSimulationEngine_LargeCircuit45Components_MeasuresLowAllocationAndFastStep()
    {
        var comps = new List<ElectricalComponent>();
        var wires = new List<WireModel>();

        // 1 nguồn 3 pha + 1 MCB 3 pha + 1 Contactor + 1 Rơ-le nhiệt + 1 Động cơ 3 pha (5 linh kiện, 15 dây)
        var src3p = new Ac3PhaseSourceComponent { LineVoltage = 380.0 };
        var mcb3p = new Mcb3PhaseComponent { IsOn = true };
        var km1 = new ContactorComponent();
        var ol1 = new ThermalOverloadRelayComponent();
        var mot1 = new Motor3Phase3PinComponent();
        comps.AddRange([src3p, mcb3p, km1, ol1, mot1]);

        wires.Add(new WireModel(src3p.L1Terminal, mcb3p.In1, WireColorPreset.Red_L1_DCPlus));
        wires.Add(new WireModel(src3p.L2Terminal, mcb3p.In3, WireColorPreset.Yellow_L2));
        wires.Add(new WireModel(src3p.L3Terminal, mcb3p.In5, WireColorPreset.Blue_L3));
        wires.Add(new WireModel(mcb3p.Out2, km1.L1In, WireColorPreset.Red_L1_DCPlus));
        wires.Add(new WireModel(mcb3p.Out4, km1.L2In, WireColorPreset.Yellow_L2));
        wires.Add(new WireModel(mcb3p.Out6, km1.L3In, WireColorPreset.Blue_L3));
        wires.Add(new WireModel(km1.T1Out, ol1.L1In, WireColorPreset.Red_L1_DCPlus));
        wires.Add(new WireModel(km1.T2Out, ol1.L2In, WireColorPreset.Yellow_L2));
        wires.Add(new WireModel(km1.T3Out, ol1.L3In, WireColorPreset.Blue_L3));
        wires.Add(new WireModel(ol1.T1Out, mot1.U1, WireColorPreset.Red_L1_DCPlus));
        wires.Add(new WireModel(ol1.T2Out, mot1.V1, WireColorPreset.Yellow_L2));
        wires.Add(new WireModel(ol1.T3Out, mot1.W1, WireColorPreset.Blue_L3));
        // Cuộn hút KM1 nối vào L1 - N để kéo đóng mạch động lực
        wires.Add(new WireModel(src3p.L1Terminal, km1.CoilA1, WireColorPreset.Red_L1_DCPlus));
        wires.Add(new WireModel(src3p.NeutralTerminal, km1.CoilA2, WireColorPreset.Black_N_DCMinus));
        wires.Add(new WireModel(src3p.PeTerminal, mot1.Pe, WireColorPreset.Green_PE));

        // 1 nguồn 1 pha + 40 đèn báo song song (~41 linh kiện, 80 dây => tổng 46 linh kiện, 95 dây!)
        var src1p = new Ac1PhaseSourceComponent { OutputVoltage = 220.0 };
        comps.Add(src1p);
        for (int i = 0; i < 40; i++)
        {
            var lamp = new PilotLightComponent((PilotLightColor)(i % 4));
            comps.Add(lamp);
            wires.Add(new WireModel(src1p.LineTerminal, lamp.X1, WireColorPreset.Red_L1_DCPlus));
            wires.Add(new WireModel(src1p.NeutralTerminal, lamp.X2, WireColorPreset.Black_N_DCMinus));
        }

        Assert.True(comps.Count >= 40);
        Assert.True(wires.Count >= 80);

        var engine = new CircuitSimulationEngine();
        engine.BindCircuit(comps, wires);
        engine.Start();

        // Warm-up 20 bước
        for (int i = 0; i < 20; i++)
            engine.StepSimulation(0.05);

        Assert.True(km1.IsCoilEnergized);
        Assert.True(mot1.OperatingCurrentAmps > 0.0);

        const int measuredSteps = 100;
        long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        var sw = Stopwatch.StartNew();
        for (int i = 0; i < measuredSteps; i++)
            engine.StepSimulation(0.05);
        sw.Stop();
        long afterBytes = GC.GetAllocatedBytesForCurrentThread();

        double bytesPerStep = (afterBytes - beforeBytes) / (double)measuredSteps;
        double msPerStep = sw.Elapsed.TotalMilliseconds / measuredSteps;

        _output.WriteLine($"[Circuit Benchmark] Components={comps.Count}, Wires={wires.Count}, Steps={measuredSteps} => {bytesPerStep:F1} bytes/step | {msPerStep:F4} ms/step");

        Assert.True(msPerStep < 10.0, $"Circuit step took too long: {msPerStep:F4} ms/step");
    }

    private static PlcProgramModel BuildLargeBenchmarkProgram(int nodeTarget)
    {
        var prog = new PlcProgramModel { SchemaVersion = "2.0" };
        int dbCounter = 1;
        int nodeCount = 0;
        int blockIdx = 0;

        while (nodeCount < nodeTarget)
        {
            int b = blockIdx++;
            // Mỗi vòng tạo 1 Network chuẩn gồm ~11 nút: 2 tiếp điểm song song -> BranchJunction -> RS -> TON -> CTU -> ADD -> MUL -> MOVE -> CMP -> Coil
            var nw = new LadderNetwork { Title = $"Bench NW {b + 1}" };
            var g = new LadderNetworkGraph();

            var c1 = new LadderGraphNode { Id = $"b{b}_c1", Kind = LadderElementKind.ContactNO, Operand = "%I0.0" };
            var c2 = new LadderGraphNode { Id = $"b{b}_c2", Kind = LadderElementKind.ContactNO, Operand = "%I0.1" };
            var j1 = new LadderGraphNode { Id = $"b{b}_j1", Kind = LadderElementKind.BranchJunction };

            var rs = new LadderGraphNode { Id = $"b{b}_rs", Kind = LadderElementKind.FlipFlopRS, Operand = $"%M{20 + (b % 10)}.{b % 8}" };
            rs.SetPin(PlcPinNames.R, "%I0.2");

            int tonDb = dbCounter++;
            var ton = new LadderGraphNode { Id = $"b{b}_ton", Kind = LadderElementKind.TimerTON, Operand = $"%DB{tonDb}" };
            ton.SetPin(PlcPinNames.Pt, "T#100ms");
            if (b == 0) ton.SetPin(PlcPinNames.Et, "%MD60");

            int ctuDb = dbCounter++;
            var ctu = new LadderGraphNode { Id = $"b{b}_ctu", Kind = LadderElementKind.CounterCTU, Operand = $"%DB{ctuDb}", DataType = "Int" };
            ctu.SetPin(PlcPinNames.Pv, "5");
            ctu.SetPin(PlcPinNames.R, "%I0.2");
            if (b == 0) ctu.SetPin(PlcPinNames.Cv, "%MW80");

            var add = new LadderGraphNode { Id = $"b{b}_add", Kind = LadderElementKind.MathAdd, DataType = "Int" };
            add.SetPin(PlcPinNames.In1, "10");
            add.SetPin(PlcPinNames.In2, "20");
            add.SetPin(PlcPinNames.Out, $"%MW{40 + (b % 8) * 2}");

            var mul = new LadderGraphNode { Id = $"b{b}_mul", Kind = LadderElementKind.MathMul, DataType = "Int" };
            mul.SetPin(PlcPinNames.In1, $"%MW{40 + (b % 8) * 2}");
            mul.SetPin(PlcPinNames.In2, "2");
            mul.SetPin(PlcPinNames.Out, $"%MW{100 + (b % 8) * 2}");

            var mv = new LadderGraphNode { Id = $"b{b}_mv", Kind = LadderElementKind.Move, DataType = "Int" };
            mv.SetPin(PlcPinNames.In, $"%MW{100 + (b % 8) * 2}");
            mv.SetPin(PlcPinNames.Out1, $"%MW{120 + (b % 8) * 2}");

            var cmp = new LadderGraphNode { Id = $"b{b}_cmp", Kind = LadderElementKind.CmpGreaterOrEqual, DataType = "Int" };
            cmp.SetPin(PlcPinNames.In1, $"%MW{120 + (b % 8) * 2}");
            cmp.SetPin(PlcPinNames.In2, "60");

            var q = new LadderGraphNode { Id = $"b{b}_q", Kind = LadderElementKind.CoilOut, Operand = $"%Q0.{b % 8}" };

            g.Nodes.AddRange([c1, c2, j1, rs, ton, ctu, add, mul, mv, cmp, q]);
            g.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, c1.Id, PlcPinNames.In);
            g.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, c2.Id, PlcPinNames.In);
            g.AddConnection(c1.Id, PlcPinNames.Out, j1.Id, PlcPinNames.In);
            g.AddConnection(c2.Id, PlcPinNames.Out, j1.Id, PlcPinNames.In);
            g.AddConnection(j1.Id, PlcPinNames.Out, rs.Id, PlcPinNames.S1);
            g.AddConnection(rs.Id, PlcPinNames.Q, ton.Id, PlcPinNames.In);
            g.AddConnection(c2.Id, PlcPinNames.Out, ctu.Id, PlcPinNames.Cu);
            g.AddConnection(ton.Id, PlcPinNames.Q, add.Id, PlcPinNames.En);
            g.AddConnection(add.Id, PlcPinNames.Eno, mul.Id, PlcPinNames.En);
            g.AddConnection(mul.Id, PlcPinNames.Eno, mv.Id, PlcPinNames.En);
            g.AddConnection(mv.Id, PlcPinNames.Eno, cmp.Id, PlcPinNames.En);
            g.AddConnection(cmp.Id, PlcPinNames.Eno, q.Id, PlcPinNames.In);

            nw.Graph = g;
            prog.Networks.Add(nw);
            nodeCount += g.Nodes.Count;
        }

        return prog;
    }
}
