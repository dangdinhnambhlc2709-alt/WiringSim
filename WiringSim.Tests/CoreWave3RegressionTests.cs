using WiringSim.Models;
using WiringSim.Models.Components.Loads;
using WiringSim.Models.Components.Sources;
using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using WiringSim.Simulation;
using Xunit;

namespace WiringSim.Tests;

/// <summary>
/// Bộ Unit Test hồi quy Đợt 3 (TDD):
/// - Đọc thành viên DB (%DB1.Q / %DB1.ET) & CoilRT/CoilPT tách biệt hoàn toàn bên trong CALL FB.
/// - Truy xuất ngoại vi tức thời :P (%QB0:P không xả sớm %Q1.0; %IB1:P & %IB64:P/%IW64:P đọc đúng phần cứng).
/// - PWM chống kẹt pha Nyquist (20Hz @ 50ms) và tự gỡ Force cũ khi chiếm quyền chân DQ.
/// - HSC nạp lại NEW_CV tại mọi sườn lên EN và gỡ Force cũ trên chân DI.
/// - PID_Compact triệt tiêu Derivative Kick khi tắt/bật lại EN.
/// - ModbusMaster & ModbusTcpClient chỉ thực thi 1 lần tại sườn lên REQ.
/// - CircuitSimulationEngine hiển thị đúng điện áp pha (220V) cho dây pha đơn L1/L2/L3.
/// </summary>
public sealed class CoreWave3RegressionTests
{
    // =========================================================================
    // 1. Đọc thành viên DB (%DB1.Q) & CoilRT/CoilPT cách ly tuyệt đối trong CALL FB
    // =========================================================================

