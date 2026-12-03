using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using Xunit;

namespace WiringSim.Tests;

public class PlcScanCycleAlgorithmTests
{
    [Fact]
    public void FlipFlopRS_IsSetDominant_WithContactBranchesOnBothPins()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "RS Set Dominant" };
        prog.Networks.Add(nw);

        var cR = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cR.Operand = "%I0.0";
        var cS1 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cS1.Operand = "%I0.1";
        var rs = LadderGraphEditorService.CreateNode(prog, LadderElementKind.FlipFlopRS);
        rs.Operand = "%M2.0";
        var coil = LadderGraphEditorService.CreateNode(prog, LadderElementKind.CoilOut);
        coil.Operand = "%Q0.0";

        LadderGraphEditorService.AddSeriesNode(nw, cR);
        LadderGraphEditorService.AddSeriesNode(nw, rs, cR.Id, PlcPinNames.Out);
        LadderGraphEditorService.AttachBranchToPin(nw, rs.Id, PlcPinNames.S1, [cS1]);
        LadderGraphEditorService.AddSeriesNode(nw, coil, rs.Id, PlcPinNames.Q);

        Assert.True(PlcProgramCompiler.Compile(prog).Success);
        var rt = new PlcRuntimeEngine();

        // R=0, S1=1 -> Q=1
        rt.Di[0] = false; rt.Di[1] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.True(rt.Dq[0]);

        // R=0, S1=0 -> Hold Q=1
        rt.Di[0] = false; rt.Di[1] = false;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.True(rt.Dq[0]);

        // R=1, S1=0 -> Q=0
        rt.Di[0] = true; rt.Di[1] = false;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.False(rt.Dq[0]);

        // R=1, S1=1 -> SET DOMINANT => Q=1
        rt.Di[0] = true; rt.Di[1] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.True(rt.Dq[0]);
    }

    [Fact]
    public void FlipFlopSR_IsResetDominant_WithContactBranchesOnBothPins()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "SR Reset Dominant" };
        prog.Networks.Add(nw);

        var cS = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cS.Operand = "%I0.0";
        var cR1 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cR1.Operand = "%I0.1";
        var sr = LadderGraphEditorService.CreateNode(prog, LadderElementKind.FlipFlopSR);
        sr.Operand = "%M2.1";
        var coil = LadderGraphEditorService.CreateNode(prog, LadderElementKind.CoilOut);
        coil.Operand = "%Q0.0";

        LadderGraphEditorService.AddSeriesNode(nw, cS);
        LadderGraphEditorService.AddSeriesNode(nw, sr, cS.Id, PlcPinNames.Out);
        LadderGraphEditorService.AttachBranchToPin(nw, sr.Id, PlcPinNames.R1, [cR1]);
        LadderGraphEditorService.AddSeriesNode(nw, coil, sr.Id, PlcPinNames.Q);

        Assert.True(PlcProgramCompiler.Compile(prog).Success);
        var rt = new PlcRuntimeEngine();

        // S=1, R1=0 -> Q=1
        rt.Di[0] = true; rt.Di[1] = false;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.True(rt.Dq[0]);

        // S=0, R1=0 -> Hold Q=1
        rt.Di[0] = false; rt.Di[1] = false;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.True(rt.Dq[0]);

        // S=1, R1=1 -> RESET DOMINANT => Q=0
        rt.Di[0] = true; rt.Di[1] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.False(rt.Dq[0]);
    }

    [Fact]
    public void CounterCTU_IncrementsOnlyOnRisingEdge_ResetsOnLevel_AndWritesCvPin()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "CTU Test" };
        prog.Networks.Add(nw);

        var cCu = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO);
        cCu.Operand = "%I0.0";
        var ctu = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CounterCTU, cCu.Id);
        LadderGraphEditorService.SetPinBinding(ctu, PlcPinNames.Pv, "3");
        LadderGraphEditorService.SetPinBinding(ctu, PlcPinNames.Cv, "%MW10");

        var cR = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cR.Operand = "%I0.1";
        LadderGraphEditorService.AttachBranchToPin(nw, ctu.Id, PlcPinNames.R, [cR]);

        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, ctu.Id, PlcPinNames.Q);
        q.Operand = "%Q0.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);
        var rt = new PlcRuntimeEngine();

        // Giữ CU=1 liên tục 4 vòng quét -> chỉ tăng đúng 1 đơn vị tại sườn lên đầu tiên!
        rt.Di[0] = true;
        for (int i = 0; i < 4; i++) rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(1, rt.ReadWordOrConstant("%MW10"));
        Assert.False(rt.Dq[0]);

        // Tạo thêm 2 sườn lên (0 -> 1) -> CV = 3 => Q = 1
        for (int pulse = 0; pulse < 2; pulse++)
        {
            rt.Di[0] = false; rt.ExecuteScanCycle(prog, 0.05);
            rt.Di[0] = true; rt.ExecuteScanCycle(prog, 0.05);
        }
        Assert.Equal(3, rt.ReadWordOrConstant("%MW10"));
        Assert.True(rt.Dq[0]);

        // Giữ CU=1 đồng thời bật R=1 -> CV=0, Q=0
        rt.Di[1] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(0, rt.ReadWordOrConstant("%MW10"));
        Assert.False(rt.Dq[0]);

        // Nhả R=0 trong khi CU vẫn giữ 1 -> KHÔNG được đếm giả (CV vẫn là 0)
        rt.Di[1] = false;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(0, rt.ReadWordOrConstant("%MW10"));
    }

    [Fact]
    public void CounterCTD_And_CTUD_SupportIndependentQuQdBranches_AndLevelPriority()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "CTUD Full Test" };
        prog.Networks.Add(nw);

        var cCu = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO); cCu.Operand = "%I0.0";
        var ctud = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CounterCTUD, cCu.Id);
        LadderGraphEditorService.SetPinBinding(ctud, PlcPinNames.Pv, "2");
        LadderGraphEditorService.SetPinBinding(ctud, PlcPinNames.Cv, "%MW20");

        var cCd = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO); cCd.Operand = "%I0.1";
        var cR = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO); cR.Operand = "%I0.2";
        var cLd = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO); cLd.Operand = "%I0.3";
        LadderGraphEditorService.AttachBranchToPin(nw, ctud.Id, PlcPinNames.Cd, [cCd]);
        LadderGraphEditorService.AttachBranchToPin(nw, ctud.Id, PlcPinNames.R, [cR]);
        LadderGraphEditorService.AttachBranchToPin(nw, ctud.Id, PlcPinNames.Ld, [cLd]);

        var qUp = LadderGraphEditorService.CreateNode(prog, LadderElementKind.CoilOut); qUp.Operand = "%Q0.0";
        var qDown = LadderGraphEditorService.CreateNode(prog, LadderElementKind.CoilOut); qDown.Operand = "%Q0.1";
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw, ctud.Id, PlcPinNames.Qu, qUp);
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw, ctud.Id, PlcPinNames.Qd, qDown);

        Assert.True(PlcProgramCompiler.Compile(prog).Success);
        var rt = new PlcRuntimeEngine();

        // Khởi tạo: CV=0 => QU=0, QD=1
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(0, rt.ReadWordOrConstant("%MW20"));
        Assert.False(rt.Dq[0]);
        Assert.True(rt.Dq[1]);

        // LD=1 -> nạp CV=PV=2 => QU=1, QD=0
        rt.Di[3] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(2, rt.ReadWordOrConstant("%MW20"));
        Assert.True(rt.Dq[0]);
        Assert.False(rt.Dq[1]);

        // Nhả LD, đếm xuống 1 xung CD -> CV=1 => QU=0, QD=0
        rt.Di[3] = false;
        rt.Di[1] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(1, rt.ReadWordOrConstant("%MW20"));
        Assert.False(rt.Dq[0]);
        Assert.False(rt.Dq[1]);

        // Đếm xuống lần 2 -> CV=0 => QU=0, QD=1
        rt.Di[1] = false; rt.ExecuteScanCycle(prog, 0.05);
        rt.Di[1] = true; rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(0, rt.ReadWordOrConstant("%MW20"));
        Assert.False(rt.Dq[0]);
        Assert.True(rt.Dq[1]);

        // Ưu tiên R > LD: bật đồng thời R=1 và LD=1 -> CV=0
        rt.Di[1] = false;
        rt.Di[2] = true; rt.Di[3] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(0, rt.ReadWordOrConstant("%MW20"));
    }

    [Fact]
    public void CounterCTD_LoadsOnLevelLd_DecrementsOnlyOnRisingEdgeCd_AndWritesCvPin()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "CTD Standalone Test" };
        prog.Networks.Add(nw);

        var cCd = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO); cCd.Operand = "%I0.0";
        var ctd = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CounterCTD, cCd.Id);
        LadderGraphEditorService.SetPinBinding(ctd, PlcPinNames.Pv, "2");
        LadderGraphEditorService.SetPinBinding(ctd, PlcPinNames.Cv, "%MW14");

        var cLd = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO); cLd.Operand = "%I0.1";
        LadderGraphEditorService.AttachBranchToPin(nw, ctd.Id, PlcPinNames.Ld, [cLd]);
        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, ctd.Id, PlcPinNames.Q); q.Operand = "%Q0.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);
        var rt = new PlcRuntimeEngine();

        // LD=1 -> nạp CV=2, Q=0
        rt.Di[1] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(2, rt.ReadWordOrConstant("%MW14"));
        Assert.False(rt.Dq[0]);

        // Nhả LD, giữ CD=1 liên tục 3 vòng -> chỉ giảm đúng 1 đơn vị (CV=1, Q=0)
        rt.Di[1] = false;
        rt.Di[0] = true;
        for (int i = 0; i < 3; i++) rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(1, rt.ReadWordOrConstant("%MW14"));
        Assert.False(rt.Dq[0]);

        // Tạo sườn lên CD lần 2 -> CV=0 => Q=1
        rt.Di[0] = false; rt.ExecuteScanCycle(prog, 0.05);
        rt.Di[0] = true; rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(0, rt.ReadWordOrConstant("%MW14"));
        Assert.True(rt.Dq[0]);
    }

    [Fact]
    public void TimerTON_AccumulatesRealDeltaTime_ReadsDynamicPtFromMd12_AndWritesEt()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "SET_PT", Address = "%MD12", DataType = "Time" });
        prog.Tags.Add(new PlcTagEntry { Name = "CUR_ET", Address = "%MD16", DataType = "Time" });

        var nw = new LadderNetwork { Title = "TON Dynamic PT" };
        prog.Networks.Add(nw);

        var cIn = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO); cIn.Operand = "%I0.0";
        var ton = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.TimerTON, cIn.Id);
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Pt, "%MD12");
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Et, "%MD16");
        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, ton.Id, PlcPinNames.Q); q.Operand = "%Q0.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);
        var rt = new PlcRuntimeEngine();
        rt.WriteTypedValue("%MD12", PlcValue.FromTimeMs(2000)); // 2s

        // Quét với deltaTime biến thiên: 0.3s + 0.45s + 0.25s = 1.0s (1000ms) -> chưa đạt 2000ms
        rt.Di[0] = true;
        rt.ExecuteScanCycle(prog, 0.30);
        rt.ExecuteScanCycle(prog, 0.45);
        rt.ExecuteScanCycle(prog, 0.25);
        Assert.False(rt.Dq[0]);
        Assert.Equal(1000, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Đổi động %MD12 xuống 900ms ngay khi đang chạy -> TON cập nhật động lập tức bật Q=1 và kẹp ET=900ms
        rt.WriteTypedValue("%MD12", PlcValue.FromTimeMs(900));
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.True(rt.Dq[0]);
        Assert.Equal(900, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Ngắt IN -> reset ET=0, Q=0
        rt.Di[0] = false;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.False(rt.Dq[0]);
        Assert.Equal(0, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);
    }

    [Fact]
    public void TimerTOF_DelaysOffWithDynamicPt_AndRealDeltaTime()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "TOF_PT", Address = "%MD12", DataType = "Time" });
        prog.Tags.Add(new PlcTagEntry { Name = "TOF_ET", Address = "%MD16", DataType = "Time" });

        var nw = new LadderNetwork { Title = "TOF Test" };
        prog.Networks.Add(nw);

        var cIn = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO); cIn.Operand = "%I0.0";
        var tof = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.TimerTOF, cIn.Id);
        LadderGraphEditorService.SetPinBinding(tof, PlcPinNames.Pt, "%MD12");
        LadderGraphEditorService.SetPinBinding(tof, PlcPinNames.Et, "%MD16");
        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, tof.Id, PlcPinNames.Q); q.Operand = "%Q0.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);
        var rt = new PlcRuntimeEngine();
        rt.WriteTypedValue("%MD12", PlcValue.FromTimeMs(1000));

        // IN=1 -> Q=1, ET=0
        rt.Di[0] = true;
        rt.ExecuteScanCycle(prog, 0.1);
        Assert.True(rt.Dq[0]);
        Assert.Equal(0, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // IN=0 -> vòng quét sườn xuống đầu tiên chuẩn IEC giữ Q=1, ET=0ms (tránh nuốt trễ khi dt>=PT)
        rt.Di[0] = false;
        rt.ExecuteScanCycle(prog, 0.4);
        Assert.True(rt.Dq[0]);
        Assert.Equal(0, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Vòng quét kế tiếp bắt đầu cộng dt: 0.4s + 0.4s = 0.8s (vẫn Q=1)
        rt.ExecuteScanCycle(prog, 0.4);
        Assert.True(rt.Dq[0]);
        Assert.Equal(400, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);
        rt.ExecuteScanCycle(prog, 0.4);
        Assert.True(rt.Dq[0]);
        Assert.Equal(800, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Thêm 0.2s -> đủ 1000ms => Q=0
        rt.ExecuteScanCycle(prog, 0.2);
        Assert.False(rt.Dq[0]);
        Assert.Equal(1000, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);
    }

    [Fact]
    public void TimerTP_LatchesPtAtRisingEdge_OptionA_S7Standard()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "TP_PT", Address = "%MD12", DataType = "Time" });
        prog.Tags.Add(new PlcTagEntry { Name = "TP_ET", Address = "%MD16", DataType = "Time" });

        var nw = new LadderNetwork { Title = "TP Option A" };
        prog.Networks.Add(nw);

        var cIn = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO); cIn.Operand = "%I0.0";
        var tp = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.TimerTP, cIn.Id);
        LadderGraphEditorService.SetPinBinding(tp, PlcPinNames.Pt, "%MD12");
        LadderGraphEditorService.SetPinBinding(tp, PlcPinNames.Et, "%MD16");
        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, tp.Id, PlcPinNames.Q); q.Operand = "%Q0.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);
        var rt = new PlcRuntimeEngine();
        rt.WriteTypedValue("%MD12", PlcValue.FromTimeMs(1000)); // 1s

        // Vòng quét sườn lên kích xung chuẩn IEC -> chốt PT=1000ms, Q=1, ET=0ms (bắt đầu cộng dt từ vòng kế tiếp)
        rt.Di[0] = true;
        rt.ExecuteScanCycle(prog, 0.2);
        Assert.True(rt.Dq[0]);
        Assert.Equal(0, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Đổi %MD12 sang 5000ms ngay giữa xung VÀ nhả IN=0 -> theo Phương án A (S7-1200/1500), xung vẫn giữ PT đã chốt = 1000ms!
        rt.WriteTypedValue("%MD12", PlcValue.FromTimeMs(5000));
        rt.Di[0] = false;
        rt.ExecuteScanCycle(prog, 0.5); // 500ms < 1000ms -> Q=1
        Assert.True(rt.Dq[0]);
        Assert.Equal(500, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);
        rt.ExecuteScanCycle(prog, 0.5); // 1000ms -> hết xung
        Assert.False(rt.Dq[0]);

        // Lần kích mới -> chốt PT mới = 5000ms
        rt.ExecuteScanCycle(prog, 0.05); // ET=0 khi IN=0 và không chạy xung
        Assert.Equal(0, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);
        rt.Di[0] = true;
        rt.ExecuteScanCycle(prog, 0.2); // vòng kích hoạt đầu: ET=0, Q=1, chốt PT=5000ms
        Assert.True(rt.Dq[0]);
        rt.ExecuteScanCycle(prog, 1.5); // 1500ms < 5000ms -> Q vẫn 1
        Assert.True(rt.Dq[0]);
    }

    [Fact]
    public void TimerTONR_RetainsElapsedTime_ResetsOnWiredRPin_AndReadsDynamicPt()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "TONR_PT", Address = "%MD12", DataType = "Time" });
        prog.Tags.Add(new PlcTagEntry { Name = "TONR_ET", Address = "%MD16", DataType = "Time" });

        var nw = new LadderNetwork { Title = "TONR Test" };
        prog.Networks.Add(nw);

        var cIn = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO); cIn.Operand = "%I0.0";
        var tonr = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.TimerTONR, cIn.Id);
        LadderGraphEditorService.SetPinBinding(tonr, PlcPinNames.Pt, "%MD12");
        LadderGraphEditorService.SetPinBinding(tonr, PlcPinNames.Et, "%MD16");
        var cR = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO); cR.Operand = "%I0.1";
        LadderGraphEditorService.AttachBranchToPin(nw, tonr.Id, PlcPinNames.R, [cR]);
        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, tonr.Id, PlcPinNames.Q); q.Operand = "%Q0.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);
        var rt = new PlcRuntimeEngine();
        rt.WriteTypedValue("%MD12", PlcValue.FromTimeMs(1000));

        // Chạy 0.4s rồi ngắt -> giữ nguyên 400ms
        rt.Di[0] = true; rt.ExecuteScanCycle(prog, 0.4);
        rt.Di[0] = false; rt.ExecuteScanCycle(prog, 0.5);
        Assert.False(rt.Dq[0]);
        Assert.Equal(400, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Chạy tiếp 0.6s -> đạt 1000ms => Q=1
        rt.Di[0] = true; rt.ExecuteScanCycle(prog, 0.6);
        Assert.True(rt.Dq[0]);
        Assert.Equal(1000, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        // Ngắt IN -> Q vẫn giữ 1; bật R (%I0.1=1) -> reset ET=0, Q=0
        rt.Di[0] = false; rt.ExecuteScanCycle(prog, 0.1);
        Assert.True(rt.Dq[0]);
        rt.Di[1] = true; rt.ExecuteScanCycle(prog, 0.1);
        Assert.False(rt.Dq[0]);
        Assert.Equal(0, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);
    }

    [Fact]
    public void Math_Move_And_Comparators_EnforceStrictEnEnoSemantics()
    {
        var prog = new PlcProgramModel();

        // NW1: %I0.0 -> ADD(%MW2 + %MW4 -> %MW6) -> SUB(%MW6 - 2 -> %MW8) -> MUL(%MW8 * 3 -> %MW10) -> DIV(%MW10 / %MW12 -> %MW14) -> MOVE(%MW14 -> %MW16) -> Coil %Q0.0
        var nw1 = new LadderNetwork { Title = "Math & Move EN/ENO Chain" };
        prog.Networks.Add(nw1);

        var cEn = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.ContactNO); cEn.Operand = "%I0.0";

        var add = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.MathAdd, cEn.Id);
        LadderGraphEditorService.SetPinBinding(add, PlcPinNames.In1, "%MW2");
        LadderGraphEditorService.SetPinBinding(add, PlcPinNames.In2, "%MW4");
        LadderGraphEditorService.SetPinBinding(add, PlcPinNames.Out, "%MW6");

        var sub = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.MathSub, add.Id, PlcPinNames.Eno);
        LadderGraphEditorService.SetPinBinding(sub, PlcPinNames.In1, "%MW6");
        LadderGraphEditorService.SetPinBinding(sub, PlcPinNames.In2, "2");
        LadderGraphEditorService.SetPinBinding(sub, PlcPinNames.Out, "%MW8");

        var mul = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.MathMul, sub.Id, PlcPinNames.Eno);
        LadderGraphEditorService.SetPinBinding(mul, PlcPinNames.In1, "%MW8");
        LadderGraphEditorService.SetPinBinding(mul, PlcPinNames.In2, "3");
        LadderGraphEditorService.SetPinBinding(mul, PlcPinNames.Out, "%MW10");

        var div = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.MathDiv, mul.Id, PlcPinNames.Eno);
        LadderGraphEditorService.SetPinBinding(div, PlcPinNames.In1, "%MW10");
        LadderGraphEditorService.SetPinBinding(div, PlcPinNames.In2, "%MW12");
        LadderGraphEditorService.SetPinBinding(div, PlcPinNames.Out, "%MW14");

        var mov = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.Move, div.Id, PlcPinNames.Eno);
        LadderGraphEditorService.SetPinBinding(mov, PlcPinNames.In, "%MW14");
        LadderGraphEditorService.SetPinBinding(mov, PlcPinNames.Out1, "%MW16");

        var qMath = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.CoilOut, mov.Id, PlcPinNames.Eno); qMath.Operand = "%Q0.0";

        // NW2: %I0.1 -> CMP == (%MW20 == 10) -> Coil %Q0.1
        var nw2 = new LadderNetwork { Title = "Compare EN && (IN1 == IN2)" };
        prog.Networks.Add(nw2);
        var cCmpEn = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.ContactNO); cCmpEn.Operand = "%I0.1";
        var cmpEq = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.CmpEqual, cCmpEn.Id);
        LadderGraphEditorService.SetPinBinding(cmpEq, PlcPinNames.In1, "%MW20");
        LadderGraphEditorService.SetPinBinding(cmpEq, PlcPinNames.In2, "10");
        var qCmp = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.CoilOut, cmpEq.Id, PlcPinNames.Eno); qCmp.Operand = "%Q0.1";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);
        var rt = new PlcRuntimeEngine();
        rt.WriteNumber("%MW2", 5);
        rt.WriteNumber("%MW4", 7);
        rt.WriteNumber("%MW12", 5);
        rt.WriteNumber("%MW16", 999);
        rt.WriteNumber("%MW20", 10); // Thỏa điều kiện == 10 nhưng EN (%I0.1) đang FALSE!

        // Khi EN = false: Math/Move KHÔNG thực thi (%MW16 vẫn là 999), Compare xuất ENO = false dù 10 == 10!
        rt.Di[0] = false;
        rt.Di[1] = false;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(999, rt.ReadWordOrConstant("%MW16"));
        Assert.False(rt.Dq[0]);
        Assert.False(rt.Dq[1]);

        // Khi EN = true: ((5 + 7) - 2) * 3 / 5 = 6 -> %MW16 = 6, ENO = true -> Q0.0 = 1; Compare EN=true & 10==10 -> Q0.1 = 1
        rt.Di[0] = true;
        rt.Di[1] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(12, rt.ReadWordOrConstant("%MW6"));
        Assert.Equal(10, rt.ReadWordOrConstant("%MW8"));
        Assert.Equal(30, rt.ReadWordOrConstant("%MW10"));
        Assert.Equal(6, rt.ReadWordOrConstant("%MW14"));
        Assert.Equal(6, rt.ReadWordOrConstant("%MW16"));
        Assert.True(rt.Dq[0]);
        Assert.True(rt.Dq[1]);

        // Chia cho 0 (%MW12 = 0): DIV xuất ENO = false -> MOVE không chạy (%MW16 giữ nguyên 6), Q0.0 = 0!
        rt.WriteNumber("%MW12", 0);
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.False(rt.Dq[0]);
        Assert.Equal(6, rt.ReadWordOrConstant("%MW16"));
        Assert.False(rt.GetLivePinState(div.Id, PlcPinNames.Eno));
    }

    [Theory]
    [InlineData(LadderElementKind.CmpEqual, 10, 10, true)]
    [InlineData(LadderElementKind.CmpEqual, 10, 11, false)]
    [InlineData(LadderElementKind.CmpNotEqual, 10, 11, true)]
    [InlineData(LadderElementKind.CmpNotEqual, 10, 10, false)]
    [InlineData(LadderElementKind.CmpGreater, 11, 10, true)]
    [InlineData(LadderElementKind.CmpGreater, 10, 10, false)]
    [InlineData(LadderElementKind.CmpLess, 9, 10, true)]
    [InlineData(LadderElementKind.CmpLess, 10, 10, false)]
    [InlineData(LadderElementKind.CmpGreaterOrEqual, 10, 10, true)]
    [InlineData(LadderElementKind.CmpGreaterOrEqual, 9, 10, false)]
    [InlineData(LadderElementKind.CmpLessOrEqual, 10, 10, true)]
    [InlineData(LadderElementKind.CmpLessOrEqual, 11, 10, false)]
    public void AllSixComparators_RespectEnGateAndComparisonOperator(LadderElementKind cmpKind, int in1, int in2, bool expectedWhenEnTrue)
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = $"Compare {cmpKind}" };
        prog.Networks.Add(nw);

        var cEn = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO); cEn.Operand = "%I0.0";
        var cmp = LadderGraphEditorService.AddSeriesNode(nw, prog, cmpKind, cEn.Id);
        LadderGraphEditorService.SetPinBinding(cmp, PlcPinNames.In1, in1.ToString());
        LadderGraphEditorService.SetPinBinding(cmp, PlcPinNames.In2, in2.ToString());
        var coil = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, cmp.Id, PlcPinNames.Eno); coil.Operand = "%Q0.0";

        Assert.True(PlcProgramCompiler.Compile(prog).Success);
        var rt = new PlcRuntimeEngine();

        // EN = false -> luôn false bất kể kết quả so sánh
        rt.Di[0] = false;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.False(rt.Dq[0]);

        // EN = true -> đúng bằng kết quả phép so sánh
        rt.Di[0] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(expectedWhenEnTrue, rt.Dq[0]);
    }
}
