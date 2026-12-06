using System.Diagnostics;
using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using Xunit;
using Xunit.Abstractions;

namespace WiringSim.Tests;

/// <summary>
/// Cô lập thực thi tuần tự cho bộ kiểm thử chuẩn S7-1200 P0 (đặc biệt S30 Zero-GC)
/// nhằm tránh nhiễu chéo runtime/thread-pool từ các test collection song song khác.
/// </summary>
[CollectionDefinition("PlcFidelityZeroGcIsolated", DisableParallelization = true)]
public sealed class PlcFidelityZeroGcCollection { }

/// <summary>
/// Bộ kiểm thử chuẩn độ trung thực lõi Siemens S7-1200 P0 theo đặc tả FEAT-001 (v1.3 IMPLEMENTED).
/// Không sửa/xóa bất kỳ tệp kiểm thử cũ nào (bảo toàn 87/87 tests nền).
/// </summary>
[Collection("PlcFidelityZeroGcIsolated")]
public sealed class PlcS71200FidelityP0Tests
{
    private readonly ITestOutputHelper _output;

    public PlcS71200FidelityP0Tests(ITestOutputHelper output)
    {
        _output = output;
    }
    // =========================================================================
    // BATCH B1: ĐỒNG HỒ MỘT ĐIỂM TĂNG (P1) + PROCESS IMAGE (PII/PIQ) + :P / SLICE
    // Tests: S01, S02, S03, S04, S09, S22, S25, S26
    // =========================================================================