    [Fact]
    public void CallFb_DbMemberReadAndTimerCoils_AreStrictlyIsolatedPerInstanceDb()
    {
        var prog = new PlcProgramModel { SchemaVersion = "2.0" };

        // FB1:
        // - NW1: ContactNO(%DB1.Q) -> CoilOut(%M50.0)   (đọc thành viên DB TRƯỚC lệnh TON)
        // - NW2: ContactNO(%M49.0) -> TON(%DB1, PT=T#500ms)
        // - NW3: ContactNO(%M49.1) -> CoilRT(%DB1)      (Reset Timer cục bộ trong FB)
        // - NW4: ContactNO(%M49.2) -> CoilPT(%DB1, PT=T#200ms) (Đổi PT cục bộ trong FB)
        // - NW5: ContactNO(%DB1.Q) -> CoilOut(%M50.1)
        var fb1 = new PlcCodeBlock { Name = "FB1", Kind = PlcBlockKind.FB, Number = 1 };

        static LadderNetwork MakeSeriesNet(params (LadderElementKind Kind, string Op, string? PinName, string? PinVal)[] items)
        {
            var nw = new LadderNetwork();
            var g = new LadderNetworkGraph();
            string prevId = LadderNetworkGraph.PowerRailNodeId;
            string prevPin = PlcPinNames.Out;
            foreach (var (kind, op, pinName, pinVal) in items)
            {
                var n = new LadderGraphNode
                {
                    Id = Guid.NewGuid().ToString("N")[..8],
                    Kind = kind,
                    Operand = op
                };
                if (!string.IsNullOrEmpty(pinName) && pinVal is not null)
                    n.SetPin(pinName, pinVal);
                g.Nodes.Add(n);
                g.AddConnection(prevId, prevPin, n.Id, PlcPinSchema.GetPrimaryFlowInputPin(kind));
                prevId = n.Id;
                prevPin = PlcPinSchema.GetPrimaryFlowOutputPin(kind);
            }
            nw.Graph = g;
            return nw;
        }

        fb1.Networks.Add(MakeSeriesNet((LadderElementKind.ContactNO, "%DB1.Q", null, null), (LadderElementKind.CoilOut, "%M50.0", null, null)));
        fb1.Networks.Add(MakeSeriesNet((LadderElementKind.ContactNO, "%M49.0", null, null), (LadderElementKind.TimerTON, "%DB1", PlcPinNames.Pt, "T#500ms")));
        fb1.Networks.Add(MakeSeriesNet((LadderElementKind.ContactNO, "%M49.1", null, null), (LadderElementKind.CoilRT, "%DB1", null, null)));
        fb1.Networks.Add(MakeSeriesNet((LadderElementKind.ContactNO, "%M49.2", null, null), (LadderElementKind.CoilPT, "%DB1", PlcPinNames.Pt, "T#200ms")));
        fb1.Networks.Add(MakeSeriesNet((LadderElementKind.ContactNO, "%DB1.Q", null, null), (LadderElementKind.CoilOut, "%M50.1", null, null)));
        prog.AdditionalBlocks.Add(fb1);

        // OB1:
        // - NW1: Global TON(%DB1, PT=T#100ms) luôn kích -> global %DB1.Q = true sau 0.2s (không được rò vào FB1!)
        prog.Networks.Add(MakeSeriesNet((LadderElementKind.TimerTON, "%DB1", PlcPinNames.Pt, "T#100ms")));

        // - Instance 1 (%DB10): nhận điều khiển từ %I0.0 (IN), %I0.2 (RT), %I0.3 (PT) -> xuất %Q0.0 (NW1) và %Q0.1 (NW5)
        prog.Networks.Add(MakeSeriesNet((LadderElementKind.ContactNO, "%I0.0", null, null), (LadderElementKind.CoilOut, "%M49.0", null, null)));
        prog.Networks.Add(MakeSeriesNet((LadderElementKind.ContactNO, "%I0.2", null, null), (LadderElementKind.CoilOut, "%M49.1", null, null)));
        prog.Networks.Add(MakeSeriesNet((LadderElementKind.ContactNO, "%I0.3", null, null), (LadderElementKind.CoilOut, "%M49.2", null, null)));
        prog.Networks.Add(MakeSeriesNet((LadderElementKind.CallBlock, "FB1", PlcPinNames.Db, "%DB10")));
        prog.Networks.Add(MakeSeriesNet((LadderElementKind.ContactNO, "%M50.0", null, null), (LadderElementKind.CoilOut, "%Q0.0", null, null)));
        prog.Networks.Add(MakeSeriesNet((LadderElementKind.ContactNO, "%M50.1", null, null), (LadderElementKind.CoilOut, "%Q0.1", null, null)));

        // - Instance 2 (%DB11): nhận điều khiển từ %I0.1 (IN), %I0.4 (RT), %I0.5 (PT) -> xuất %Q0.2 (NW1) và %Q0.3 (NW5)
        prog.Networks.Add(MakeSeriesNet((LadderElementKind.ContactNO, "%I0.1", null, null), (LadderElementKind.CoilOut, "%M49.0", null, null)));
        prog.Networks.Add(MakeSeriesNet((LadderElementKind.ContactNO, "%I0.4", null, null), (LadderElementKind.CoilOut, "%M49.1", null, null)));
        prog.Networks.Add(MakeSeriesNet((LadderElementKind.ContactNO, "%I0.5", null, null), (LadderElementKind.CoilOut, "%M49.2", null, null)));
        prog.Networks.Add(MakeSeriesNet((LadderElementKind.CallBlock, "FB1", PlcPinNames.Db, "%DB11")));
        prog.Networks.Add(MakeSeriesNet((LadderElementKind.ContactNO, "%M50.0", null, null), (LadderElementKind.CoilOut, "%Q0.2", null, null)));
        prog.Networks.Add(MakeSeriesNet((LadderElementKind.ContactNO, "%M50.1", null, null), (LadderElementKind.CoilOut, "%Q0.3", null, null)));

        var rt = new PlcRuntimeEngine();
        // Scan 1 (0.2s): Global %DB1.Q đã lên true, nhưng %DB10 chưa đủ 0.5s và %DB11 đang OFF -> NW1 của cả 2 FB PHẢI đọc false (không rò global %DB1!)
        rt.Di[0] = true;
        rt.Di[1] = false;
        rt.ExecuteScanCycle(prog, 0.2);
        Assert.True(rt.ReadBit("%DB1.Q"));
        Assert.False(rt.ReadBit("%Q0.0"));
        Assert.False(rt.ReadBit("%Q0.1"));
        Assert.False(rt.ReadBit("%Q0.2"));
        Assert.False(rt.ReadBit("%Q0.3"));

        // Scan 2 (thêm 0.4s -> tổng 0.6s >= 0.5s): %DB10 lên Q=true (%Q0.1=true), %DB11 vẫn false
        rt.ExecuteScanCycle(prog, 0.4);
        Assert.True(rt.ReadBit("%Q0.1"));
        Assert.False(rt.ReadBit("%Q0.2"));
        Assert.False(rt.ReadBit("%Q0.3"));

        // Scan 3: kích CoilRT cho %DB10 (%I0.2=true) -> chỉ reset %DB10 (%Q0.1=false), global %DB1 vẫn true!
        rt.Di[2] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.False(rt.ReadBit("%Q0.1"));
        Assert.True(rt.ReadBit("%DB1.Q"));
        rt.Di[2] = false;

        // Scan 4: kiểm chứng CoilPT trong %DB11 (%I0.5=true nạp PT=200ms) chỉ đổi PT của %DB11
        rt.Di[5] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(0.2, rt.TimerDbs["%DB11/%DB1"].PresetSeconds, 3);
        Assert.Equal(0.5, rt.TimerDbs["%DB10/%DB1"].PresetSeconds, 3);
    }

