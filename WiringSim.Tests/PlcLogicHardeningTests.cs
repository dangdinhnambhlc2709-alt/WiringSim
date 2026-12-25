using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using Xunit;

namespace WiringSim.Tests;

/// <summary>
/// POST-FEAT-006c Batch C1 behavioral and Zero-GC tests (S82..S85):
/// - Hybrid Timer PT comma/shorthand normalization &amp; bare-integer rejection (PLC-01, PLC-03)
/// - Unique edge-contact %M allocation &lt;= %M199.7 &amp; full EdgeNegative/CoilNegate/CoilSet/CoilReset behavior (PLC-02, PLC-10)
/// - Secondary BooleanFlow pin checks, Timer ET / Counter CV width rules, &amp; Zero-GC 0x8205 runtime errors (PLC-08)
/// - Move same-width bit-string preservation vs atomic numeric narrowing overflow ENO=false + 0x8203 (PLC-08)
/// </summary>
[Collection("PlcFidelityZeroGcIsolated")]
public sealed class PlcLogicHardeningTests
{
    [Fact]
    public void S82_PlcTimeLiteral_HybridNormalization_CommaDecimal_AndBareIntRejection()
    {
        // 1. TryParseTimeMs supports comma decimals globally while keeping strict IEC prefix requirement
        Assert.True(OperandResolver.TryParseTimeMs("T#2,5s", out int msComma));
        Assert.Equal(2500, msComma);
        Assert.True(OperandResolver.TryParseTimeMs("t#1m2,5s", out int msMulti));
        Assert.Equal(62500, msMulti);
        Assert.True(OperandResolver.TryParseTimeMs("TIME#0,5s", out int msTimePrefix));
        Assert.Equal(500, msTimePrefix);
        Assert.False(OperandResolver.TryParseTimeMs("5s", out _));
        Assert.False(OperandResolver.TryParseLiteral("5s", out _));

        // 2. TryNormalizeTimeShorthand rejects negative durations and bare integers without units
        Assert.False(OperandResolver.TryNormalizeTimeShorthand("-5s", out _));
        Assert.False(OperandResolver.TryNormalizeTimeShorthand("T#-5s", out _));
        Assert.False(OperandResolver.TryNormalizeTimeShorthand("5", out _));

        // 3. SetPinBinding auto-normalizes PT shorthand & comma decimals, but leaves non-PT pins untouched
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "TimerTag", Address = "%MD12", DataType = "Time" });
        var nw = new LadderNetwork { Title = "PT Normalization" };
        prog.Networks.Add(nw);

        var ton = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.TimerTON);
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Pt, "5s", prog);
        Assert.Equal("T#5s", ton.GetPinExpression(PlcPinNames.Pt));

        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Pt, "500ms", prog);
        Assert.Equal("T#500ms", ton.GetPinExpression(PlcPinNames.Pt));

        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Pt, "2,5s", prog);
        Assert.Equal("T#2.5s", ton.GetPinExpression(PlcPinNames.Pt));

        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Pt, "T#2,5s", prog);
        Assert.Equal("T#2.5s", ton.GetPinExpression(PlcPinNames.Pt));

        var addNode = LadderGraphEditorService.CreateNode(prog, LadderElementKind.MathAdd);
        LadderGraphEditorService.SetPinBinding(addNode, PlcPinNames.In1, "5s", prog);
        Assert.Equal("5s", addNode.GetPinExpression(PlcPinNames.In1));

        // 4. Bare integer "5" fails IsValidTimeOperand and Compile with E-OP-001; valid %MD12 / "TimerTag" pass
        Assert.False(PlcProgramCompiler.IsValidTimeOperand("5", out _, prog));
        Assert.False(PlcProgramCompiler.IsValidTimeOperand("1000", out _, prog));
        Assert.True(PlcProgramCompiler.IsValidTimeOperand("%MD12", out _, prog));
        Assert.True(PlcProgramCompiler.IsValidTimeOperand("\"TimerTag\"", out _, prog));

        ton.SetPin(PlcPinNames.Pt, "5");
        var bareIntCompile = PlcProgramCompiler.Compile(prog);
        Assert.False(bareIntCompile.Success);
        Assert.Contains(bareIntCompile.Diagnostics, d => d.IsError && d.Code == PlcDiagnosticCodes.OperandInvalidOrAccess && d.NodeId == ton.Id);

        // 5. Uncompiled invalid non-empty PT sets LastErrorCode == 0x8205 with 0 B steady-state allocation
        ton.SetPin(PlcPinNames.Pt, "INVALID_PT");
        var rt = new PlcRuntimeEngine { CollectLiveOverlay = false };
        rt.ExecuteScanCycle(prog, 50L);
        Assert.Equal(0x8205, rt.LastErrorCode);

        // Warm up 50 scans (past .NET Tiered Compilation 30-call threshold) then measure 1000 steady-state scans
        for (int i = 0; i < 50; i++)
            rt.ExecuteScanCycle(prog, 50L);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
            rt.ExecuteScanCycle(prog, 50L);
        long allocBytes = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0x8205, rt.LastErrorCode);
        Assert.Equal(0L, allocBytes);
    }

    [Fact]
    public void S83_PlcEdgeAndCoilLogic_UniqueEdgeMemoryAllocation_AndFullBitBehavior()
    {
        // 1. Unique M_BIT allocation across CreateNode & SwitchContactKind avoiding Sys/Clk & tags
        var prog = new PlcProgramModel
        {
            EnableSystemMemory = true,
            SystemMemoryByte = 10,
            EnableClockMemory = true,
            ClockMemoryByte = 11
        };
        prog.Tags.Add(new PlcTagEntry { Name = "USED_BIT", Address = "%M12.0", DataType = "Bool" });

        var nw = new LadderNetwork { Title = "Edge Allocation" };
        prog.Networks.Add(nw);

        var p1 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.EdgePositive);
        var p2 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.EdgePositive, p1.Id);
        var n1 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.EdgeNegative, p2.Id);
        var sw = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO, n1.Id);
        Assert.True(LadderGraphEditorService.SwitchContactKind(sw, LadderElementKind.EdgeNegative, prog));

        string[] allocatedBits =
        [
            p1.GetPinExpression(PlcPinNames.MBit),
            p2.GetPinExpression(PlcPinNames.MBit),
            n1.GetPinExpression(PlcPinNames.MBit),
            sw.GetPinExpression(PlcPinNames.MBit)
        ];

        Assert.Equal(4, allocatedBits.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        foreach (string bit in allocatedBits)
        {
            Assert.DoesNotContain("%M10.", bit, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("%M11.", bit, StringComparison.OrdinalIgnoreCase);
            Assert.NotEqual("%M12.0", bit, StringComparer.OrdinalIgnoreCase);
            Assert.True(PlcProgramCompiler.IsValidBitAddress(bit, allowInputsAndDb: false, out _, prog));
        }

        // 2. Exhaustion cap stays within valid hardware range <= %M199.7 (never %M255.7)
        var fullProg = new PlcProgramModel { EnableSystemMemory = false, EnableClockMemory = false };
        for (int b = 0; b < OperandResolver.MaxMemoryBytes; b += 4)
            fullProg.Tags.Add(new PlcTagEntry { Name = $"D{b}", Address = $"%MD{b}", DataType = "DWord" });
        string fallback = LadderGraphEditorService.AllocateFreeMemoryBit(fullProg);
        Assert.Equal("%M199.7", fallback);
        Assert.True(PlcProgramCompiler.IsValidBitAddress(fallback, allowInputsAndDb: false, out _, fullProg));

        // 3. Multi-scan behavioral tests for EdgeNegative, CoilNegate, CoilSet, and CoilReset
        var behProg = new PlcProgramModel { EnableSystemMemory = false, EnableClockMemory = false };

        // NW1: EdgeNegative(%I0.0, M_BIT=%M20.0) -> CoilOut(%Q0.0)
        var nwEdge = new LadderNetwork { Title = "Falling Edge" };
        behProg.Networks.Add(nwEdge);
        var edgeNeg = LadderGraphEditorService.AddSeriesNode(nwEdge, behProg, LadderElementKind.EdgeNegative);
        edgeNeg.Operand = "%I0.0";
        LadderGraphEditorService.SetPinBinding(edgeNeg, PlcPinNames.MBit, "%M20.0", behProg);
        var qEdge = LadderGraphEditorService.AddSeriesNode(nwEdge, behProg, LadderElementKind.CoilOut, edgeNeg.Id);
        qEdge.Operand = "%Q0.0";

        // NW2: ContactNO(%I0.1) -> CoilNegate(%Q0.1)
        var nwNeg = new LadderNetwork { Title = "Coil Negate" };
        behProg.Networks.Add(nwNeg);
        var cNeg = LadderGraphEditorService.AddSeriesNode(nwNeg, behProg, LadderElementKind.ContactNO);
        cNeg.Operand = "%I0.1";
        var qNeg = LadderGraphEditorService.AddSeriesNode(nwNeg, behProg, LadderElementKind.CoilNegate, cNeg.Id);
        qNeg.Operand = "%Q0.1";

        // NW3: ContactNO(%I0.2) -> CoilSet(%Q0.2)
        var nwSet = new LadderNetwork { Title = "Coil Set" };
        behProg.Networks.Add(nwSet);
        var cSet = LadderGraphEditorService.AddSeriesNode(nwSet, behProg, LadderElementKind.ContactNO);
        cSet.Operand = "%I0.2";
        var qSet = LadderGraphEditorService.AddSeriesNode(nwSet, behProg, LadderElementKind.CoilSet, cSet.Id);
        qSet.Operand = "%Q0.2";

        // NW4: ContactNO(%I0.3) -> CoilReset(%Q0.2)
        var nwRst = new LadderNetwork { Title = "Coil Reset" };
        behProg.Networks.Add(nwRst);
        var cRst = LadderGraphEditorService.AddSeriesNode(nwRst, behProg, LadderElementKind.ContactNO);
        cRst.Operand = "%I0.3";
        var qRst = LadderGraphEditorService.AddSeriesNode(nwRst, behProg, LadderElementKind.CoilReset, cRst.Id);
        qRst.Operand = "%Q0.2";

        Assert.True(PlcProgramCompiler.Compile(behProg).Success);

        var rt = new PlcRuntimeEngine();

        // Scan 1: all inputs LOW -> EdgeNegative=0, CoilNegate=1, CoilSet/Reset=0
        rt.ExecuteScanCycle(behProg, 50L);
        Assert.False(rt.PhysicalDq[0]);
        Assert.True(rt.PhysicalDq[1]);
        Assert.False(rt.PhysicalDq[2]);

        // Scan 2: I0.0=1 (rising, no falling pulse), I0.1=1 (CoilNegate->0), I0.2=1 (CoilSet->1)
        rt.PhysicalDi[0] = true;
        rt.PhysicalDi[1] = true;
        rt.PhysicalDi[2] = true;
        rt.ExecuteScanCycle(behProg, 50L);
        Assert.False(rt.PhysicalDq[0]);
        Assert.False(rt.PhysicalDq[1]);
        Assert.True(rt.PhysicalDq[2]);

        // Scan 3: I0.0=0 (falling edge -> 1-scan pulse!), I0.1=0 (CoilNegate->1), I0.2=0 (Q0.2 stays latched 1)
        rt.PhysicalDi[0] = false;
        rt.PhysicalDi[1] = false;
        rt.PhysicalDi[2] = false;
        rt.ExecuteScanCycle(behProg, 50L);
        Assert.True(rt.PhysicalDq[0]);
        Assert.True(rt.PhysicalDq[1]);
        Assert.True(rt.PhysicalDq[2]);

        // Scan 4: I0.0 stays 0 (pulse clears), I0.3=1 (CoilReset clears Q0.2 -> 0)
        rt.PhysicalDi[3] = true;
        rt.ExecuteScanCycle(behProg, 50L);
        Assert.False(rt.PhysicalDq[0]);
        Assert.False(rt.PhysicalDq[2]);

        // Scan 5: I0.3=0 -> Q0.2 remains 0
        rt.PhysicalDi[3] = false;
        rt.ExecuteScanCycle(behProg, 50L);
        Assert.False(rt.PhysicalDq[2]);
    }

    [Fact]
    public void S84_PlcGraphCompilerAndRuntime_SecondaryFlowPins_EtWidth_AndDbErrorSafety()
    {
        // 1. Secondary BooleanFlow pin expressions validated (TimerTONR.R, CounterCTU.R, FlipFlopRS.S1)
        var secProg = new PlcProgramModel();
        var nw1 = new LadderNetwork { Title = "Secondary Pins" };
        secProg.Networks.Add(nw1);

        var tonr = LadderGraphEditorService.AddSeriesNode(nw1, secProg, LadderElementKind.TimerTONR);
        tonr.SetPin(PlcPinNames.R, "BAD_BIT_R");

        var ctu = LadderGraphEditorService.CreateNode(secProg, LadderElementKind.CounterCTU);
        ctu.SetPin(PlcPinNames.R, "BAD_CTU_R");
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw1, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, ctu);

        var rs = LadderGraphEditorService.CreateNode(secProg, LadderElementKind.FlipFlopRS);
        rs.SetPin(PlcPinNames.S1, "BAD_RS_S1");
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw1, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, rs);

        var secRes = PlcProgramCompiler.Compile(secProg);
        Assert.False(secRes.Success);
        Assert.Contains(secRes.Diagnostics, d => d.IsError && d.Code == PlcDiagnosticCodes.OperandInvalidOrAccess && d.NodeId == tonr.Id);
        Assert.Contains(secRes.Diagnostics, d => d.IsError && d.Code == PlcDiagnosticCodes.OperandInvalidOrAccess && d.NodeId == ctu.Id);
        Assert.Contains(secRes.Diagnostics, d => d.IsError && d.Code == PlcDiagnosticCodes.OperandInvalidOrAccess && d.NodeId == rs.Id);

        // 2. Timer ET width ([VERIFY-49]=A): rejects 16-bit %MW20, accepts 32-bit %MD20
        var etProg = new PlcProgramModel();
        var nwEt = new LadderNetwork { Title = "Timer ET Width" };
        etProg.Networks.Add(nwEt);
        var ton = LadderGraphEditorService.AddSeriesNode(nwEt, etProg, LadderElementKind.TimerTON);
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Pt, "T#2s", etProg);
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Et, "%MW20", etProg);

        var badEtRes = PlcProgramCompiler.Compile(etProg);
        Assert.False(badEtRes.Success);
        Assert.Contains(badEtRes.Diagnostics, d => d.IsError && d.Code == PlcDiagnosticCodes.OperandInvalidOrAccess && d.NodeId == ton.Id);

        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Et, "%MD20", etProg);
        Assert.True(PlcProgramCompiler.Compile(etProg).Success);

        // 3. Counter CV width ([VERIFY-53]=A): Int accepts %MW20 / rejects %MB20; DInt accepts %MD20 / rejects %MW20; SInt accepts %MB20
        var cvProg = new PlcProgramModel();
        var nwCv = new LadderNetwork { Title = "Counter CV Width" };
        cvProg.Networks.Add(nwCv);
        var cnt = LadderGraphEditorService.AddSeriesNode(nwCv, cvProg, LadderElementKind.CounterCTU);
        cnt.DataType = "Int";
        LadderGraphEditorService.SetPinBinding(cnt, PlcPinNames.Cv, "%MW20", cvProg);
        Assert.True(PlcProgramCompiler.Compile(cvProg).Success);

        LadderGraphEditorService.SetPinBinding(cnt, PlcPinNames.Cv, "%MB20", cvProg);
        var intNarrowRes = PlcProgramCompiler.Compile(cvProg);
        Assert.False(intNarrowRes.Success);
        Assert.Contains(intNarrowRes.Diagnostics, d => d.IsError && d.Code == PlcDiagnosticCodes.OperandInvalidOrAccess && d.NodeId == cnt.Id);

        cnt.DataType = "DInt";
        LadderGraphEditorService.SetPinBinding(cnt, PlcPinNames.Cv, "%MW20", cvProg);
        var dintNarrowRes = PlcProgramCompiler.Compile(cvProg);
        Assert.False(dintNarrowRes.Success);
        Assert.Contains(dintNarrowRes.Diagnostics, d => d.IsError && d.Code == PlcDiagnosticCodes.OperandInvalidOrAccess && d.NodeId == cnt.Id);

        LadderGraphEditorService.SetPinBinding(cnt, PlcPinNames.Cv, "%MD20", cvProg);
        Assert.True(PlcProgramCompiler.Compile(cvProg).Success);

        cnt.DataType = "SInt";
        LadderGraphEditorService.SetPinBinding(cnt, PlcPinNames.Cv, "%MB20", cvProg);
        Assert.True(PlcProgramCompiler.Compile(cvProg).Success);

        // 4. Runtime sets LastErrorCode == 0x8205 (CPU stays RUN, 0 B steady-state alloc) on Optimized DB absolute ET & CV
        var dbProg = new PlcProgramModel();
        dbProg.DataBlocks.Add(new PlcDataBlock { Number = 10, Name = "OptDb", Kind = PlcDataBlockKind.Global, IsOptimized = true });

        var nwDbEt = new LadderNetwork { Title = "Bad DB ET" };
        dbProg.Networks.Add(nwDbEt);
        var tonBadDb = LadderGraphEditorService.AddSeriesNode(nwDbEt, dbProg, LadderElementKind.TimerTON);
        LadderGraphEditorService.SetPinBinding(tonBadDb, PlcPinNames.Pt, "T#1s", dbProg);
        tonBadDb.SetPin(PlcPinNames.Et, "%DB10.DBD0");

        var rtEt = new PlcRuntimeEngine { CollectLiveOverlay = false };
        rtEt.ExecuteScanCycle(dbProg, 50L);
        Assert.Equal(0x8205, rtEt.LastErrorCode);
        Assert.False(rtEt.CpuStopRequested);

        for (int i = 0; i < 50; i++) rtEt.ExecuteScanCycle(dbProg, 50L);
        long beforeEt = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) rtEt.ExecuteScanCycle(dbProg, 50L);
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - beforeEt);

        var cvDbProg = new PlcProgramModel();
        cvDbProg.DataBlocks.Add(new PlcDataBlock { Number = 10, Name = "OptDb", Kind = PlcDataBlockKind.Global, IsOptimized = true });
        var nwDbCv = new LadderNetwork { Title = "Bad DB CV" };
        cvDbProg.Networks.Add(nwDbCv);
        var ctuBadDb = LadderGraphEditorService.AddSeriesNode(nwDbCv, cvDbProg, LadderElementKind.CounterCTU);
        ctuBadDb.SetPin(PlcPinNames.Cv, "%DB10.DBD0");

        var rtCv = new PlcRuntimeEngine { CollectLiveOverlay = false };
        rtCv.ExecuteScanCycle(cvDbProg, 50L);
        Assert.Equal(0x8205, rtCv.LastErrorCode);
        Assert.False(rtCv.CpuStopRequested);

        for (int i = 0; i < 50; i++) rtCv.ExecuteScanCycle(cvDbProg, 50L);
        long beforeCv = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) rtCv.ExecuteScanCycle(cvDbProg, 50L);
        Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - beforeCv);
    }

    [Fact]
    public void S85_PlcMove_PreservesSameWidthBitString_AndFlagsNumericNarrowingOverflow()
    {
        // 1. Word 16#FFFF -> Int %MW2 preserves raw bits (-1), ENO = true, LastErrorCode = 0
        var bitProg = new PlcProgramModel();
        var nwBit = new LadderNetwork { Title = "BitString Move" };
        bitProg.Networks.Add(nwBit);
        var mvBit = LadderGraphEditorService.AddSeriesNode(nwBit, bitProg, LadderElementKind.Move);
        LadderGraphEditorService.SetPinBinding(mvBit, PlcPinNames.In, "16#FFFF", bitProg);
        LadderGraphEditorService.SetPinBinding(mvBit, PlcPinNames.Out1, "%MW2", bitProg);
        var qBit = LadderGraphEditorService.AddSeriesNode(nwBit, bitProg, LadderElementKind.CoilOut, mvBit.Id, PlcPinNames.Eno);
        qBit.Operand = "%Q0.0";

        Assert.True(PlcProgramCompiler.Compile(bitProg).Success);
        var rtBit = new PlcRuntimeEngine();
        rtBit.ExecuteScanCycle(bitProg, 50L);
        Assert.Equal(-1, rtBit.ReadTypedValue("%MW2", PlcDataType.Int).AsInt64);
        Assert.True(rtBit.PhysicalDq[0]);
        Assert.Equal(0, rtBit.LastErrorCode);

        // 2. DInt 100000 -> Int %MW4 overflows: ENO = false, 0x8203, preserves previous %MW4 (77)
        var dintProg = new PlcProgramModel();
        var nwDint = new LadderNetwork { Title = "DInt Overflow Move" };
        dintProg.Networks.Add(nwDint);
        var mvDint = LadderGraphEditorService.AddSeriesNode(nwDint, dintProg, LadderElementKind.Move);
        LadderGraphEditorService.SetPinBinding(mvDint, PlcPinNames.In, "100000", dintProg);
        LadderGraphEditorService.SetPinBinding(mvDint, PlcPinNames.Out1, "%MW4", dintProg);
        var qDint = LadderGraphEditorService.AddSeriesNode(nwDint, dintProg, LadderElementKind.CoilOut, mvDint.Id, PlcPinNames.Eno);
        qDint.Operand = "%Q0.1";

        Assert.True(PlcProgramCompiler.Compile(dintProg).Success);
        var rtDint = new PlcRuntimeEngine();
        rtDint.WriteTypedValue("%MW4", PlcValue.FromInt(77));
        rtDint.ExecuteScanCycle(dintProg, 50L);
        Assert.Equal(77, rtDint.ReadTypedValue("%MW4", PlcDataType.Int).AsInt64);
        Assert.False(rtDint.PhysicalDq[1]);
        Assert.Equal(0x8203, rtDint.LastErrorCode);

        // 3. Real NaN and Real 1e20 -> Int %MW4 overflow: ENO = false, 0x8203, preserves previous %MW4 (77)
        var realProg = new PlcProgramModel();
        realProg.Tags.Add(new PlcTagEntry { Name = "R_IN", Address = "%MD32", DataType = "Real" });
        var nwReal = new LadderNetwork { Title = "Real Overflow Move" };
        realProg.Networks.Add(nwReal);
        var mvReal = LadderGraphEditorService.AddSeriesNode(nwReal, realProg, LadderElementKind.Move);
        mvReal.DataType = "Real";
        LadderGraphEditorService.SetPinBinding(mvReal, PlcPinNames.In, "%MD32", realProg);
        LadderGraphEditorService.SetPinBinding(mvReal, PlcPinNames.Out1, "%MW4", realProg);
        var qReal = LadderGraphEditorService.AddSeriesNode(nwReal, realProg, LadderElementKind.CoilOut, mvReal.Id, PlcPinNames.Eno);
        qReal.Operand = "%Q0.2";

        Assert.True(PlcProgramCompiler.Compile(realProg).Success);
        var rtReal = new PlcRuntimeEngine();
        rtReal.WriteTypedValue("%MW4", PlcValue.FromInt(77));
        rtReal.WriteTypedValue("%MD32", PlcValue.FromRawBits(0x7FC00000u, PlcDataType.Real)); // NaN
        rtReal.ExecuteScanCycle(realProg, 50L);
        Assert.Equal(77, rtReal.ReadTypedValue("%MW4", PlcDataType.Int).AsInt64);
        Assert.False(rtReal.PhysicalDq[2]);
        Assert.Equal(0x8203, rtReal.LastErrorCode);

        var rtRealHuge = new PlcRuntimeEngine();
        rtRealHuge.WriteTypedValue("%MW4", PlcValue.FromInt(77));
        rtRealHuge.WriteTypedValue("%MD32", PlcValue.FromReal(1e20f));
        rtRealHuge.ExecuteScanCycle(realProg, 50L);
        Assert.Equal(77, rtRealHuge.ReadTypedValue("%MW4", PlcDataType.Int).AsInt64);
        Assert.False(rtRealHuge.PhysicalDq[2]);
        Assert.Equal(0x8203, rtRealHuge.LastErrorCode);

        // 4. Multi-output Move atomic pre-validation: OUT1 (%MD20) fits 100000, OUT2 (%MW6) overflows -> neither mutated!
        var multiProg = new PlcProgramModel();
        var nwMulti = new LadderNetwork { Title = "Multi-Output Atomic Move" };
        multiProg.Networks.Add(nwMulti);
        var mvMulti = LadderGraphEditorService.AddSeriesNode(nwMulti, multiProg, LadderElementKind.Move);
        LadderGraphEditorService.SetPinBinding(mvMulti, PlcPinNames.In, "100000", multiProg);
        LadderGraphEditorService.SetPinBinding(mvMulti, PlcPinNames.Out1, "%MD20", multiProg);
        LadderGraphEditorService.AddExtraOutputPin(mvMulti);
        LadderGraphEditorService.SetPinBinding(mvMulti, "OUT2", "%MW6", multiProg);
        var qMulti = LadderGraphEditorService.AddSeriesNode(nwMulti, multiProg, LadderElementKind.CoilOut, mvMulti.Id, PlcPinNames.Eno);
        qMulti.Operand = "%Q0.3";

        Assert.True(PlcProgramCompiler.Compile(multiProg).Success);
        var rtMulti = new PlcRuntimeEngine();
        rtMulti.WriteTypedValue("%MD20", PlcValue.FromDInt(1234));
        rtMulti.WriteTypedValue("%MW6", PlcValue.FromInt(55));
        rtMulti.ExecuteScanCycle(multiProg, 50L);

        Assert.Equal(1234, rtMulti.ReadTypedValue("%MD20", PlcDataType.DInt).AsInt64);
        Assert.Equal(55, rtMulti.ReadTypedValue("%MW6", PlcDataType.Int).AsInt64);
        Assert.False(rtMulti.PhysicalDq[3]);
        Assert.Equal(0x8203, rtMulti.LastErrorCode);
    }
}