    [Fact]
    public void S01_ProcessImage_PiiSnapshotHeldAcrossPhase2_AndPiqFlushesInPhase3()
    {
        var prog = new PlcProgramModel();

        // NW1: %I0.0 -> %Q0.0
        var nw1 = new LadderNetwork { Title = "NW1 Copy I0.0 to Q0.0" };
        prog.Networks.Add(nw1);
        var c1 = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.ContactNO);
        c1.Operand = "%I0.0";
        var q1 = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.CoilOut, c1.Id);
        q1.Operand = "%Q0.0";

        // NW2: %I0.0 -> %M10.0 (kiểm tra PII vẫn giữ nguyên sau khi PhysicalDi đổi giữa Pha 2)
        var nw2 = new LadderNetwork { Title = "NW2 Read PII again" };
        prog.Networks.Add(nw2);
        var c2 = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.ContactNO);
        c2.Operand = "%I0.0";
        var m2 = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.CoilOut, c2.Id);
        m2.Operand = "%M10.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine();
        rt.PhysicalDi[0] = true;

        bool dq0DuringPhase2 = true;
        bool piq0DuringPhase2 = false;
        rt.OnAfterNetworkExecuted = netIdx =>
        {
            if (netIdx == 0)
            {
                // Ngay sau NW1 (đang ở giữa Pha 2, trước Pha 3):
                dq0DuringPhase2 = rt.PhysicalDq[0];
                piq0DuringPhase2 = (rt.ProcessImageOutputs[0] & 1) != 0;
                // Đổi ngõ vào vật lý giữa Pha 2 -> PII phải giữ nguyên snapshot = true cho NW2
                rt.PhysicalDi[0] = false;
            }
        };

        rt.ExecuteScanCycle(prog, 50L);

        Assert.False(dq0DuringPhase2);
        Assert.True(piq0DuringPhase2);
        Assert.True(rt.ReadBit("%M10.0"));
        Assert.True((rt.ProcessImageInputs[0] & 1) != 0);
        Assert.True(rt.PhysicalDq[0]);
    }

    [Fact]
    public void S02_ImmediatePeripheralInput_ReadsPhysicalDiWithoutMutatingPii()
    {
        var prog = new PlcProgramModel();

        // NW1: đặt cờ đánh dấu đã chạy NW1
        var nw1 = new LadderNetwork { Title = "NW1 Marker" };
        prog.Networks.Add(nw1);
        var m1 = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.CoilOut);
        m1.Operand = "%M10.7";

        // NW2: nhánh song song đọc %I0.0 (PII) -> %M10.0 và %I0.0:P (vật lý) -> %M10.1
        var nw2 = new LadderNetwork { Title = "NW2 PII vs :P" };
        prog.Networks.Add(nw2);
        var cPii = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.ContactNO);
        cPii.Operand = "%I0.0";
        var mPii = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.CoilOut, cPii.Id);
        mPii.Operand = "%M10.0";

        var cImm = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cImm.Operand = "%I0.0:P";
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw2, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, cImm);
        var mImm = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.CoilOut, cImm.Id);
        mImm.Operand = "%M10.1";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine();
        rt.PhysicalDi[0] = false;
        rt.OnAfterNetworkExecuted = netIdx =>
        {
            if (netIdx == 0)
                rt.PhysicalDi[0] = true; // Đổi DI vật lý giữa Pha 2
        };

        rt.ExecuteScanCycle(prog, 50L);

        Assert.False(rt.ReadBit("%M10.0")); // %I0.0 đọc từ PII = false
        Assert.True(rt.ReadBit("%M10.1"));  // %I0.0:P đọc trực tiếp từ PhysicalDi = true
        Assert.Equal(0, rt.ProcessImageInputs[0] & 1); // PII không bị biến đổi

        // Truy cập :P ngoài dải phần cứng đặt LastErrorCode = 0x8206
        Assert.False(rt.ReadBit("%I10.0:P"));
        Assert.Equal(0x8206, rt.LastErrorCode);
    }

    [Fact]
    public void S03_ImmediatePeripheralOutput_UpdatesPhysicalDqAndPiqInPhase2WithoutFlushingOtherBits()
    {
        var prog = new PlcProgramModel();

        // NW1: ghi %Q0.0:P = true và %Q0.1 = true (ghi thường vào PIQ)
        var nw1 = new LadderNetwork { Title = "NW1 Write Q0.0:P and Q0.1" };
        prog.Networks.Add(nw1);
        var qImm = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.CoilOut);
        qImm.Operand = "%Q0.0:P";

        var qNorm = LadderGraphEditorService.CreateNode(prog, LadderElementKind.CoilOut);
        qNorm.Operand = "%Q0.1";
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw1, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, qNorm);

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine();
        bool dq0InPhase2 = false;
        bool dq1InPhase2 = true;
        bool piq0InPhase2 = false;
        rt.OnAfterNetworkExecuted = netIdx =>
        {
            if (netIdx == 0)
            {
                dq0InPhase2 = rt.PhysicalDq[0];
                dq1InPhase2 = rt.PhysicalDq[1];
                piq0InPhase2 = (rt.ProcessImageOutputs[0] & 1) != 0;
            }
        };

        rt.ExecuteScanCycle(prog, 50L);

        Assert.True(dq0InPhase2);  // %Q0.0:P xả ngay ra PhysicalDq trong Pha 2
        Assert.True(piq0InPhase2); // Cập nhật đồng thời PIQ ([VERIFY-06] A)
        Assert.False(dq1InPhase2); // %Q0.1 chưa xả trước Pha 3
        Assert.True(rt.PhysicalDq[0]);
        Assert.True(rt.PhysicalDq[1]); // Sau Pha 3 cả Q0.0 và Q0.1 đều ON
    }

    [Fact]
    public void S04_ImmediatePeripheralInvalidDirection_ReportsCompilerError_E_OP_001()
    {
        var prog = new PlcProgramModel();

        // NW1: đọc %Q0.0:P trên tiếp điểm (cấm) -> ghi %I0.0:P trên cuộn dây (cấm)
        var nw1 = new LadderNetwork { Title = "Invalid :P Directions" };
        prog.Networks.Add(nw1);
        var cBad = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.ContactNO);
        cBad.Operand = "%Q0.0:P";
        var qBad = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.CoilOut, cBad.Id);
        qBad.Operand = "%I0.0:P";

        var res = PlcProgramCompiler.Compile(prog);
        Assert.False(res.Success);
        var opErrors = res.Diagnostics.Where(d => d.IsError && d.Code == PlcDiagnosticCodes.OperandInvalidOrAccess).ToList();
        Assert.Equal(2, opErrors.Count);
        Assert.Contains(opErrors, d => d.NodeId == cBad.Id);
        Assert.Contains(opErrors, d => d.NodeId == qBad.Id);
    }

    [Fact]
    public void S09_ScanScheduler_DeterministicFixedCycles_BitExactAcrossTwoRuntimes()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "Deterministic Counter + TON" };
        prog.Networks.Add(nw);
        var cIn = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        cIn.Operand = "%I0.0";
        var ton = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.TimerTON, cIn.Id);
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Pt, "T#400ms", prog);
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Et, "%MD20", prog);
        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, ton.Id, PlcPinNames.Q);
        q.Operand = "%Q0.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt1 = new PlcRuntimeEngine();
        var rt2 = new PlcRuntimeEngine();
        rt1.PhysicalDi[0] = true;
        rt2.PhysicalDi[0] = true;

        int ran1 = rt1.Scheduler.StepFixedCycles(rt1, prog, 1.0); // 20 x 50ms = 1000ms
        int ran2 = rt2.Scheduler.StepFixedCycles(rt2, prog, 1.0);

        Assert.Equal(20, ran1);
        Assert.Equal(20, ran2);
        Assert.Equal(1000L, rt1.VirtualTimeMs);
        Assert.Equal(1000L, rt2.VirtualTimeMs);
        Assert.Equal(20L, rt1.Scheduler.ScanCount);
        Assert.Equal(rt1.Dq[0], rt2.Dq[0]);
        Assert.True(rt1.Dq[0]);
        Assert.Equal(
            rt1.ReadTypedValue("%MD20", PlcDataType.Time).AsTimeMs,
            rt2.ReadTypedValue("%MD20", PlcDataType.Time).AsTimeMs);
    }

    [Fact]
    public void S22_SingleWriterClock_StepFixedCyclesAccumulatesRemainder_AndDrivesClockMemory()
    {
        var prog = new PlcProgramModel
        {
            EnableClockMemory = true,
            ClockMemoryByte = 0,
            EnableSystemMemory = true,
            SystemMemoryByte = 1
        };
        var nw = new LadderNetwork { Title = "Clock Mirror" };
        prog.Networks.Add(nw);
        var cClk = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        cClk.Operand = "Clock_10Hz";
        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, cClk.Id);
        q.Operand = "%Q0.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine();
        rt.Scheduler.FixedCycleMs = 50;

        // 175 ms => 3 scans (150 ms) + dư 25 ms
        int s1 = rt.Scheduler.StepFixedCycles(rt, prog, 0.175);
        Assert.Equal(3, s1);
        Assert.Equal(150L, rt.VirtualTimeMs);
        Assert.Equal(3L, rt.Scheduler.ScanCount);
        Assert.Equal(25.0, rt.Scheduler.FractionalRemainderMs, 6);

        // Thêm 75 ms => tổng dư 100 ms => thêm 2 scans (tổng 250 ms, 5 scans)
        int s2 = rt.Scheduler.StepFixedCycles(rt, prog, 0.075);
        Assert.Equal(2, s2);
        Assert.Equal(250L, rt.VirtualTimeMs);
        Assert.Equal(5L, rt.Scheduler.ScanCount);
        Assert.Equal(0.0, rt.Scheduler.FractionalRemainderMs, 6);

        // Ở scan thứ 5 (t = 200 ms đầu scan), Clock_10Hz (chu kỳ 100 ms, bán chu kỳ 50 ms): 200ms / 50ms = 4 (chẵn -> HIGH)
        Assert.True(rt.ReadBit("Clock_10Hz"));
        Assert.True(rt.Dq[0]);

        // Scan thứ 6 (t = 250 ms đầu scan): 250ms / 50ms = 5 (lẻ -> LOW)
        rt.Scheduler.ExecuteSingleScan(rt, prog, 50L);
        Assert.Equal(300L, rt.VirtualTimeMs);
        Assert.Equal(6L, rt.Scheduler.ScanCount);
        Assert.False(rt.ReadBit("Clock_10Hz"));
        Assert.False(rt.Dq[0]);
    }

    [Fact]
    public void S25_TiaPortalSliceSyntax_PercentXBW_MatchesLegacyXbw_AndOutOfRangeReports_E_OP_001()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "CTRL_WORD", Address = "%MW20", DataType = "Word" });

        // NW1: ghi %MW20.%X0 = 1, %MW20.%X15 = 1, %MD24.%B3 = 16#AB, %MD24.%W1 = 16#1234
        var nw1 = new LadderNetwork { Title = "TIA Slice Write" };
        prog.Networks.Add(nw1);
        var qBit0 = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.CoilOut);
        qBit0.Operand = "%MW20.%X0";

        var qBit15 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.CoilOut);
        qBit15.Operand = "\"CTRL_WORD\".%X15";
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw1, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, qBit15);

        var mvByte = LadderGraphEditorService.CreateNode(prog, LadderElementKind.Move);
        LadderGraphEditorService.SetPinBinding(mvByte, PlcPinNames.In, "16#AB", prog);
        LadderGraphEditorService.SetPinBinding(mvByte, PlcPinNames.Out1, "%MD24.%B3", prog);
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw1, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, mvByte);

        var mvWord = LadderGraphEditorService.CreateNode(prog, LadderElementKind.Move);
        LadderGraphEditorService.SetPinBinding(mvWord, PlcPinNames.In, "16#1234", prog);
        LadderGraphEditorService.SetPinBinding(mvWord, PlcPinNames.Out1, "%MD28.%W1", prog);
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw1, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, mvWord);

        Assert.True(PlcProgramCompiler.Compile(prog).Success);
        Assert.Equal("%MW20.x0", PlcAddressHelper.NormalizeAddress("%MW20.%X0"));
        Assert.Equal("%MD24.b3", PlcAddressHelper.NormalizeAddress("%MD24.%B3"));
        Assert.Equal("%MD28.w1", PlcAddressHelper.NormalizeAddress("%MD28.%W1"));

        var rt = new PlcRuntimeEngine();
        rt.ExecuteScanCycle(prog, 50L);

        Assert.True(rt.ReadBit("%MW20.%X0"));
        Assert.True(rt.ReadBit("%MW20.x0"));
        Assert.True(rt.ReadBit("%MW20.%X15"));
        Assert.Equal(0x8001u, rt.ReadTypedValue("%MW20", PlcDataType.Word).AsRawUInt32);
        Assert.Equal(0xABu, rt.ReadTypedValue("%MD24.%B3", PlcDataType.Byte).AsRawUInt32);
        Assert.Equal(0x1234u, rt.ReadTypedValue("%MD28.%W1", PlcDataType.Word).AsRawUInt32);

        // Slice vượt biên (%MB20.%X8) phải phát lỗi E-OP-001
        var badProg = new PlcProgramModel();
        var badNw = new LadderNetwork { Title = "Out of range slice" };
        badProg.Networks.Add(badNw);
        var badContact = LadderGraphEditorService.AddSeriesNode(badNw, badProg, LadderElementKind.ContactNO);
        badContact.Operand = "%MB20.%X8";
        var qOut = LadderGraphEditorService.AddSeriesNode(badNw, badProg, LadderElementKind.CoilOut, badContact.Id);
        qOut.Operand = "%Q0.0";

        var badRes = PlcProgramCompiler.Compile(badProg);
        Assert.False(badRes.Success);
        Assert.Contains(badRes.Diagnostics, d => d.IsError && d.Code == PlcDiagnosticCodes.OperandInvalidOrAccess && d.NodeId == badContact.Id);
    }

    [Fact]
    public void S26_ImmediateWordAndForceTable_ForceWinsOverPeripheral_AndByteFlushIsolated()
    {
        var prog = new PlcProgramModel();
        prog.ForceEntries.Add(new PlcForceEntry { Address = "%I0.0:P", ForceValue = "TRUE", IsEnabled = true });
        prog.ForceEntries.Add(new PlcForceEntry { Address = "%Q0.0:P", ForceValue = "FALSE", IsEnabled = true });

        // NW1: MOVE 16#05 -> %QB0:P (bits 0 và 2), %Q1.0 = 1 (byte 1 ghi thường), MOVE %IW64:P -> %MW30
        var nw1 = new LadderNetwork { Title = "Immediate Byte + AI + Force" };
        prog.Networks.Add(nw1);

        var mvQ = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.Move);
        LadderGraphEditorService.SetPinBinding(mvQ, PlcPinNames.In, "16#05", prog);
        LadderGraphEditorService.SetPinBinding(mvQ, PlcPinNames.Out1, "%QB0:P", prog);

        var qByte1 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.CoilOut);
        qByte1.Operand = "%Q1.0";
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw1, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, qByte1);

        var mvAi = LadderGraphEditorService.CreateNode(prog, LadderElementKind.Move);
        LadderGraphEditorService.SetPinBinding(mvAi, PlcPinNames.In, "%IW64:P", prog);
        LadderGraphEditorService.SetPinBinding(mvAi, PlcPinNames.Out1, "%MW30", prog);
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw1, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, mvAi);

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine();
        Assert.True(rt.ApplyForceTable(prog, out _));
        rt.PhysicalDi[0] = false;
        rt.PhysicalAi[0] = 13824;

        bool dq0InPhase2 = true;
        bool dq2InPhase2 = false;
        bool dq8InPhase2 = true;
        rt.OnAfterNetworkExecuted = netIdx =>
        {
            if (netIdx == 0)
            {
                dq0InPhase2 = rt.PhysicalDq[0];
                dq2InPhase2 = rt.PhysicalDq[2];
                dq8InPhase2 = rt.PhysicalDq[8]; // %Q1.0 (byte 1) không bị %QB0:P xả sớm
            }
        };

        rt.ExecuteScanCycle(prog, 50L);

        Assert.True(rt.ReadBit("%I0.0:P"));  // Force TRUE thắng PhysicalDi[0]=false
        Assert.False(dq0InPhase2);           // Force FALSE thắng %QB0:P bit 0
        Assert.True(dq2InPhase2);            // %QB0:P xả ngay bit 2 trong Pha 2
        Assert.False(dq8InPhase2);           // %Q1.0 chưa xả trước Pha 3
        Assert.True(rt.PhysicalDq[8]);       // %Q1.0 bật sau Pha 3
        Assert.Equal(13824, rt.ReadWordOrConstant("%MW30"));
    }

    // =========================================================================
    // BATCH B2: EN / ENO GIỮ NGUYÊN OUT CŨ ([VERIFY-01] A, BH-06..09)
    // Tests: S05, S06, S07, S08, S24
    // =========================================================================

    [Fact]
    public void S05_EnFalse_SkipsExecution_PreservesOut_AndBlocksDownstreamEno()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "EN=0 ADD + MOVE" };
        prog.Networks.Add(nw);

        var cEn = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        cEn.Operand = "%I0.0";
        var add = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.MathAdd, cEn.Id);
        add.DataType = "Int";
        LadderGraphEditorService.SetPinBinding(add, PlcPinNames.In1, "10", prog);
        LadderGraphEditorService.SetPinBinding(add, PlcPinNames.In2, "20", prog);
        LadderGraphEditorService.SetPinBinding(add, PlcPinNames.Out, "%MW10", prog);

        var mov = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.Move, add.Id, PlcPinNames.Eno);
        LadderGraphEditorService.SetPinBinding(mov, PlcPinNames.In, "999", prog);
        LadderGraphEditorService.SetPinBinding(mov, PlcPinNames.Out1, "%MW12", prog);

        var qEno = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, mov.Id, PlcPinNames.Eno);
        qEno.Operand = "%Q0.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine();
        rt.WriteNumber("%MW10", 123);
        rt.WriteNumber("%MW12", 456);
        rt.PhysicalDi[0] = false;

        rt.ExecuteScanCycle(prog, 50L);

        Assert.Equal(123, rt.ReadWordOrConstant("%MW10"));
        Assert.Equal(456, rt.ReadWordOrConstant("%MW12"));
        Assert.False(rt.GetLivePinState(add.Id, PlcPinNames.Eno));
        Assert.False(rt.Dq[0]);
        Assert.Equal(0, rt.LastErrorCode);
    }

    [Fact]
    public void S06_DivByZeroInt_SetsEnoFalse_Error0x8201_AndPreservesPreviousOut()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "DIV Int by Zero" };
        prog.Networks.Add(nw);

        var div = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.MathDiv);
        div.DataType = "Int";
        LadderGraphEditorService.SetPinBinding(div, PlcPinNames.In1, "100", prog);
        LadderGraphEditorService.SetPinBinding(div, PlcPinNames.In2, "0", prog);
        LadderGraphEditorService.SetPinBinding(div, PlcPinNames.Out, "%MW10", prog);

        var qEno = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, div.Id, PlcPinNames.Eno);
        qEno.Operand = "%Q0.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine();
        rt.WriteNumber("%MW10", 77); // Giá trị OUT cũ phải được bảo toàn theo [VERIFY-01] A
        rt.ExecuteScanCycle(prog, 50L);

        Assert.False(rt.GetLivePinState(div.Id, PlcPinNames.Eno));
        Assert.False(rt.Dq[0]);
        Assert.Equal(0x8201, rt.LastErrorCode);
        Assert.Equal(77, rt.ReadWordOrConstant("%MW10"));
        Assert.False(rt.CpuStopRequested);
    }

    [Fact]
    public void S07_IntOverflowAddAndSub_SetsEnoFalse_Error0x8203_AndPreservesPreviousOut()
    {
        var prog = new PlcProgramModel();

        // NW1: ADD Int tràn dương (30000 + 10000 > 32767)
        var nw1 = new LadderNetwork { Title = "ADD Int Overflow" };
        prog.Networks.Add(nw1);
        var add = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.MathAdd);
        add.DataType = "Int";
        LadderGraphEditorService.SetPinBinding(add, PlcPinNames.In1, "30000", prog);
        LadderGraphEditorService.SetPinBinding(add, PlcPinNames.In2, "10000", prog);
        LadderGraphEditorService.SetPinBinding(add, PlcPinNames.Out, "%MW10", prog);
        var q1 = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.CoilOut, add.Id, PlcPinNames.Eno);
        q1.Operand = "%Q0.0";

        // NW2: SUB Int tràn âm (-30000 - 10000 < -32768)
        var nw2 = new LadderNetwork { Title = "SUB Int Underflow" };
        prog.Networks.Add(nw2);
        var sub = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.MathSub);
        sub.DataType = "Int";
        LadderGraphEditorService.SetPinBinding(sub, PlcPinNames.In1, "-30000", prog);
        LadderGraphEditorService.SetPinBinding(sub, PlcPinNames.In2, "10000", prog);
        LadderGraphEditorService.SetPinBinding(sub, PlcPinNames.Out, "%MW12", prog);
        var q2 = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.CoilOut, sub.Id, PlcPinNames.Eno);
        q2.Operand = "%Q0.1";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine();
        rt.WriteNumber("%MW10", 55);
        rt.WriteNumber("%MW12", -66);
        rt.ExecuteScanCycle(prog, 50L);

        Assert.False(rt.GetLivePinState(add.Id, PlcPinNames.Eno));
        Assert.False(rt.GetLivePinState(sub.Id, PlcPinNames.Eno));
        Assert.False(rt.Dq[0]);
        Assert.False(rt.Dq[1]);
        Assert.Equal(0x8203, rt.LastErrorCode);
        Assert.Equal(55, rt.ReadWordOrConstant("%MW10"));
        Assert.Equal(-66, rt.ReadWordOrConstant("%MW12"));
        Assert.False(rt.CpuStopRequested);
    }

    [Fact]
    public void S08_InvalidDbAccessAtRuntime_SetsEnoFalse_Error0x8205_PreservesOut_AndDoesNotStopCpu()
    {
        var prog = new PlcProgramModel();
        var optDb = prog.CreateDataBlock(10, "MotorDB", PlcDataBlockKind.Global, isOptimized: true);
        optDb.Fields.Add(new PlcDbField { Name = "Speed", DataType = "Int" });

        // NW1: MOVE từ %DB10.DBW0 (bị cấm trên Optimized DB -> E-DB-001) sang %MW12 -> ENO=0, 0x8205, giữ %MW12=88
        var nw1 = new LadderNetwork { Title = "MOVE from invalid Optimized DB offset" };
        prog.Networks.Add(nw1);
        var mov = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.Move);
        LadderGraphEditorService.SetPinBinding(mov, PlcPinNames.In, "%DB10.DBW0", prog);
        LadderGraphEditorService.SetPinBinding(mov, PlcPinNames.Out1, "%MW12", prog);
        var q1 = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.CoilOut, mov.Id, PlcPinNames.Eno);
        q1.Operand = "%Q0.0";

        // NW2: nhánh độc lập khác vẫn thực thi bình thường
        var nw2 = new LadderNetwork { Title = "Independent branch still runs" };
        prog.Networks.Add(nw2);
        var q2 = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.CoilOut);
        q2.Operand = "%Q0.1";

        var rt = new PlcRuntimeEngine();
        rt.WriteNumber("%MW12", 88);
        rt.ExecuteScanCycle(prog, 50L);

        Assert.False(rt.GetLivePinState(mov.Id, PlcPinNames.Eno));
        Assert.False(rt.Dq[0]);
        Assert.True(rt.Dq[1]);
        Assert.Equal(0x8205, rt.LastErrorCode);
        Assert.Equal(88, rt.ReadWordOrConstant("%MW12"));
        Assert.False(rt.CpuStopRequested);
    }

    [Fact]
    public void S24_EnEnoMathCalcConvert_RealDivZero_NanInf_Overflow_AlwaysPreserveOut()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "R_DIV_OUT", Address = "%MD20", DataType = "Real" });
        prog.Tags.Add(new PlcTagEntry { Name = "R_INF_IN", Address = "%MD24", DataType = "Real" });
        prog.Tags.Add(new PlcTagEntry { Name = "R_INF_OUT", Address = "%MD28", DataType = "Real" });
        prog.Tags.Add(new PlcTagEntry { Name = "R_NAN_IN", Address = "%MD32", DataType = "Real" });
        prog.Tags.Add(new PlcTagEntry { Name = "R_NAN_OUT", Address = "%MD36", DataType = "Real" });
        prog.Tags.Add(new PlcTagEntry { Name = "CALC_OUT", Address = "%MW40", DataType = "Int" });
        prog.Tags.Add(new PlcTagEntry { Name = "CONV_SRC", Address = "%MD44", DataType = "DInt" });
        prog.Tags.Add(new PlcTagEntry { Name = "CONV_OUT", Address = "%MW48", DataType = "Int" });

        // NW1: Real DIV 0.0 -> ENO=0, 0x8201, giữ R_DIV_OUT cũ
        var nw1 = new LadderNetwork { Title = "Real DIV 0.0" };
        prog.Networks.Add(nw1);
        var rDiv = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.MathDiv);
        rDiv.DataType = "Real";
        LadderGraphEditorService.SetPinBinding(rDiv, PlcPinNames.In1, "12.5", prog);
        LadderGraphEditorService.SetPinBinding(rDiv, PlcPinNames.In2, "0.0", prog);
        LadderGraphEditorService.SetPinBinding(rDiv, PlcPinNames.Out, "%MD20", prog);
        var q1 = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.CoilOut, rDiv.Id, PlcPinNames.Eno);
        q1.Operand = "%Q0.0";

        // NW2: Real MUL tạo +Infinity (3e38 * 10.0) -> ENO=0, 0x8203, giữ R_INF_OUT cũ
        var nw2 = new LadderNetwork { Title = "Real MUL Infinity" };
        prog.Networks.Add(nw2);
        var rMul = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.MathMul);
        rMul.DataType = "Real";
        LadderGraphEditorService.SetPinBinding(rMul, PlcPinNames.In1, "%MD24", prog);
        LadderGraphEditorService.SetPinBinding(rMul, PlcPinNames.In2, "10.0", prog);
        LadderGraphEditorService.SetPinBinding(rMul, PlcPinNames.Out, "%MD28", prog);
        var q2 = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.CoilOut, rMul.Id, PlcPinNames.Eno);
        q2.Operand = "%Q0.1";

        // NW3: Real ADD với NaN -> ENO=0, 0x8203, giữ R_NAN_OUT cũ
        var nw3 = new LadderNetwork { Title = "Real ADD NaN" };
        prog.Networks.Add(nw3);
        var rNan = LadderGraphEditorService.AddSeriesNode(nw3, prog, LadderElementKind.MathAdd);
        rNan.DataType = "Real";
        LadderGraphEditorService.SetPinBinding(rNan, PlcPinNames.In1, "%MD32", prog);
        LadderGraphEditorService.SetPinBinding(rNan, PlcPinNames.In2, "1.0", prog);
        LadderGraphEditorService.SetPinBinding(rNan, PlcPinNames.Out, "%MD36", prog);
        var q3 = LadderGraphEditorService.AddSeriesNode(nw3, prog, LadderElementKind.CoilOut, rNan.Id, PlcPinNames.Eno);
        q3.Operand = "%Q0.2";

        // NW4: CALCULATE chia 0 -> ENO=0, giữ CALC_OUT cũ
        var nw4 = new LadderNetwork { Title = "CALCULATE div 0" };
        prog.Networks.Add(nw4);
        var calc = LadderGraphEditorService.AddSeriesNode(nw4, prog, LadderElementKind.Calculate);
        calc.DataType = "Int";
        calc.Expression = "IN1 / IN2";
        LadderGraphEditorService.SetPinBinding(calc, PlcPinNames.In1, "10", prog);
        LadderGraphEditorService.SetPinBinding(calc, PlcPinNames.In2, "0", prog);
        LadderGraphEditorService.SetPinBinding(calc, PlcPinNames.Out, "%MW40", prog);
        var q4 = LadderGraphEditorService.AddSeriesNode(nw4, prog, LadderElementKind.CoilOut, calc.Id, PlcPinNames.Eno);
        q4.Operand = "%Q0.3";

        // NW5: CONVERT DInt (40000) -> Int tràn -> ENO=0, giữ CONV_OUT cũ
        var nw5 = new LadderNetwork { Title = "CONVERT DInt to Int overflow" };
        prog.Networks.Add(nw5);
        var conv = LadderGraphEditorService.AddSeriesNode(nw5, prog, LadderElementKind.Convert);
        conv.DataType = "Int";
        LadderGraphEditorService.SetPinBinding(conv, PlcPinNames.In, "%MD44", prog);
        LadderGraphEditorService.SetPinBinding(conv, PlcPinNames.Out, "%MW48", prog);
        var q5 = LadderGraphEditorService.AddSeriesNode(nw5, prog, LadderElementKind.CoilOut, conv.Id, PlcPinNames.Eno);
        q5.Operand = "%Q0.4";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine();
        rt.WriteTypedValue("%MD20", PlcValue.FromReal(42.5f));
        rt.WriteTypedValue("%MD24", PlcValue.FromReal(3.0e38f));
        rt.WriteTypedValue("%MD28", PlcValue.FromReal(9.5f));
        rt.WriteTypedValue("%MD32", PlcValue.FromRawBits(0x7FC00000u, PlcDataType.Real)); // IEEE-754 NaN
        rt.WriteTypedValue("%MD36", PlcValue.FromReal(-3.25f));
        rt.WriteNumber("%MW40", 321);
        rt.WriteTypedValue("%MD44", PlcValue.FromDInt(40000));
        rt.WriteNumber("%MW48", 654);

        rt.ExecuteScanCycle(prog, 50L);

        Assert.False(rt.Dq[0]);
        Assert.False(rt.Dq[1]);
        Assert.False(rt.Dq[2]);
        Assert.False(rt.Dq[3]);
        Assert.False(rt.Dq[4]);
        Assert.Equal(42.5, rt.ReadTypedValue("%MD20", PlcDataType.Real).AsDouble, 4);
        Assert.Equal(9.5, rt.ReadTypedValue("%MD28", PlcDataType.Real).AsDouble, 4);
        Assert.Equal(-3.25, rt.ReadTypedValue("%MD36", PlcDataType.Real).AsDouble, 4);
        Assert.Equal(321, rt.ReadWordOrConstant("%MW40"));
        Assert.Equal(654, rt.ReadWordOrConstant("%MW48"));
    }

    // =========================================================================
    // BATCH B3: IEC TIMER ON-CALL (TON/TOF/TP/TONR) & IEC COUNTER (CTU/CTD/CTUD)
    // Tests: S10, S11, S12, S13, S14, S15, S16, S17, S23, S28
    // =========================================================================

    [Fact]
    public void S10_TimerTonOnCall_SkippedByJumpFor400ms_ReachesPtAt500ms()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "TON_ET", Address = "%MD16", DataType = "Time" });

        // NW1: %I0.1 -> JMP "LBL_SKIP"
        var nw1 = new LadderNetwork { Title = "NW1 Conditional Jump" };
        prog.Networks.Add(nw1);
        var cJmp = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.ContactNO);
        cJmp.Operand = "%I0.1";
        var jmp = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.Jump, cJmp.Id);
        jmp.Operand = "LBL_SKIP";

        // NW2: %I0.0 -> TON(%DB1, PT=T#500ms, ET=%MD16) -> %Q0.0
        var nw2 = new LadderNetwork { Title = "NW2 TON On-Call" };
        prog.Networks.Add(nw2);
        var cIn = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.ContactNO);
        cIn.Operand = "%I0.0";
        var ton = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.TimerTON, cIn.Id);
        ton.Operand = "%DB1";
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Pt, "T#500ms", prog);
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Et, "%MD16", prog);
        var q = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.CoilOut, ton.Id, PlcPinNames.Q);
        q.Operand = "%Q0.0";

        // NW3: LBL_SKIP -> %M10.0
        var nw3 = new LadderNetwork { Title = "NW3 Label Target" };
        prog.Networks.Add(nw3);
        var lbl = LadderGraphEditorService.AddSeriesNode(nw3, prog, LadderElementKind.Label);
        lbl.Operand = "LBL_SKIP";
        var mDone = LadderGraphEditorService.AddSeriesNode(nw3, prog, LadderElementKind.CoilOut, lbl.Id);
        mDone.Operand = "%M10.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine();
        // t = 50ms: khởi động TON (StartVirtualTimeMs = 0ms, ET = 50ms, Q = false)
        rt.PhysicalDi[0] = true;
        rt.PhysicalDi[1] = false;
        rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(50L, rt.VirtualTimeMs);
        Assert.False(rt.PhysicalDq[0]);
        Assert.Equal(50, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Bỏ qua TON bằng JMP suốt 400ms (8 vòng quét x 50ms => VirtualTimeMs = 450ms)
        rt.PhysicalDi[1] = true;
        for (int i = 0; i < 8; i++)
            rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(450L, rt.VirtualTimeMs);
        Assert.Equal(50, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs); // Chưa được gọi lại

        // Tại t = 500ms: bỏ JMP, gọi lại TON -> tính on-call (500 - 0 = 500ms) => ET = 500ms, Q = true
        rt.PhysicalDi[1] = false;
        rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(500L, rt.VirtualTimeMs);
        Assert.True(rt.PhysicalDq[0]);
        Assert.Equal(500, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);
    }

    [Fact]
    public void S11_TimerTon_RisingEdgeAccumulationDynamicPtAndResetOnInZero()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "PT_VAR", Address = "%MD12", DataType = "Time" });
        prog.Tags.Add(new PlcTagEntry { Name = "ET_VAR", Address = "%MD16", DataType = "Time" });

        var nw = new LadderNetwork { Title = "TON S11" };
        prog.Networks.Add(nw);
        var cIn = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        cIn.Operand = "%I0.0";
        var ton = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.TimerTON, cIn.Id);
        ton.Operand = "%DB1";
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Pt, "%MD12", prog);
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Et, "%MD16", prog);
        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, ton.Id, PlcPinNames.Q);
        q.Operand = "%Q0.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine();
        rt.WriteTypedValue("%MD12", PlcValue.FromTimeMs(300));

        // Sườn lên IN: 0 -> 1 với delta=100ms ([VERIFY-02] A: ET = 100ms ngay vòng đầu)
        rt.PhysicalDi[0] = true;
        rt.ExecuteScanCycle(prog, 100L);
        Assert.False(rt.PhysicalDq[0]);
        Assert.Equal(100, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Tích lũy thêm 100ms -> 200ms (chưa đạt 300ms)
        rt.ExecuteScanCycle(prog, 100L);
        Assert.False(rt.PhysicalDq[0]);
        Assert.Equal(200, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Tích lũy thêm 100ms -> 300ms => Q = true
        rt.ExecuteScanCycle(prog, 100L);
        Assert.True(rt.PhysicalDq[0]);
        Assert.Equal(300, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Đổi động PT lên 500ms -> Q hạ xuống false cho tới khi đạt 500ms
        rt.WriteTypedValue("%MD12", PlcValue.FromTimeMs(500));
        rt.ExecuteScanCycle(prog, 100L); // 400ms < 500ms
        Assert.False(rt.PhysicalDq[0]);
        Assert.Equal(400, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        rt.ExecuteScanCycle(prog, 100L); // 500ms >= 500ms
        Assert.True(rt.PhysicalDq[0]);
        Assert.Equal(500, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Hạ IN = 0 -> lập tức xóa ET = 0, Q = 0
        rt.PhysicalDi[0] = false;
        rt.ExecuteScanCycle(prog, 50L);
        Assert.False(rt.PhysicalDq[0]);
        Assert.Equal(0, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);
    }

    [Fact]
    public void S12_TimerTof_FallingEdgeRetriggerResetsEtAndExpiresAt300ms()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "TOF_ET", Address = "%MD16", DataType = "Time" });

        var nw = new LadderNetwork { Title = "TOF S12" };
        prog.Networks.Add(nw);
        var cIn = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        cIn.Operand = "%I0.0";
        var tof = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.TimerTOF, cIn.Id);
        tof.Operand = "%DB1";
        LadderGraphEditorService.SetPinBinding(tof, PlcPinNames.Pt, "T#300ms", prog);
        LadderGraphEditorService.SetPinBinding(tof, PlcPinNames.Et, "%MD16", prog);
        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, tof.Id, PlcPinNames.Q);
        q.Operand = "%Q0.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine();
        // IN = 1 -> Q = 1, ET = 0
        rt.PhysicalDi[0] = true;
        rt.ExecuteScanCycle(prog, 50L);
        Assert.True(rt.PhysicalDq[0]);
        Assert.Equal(0, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // IN = 0 (cạnh xuống -> chốt StartVirtualTimeMs = nowMs, ET = 0, Q = 1)
        rt.PhysicalDi[0] = false;
        rt.ExecuteScanCycle(prog, 50L);
        Assert.True(rt.PhysicalDq[0]);
        Assert.Equal(0, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Đếm 150ms -> ET = 150ms, Q vẫn = 1
        rt.ExecuteScanCycle(prog, 150L);
        Assert.True(rt.PhysicalDq[0]);
        Assert.Equal(150, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Bật lại IN = 1 giữa chừng -> xóa ET = 0, giữ Q = 1
        rt.PhysicalDi[0] = true;
        rt.ExecuteScanCycle(prog, 50L);
        Assert.True(rt.PhysicalDq[0]);
        Assert.Equal(0, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Hạ lại IN = 0 và đếm đủ 300ms -> Q = 0, ET = 300ms
        rt.PhysicalDi[0] = false;
        rt.ExecuteScanCycle(prog, 50L); // cạnh xuống: ET = 0, Q = 1
        Assert.True(rt.PhysicalDq[0]);
        rt.ExecuteScanCycle(prog, 200L); // ET = 200, Q = 1
        Assert.True(rt.PhysicalDq[0]);
        Assert.Equal(200, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);
        rt.ExecuteScanCycle(prog, 100L); // ET = 300, Q = 0
        Assert.False(rt.PhysicalDq[0]);
        Assert.Equal(300, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);
    }

    [Fact]
    public void S13_TimerTp_LatchedPtIgnoresMidPulseChangeAndVerify03AOnExpiry()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "TP_PT", Address = "%MD12", DataType = "Time" });
        prog.Tags.Add(new PlcTagEntry { Name = "TP_ET", Address = "%MD16", DataType = "Time" });

        var nw = new LadderNetwork { Title = "TP S13" };
        prog.Networks.Add(nw);
        var cIn = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        cIn.Operand = "%I0.0";
        var tp = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.TimerTP, cIn.Id);
        tp.Operand = "%DB1";
        LadderGraphEditorService.SetPinBinding(tp, PlcPinNames.Pt, "%MD12", prog);
        LadderGraphEditorService.SetPinBinding(tp, PlcPinNames.Et, "%MD16", prog);
        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, tp.Id, PlcPinNames.Q);
        q.Operand = "%Q0.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        // Kịch bản 1: IN hạ xuống 0 giữa xung -> đúng lượt hết xung (300ms), [VERIFY-03] A reset ngay ET = 0
        var rt1 = new PlcRuntimeEngine();
        rt1.WriteTypedValue("%MD12", PlcValue.FromTimeMs(300));
        rt1.PhysicalDi[0] = true;
        rt1.ExecuteScanCycle(prog, 50L); // cạnh lên: chốt PT=300ms, Q=1, ET=0
        Assert.True(rt1.PhysicalDq[0]);
        Assert.Equal(0, rt1.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Sau 100ms: hạ IN=0 và đổi PT sang 1000ms giữa xung -> xung vẫn chạy theo PT đã chốt = 300ms
        rt1.PhysicalDi[0] = false;
        rt1.WriteTypedValue("%MD12", PlcValue.FromTimeMs(1000));
        rt1.ExecuteScanCycle(prog, 100L);
        Assert.True(rt1.PhysicalDq[0]);
        Assert.Equal(100, rt1.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Đúng lượt hết xung t = 300ms với IN = 0 -> Q = false và ET = 0 ngay lập tức ([VERIFY-03] A)
        rt1.ExecuteScanCycle(prog, 200L);
        Assert.False(rt1.PhysicalDq[0]);
        Assert.Equal(0, rt1.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Kịch bản 2: IN giữ bằng 1 qua thời điểm hết xung -> giữ ET = 300ms đến khi IN = 0
        var rt2 = new PlcRuntimeEngine();
        rt2.WriteTypedValue("%MD12", PlcValue.FromTimeMs(300));
        rt2.PhysicalDi[0] = true;
        rt2.ExecuteScanCycle(prog, 50L); // cạnh lên: Q=1, ET=0
        rt2.ExecuteScanCycle(prog, 300L); // hết xung khi IN=1 -> Q=0, ET=300ms
        Assert.False(rt2.PhysicalDq[0]);
        Assert.Equal(300, rt2.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Hạ IN = 0 -> xóa ET = 0
        rt2.PhysicalDi[0] = false;
        rt2.ExecuteScanCycle(prog, 50L);
        Assert.False(rt2.PhysicalDq[0]);
        Assert.Equal(0, rt2.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);
    }

    [Fact]
    public void S14_TimerTonr_RetainsOnPauseReachesPtAndResetHasPriorityOverIn()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "TONR_ET", Address = "%MD16", DataType = "Time" });

        var nw = new LadderNetwork { Title = "TONR S14" };
        prog.Networks.Add(nw);
        var cIn = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        cIn.Operand = "%I0.0";
        var tonr = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.TimerTONR, cIn.Id);
        tonr.Operand = "%DB1";
        LadderGraphEditorService.SetPinBinding(tonr, PlcPinNames.Pt, "T#500ms", prog);
        LadderGraphEditorService.SetPinBinding(tonr, PlcPinNames.Et, "%MD16", prog);
        var cR = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cR.Operand = "%I0.1";
        LadderGraphEditorService.AttachBranchToPin(nw, tonr.Id, PlcPinNames.R, [cR]);
        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, tonr.Id, PlcPinNames.Q);
        q.Operand = "%Q0.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine();
        // Chạy IN=1 trong 200ms (4 x 50ms)
        rt.PhysicalDi[0] = true;
        for (int i = 0; i < 4; i++) rt.ExecuteScanCycle(prog, 50L);
        Assert.False(rt.PhysicalDq[0]);
        Assert.Equal(200, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Tạm dừng IN=0 trong 200ms -> giữ nguyên ET=200ms
        rt.PhysicalDi[0] = false;
        for (int i = 0; i < 4; i++) rt.ExecuteScanCycle(prog, 50L);
        Assert.False(rt.PhysicalDq[0]);
        Assert.Equal(200, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Chạy tiếp IN=1 thêm 300ms (6 x 50ms) -> tổng 500ms => Q=1, ET=500ms
        rt.PhysicalDi[0] = true;
        for (int i = 0; i < 6; i++) rt.ExecuteScanCycle(prog, 50L);
        Assert.True(rt.PhysicalDq[0]);
        Assert.Equal(500, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Kích R=1 ngay khi IN vẫn đang bằng 1 -> R ưu tiên tuyệt đối => ET=0, Q=0
        rt.PhysicalDi[1] = true;
        rt.ExecuteScanCycle(prog, 50L);
        Assert.False(rt.PhysicalDq[0]);
        Assert.Equal(0, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);
    }

    [Fact]
    public void S15_CounterCtu_RisingEdgeOnly_ResetPriority_AndMaxClamping()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "CTU S15" };
        prog.Networks.Add(nw);

        var cCu = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        cCu.Operand = "%I0.0";
        var ctu = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CounterCTU, cCu.Id);
        ctu.Operand = "%DB1";
        ctu.DataType = "Int";
        LadderGraphEditorService.SetPinBinding(ctu, PlcPinNames.Pv, "3", prog);
        LadderGraphEditorService.SetPinBinding(ctu, PlcPinNames.Cv, "%MW10", prog);
        var cR = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cR.Operand = "%I0.1";
        LadderGraphEditorService.AttachBranchToPin(nw, ctu.Id, PlcPinNames.R, [cR]);
        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, ctu.Id, PlcPinNames.Q);
        q.Operand = "%Q0.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine();

        // Giữ CU = 1 liên tục 3 vòng quét -> chỉ đếm 1 lần ở sườn lên đầu tiên
        rt.PhysicalDi[0] = true;
        rt.ExecuteScanCycle(prog, 50L);
        rt.ExecuteScanCycle(prog, 50L);
        rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(1, rt.ReadWordOrConstant("%MW10"));
        Assert.False(rt.PhysicalDq[0]);

        // Tạo thêm 2 sườn lên nữa -> CV = 3, Q = true
        rt.PhysicalDi[0] = false; rt.ExecuteScanCycle(prog, 50L);
        rt.PhysicalDi[0] = true;  rt.ExecuteScanCycle(prog, 50L); // CV = 2
        rt.PhysicalDi[0] = false; rt.ExecuteScanCycle(prog, 50L);
        rt.PhysicalDi[0] = true;  rt.ExecuteScanCycle(prog, 50L); // CV = 3
        Assert.Equal(3, rt.ReadWordOrConstant("%MW10"));
        Assert.True(rt.PhysicalDq[0]);

        // Kích đồng thời R = 1 và cạnh lên CU -> R thắng (CV = 0, Q = false)
        rt.PhysicalDi[0] = false; rt.ExecuteScanCycle(prog, 50L);
        rt.PhysicalDi[0] = true;
        rt.PhysicalDi[1] = true;
        rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(0, rt.ReadWordOrConstant("%MW10"));
        Assert.False(rt.PhysicalDq[0]);

        // Kiểm tra kẹp ngưỡng trên Int.MaxValue = 32767
        rt.PhysicalDi[1] = false;
        rt.PhysicalDi[0] = false; rt.ExecuteScanCycle(prog, 50L);
        rt.CounterDbs["%DB1"].Cv = short.MaxValue;
        rt.PhysicalDi[0] = true; rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(short.MaxValue, rt.CounterDbs["%DB1"].Cv);
        Assert.Equal(short.MaxValue, rt.ReadWordOrConstant("%MW10"));
    }

    [Fact]
    public void S16_CounterCtd_UIntLoadPriority_AndZeroFloorClamping()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "CTD_CV", Address = "%MW10", DataType = "UInt" });

        var nw = new LadderNetwork { Title = "CTD S16" };
        prog.Networks.Add(nw);

        var cCd = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        cCd.Operand = "%I0.0";
        var ctd = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CounterCTD, cCd.Id);
        ctd.Operand = "%DB1";
        ctd.DataType = "UInt";
        LadderGraphEditorService.SetPinBinding(ctd, PlcPinNames.Pv, "2", prog);
        LadderGraphEditorService.SetPinBinding(ctd, PlcPinNames.Cv, "%MW10", prog);
        var cLd = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cLd.Operand = "%I0.1";
        LadderGraphEditorService.AttachBranchToPin(nw, ctd.Id, PlcPinNames.Ld, [cLd]);
        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, ctd.Id, PlcPinNames.Q);
        q.Operand = "%Q0.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine();
        // LD = 1 -> nạp CV = 2, QD = false
        rt.PhysicalDi[1] = true;
        rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(2L, rt.CounterDbs["%DB1"].Cv);
        Assert.False(rt.PhysicalDq[0]);

        // 3 sườn lên CD: 2 -> 1 -> 0 -> kẹp ở 0 (QD = true)
        rt.PhysicalDi[1] = false;
        rt.PhysicalDi[0] = true;  rt.ExecuteScanCycle(prog, 50L); // CV = 1
        Assert.Equal(1L, rt.CounterDbs["%DB1"].Cv);
        Assert.False(rt.PhysicalDq[0]);

        rt.PhysicalDi[0] = false; rt.ExecuteScanCycle(prog, 50L);
        rt.PhysicalDi[0] = true;  rt.ExecuteScanCycle(prog, 50L); // CV = 0, QD = true
        Assert.Equal(0L, rt.CounterDbs["%DB1"].Cv);
        Assert.True(rt.PhysicalDq[0]);

        rt.PhysicalDi[0] = false; rt.ExecuteScanCycle(prog, 50L);
        rt.PhysicalDi[0] = true;  rt.ExecuteScanCycle(prog, 50L); // vẫn kẹp ở 0
        Assert.Equal(0L, rt.CounterDbs["%DB1"].Cv);
        Assert.True(rt.PhysicalDq[0]);

        // Kích đồng thời LD = 1 và sườn lên CD -> LD ưu tiên hơn CD (CV = 2)
        rt.PhysicalDi[0] = false; rt.ExecuteScanCycle(prog, 50L);
        rt.PhysicalDi[0] = true;
        rt.PhysicalDi[1] = true;
        rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(2L, rt.CounterDbs["%DB1"].Cv);
        Assert.False(rt.PhysicalDq[0]);
    }

    [Fact]
    public void S17_CounterCtud_SIntSimultaneousCancel_Clamping_AndResetOverLoad()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "CTUD_CV", Address = "%MB10", DataType = "SInt" });

        var nw = new LadderNetwork { Title = "CTUD S17" };
        prog.Networks.Add(nw);

        var cCu = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        cCu.Operand = "%I0.0";
        var ctud = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CounterCTUD, cCu.Id);
        ctud.Operand = "%DB1";
        ctud.DataType = "SInt";
        LadderGraphEditorService.SetPinBinding(ctud, PlcPinNames.Pv, "2", prog);
        LadderGraphEditorService.SetPinBinding(ctud, PlcPinNames.Cv, "%MB10", prog);

        var cCd = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO); cCd.Operand = "%I0.1";
        var cR  = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO); cR.Operand  = "%I0.2";
        var cLd = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO); cLd.Operand = "%I0.3";
        LadderGraphEditorService.AttachBranchToPin(nw, ctud.Id, PlcPinNames.Cd, [cCd]);
        LadderGraphEditorService.AttachBranchToPin(nw, ctud.Id, PlcPinNames.R,  [cR]);
        LadderGraphEditorService.AttachBranchToPin(nw, ctud.Id, PlcPinNames.Ld, [cLd]);

        var qQu = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, ctud.Id, PlcPinNames.Qu);
        qQu.Operand = "%Q0.0";
        var qQd = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, ctud.Id, PlcPinNames.Qd);
        qQd.Operand = "%Q0.1";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine();
        // Nạp PV = 2
        rt.PhysicalDi[3] = true;
        rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(2L, rt.CounterDbs["%DB1"].Cv);
        Assert.True(rt.PhysicalDq[0]);  // QU = true (2 >= 2)
        Assert.False(rt.PhysicalDq[1]); // QD = false

        // Sườn lên CU và CD đồng thời -> triệt tiêu nhau, CV giữ nguyên = 2
        rt.PhysicalDi[3] = false;
        rt.PhysicalDi[0] = true;
        rt.PhysicalDi[1] = true;
        rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(2L, rt.CounterDbs["%DB1"].Cv);

        // Kẹp ngưỡng trên SInt (+127)
        rt.PhysicalDi[0] = false; rt.PhysicalDi[1] = false; rt.ExecuteScanCycle(prog, 50L);
        rt.CounterDbs["%DB1"].Cv = sbyte.MaxValue;
        rt.PhysicalDi[0] = true; rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(sbyte.MaxValue, rt.CounterDbs["%DB1"].Cv);

        // Kẹp ngưỡng dưới SInt (-128)
        rt.PhysicalDi[0] = false; rt.ExecuteScanCycle(prog, 50L);
        rt.CounterDbs["%DB1"].Cv = sbyte.MinValue;
        rt.PhysicalDi[1] = true; rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(sbyte.MinValue, rt.CounterDbs["%DB1"].Cv);
        Assert.True(rt.PhysicalDq[1]); // QD = true (-128 <= 0)

        // [VERIFY-04] A: R = 1 đồng thời LD = 1 -> R ưu tiên tuyệt đối => CV = 0
        rt.PhysicalDi[1] = false;
        rt.PhysicalDi[2] = true;
        rt.PhysicalDi[3] = true;
        rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(0L, rt.CounterDbs["%DB1"].Cv);
        Assert.Equal(0, (sbyte)rt.ReadTypedValue("%MB10", PlcDataType.SInt).AsInt64);
    }

    [Fact]
    public void S23_TimerCalledTwiceInSameScan_DoesNotDoubleCountEt()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "TON_ET", Address = "%MD16", DataType = "Time" });
        prog.Tags.Add(new PlcTagEntry { Name = "TP_ET", Address = "%MD20", DataType = "Time" });

        // Tạo FC1 chứa TON(%DB1, PT=T#500ms) và TP(%DB2, PT=T#500ms)
        var fc1 = new PlcCodeBlock { Name = "FC1", Number = 1, Kind = PlcBlockKind.FC };
        var fcNw1 = new LadderNetwork { Title = "FC1 TON" };
        var fcIn1 = LadderGraphEditorService.AddSeriesNode(fcNw1, prog, LadderElementKind.ContactNO);
        fcIn1.Operand = "%I0.0";
        var ton = LadderGraphEditorService.AddSeriesNode(fcNw1, prog, LadderElementKind.TimerTON, fcIn1.Id);
        ton.Operand = "%DB1";
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Pt, "T#500ms", prog);
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Et, "%MD16", prog);
        var q1 = LadderGraphEditorService.AddSeriesNode(fcNw1, prog, LadderElementKind.CoilOut, ton.Id, PlcPinNames.Q);
        q1.Operand = "%Q0.0";
        fc1.Networks.Add(fcNw1);

        var fcNw2 = new LadderNetwork { Title = "FC1 TP" };
        var fcIn2 = LadderGraphEditorService.AddSeriesNode(fcNw2, prog, LadderElementKind.ContactNO);
        fcIn2.Operand = "%I0.1";
        var tp = LadderGraphEditorService.AddSeriesNode(fcNw2, prog, LadderElementKind.TimerTP, fcIn2.Id);
        tp.Operand = "%DB2";
        LadderGraphEditorService.SetPinBinding(tp, PlcPinNames.Pt, "T#500ms", prog);
        LadderGraphEditorService.SetPinBinding(tp, PlcPinNames.Et, "%MD20", prog);
        var q2 = LadderGraphEditorService.AddSeriesNode(fcNw2, prog, LadderElementKind.CoilOut, tp.Id, PlcPinNames.Q);
        q2.Operand = "%Q0.1";
        fc1.Networks.Add(fcNw2);
        prog.AdditionalBlocks.Add(fc1);

        // OB1 gọi FC1 hai lần trong CÙNG 1 vòng quét (cùng VirtualTimeMs)
        for (int callIdx = 1; callIdx <= 2; callIdx++)
        {
            var nw = new LadderNetwork { Title = $"OB1 Call FC1 #{callIdx}" };
            prog.Networks.Add(nw);
            var call = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CallBlock);
            call.Operand = "FC1";
        }

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine();
        rt.PhysicalDi[0] = true;
        rt.PhysicalDi[1] = true;

        // Vòng 1 (delta=100ms): TON gọi 2 lần vẫn chỉ ET=100ms (không phải 200ms); TP gọi 2 lần vẫn ET=0ms
        rt.ExecuteScanCycle(prog, 100L);
        Assert.Equal(100, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);
        Assert.Equal(0, rt.ReadTypedValue("%MD20", PlcDataType.Time).AsTimeMs);
        Assert.True(rt.PhysicalDq[1]);

        // Vòng 2 (delta=100ms): TON gọi 2 lần -> ET=200ms (không phải 400ms); TP gọi 2 lần -> ET=100ms (không phải 200ms)
        rt.ExecuteScanCycle(prog, 100L);
        Assert.Equal(200, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);
        Assert.Equal(100, rt.ReadTypedValue("%MD20", PlcDataType.Time).AsTimeMs);
    }

    [Theory]
    [InlineData("SInt",  (long)sbyte.MinValue,  (long)sbyte.MaxValue,  "%MB20")]
    [InlineData("USInt", (long)byte.MinValue,   (long)byte.MaxValue,   "%MB20")]
    [InlineData("Int",   (long)short.MinValue,  (long)short.MaxValue,  "%MW20")]
    [InlineData("UInt",  (long)ushort.MinValue, (long)ushort.MaxValue, "%MW20")]
    [InlineData("DInt",  (long)int.MinValue,    (long)int.MaxValue,    "%MD20")]
    [InlineData("UDInt", (long)uint.MinValue,   (long)uint.MaxValue,   "%MD20")]
    public void S28_Counters_AllSixIntegerDataTypes_ClampAtMinAndMaxBounds(
        string dataTypeName, long expectedMin, long expectedMax, string cvAddress)
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "CV_TAG", Address = cvAddress, DataType = dataTypeName });

        var nw = new LadderNetwork { Title = $"CTUD {dataTypeName} Bounds" };
        prog.Networks.Add(nw);

        var cCu = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        cCu.Operand = "%I0.0";
        var ctud = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CounterCTUD, cCu.Id);
        ctud.Operand = "%DB1";
        ctud.DataType = dataTypeName;
        LadderGraphEditorService.SetPinBinding(ctud, PlcPinNames.Pv, "1", prog);
        LadderGraphEditorService.SetPinBinding(ctud, PlcPinNames.Cv, cvAddress, prog);

        var cCd = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cCd.Operand = "%I0.1";
        LadderGraphEditorService.AttachBranchToPin(nw, ctud.Id, PlcPinNames.Cd, [cCd]);

        Assert.True(PlcProgramCompiler.Compile(prog).Success);
        Assert.True(PlcDataTypeHelper.TryParse(dataTypeName, out var dt));

        var rt = new PlcRuntimeEngine();
        // Khởi tạo instance DB ở vòng 1
        rt.ExecuteScanCycle(prog, 50L);

        // Kiểm tra chặn ngưỡng trên MaxBound (không tràn vòng sang số âm/0)
        rt.CounterDbs["%DB1"].Cv = expectedMax;
        rt.PhysicalDi[0] = true;
        rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(expectedMax, rt.CounterDbs["%DB1"].Cv);
        Assert.Equal(expectedMax, rt.ReadTypedValue(cvAddress, dt).AsInt64);

        // Nhả CU, đặt CV = MinBound, kích cạnh lên CD -> chặn ngưỡng dưới MinBound
        rt.PhysicalDi[0] = false;
        rt.ExecuteScanCycle(prog, 50L);
        rt.CounterDbs["%DB1"].Cv = expectedMin;
        rt.PhysicalDi[1] = true;
        rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(expectedMin, rt.CounterDbs["%DB1"].Cv);
        Assert.Equal(expectedMin, rt.ReadTypedValue(cvAddress, dt).AsInt64);
    }

    // =========================================================================
    // BATCH B4: OPTIMIZED GLOBAL DB ZERO-GC (P1b) + RETAIN / INITIALVALUE
    // Tests: S18, S27
    // =========================================================================

    [Fact]
    public void S18_OptimizedGlobalDb_DefaultOptimized_SymbolicReadWrite_CloneAndJsonRoundTrip()
    {
        var prog = new PlcProgramModel();
        var db = prog.CreateDataBlock(10, "MotorDB");
        Assert.True(db.IsOptimized);
        Assert.Equal(PlcDataBlockKind.Global, db.Kind);

        db.Fields.Add(new PlcDbField { Name = "Speed", DataType = "Int", InitialValue = "100", Retain = false });
        db.Fields.Add(new PlcDbField { Name = "Run", DataType = "Bool", InitialValue = "false", Retain = true });
        db.Fields.Add(new PlcDbField { Name = "Label", DataType = "String", InitialValue = "M1", Retain = false });

        // NW1: %I0.0 -> MOVE(1450 -> "MotorDB".Speed) -> Coil("MotorDB".Run)
        var nw1 = new LadderNetwork { Title = "Write Optimized DB Symbolic" };
        prog.Networks.Add(nw1);
        var c1 = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.ContactNO);
        c1.Operand = "%I0.0";
        var mov = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.Move, c1.Id);
        mov.DataType = "Int";
        LadderGraphEditorService.SetPinBinding(mov, PlcPinNames.In, "1450", prog);
        LadderGraphEditorService.SetPinBinding(mov, PlcPinNames.Out1, "\"MotorDB\".Speed", prog);
        var coilRun = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.CoilOut, mov.Id, PlcPinNames.Eno);
        coilRun.Operand = "\"MotorDB\".Run";

        // NW2: %DB10.Run -> ADD(%DB10.Speed + 50 -> %MW20) -> Coil(%Q0.0)
        var nw2 = new LadderNetwork { Title = "Read Optimized DB via %DB10.Field" };
        prog.Networks.Add(nw2);
        var cRun = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.ContactNO);
        cRun.Operand = "%DB10.Run";
        var add = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.MathAdd, cRun.Id);
        add.DataType = "Int";
        LadderGraphEditorService.SetPinBinding(add, PlcPinNames.In1, "%DB10.Speed", prog);
        LadderGraphEditorService.SetPinBinding(add, PlcPinNames.In2, "50", prog);
        LadderGraphEditorService.SetPinBinding(add, PlcPinNames.Out, "%MW20", prog);
        var q0 = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.CoilOut, add.Id, PlcPinNames.Eno);
        q0.Operand = "%Q0.0";

        // Kiểm tra ResolvedOperand gắn OptimizedFieldIndex chính xác
        var opSpeed = OperandResolver.Resolve("\"MotorDB\".Speed", prog);
        var opRun = OperandResolver.Resolve("%DB10.Run", prog);
        Assert.True(opSpeed.IsValid);
        Assert.Equal(0, opSpeed.OptimizedFieldIndex);
        Assert.Equal(PlcDataType.Int, opSpeed.InferredType);
        Assert.True(opRun.IsValid);
        Assert.Equal(1, opRun.OptimizedFieldIndex);
        Assert.True(opRun.IsBitAccess);

        var comp = PlcProgramCompiler.Compile(prog);
        Assert.True(comp.Success, string.Join(" | ", comp.Diagnostics.Select(d => d.Message)));

        // Chạy thực tế trên bản gốc + kiểm tra Watch/Modify trước vòng quét đầu tiên
        var rt = new PlcRuntimeEngine();
        var watchInit = rt.ReadWatchFormatted(prog, "\"MotorDB\".Speed", PlcWatchFormat.Auto);
        Assert.True(watchInit.IsValid);
        Assert.Equal("100", watchInit.ValueText);
        Assert.True(rt.TryModifyFromWatch(prog, "\"MotorDB\".Label", "'PumpA'", out _));
        Assert.Equal("'PumpA'", rt.ReadWatchFormatted(prog, "\"MotorDB\".Label", PlcWatchFormat.Auto).ValueText);

        rt.PhysicalDi[0] = true;
        rt.ExecuteScanCycle(prog, 50L);
        Assert.True(rt.PhysicalDq[0]);
        Assert.True(rt.ReadBit("\"MotorDB\".Run"));
        Assert.Equal(1450, rt.ReadWordOrConstant("\"MotorDB\".Speed"));
        Assert.Equal(1500, rt.ReadWordOrConstant("%MW20"));

        // Kiểm tra Clone() bảo toàn DataBlocks / IsOptimized / Fields / InitialValue / Retain
        var cloned = prog.Clone();
        Assert.Single(cloned.DataBlocks);
        Assert.True(cloned.DataBlocks[0].IsOptimized);
        Assert.Equal("MotorDB", cloned.DataBlocks[0].Name);
        Assert.Equal(3, cloned.DataBlocks[0].Fields.Count);
        Assert.Equal("100", cloned.DataBlocks[0].Fields[0].InitialValue);
        Assert.True(cloned.DataBlocks[0].Fields[1].Retain);
        Assert.Equal("M1", cloned.DataBlocks[0].Fields[2].InitialValue);

        // Kiểm tra JSON round-trip bảo toàn toàn vẹn và thực thi khớp 100%
        string json = PlcProgramSerializer.Serialize(prog, indented: true);
        var restored = PlcProgramSerializer.Deserialize(json);
        Assert.Single(restored.DataBlocks);
        Assert.True(restored.DataBlocks[0].IsOptimized);
        Assert.Equal(10, restored.DataBlocks[0].Number);
        Assert.Equal("MotorDB", restored.DataBlocks[0].Name);
        Assert.Equal(PlcDataBlockKind.Global, restored.DataBlocks[0].Kind);
        Assert.Equal(3, restored.DataBlocks[0].Fields.Count);
        Assert.Equal("100", restored.DataBlocks[0].Fields[0].InitialValue);
        Assert.False(restored.DataBlocks[0].Fields[0].Retain);
        Assert.Equal("false", restored.DataBlocks[0].Fields[1].InitialValue);
        Assert.True(restored.DataBlocks[0].Fields[1].Retain);
        Assert.Equal("M1", restored.DataBlocks[0].Fields[2].InitialValue);

        var rtRestored = new PlcRuntimeEngine();
        rtRestored.PhysicalDi[0] = true;
        rtRestored.ExecuteScanCycle(restored, 50L);
        Assert.True(rtRestored.PhysicalDq[0]);
        Assert.Equal(1450, rtRestored.ReadWordOrConstant("\"MotorDB\".Speed"));
        Assert.Equal(1500, rtRestored.ReadWordOrConstant("%MW20"));
    }

    [Fact]
    public void S27_OptimizedDb_StopToRunRetainAndInitialValue_AndResetAllMemoryZerosAllSlots()
    {
        var prog = new PlcProgramModel();
        var db = prog.CreateDataBlock(10, "BatchDB");
        db.Fields.Add(new PlcDbField { Name = "BatchCount", DataType = "Int", Retain = true, InitialValue = "1" });
        db.Fields.Add(new PlcDbField { Name = "TempStep", DataType = "Int", Retain = false, InitialValue = "5" });
        db.Fields.Add(new PlcDbField { Name = "ReadyFlag", DataType = "Bool", Retain = false, InitialValue = "TRUE" });
        db.Fields.Add(new PlcDbField { Name = "InvalidInit", DataType = "Int", Retain = false, InitialValue = "not_a_num" });

        // NW1: %I0.0 -> ghi BatchCount=9, TempStep=99
        var nw1 = new LadderNetwork { Title = "Mutate DB fields" };
        prog.Networks.Add(nw1);
        var c1 = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.ContactNO);
        c1.Operand = "%I0.0";
        var m1 = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.Move, c1.Id);
        m1.DataType = "Int";
        LadderGraphEditorService.SetPinBinding(m1, PlcPinNames.In, "9", prog);
        LadderGraphEditorService.SetPinBinding(m1, PlcPinNames.Out1, "\"BatchDB\".BatchCount", prog);
        var m2 = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.Move, m1.Id, PlcPinNames.Eno);
        m2.DataType = "Int";
        LadderGraphEditorService.SetPinBinding(m2, PlcPinNames.In, "99", prog);
        LadderGraphEditorService.SetPinBinding(m2, PlcPinNames.Out1, "\"BatchDB\".TempStep", prog);
        var m3 = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.Move, m2.Id, PlcPinNames.Eno);
        m3.DataType = "Int";
        LadderGraphEditorService.SetPinBinding(m3, PlcPinNames.In, "42", prog);
        LadderGraphEditorService.SetPinBinding(m3, PlcPinNames.Out1, "\"BatchDB\".InvalidInit", prog);

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine();

        // Vòng 1 (%I0.0 = false): kiểm tra InitialValue khi khởi tạo lần đầu
        rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(1, rt.ReadWordOrConstant("\"BatchDB\".BatchCount"));
        Assert.Equal(5, rt.ReadWordOrConstant("\"BatchDB\".TempStep"));
        Assert.True(rt.ReadBit("\"BatchDB\".ReadyFlag"));
        Assert.Equal(0, rt.ReadWordOrConstant("\"BatchDB\".InvalidInit"));

        // Vòng 2 (%I0.0 = true): ghi đè BatchCount=9, TempStep=99, InvalidInit=42 và hạ ReadyFlag=false
        rt.PhysicalDi[0] = true;
        rt.ExecuteScanCycle(prog, 50L);
        rt.WriteBit("\"BatchDB\".ReadyFlag", false);
        Assert.Equal(9, rt.ReadWordOrConstant("\"BatchDB\".BatchCount"));
        Assert.Equal(99, rt.ReadWordOrConstant("\"BatchDB\".TempStep"));
        Assert.False(rt.ReadBit("\"BatchDB\".ReadyFlag"));
        Assert.Equal(42, rt.ReadWordOrConstant("\"BatchDB\".InvalidInit"));

        // Chuyển STOP -> RUN ([VERIFY-10] A): Retain=true giữ 9; Retain=false khôi phục InitialValue (5, true, 0)
        rt.PhysicalDi[0] = false;
        rt.NotifyStopToRunTransition();
        rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(9, rt.ReadWordOrConstant("\"BatchDB\".BatchCount"));
        Assert.Equal(5, rt.ReadWordOrConstant("\"BatchDB\".TempStep"));
        Assert.True(rt.ReadBit("\"BatchDB\".ReadyFlag"));
        Assert.Equal(0, rt.ReadWordOrConstant("\"BatchDB\".InvalidInit"));

        // BH-28: ResetAllMemory xóa sạch toàn bộ slot về 0/false/"" (KHÔNG áp InitialValue) + Scheduler.Reset()
        rt.ResetAllMemory();
        Assert.Equal(0L, rt.VirtualTimeMs);
        Assert.Equal(0L, rt.Scheduler.ScanCount);
        Assert.Equal(0, rt.ReadWordOrConstant("\"BatchDB\".BatchCount"));
        Assert.Equal(0, rt.ReadWordOrConstant("\"BatchDB\".TempStep"));
        Assert.False(rt.ReadBit("\"BatchDB\".ReadyFlag"));
        Assert.Equal(0, rt.ReadWordOrConstant("\"BatchDB\".InvalidInit"));

        // Kiểm tra giải phóng cache & tái phân giải khi cấu trúc DataBlocks thay đổi (BH-26)
        db.Fields.Add(new PlcDbField { Name = "ExtraVal", DataType = "Int", InitialValue = "77", Retain = false });
        rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(77, rt.ReadWordOrConstant("\"BatchDB\".ExtraVal"));

        // [VERIFY-11] A: ResetAllMemory() ở cuối S27 xóa sạch toàn bộ slot (kể cả trường mới thêm) về 0/false/"" và đặt Scheduler.VirtualTimeMs == 0
        rt.ResetAllMemory();
        Assert.Equal(0L, rt.Scheduler.VirtualTimeMs);
        Assert.Equal(0, rt.ReadWordOrConstant("\"BatchDB\".BatchCount"));
        Assert.Equal(0, rt.ReadWordOrConstant("\"BatchDB\".TempStep"));
        Assert.Equal(0, rt.ReadWordOrConstant("\"BatchDB\".ExtraVal"));
    }

    // =========================================================================
    // BATCH B5: MÃ CHẨN ĐOÁN CHUẨN S7-1200 (E-DB-001..003, E-CPU-001, E-OP-001)
    // Tests: S19, S20, S21, S29
    // =========================================================================

    [Fact]
    public void S19_EDb001_BlocksAbsoluteOffsetOnOptimizedDb_AllowsNonOptimizedAndLegacyDb()
    {
        // (a) Optimized DB10 -> truy cập %DB10.DBW0 và %DB10.DBX0.0 phải báo lỗi E-DB-001
        var progOpt = new PlcProgramModel();
        var optDb = progOpt.CreateDataBlock(10, "MotorDB", PlcDataBlockKind.Global, isOptimized: true);
        optDb.Fields.Add(new PlcDbField { Name = "Speed", DataType = "Int" });

        var nwOpt1 = new LadderNetwork { Title = "Forbidden DBW on Optimized DB" };
        progOpt.Networks.Add(nwOpt1);
        var movOpt = LadderGraphEditorService.AddSeriesNode(nwOpt1, progOpt, LadderElementKind.Move);
        LadderGraphEditorService.SetPinBinding(movOpt, PlcPinNames.In, "123", progOpt);
        LadderGraphEditorService.SetPinBinding(movOpt, PlcPinNames.Out1, "%DB10.DBW0", progOpt);

        var nwOpt2 = new LadderNetwork { Title = "Forbidden DBX on Optimized DB" };
        progOpt.Networks.Add(nwOpt2);
        var cOpt = LadderGraphEditorService.AddSeriesNode(nwOpt2, progOpt, LadderElementKind.ContactNO);
        cOpt.Operand = "%DB10.DBX0.0";
        var qOpt = LadderGraphEditorService.AddSeriesNode(nwOpt2, progOpt, LadderElementKind.CoilOut, cOpt.Id);
        qOpt.Operand = "%Q0.0";

        var compOpt = PlcProgramCompiler.Compile(progOpt);
        Assert.False(compOpt.Success);
        Assert.Equal(2, compOpt.Diagnostics.Count(d => d.IsError && d.Code == PlcDiagnosticCodes.DbOptimizedAbsoluteAccess));

        // (b) Non-optimized DB11 (IsOptimized=false) và Legacy DB12 chưa khai báo -> biên dịch xanh & đọc/ghi bình thường
        var progNonOpt = new PlcProgramModel();
        var legacyDb = progNonOpt.CreateDataBlock(11, "LegacyDB", PlcDataBlockKind.Global, isOptimized: false);
        legacyDb.Fields.Add(new PlcDbField { Name = "Word0", DataType = "Int", ByteOffset = 0 });

        var nwLeg = new LadderNetwork { Title = "Allowed DBW on Non-optimized & Legacy DB" };
        progNonOpt.Networks.Add(nwLeg);
        var m1 = LadderGraphEditorService.AddSeriesNode(nwLeg, progNonOpt, LadderElementKind.Move);
        LadderGraphEditorService.SetPinBinding(m1, PlcPinNames.In, "777", progNonOpt);
        LadderGraphEditorService.SetPinBinding(m1, PlcPinNames.Out1, "%DB11.DBW0", progNonOpt);
        var m2 = LadderGraphEditorService.AddSeriesNode(nwLeg, progNonOpt, LadderElementKind.Move, m1.Id, PlcPinNames.Eno);
        LadderGraphEditorService.SetPinBinding(m2, PlcPinNames.In, "%DB11.DBW0", progNonOpt);
        LadderGraphEditorService.SetPinBinding(m2, PlcPinNames.Out1, "%DB12.DBW0", progNonOpt);

        var compNonOpt = PlcProgramCompiler.Compile(progNonOpt);
        Assert.True(compNonOpt.Success, string.Join(" | ", compNonOpt.Diagnostics.Select(d => d.Message)));

        var rt = new PlcRuntimeEngine();
        rt.ExecuteScanCycle(progNonOpt, 50L);
        Assert.Equal(777, rt.ReadWordOrConstant("%DB11.DBW0"));
        Assert.Equal(777, rt.ReadWordOrConstant("%DB12.DBW0"));
    }

    [Fact]
    public void S20_EDb002_MissingFieldOrUnknownDb_And_EDb003_DuplicateOrConflictingDbNumbers()
    {
        // (a) E-DB-002: thiếu trường trên DB đã khai báo + tên DB symbolic không tồn tại; thành viên chuẩn Instance DB vẫn hợp lệ
        var progMissing = new PlcProgramModel();
        var db = progMissing.CreateDataBlock(10, "MotorDB");
        db.Fields.Add(new PlcDbField { Name = "Speed", DataType = "Int" });

        var nw1 = new LadderNetwork { Title = "Missing field on declared DB" };
        progMissing.Networks.Add(nw1);
        var m1 = LadderGraphEditorService.AddSeriesNode(nw1, progMissing, LadderElementKind.Move);
        LadderGraphEditorService.SetPinBinding(m1, PlcPinNames.In, "\"MotorDB\".MissingField", progMissing);
        LadderGraphEditorService.SetPinBinding(m1, PlcPinNames.Out1, "%MW10", progMissing);

        var nw2 = new LadderNetwork { Title = "Unknown symbolic DB" };
        progMissing.Networks.Add(nw2);
        var m2 = LadderGraphEditorService.AddSeriesNode(nw2, progMissing, LadderElementKind.Move);
        LadderGraphEditorService.SetPinBinding(m2, PlcPinNames.In, "\"GhostDB\".Speed", progMissing);
        LadderGraphEditorService.SetPinBinding(m2, PlcPinNames.Out1, "%MW12", progMissing);

        // Thành viên chuẩn Instance DB (%DB1.Q) không được phát E-DB-002
        var nw3 = new LadderNetwork { Title = "Standard Instance DB member allowed" };
        progMissing.Networks.Add(nw3);
        var ton = LadderGraphEditorService.AddSeriesNode(nw3, progMissing, LadderElementKind.TimerTON);
        ton.Operand = "%DB1";
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Pt, "T#100ms", progMissing);
        var cInst = LadderGraphEditorService.AddSeriesNode(nw3, progMissing, LadderElementKind.ContactNO, ton.Id, PlcPinNames.Q);
        cInst.Operand = "%DB1.Q";
        var qInst = LadderGraphEditorService.AddSeriesNode(nw3, progMissing, LadderElementKind.CoilOut, cInst.Id);
        qInst.Operand = "%Q0.0";

        var compMissing = PlcProgramCompiler.Compile(progMissing);
        Assert.False(compMissing.Success);
        Assert.Equal(2, compMissing.Diagnostics.Count(d => d.IsError && d.Code == PlcDiagnosticCodes.DbMemberOrBlockNotFound));
        Assert.DoesNotContain(compMissing.Diagnostics, d => d.NetworkNumber == 3 && d.IsError);

        // (b) E-DB-003: (1) Trùng số DB10 giữa hai PlcDataBlock, (2) Trùng Instance DB %DB2 giữa hai Timer, (3) Instance DB %DB10 đụng Global DB10
        var progDup = new PlcProgramModel();
        progDup.CreateDataBlock(10, "DbA");
        progDup.CreateDataBlock(10, "DbB");

        var nwDup1 = new LadderNetwork { Title = "Timer DB2 #1" };
        progDup.Networks.Add(nwDup1);
        var t1 = LadderGraphEditorService.AddSeriesNode(nwDup1, progDup, LadderElementKind.TimerTON);
        t1.Operand = "%DB2";
        LadderGraphEditorService.SetPinBinding(t1, PlcPinNames.Pt, "T#100ms", progDup);

        var nwDup2 = new LadderNetwork { Title = "Timer DB2 #2 (duplicate instance)" };
        progDup.Networks.Add(nwDup2);
        var t2 = LadderGraphEditorService.AddSeriesNode(nwDup2, progDup, LadderElementKind.TimerTON);
        t2.Operand = "%DB2";
        LadderGraphEditorService.SetPinBinding(t2, PlcPinNames.Pt, "T#100ms", progDup);

        var nwDup3 = new LadderNetwork { Title = "Timer DB10 conflicts with Global DB10" };
        progDup.Networks.Add(nwDup3);
        var t3 = LadderGraphEditorService.AddSeriesNode(nwDup3, progDup, LadderElementKind.TimerTON);
        t3.Operand = "%DB10";
        LadderGraphEditorService.SetPinBinding(t3, PlcPinNames.Pt, "T#100ms", progDup);

        var compDup = PlcProgramCompiler.Compile(progDup);
        Assert.False(compDup.Success);
        Assert.Equal(3, compDup.Diagnostics.Count(d => d.IsError && d.Code == PlcDiagnosticCodes.DbNumberConflictOrInvalid));
    }

    [Fact]
    public void S21_ECpu001_InvalidCpuConfiguration_And_LegacyJsonWithoutDataBlocksCompatibility()
    {
        // (a1) SystemMemoryByte == ClockMemoryByte -> E-CPU-001 + giữ nguyên thông điệp cũ
        var progOverlap = new PlcProgramModel
        {
            EnableSystemMemory = true,
            SystemMemoryByte = 2,
            EnableClockMemory = true,
            ClockMemoryByte = 2
        };
        var nw0 = new LadderNetwork { Title = "Simple" };
        progOverlap.Networks.Add(nw0);
        var q0 = LadderGraphEditorService.AddSeriesNode(nw0, progOverlap, LadderElementKind.CoilOut);
        q0.Operand = "%Q0.0";

        var compOverlap = PlcProgramCompiler.Compile(progOverlap);
        Assert.False(compOverlap.Success);
        Assert.Contains(compOverlap.Diagnostics, d => d.IsError && d.Code == PlcDiagnosticCodes.CpuConfigurationInvalid);

        // (a2) MaxCycleTimeMs = 9999 và SystemMemoryByte ngoài biên -> E-CPU-001
        var progBadCfg = new PlcProgramModel
        {
            EnableSystemMemory = true,
            SystemMemoryByte = 999,
            EnableClockMemory = true,
            ClockMemoryByte = -1,
            MaxCycleTimeMs = 9999
        };
        progBadCfg.Networks.Add(nw0.Clone());
        var compBadCfg = PlcProgramCompiler.Compile(progBadCfg);
        Assert.False(compBadCfg.Success);
        Assert.Equal(3, compBadCfg.Diagnostics.Count(d => d.IsError && d.Code == PlcDiagnosticCodes.CpuConfigurationInvalid));

        // (b) Nạp JSON v2 cũ không có thuộc tính DataBlocks -> tương thích 100% Non-optimized
        const string legacyJson = """
        {
          "SchemaVersion": "2.0",
          "Tags": [],
          "Networks": [
            {
              "Id": "nw1",
              "Title": "Legacy DBW0",
              "Graph": {
                "Nodes": [
                  {
                    "Id": "mv1",
                    "Kind": "Move",
                    "DataType": "Int",
                    "Pins": {
                      "IN": { "Expression": "456" },
                      "OUT1": { "Expression": "%DB5.DBW0" }
                    }
                  }
                ],
                "Connections": [
                  {
                    "Id": "c1",
                    "FromNodeId": "RAIL",
                    "FromPin": "OUT",
                    "ToNodeId": "mv1",
                    "ToPin": "EN"
                  }
                ]
              }
            }
          ]
        }
        """;

        var legacyProg = PlcProgramSerializer.Deserialize(legacyJson);
        Assert.NotNull(legacyProg.DataBlocks);
        Assert.Empty(legacyProg.DataBlocks);
        Assert.True(PlcProgramCompiler.Compile(legacyProg).Success);

        var rt = new PlcRuntimeEngine();
        rt.ExecuteScanCycle(legacyProg, 50L);
        Assert.Equal(456, rt.ReadWordOrConstant("%DB5.DBW0"));
    }

    [Fact]
    public void S29_PlcDiagnostic_BackwardCompatible4ArgAnd5ArgConstructors()
    {
        var diag4 = new PlcDiagnostic(true, 1, "n1", "Legacy message");
        Assert.True(diag4.IsError);
        Assert.Equal(1, diag4.NetworkNumber);
        Assert.Equal("n1", diag4.NodeId);
        Assert.Equal("Legacy message", diag4.Message);
        Assert.Null(diag4.Code);

        var diag5 = new PlcDiagnostic(true, 1, "n1", "Optimized DB error", PlcDiagnosticCodes.DbOptimizedAbsoluteAccess);
        Assert.True(diag5.IsError);
        Assert.Equal(PlcDiagnosticCodes.DbOptimizedAbsoluteAccess, diag5.Code);
    }

    // =========================================================================
    // BATCH B6: S30 ZERO-GC HOT PATH (1.000 SCAN = 0 B, < 0.5 MS/SCAN)
    // =========================================================================

    [Fact]
    public void S30_ZeroGcHotPath_1000ScansWithTimerCounterMathImmediateAndOptimizedDb_AllocatesZeroBytes()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "TON_ET", Address = "%MD16", DataType = "Time" });
        prog.Tags.Add(new PlcTagEntry { Name = "CTU_CV", Address = "%MW18", DataType = "Int" });
        prog.Tags.Add(new PlcTagEntry { Name = "MATH_SUM", Address = "%MW20", DataType = "Int" });
        prog.Tags.Add(new PlcTagEntry { Name = "MATH_DIFF", Address = "%MW22", DataType = "Int" });

        var optDb = prog.CreateDataBlock(10, "MotorDB");
        optDb.Fields.Add(new PlcDbField { Name = "Speed", DataType = "Int", InitialValue = "100" });
        optDb.Fields.Add(new PlcDbField { Name = "Target", DataType = "Int", InitialValue = "250" });
        optDb.Fields.Add(new PlcDbField { Name = "Run", DataType = "Bool", InitialValue = "false" });
        optDb.Fields.Add(new PlcDbField { Name = "Ready", DataType = "Bool", InitialValue = "true" });

        // Mạch chuẩn 10 Network gồm đủ: :P input/output, Optimized DB (đọc/ghi Bool & Int), Timer TON, Counter CTU, Math ADD/SUB/MOVE, Slice .%X
        // NW1: %I0.0:P -> Coil("MotorDB".Run)
        var nw1 = new LadderNetwork { Title = "NW1 Immediate Input to Optimized DB Bool" };
        prog.Networks.Add(nw1);
        var c1 = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.ContactNO); c1.Operand = "%I0.0:P";
        var q1 = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.CoilOut, c1.Id); q1.Operand = "\"MotorDB\".Run";

        // NW2: "MotorDB".Run -> TON(%DB1, PT=T#500ms, ET=%MD16) -> Coil(%Q0.0:P)
        var nw2 = new LadderNetwork { Title = "NW2 TON On-Call to Immediate Output" };
        prog.Networks.Add(nw2);
        var c2 = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.ContactNO); c2.Operand = "\"MotorDB\".Run";
        var ton = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.TimerTON, c2.Id); ton.Operand = "%DB1";
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Pt, "T#500ms", prog);
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Et, "%MD16", prog);
        var q2 = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.CoilOut, ton.Id, PlcPinNames.Q); q2.Operand = "%Q0.0:P";

        // NW3: %I0.1 -> CTU(%DB2, PV=500, CV=%MW18) -> Coil(%Q0.1)
        var nw3 = new LadderNetwork { Title = "NW3 CTU Counter" };
        prog.Networks.Add(nw3);
        var c3 = LadderGraphEditorService.AddSeriesNode(nw3, prog, LadderElementKind.ContactNO); c3.Operand = "%I0.1";
        var ctu = LadderGraphEditorService.AddSeriesNode(nw3, prog, LadderElementKind.CounterCTU, c3.Id); ctu.Operand = "%DB2";
        ctu.DataType = "Int";
        LadderGraphEditorService.SetPinBinding(ctu, PlcPinNames.Pv, "500", prog);
        LadderGraphEditorService.SetPinBinding(ctu, PlcPinNames.Cv, "%MW18", prog);
        var q3 = LadderGraphEditorService.AddSeriesNode(nw3, prog, LadderElementKind.CoilOut, ctu.Id, PlcPinNames.Q); q3.Operand = "%Q0.1";

        // NW4: "MotorDB".Run -> ADD("MotorDB".Speed + 1 -> "MotorDB".Speed)
        var nw4 = new LadderNetwork { Title = "NW4 Math ADD on Optimized DB" };
        prog.Networks.Add(nw4);
        var c4 = LadderGraphEditorService.AddSeriesNode(nw4, prog, LadderElementKind.ContactNO); c4.Operand = "\"MotorDB\".Run";
        var add4 = LadderGraphEditorService.AddSeriesNode(nw4, prog, LadderElementKind.MathAdd, c4.Id); add4.DataType = "Int";
        LadderGraphEditorService.SetPinBinding(add4, PlcPinNames.In1, "\"MotorDB\".Speed", prog);
        LadderGraphEditorService.SetPinBinding(add4, PlcPinNames.In2, "1", prog);
        LadderGraphEditorService.SetPinBinding(add4, PlcPinNames.Out, "%MW20", prog);

        // NW5: "MotorDB".Ready -> SUB("MotorDB".Target - %MW20 -> %MW22)
        var nw5 = new LadderNetwork { Title = "NW5 Math SUB from Optimized DB" };
        prog.Networks.Add(nw5);
        var c5 = LadderGraphEditorService.AddSeriesNode(nw5, prog, LadderElementKind.ContactNO); c5.Operand = "\"MotorDB\".Ready";
        var sub5 = LadderGraphEditorService.AddSeriesNode(nw5, prog, LadderElementKind.MathSub, c5.Id); sub5.DataType = "Int";
        LadderGraphEditorService.SetPinBinding(sub5, PlcPinNames.In1, "\"MotorDB\".Target", prog);
        LadderGraphEditorService.SetPinBinding(sub5, PlcPinNames.In2, "%MW20", prog);
        LadderGraphEditorService.SetPinBinding(sub5, PlcPinNames.Out, "%MW22", prog);

        // NW6: MOVE(%MW20 -> "MotorDB".Target)
        var nw6 = new LadderNetwork { Title = "NW6 MOVE to Optimized DB" };
        prog.Networks.Add(nw6);
        var mv6 = LadderGraphEditorService.AddSeriesNode(nw6, prog, LadderElementKind.Move); mv6.DataType = "Int";
        LadderGraphEditorService.SetPinBinding(mv6, PlcPinNames.In, "%MW20", prog);
        LadderGraphEditorService.SetPinBinding(mv6, PlcPinNames.Out1, "\"MotorDB\".Target", prog);

        // NW7: CMP > (%MW20 > 50) -> Coil(%M10.0)
        var nw7 = new LadderNetwork { Title = "NW7 Comparator" };
        prog.Networks.Add(nw7);
        var cmp7 = LadderGraphEditorService.AddSeriesNode(nw7, prog, LadderElementKind.CmpGreater); cmp7.DataType = "Int";
        LadderGraphEditorService.SetPinBinding(cmp7, PlcPinNames.In1, "%MW20", prog);
        LadderGraphEditorService.SetPinBinding(cmp7, PlcPinNames.In2, "50", prog);
        var q7 = LadderGraphEditorService.AddSeriesNode(nw7, prog, LadderElementKind.CoilOut, cmp7.Id); q7.Operand = "%M10.0";

        // NW8: Slice %MW20.%X0 -> Coil(%M10.1)
        var nw8 = new LadderNetwork { Title = "NW8 Slice TIA Portal" };
        prog.Networks.Add(nw8);
        var c8 = LadderGraphEditorService.AddSeriesNode(nw8, prog, LadderElementKind.ContactNO); c8.Operand = "%MW20.%X0";
        var q8 = LadderGraphEditorService.AddSeriesNode(nw8, prog, LadderElementKind.CoilOut, c8.Id); q8.Operand = "%M10.1";

        // NW9: %I0.0 & %M10.0 -> Coil(%Q0.2)
        var nw9 = new LadderNetwork { Title = "NW9 Process Image Logic" };
        prog.Networks.Add(nw9);
        var c9a = LadderGraphEditorService.AddSeriesNode(nw9, prog, LadderElementKind.ContactNO); c9a.Operand = "%I0.0";
        var c9b = LadderGraphEditorService.AddSeriesNode(nw9, prog, LadderElementKind.ContactNO, c9a.Id); c9b.Operand = "%M10.0";
        var q9 = LadderGraphEditorService.AddSeriesNode(nw9, prog, LadderElementKind.CoilOut, c9b.Id); q9.Operand = "%Q0.2";

        // NW10: %DB1.Q -> Coil("MotorDB".Ready)
        var nw10 = new LadderNetwork { Title = "NW10 Instance DB Member to Optimized DB Bool" };
        prog.Networks.Add(nw10);
        var c10 = LadderGraphEditorService.AddSeriesNode(nw10, prog, LadderElementKind.ContactNO); c10.Operand = "%DB1.Q";
        var q10 = LadderGraphEditorService.AddSeriesNode(nw10, prog, LadderElementKind.CoilOut, c10.Id); q10.Operand = "\"MotorDB\".Ready";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);

        var rt = new PlcRuntimeEngine { CollectLiveOverlay = false };
        rt.PhysicalDi[0] = true;

        // Chuẩn bị sẵn DraftProgram tách biệt TRƯỚC vùng đo (PA-1a: chứng minh sửa DraftProgram không vô hiệu hóa cache của LoadedProgram)
        var draftProg = new PlcProgramModel();
        var draftTag = new PlcTagEntry { Name = "DRAFT_BTN", Address = "%I0.2", DataType = "Bool" };
        draftProg.Tags.Add(draftTag);
        var draftDb = draftProg.CreateDataBlock(20, "DraftDB");
        var draftField = new PlcDbField { Name = "DraftSpeed", DataType = "Int", InitialValue = "10" };
        draftDb.Fields.Add(draftField);

        // Warm-up 50 vòng quét (vượt ngưỡng 30 lượt của Tiered Compilation .NET 8, biên dịch CompiledNetwork, điền _operandCache, đồng bộ _optimizedDbSlots)
        for (int i = 0; i < 50; i++)
        {
            rt.PhysicalDi[1] = (i & 1) == 0;
            rt.ExecuteScanCycle(prog, 50L);
        }

        // Kỷ luật đo: không cấp phát bất kỳ đối tượng harness nào bên trong vùng đo (dùng Stopwatch.GetTimestamp value type)
        const int measuredScans = 1000;
        long t0 = Stopwatch.GetTimestamp();
        long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < measuredScans; i++)
        {
            if (i == 500)
            {
                // Đột biến mạnh trên DraftProgram khác ngay giữa vòng đo -> tuyệt đối không làm lệch cache hay cấp phát trên LoadedProgram (prog)
                draftProg.SystemMemoryByte = 5;
                draftTag.Address = "%I0.5";
                draftDb.IsOptimized = false;
                draftField.InitialValue = "999";
            }

            rt.PhysicalDi[1] = (i & 1) == 0;
            rt.ExecuteScanCycle(prog, 50L);
        }
        long afterBytes = GC.GetAllocatedBytesForCurrentThread();
        long t1 = Stopwatch.GetTimestamp();

        long deltaBytes = afterBytes - beforeBytes;
        double msPerScan = Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds / measuredScans;

        _output.WriteLine($"[S30 Zero-GC] Networks={prog.Networks.Count}, Scans={measuredScans} => TotalAlloc={deltaBytes} B ({deltaBytes / (double)measuredScans:F3} B/scan) | {msPerScan:F4} ms/scan");

        Assert.Equal(0L, deltaBytes);
        Assert.True(msPerScan < 0.5, $"Average scan time {msPerScan:F4} ms/scan exceeded 0.5 ms/scan budget.");
        Assert.Equal(5, draftProg.SystemMemoryByte);
        Assert.False(draftDb.IsOptimized);
        Assert.Equal(1, prog.SystemMemoryByte);
        Assert.True(optDb.IsOptimized);
        Assert.True(rt.PhysicalDq[0]); // TON đã quá 500ms
        Assert.True(rt.PhysicalDq[1]); // CTU đã đạt PV=500 (525 cạnh lên trong 1050 scan)
        Assert.Equal(101, rt.ReadWordOrConstant("\"MotorDB\".Target"));
    }
}