    // =========================================================================
    // 2. Truy xuất ngoại vi tức thời :P không xả sớm byte Q khác & đọc đúng %IB1:P / %IB64:P
    // =========================================================================

    [Fact]
    public void ImmediatePeripheralAccess_WriteQb0PDoesNotFlushQ1_AndReadIb1PReadsPhysicalDi()
    {
        var rt = new PlcRuntimeEngine();
        var prog = new PlcProgramModel { SchemaVersion = "2.0" };

        // Chạy 1 vòng quét rỗng để khởi tạo _imageI/_imageQ = 0
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.False(rt.PhysicalDq[0]);
        Assert.False(rt.PhysicalDq[8]);

        // 1) Ghi thường %Q1.0 = true (chỉ nằm trong _imageQ[1], chưa tới Pha 3)
        rt.WriteBit("%Q1.0", true);
        Assert.False(rt.PhysicalDq[8]);

        // 2) Ghi tức thời %QB0:P = 16#01 -> PhysicalDq[0] phải lên true NGAY, nhưng PhysicalDq[8] (%Q1.0) PHẢI vẫn false!
        rt.WriteTypedValue("%QB0:P", PlcValue.FromByte(0x01));
        Assert.True(rt.PhysicalDq[0]);
        Assert.False(rt.PhysicalDq[8]);

        // 3) Đọc tức thời %IB1:P lấy đúng trạng thái PhysicalDi[8..13] ngay cả khi _imageI[1] đang khác (0)
        rt.Di[8] = true;   // bit 0 của byte 1
        rt.Di[10] = true;  // bit 2 của byte 1
        rt.Di[13] = true;  // bit 5 của byte 1 -> 0b0010_0101 = 0x25
        Assert.Equal(0, (int)rt.ReadTypedValue("%IB1").AsInt64);
        Assert.Equal(0x25, (int)rt.ReadTypedValue("%IB1:P").AsInt64);

        // 4) Đọc tức thời %IW0:P, %IW64:P, %IW66:P và %ID64:P phản ánh PhysicalDi / PhysicalAi tức thời
        rt.Di[0] = true; // bit 0 của byte 0 -> %IB0:P = 0x01, %IW0:P = (0x01 << 8) | 0x25 = 0x0125
        Assert.Equal(0x01, (int)rt.ReadTypedValue("%IB0:P").AsInt64);
        Assert.Equal(0x0125, (int)rt.ReadTypedValue("%IW0:P").AsInt64);

        rt.PhysicalAi[0] = 0x1234;
        rt.PhysicalAi[1] = 0x2345;
        Assert.Equal(0x1234, (int)rt.ReadTypedValue("%IW64:P").AsInt64);
        Assert.Equal(0x2345, (int)rt.ReadTypedValue("%IW66:P").AsInt64);
        Assert.Equal(0x12342345u, (uint)rt.ReadTypedValue("%ID64:P").AsInt64);
    }

    // =========================================================================
    // 3. PWM — gỡ Force cũ khi chiếm quyền chân DQ & chống kẹt pha Nyquist (20Hz @ 50ms)
    // =========================================================================

    [Fact]
    public void CtrlPwm_ClearsStaleOutputForce_AndDoesNotPhaseLockAt20HzWith50msScan()
    {
        var prog = new PlcProgramModel { SchemaVersion = "2.0" };
        var nw = new LadderNetwork { Title = "PWM Control" };
        var g = new LadderNetworkGraph();

        var cEn = new LadderGraphNode { Id = "cEn", Kind = LadderElementKind.ContactNO, Operand = "%I0.0" };
        var pwm = new LadderGraphNode { Id = "pwm1", Kind = LadderElementKind.CtrlPwm };
        pwm.SetPin(PlcPinNames.Pwm, "1");
        pwm.SetPin(PlcPinNames.Enable, "%I0.0");
        pwm.SetPin(PlcPinNames.Freq, "20.0");
        pwm.SetPin(PlcPinNames.Status, "%MW10");

        g.Nodes.AddRange([cEn, pwm]);
        g.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, cEn.Id, PlcPinNames.In);
        g.AddConnection(cEn.Id, PlcPinNames.Out, pwm.Id, PlcPinNames.En);
        nw.Graph = g;
        prog.Networks.Add(nw);

        var rt = new PlcRuntimeEngine();
        // Phần A: Ép Force %Q0.0:P = true trước, sau đó bật PWM kênh 1 với duty 0%
        Assert.True(rt.TryModifyFromWatch(prog, "%Q0.0:P", "TRUE", out string err), err);
        Assert.True(rt.PhysicalDq[0]);

        rt.WriteTypedValue("%QW1000", PlcValue.FromWord(0)); // Duty = 0%
        rt.Di[0] = true;
        rt.ExecuteScanCycle(prog, 0.05);

        // Force trên %Q0.0 phải bị gỡ bỏ ngay khi PWM chiếm quyền, PhysicalDq[0] phải = false (0% duty)
        Assert.False(rt.PhysicalDq[0]);

        // Phần B: Đặt duty 50% (500/1000) ở tần số 20Hz với dt = 50ms (0.05s) trong 10 chu kỳ -> PHẢI đảo trạng thái (không kẹt mức 1 mãi)
        rt.WriteTypedValue("%QW1000", PlcValue.FromWord(500));
        int highCount = 0;
        int lowCount = 0;
        for (int i = 0; i < 10; i++)
        {
            rt.ExecuteScanCycle(prog, 0.05);
            if (rt.PhysicalDq[0]) highCount++;
            else lowCount++;
        }

        Assert.True(highCount > 0, "PWM output stayed permanently LOW.");
        Assert.True(lowCount > 0, "PWM output phase-locked permanently HIGH at 20Hz / 50ms scan.");
    }

    // =========================================================================
    // 4. HSC — CTRL_HSC nạp lại NEW_CV tại mọi sườn lên EN & gỡ Force DI cũ
    // =========================================================================

    [Fact]
    public void CtrlHsc_ReloadsNewCvOnEveryEnRisingEdge_AndClearsStaleInputForce()
    {
        var prog = new PlcProgramModel { SchemaVersion = "2.0" };
        var nw = new LadderNetwork { Title = "HSC1" };
        var g = new LadderNetworkGraph();

        var cEn = new LadderGraphNode { Id = "cEn", Kind = LadderElementKind.ContactNO, Operand = "%M10.0" };
        var hsc = new LadderGraphNode { Id = "hsc1", Kind = LadderElementKind.CtrlHsc };
        hsc.SetPin(PlcPinNames.Hsc, "1");
        hsc.SetPin(PlcPinNames.NewCv, "%MD20");
        hsc.SetPin(PlcPinNames.DirRv, "1,100");
        hsc.SetPin(PlcPinNames.Status, "%MW24");

        g.Nodes.AddRange([cEn, hsc]);
        g.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, cEn.Id, PlcPinNames.In);
        g.AddConnection(cEn.Id, PlcPinNames.Out, hsc.Id, PlcPinNames.En);
        nw.Graph = g;
        prog.Networks.Add(nw);

        var rt = new PlcRuntimeEngine();
        // Ép Force %I0.0 trước khi HSC1 chiếm quyền chân DI0
        Assert.True(rt.TryModifyFromWatch(prog, "%I0.0", "TRUE", out string err), err);

        // Kích lần 1: EN = true, NEW_CV = 0 -> khởi tạo HSC1 & gỡ Force %I0.0
        rt.WriteTypedValue("%MD20", PlcValue.FromDInt(0));
        rt.WriteBit("%M10.0", true);
        rt.Di[0] = false;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(0, rt.HscChannels[1].CurrentValue);
        Assert.False(rt.HasActiveForces);

        // Đếm 3 xung cạnh lên trên DI0 trong khi EN vẫn giữ true -> CurrentValue phải tăng lên 3
        for (int p = 0; p < 3; p++)
        {
            rt.Di[0] = true;
            rt.ExecuteScanCycle(prog, 0.05);
            rt.Di[0] = false;
            rt.ExecuteScanCycle(prog, 0.05);
        }
        Assert.Equal(3, rt.HscChannels[1].CurrentValue);
        Assert.Equal(3, (int)rt.ReadTypedValue("%ID1000").AsInt64);

        // Ngắt EN về false rồi kích lại sườn lên EN với NEW_CV = 0 -> PHẢI nạp lại CurrentValue = 0!
        rt.WriteBit("%M10.0", false);
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(3, rt.HscChannels[1].CurrentValue);

        rt.WriteBit("%M10.0", true);
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(0, rt.HscChannels[1].CurrentValue);
        Assert.Equal(0, (int)rt.ReadTypedValue("%ID1000").AsInt64);
    }

    // =========================================================================
    // 5. PID_Compact — chống vọt vi phân (Derivative Kick) khi tắt/bật lại EN
    // =========================================================================

    [Fact]
    public void PidCompact_EliminatesDerivativeKick_OnFirstScanAfterReEnable()
    {
        var prog = new PlcProgramModel { SchemaVersion = "2.0" };
        var nw = new LadderNetwork { Title = "PID" };
        var g = new LadderNetworkGraph();

        var cEn = new LadderGraphNode { Id = "cEn", Kind = LadderElementKind.ContactNO, Operand = "%M10.0" };
        var pid = new LadderGraphNode { Id = "pid1", Kind = LadderElementKind.PidCompact, Operand = "%DB10" };
        pid.SetPin(PlcPinNames.Setpoint, "%MD20");
        pid.SetPin(PlcPinNames.Input, "%MD24");
        pid.SetPin(PlcPinNames.Gains, "1.0,0.0,1.0"); // Kp=1, Ti=0 (tắt I), Td=1.0
        pid.SetPin(PlcPinNames.Output, "%MD28");

        g.Nodes.AddRange([cEn, pid]);
        g.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, cEn.Id, PlcPinNames.In);
        g.AddConnection(cEn.Id, PlcPinNames.Out, pid.Id, PlcPinNames.En);
        nw.Graph = g;
        prog.Networks.Add(nw);

        var rt = new PlcRuntimeEngine();

        // Kịch bản A (chống xung ngược âm): SP=50, Input=0 (err=+50) -> tắt EN -> đổi Input=30 (err=+20) -> bật lại EN
        // Với Kp=1, Ti=0, Td=1: ở vòng quét bật lại đầu tiên, D phải = 0 => Output = P = 20.0 (không bị tụt về 0 do PrevError cũ = 50)
        rt.WriteBit("%M10.0", true);
        rt.WriteTypedValue("%MD20", PlcValue.FromReal(50f));
        rt.WriteTypedValue("%MD24", PlcValue.FromReal(0f));
        rt.ExecuteScanCycle(prog, 0.1);
        Assert.Equal(50.0, rt.PidDbs["%DB10"].Output, 2);

        // Tắt EN
        rt.WriteBit("%M10.0", false);
        rt.ExecuteScanCycle(prog, 0.1);

        // Đổi Input=30 rồi bật lại EN -> D=0 => Output phải đúng 20.0
        rt.WriteTypedValue("%MD24", PlcValue.FromReal(30f));
        rt.WriteBit("%M10.0", true);
        rt.ExecuteScanCycle(prog, 0.1);
        Assert.Equal(20.0, rt.PidDbs["%DB10"].Output, 2);

        // Kịch bản B (chống xung vọt dương): SP=50, Input=100 (err=-50) -> tắt EN -> đổi Input=50 (err=0) -> bật lại EN => Output phải = 0 (không vọt 100%)
        rt.WriteTypedValue("%MD24", PlcValue.FromReal(100f));
        rt.ExecuteScanCycle(prog, 0.1);

        rt.WriteBit("%M10.0", false);
        rt.ExecuteScanCycle(prog, 0.1);

        rt.WriteTypedValue("%MD24", PlcValue.FromReal(50f));
        rt.WriteBit("%M10.0", true);
        rt.ExecuteScanCycle(prog, 0.1);
        Assert.Equal(0.0, rt.PidDbs["%DB10"].Output, 2);
    }

    // =========================================================================
    // 6. ModbusMaster & ModbusTcpClient — chỉ thực thi tại sườn lên REQ (0 -> 1)
    // =========================================================================

    [Fact]
    public void ModbusMasterAndTcpClient_ExecuteOnlyOnReqRisingEdge_AndHoldStatusWhileHigh()
    {
        foreach (var kind in new[] { LadderElementKind.ModbusMaster, LadderElementKind.ModbusTcpClient })
        {
            var prog = new PlcProgramModel { SchemaVersion = "2.0" };
            var nw = new LadderNetwork { Title = kind.ToString() };
            var g = new LadderNetworkGraph();

            var cReq = new LadderGraphNode { Id = "cReq", Kind = LadderElementKind.ContactNO, Operand = "%M10.0" };
            var mb = new LadderGraphNode { Id = "mb1", Kind = kind, Operand = "%DB12" };
            if (kind == LadderElementKind.ModbusMaster)
            {
                mb.SetPin(PlcPinNames.MbAddr, "1");
                mb.SetPin(PlcPinNames.Mode, "1"); // Write
            }
            else
            {
                mb.SetPin(PlcPinNames.UnitId, "1");
                mb.SetPin(PlcPinNames.MbMode, "1"); // Write
            }
            mb.SetPin(PlcPinNames.AddrLen, "40001,1");
            mb.SetPin(PlcPinNames.DataPtr, "%MW30");

            g.Nodes.AddRange([cReq, mb]);
            g.AddConnection(LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, cReq.Id, PlcPinNames.In);
            g.AddConnection(cReq.Id, PlcPinNames.Out, mb.Id, PlcPinNames.En);
            nw.Graph = g;
            prog.Networks.Add(nw);

            var rt = new PlcRuntimeEngine();
            rt.WriteTypedValue("%MW30", PlcValue.FromWord(111));
            rt.WriteBit("%M10.0", true);

            int regKey = (1 << 16) | 40001;

            // Scan 1 (sườn lên 0 -> 1): phải ghi 111 xuống Holding Register (1, 40001)
            rt.ExecuteScanCycle(prog, 0.05);
            Assert.True(rt.ModbusDbs["%DB12"].Done);
            Assert.Equal((ushort)111, rt.ModbusBus.VirtualHoldingRegisters[regKey]);

            // Đổi nguồn %MW30 = 222 và đổi thanh ghi giả lập thành 999 nhưng vẫn GIỮ %M10.0 = true
            rt.WriteTypedValue("%MW30", PlcValue.FromWord(222));
            rt.ModbusBus.VirtualHoldingRegisters[regKey] = 999;

            // Scan 2 & 3 (EN vẫn giữ mức 1, không có sườn lên mới): KHÔNG được ghi đè 999, vẫn giữ Done=true & Status=0
            rt.ExecuteScanCycle(prog, 0.05);
            rt.ExecuteScanCycle(prog, 0.05);
            Assert.Equal((ushort)999, rt.ModbusBus.VirtualHoldingRegisters[regKey]);
            Assert.True(rt.ModbusDbs["%DB12"].Done);
            Assert.Equal((ushort)0, rt.ModbusDbs["%DB12"].Status);

            // Hạ EN về false -> reset Done/PrevReq
            rt.WriteBit("%M10.0", false);
            rt.ExecuteScanCycle(prog, 0.05);
            Assert.False(rt.ModbusDbs["%DB12"].Done);

            // Kích lại sườn lên EN = true -> lúc này mới ghi 222 xuống thanh ghi 40001
            rt.WriteBit("%M10.0", true);
            rt.ExecuteScanCycle(prog, 0.05);
            Assert.True(rt.ModbusDbs["%DB12"].Done);
            Assert.Equal((ushort)222, rt.ModbusBus.VirtualHoldingRegisters[regKey]);
        }
    }

    // =========================================================================
    // 7. CircuitSimulationEngine — điện áp hiển thị dây pha đơn L1, L2, L3 đều bằng điện áp pha (~220V)
    // =========================================================================

    [Fact]
    public void CircuitSimulationEngine_SinglePhaseWiresL1L2L3_CarryPhaseVoltageNotLineVoltage()
    {
        var src = new Ac3PhaseSourceComponent { LineVoltage = 380.0 };
        var load1 = new PilotLightComponent();
        var load2 = new PilotLightComponent();
        var load3 = new PilotLightComponent();

        var wireL1 = new WireModel(src.L1Terminal, load1.X1, WireColorPreset.Red_L1_DCPlus);
        var wireL2 = new WireModel(src.L2Terminal, load2.X1, WireColorPreset.Yellow_L2);
        var wireL3 = new WireModel(src.L3Terminal, load3.X1, WireColorPreset.Blue_L3);

        var engine = new CircuitSimulationEngine();
        engine.BindCircuit([src, load1, load2, load3], [wireL1, wireL2, wireL3]);
        engine.Start();

        double expectedPhaseVolts = Math.Round(src.LineVoltage / Math.Sqrt(3.0), 1); // ~219.4V (220V pha)
        Assert.Equal(expectedPhaseVolts, wireL1.CarriedVoltage, 1);
        Assert.Equal(expectedPhaseVolts, wireL2.CarriedVoltage, 1);
        Assert.Equal(expectedPhaseVolts, wireL3.CarriedVoltage, 1);
        Assert.True(wireL2.CarriedVoltage < 230.0, $"L2 single wire should carry phase voltage (~220V), got {wireL2.CarriedVoltage}V.");
        Assert.True(wireL3.CarriedVoltage < 230.0, $"L3 single wire should carry phase voltage (~220V), got {wireL3.CarriedVoltage}V.");
    }
}
