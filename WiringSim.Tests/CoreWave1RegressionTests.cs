using System.Collections.Concurrent;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using Xunit;

namespace WiringSim.Tests;

/// <summary>
/// Bộ Unit Tests hồi quy Đợt 1 (WiringSim.Core):
/// Mỗi test được viết trước khi sửa để chứng minh lỗi (Red -> Green).
/// </summary>
public class CoreWave1RegressionTests
{
    [Fact]
    public void ClearedMigratedNetwork_DoesNotResurrectFromMainBranch_OnSaveLoadOrRun()
    {
        // Dựng Network v1 cũ dùng MainBranch: %I0.0 -> %Q0.0
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "Legacy v1 Network" };
        nw.MainBranch.Nodes.Add(new LadderNode { Kind = LadderElementKind.ContactNO, Address = "%I0.0" });
        nw.MainBranch.Nodes.Add(new LadderNode { Kind = LadderElementKind.CoilOut, Address = "%Q0.0" });
        prog.Networks.Add(nw);

        // Migrate sang Graph và xóa toàn bộ node trong Network
        var graph = LadderGraphEditorService.EnsureEditableGraph(nw);
        Assert.Equal(2, graph.Nodes.Count);
        foreach (var id in graph.Nodes.Select(n => n.Id).ToList())
            LadderGraphEditorService.RemoveNode(nw, id);

        Assert.Empty(nw.Graph!.Nodes);
        Assert.Empty(nw.ResolveEffectiveGraph().Nodes);

        // Chạy trực tiếp trước khi lưu: Network rỗng -> %Q0.0 KHÔNG được bật
        var rtDirect = new PlcRuntimeEngine();
        rtDirect.Di[0] = true;
        rtDirect.ExecuteScanCycle(prog, 0.05);
        Assert.False(rtDirect.Dq[0]);

        // Lưu & nạp lại qua PlcControllerComponent.ExportProperties / ImportProperties (Schema v2.0)
        var plcOut = new PlcControllerComponent();
        plcOut.DraftProgram = prog;
        plcOut.CommitDownloadedProgram(prog);
        var props = plcOut.ExportProperties();

        var plcIn = new PlcControllerComponent();
        plcIn.ImportProperties(props);

        Assert.Single(plcIn.DraftProgram.Networks);
        Assert.Empty(plcIn.DraftProgram.Networks[0].ResolveEffectiveGraph().Nodes);

        // Chạy sau khi nạp lại: tuyệt đối không hồi sinh mạch cũ từ MainBranch
        plcIn.Runtime.Di[0] = true;
        plcIn.Runtime.ExecuteScanCycle(plcIn.LoadedProgram, 0.05);
        Assert.False(plcIn.Runtime.Dq[0]);
    }

    [Fact]
    public void DeserializedGraphNodePins_AreCaseInsensitive_ForMixedCaseJsonKeys()
    {
        const string jsonWithMixedCasePins = """
        {
          "SchemaVersion": "2.0",
          "Tags": [],
          "Networks": [
            {
              "Id": "nw1",
              "Title": "Case Insensitive Pins",
              "Graph": {
                "Nodes": [
                  {
                    "Id": "n_mul",
                    "Kind": "MathMul",
                    "DataType": "DInt",
                    "Pins": {
                      "in1": { "Expression": "6" },
                      "In2": { "Expression": "7" },
                      "out": { "Expression": "%MD12" }
                    }
                  },
                  {
                    "Id": "n_ton",
                    "Kind": "TimerTON",
                    "Operand": "%DB1",
                    "Pins": {
                      "Pt": { "Expression": "T#2s" },
                      "et": { "Expression": "%MD16" }
                    }
                  }
                ],
                "Connections": [
                  { "Id": "c1", "FromNodeId": "RAIL", "FromPin": "OUT", "ToNodeId": "n_mul", "ToPin": "EN" },
                  { "Id": "c2", "FromNodeId": "n_mul", "FromPin": "ENO", "ToNodeId": "n_ton", "ToPin": "IN" }
                ]
              }
            }
          ]
        }
        """;

        var prog = PlcProgramSerializer.Deserialize(jsonWithMixedCasePins);
        var graph = prog.Networks[0].ResolveEffectiveGraph();
        var mul = graph.FindNode("n_mul")!;
        var ton = graph.FindNode("n_ton")!;

        Assert.Equal("6", mul.GetPinExpression(PlcPinNames.In1));
        Assert.Equal("7", mul.GetPinExpression(PlcPinNames.In2));
        Assert.Equal("%MD12", mul.GetPinExpression(PlcPinNames.Out));
        Assert.Equal("T#2s", ton.GetPinExpression(PlcPinNames.Pt));
        Assert.Equal("%MD16", ton.GetPinExpression(PlcPinNames.Et));

        // Đảm bảo chạy thực tế bằng Runtime cũng đọc đúng các chân dù JSON viết thường
        var rt = new PlcRuntimeEngine();
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(42, rt.ReadWordOrConstant("%MD12"));
    }

    [Fact]
    public void MathDiv_LReal_PerformsFloatingPointDivision_And_MathMod_FractionalBelowOne_ReturnsDivZero()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "LR_OUT", Address = "%MD20", DataType = "LReal" });
        prog.Tags.Add(new PlcTagEntry { Name = "MOD_OUT", Address = "%MD32", DataType = "Real" });

        // NW1: DIV LReal (1.0 / 4.0 == 0.25) -> %Q0.0
        var nw1 = new LadderNetwork { Title = "DIV LReal" };
        prog.Networks.Add(nw1);
        var div = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.MathDiv);
        div.DataType = "LReal";
        LadderGraphEditorService.SetPinBinding(div, PlcPinNames.In1, "1.0", prog);
        LadderGraphEditorService.SetPinBinding(div, PlcPinNames.In2, "4.0", prog);
        LadderGraphEditorService.SetPinBinding(div, PlcPinNames.Out, "%MD20", prog);
        var qDiv = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.CoilOut, div.Id, PlcPinNames.Eno);
        qDiv.Operand = "%Q0.0";

        // NW2: MOD Real với 0 < |b| < 1 (5.0 MOD 0.5) -> phải trả lỗi chia cho 0 (0x8201), ENO = false, %Q0.1 = false
        var nw2 = new LadderNetwork { Title = "MOD Fractional Below One" };
        prog.Networks.Add(nw2);
        var mod = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.MathMod);
        mod.DataType = "Real";
        LadderGraphEditorService.SetPinBinding(mod, PlcPinNames.In1, "5.0", prog);
        LadderGraphEditorService.SetPinBinding(mod, PlcPinNames.In2, "0.5", prog);
        LadderGraphEditorService.SetPinBinding(mod, PlcPinNames.Out, "%MD32", prog);
        var qMod = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.CoilOut, mod.Id, PlcPinNames.Eno);
        qMod.Operand = "%Q0.1";

        var rt = new PlcRuntimeEngine();
        rt.ExecuteScanCycle(prog, 0.05);

        Assert.True(rt.Dq[0]);
        Assert.Equal(0.25, rt.ReadTypedValue("%MD20", PlcDataType.LReal).AsDouble, 6);

        Assert.False(rt.Dq[1]);
        Assert.False(rt.GetLivePinState(mod.Id, PlcPinNames.Eno));
        Assert.Equal(0x8201, rt.LastErrorCode);
        Assert.Equal(0.0, rt.ReadTypedValue("%MD32", PlcDataType.Real).AsDouble, 6);

        // Lỗi toán học ENO=0 không được bật nhầm cờ hệ thống DiagStatusUpdate (%M1.1) ở vòng quét kế tiếp
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.False(rt.ReadBit("%M1.1"));
    }

    [Fact]
    public void OperandResolver_InheritsTagDataTypeForAbsoluteAddress_PreservesSlice_AndBlocksLRealOverflow()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "TEMP_REAL", Address = "%MD10", DataType = "Real" });
        prog.Tags.Add(new PlcTagEntry { Name = "BAD_LREAL", Address = "%MD196", DataType = "LReal" });

        // 1. Địa chỉ tuyệt đối %MD10 đã khai báo Real trong Tags -> phải kế thừa đúng kiểu Real & TagName
        var opReal = OperandResolver.Resolve("%MD10", prog);
        Assert.True(opReal.IsValid);
        Assert.Equal(PlcDataType.Real, opReal.InferredType);
        Assert.Equal("TEMP_REAL", opReal.ResolvedTagName);

        // Kiểm tra đọc/ghi giá trị Real thực tế trên %MD10 (không bị đọc nhầm thành raw DInt bits)
        var rt = new PlcRuntimeEngine();
        rt.ExecuteScanCycle(prog, 0.05); // bind _activeProgram
        rt.WriteTypedValue("%MD10", PlcValue.FromReal(12.5f));
        var readBack = rt.ReadTypedValue("%MD10");
        Assert.Equal(PlcDataType.Real, readBack.DataType);
        Assert.Equal(12.5, readBack.AsDouble, 4);

        // 2. Slice Access (%MD10.x0) vẫn phải giữ nguyên kiểu Bool, KHÔNG bị ghi đè thành Real
        var opSlice = OperandResolver.Resolve("%MD10.x0", prog);
        Assert.True(opSlice.IsValid);
        Assert.Equal(PlcSliceKind.Bit, opSlice.SliceKind);
        Assert.Equal(PlcDataType.Bool, opSlice.InferredType);

        // 3. LReal chiếm 8 byte: %MD196 cần byte 196..203 > 200 (MaxMemoryBytes) -> phải báo không hợp lệ!
        var opOverflowAbs = OperandResolver.Resolve("%MD196", prog);
        Assert.False(opOverflowAbs.IsValid);

        var opOverflowSym = OperandResolver.Resolve("\"BAD_LREAL\"", prog);
        Assert.False(opOverflowSym.IsValid);
    }

    [Fact]
    public void Calculate_EvaluatesModKeywordOperator_WithWhitespace()
    {
        bool ok = PlcExpressionEvaluator.TryEvaluate("IN1 MOD IN2", [17.0, 5.0], out double result);
        Assert.True(ok);
        Assert.Equal(2.0, result, 6);

        // Kiểm chứng chạy trọn vẹn qua khối Ladder CALCULATE
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "Calculate MOD" };
        prog.Networks.Add(nw);

        var calc = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.Calculate);
        calc.DataType = "Int";
        calc.Expression = "IN1 MOD IN2";
        LadderGraphEditorService.SetPinBinding(calc, PlcPinNames.In1, "17", prog);
        LadderGraphEditorService.SetPinBinding(calc, PlcPinNames.In2, "5", prog);
        LadderGraphEditorService.SetPinBinding(calc, PlcPinNames.Out, "%MW20", prog);
        var q = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, calc.Id, PlcPinNames.Eno);
        q.Operand = "%Q0.0";

        var rt = new PlcRuntimeEngine();
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.True(rt.Dq[0]);
        Assert.Equal(2, rt.ReadWordOrConstant("%MW20"));
    }

    [Fact]
    public void TimerTP_And_TimerTOF_OutputQTrueOnTriggerScanWhenDtGePt_And_TimerTONR_HandlesDynamicZeroPt()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "TONR_PT", Address = "%MD12", DataType = "Time" });
        prog.Tags.Add(new PlcTagEntry { Name = "TONR_ET", Address = "%MD16", DataType = "Time" });

        // NW1: TP (PT = T#50ms) -> %Q0.0
        var nw1 = new LadderNetwork { Title = "TP dt >= PT" };
        prog.Networks.Add(nw1);
        var cTp = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.ContactNO); cTp.Operand = "%I0.0";
        var tp = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.TimerTP, cTp.Id);
        LadderGraphEditorService.SetPinBinding(tp, PlcPinNames.Pt, "T#50ms", prog);
        var qTp = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.CoilOut, tp.Id, PlcPinNames.Q); qTp.Operand = "%Q0.0";

        // NW2: TOF (PT = T#50ms) -> %Q0.1
        var nw2 = new LadderNetwork { Title = "TOF dt >= PT" };
        prog.Networks.Add(nw2);
        var cTof = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.ContactNO); cTof.Operand = "%I0.1";
        var tof = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.TimerTOF, cTof.Id);
        LadderGraphEditorService.SetPinBinding(tof, PlcPinNames.Pt, "T#50ms", prog);
        var qTof = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.CoilOut, tof.Id, PlcPinNames.Q); qTof.Operand = "%Q0.1";

        // NW3: TONR (PT động từ %MD12, ET ghi %MD16) -> %Q0.2
        var nw3 = new LadderNetwork { Title = "TONR Dynamic PT=0" };
        prog.Networks.Add(nw3);
        var cTonr = LadderGraphEditorService.AddSeriesNode(nw3, prog, LadderElementKind.ContactNO); cTonr.Operand = "%I0.2";
        var tonr = LadderGraphEditorService.AddSeriesNode(nw3, prog, LadderElementKind.TimerTONR, cTonr.Id);
        LadderGraphEditorService.SetPinBinding(tonr, PlcPinNames.Pt, "%MD12", prog);
        LadderGraphEditorService.SetPinBinding(tonr, PlcPinNames.Et, "%MD16", prog);
        var qTonr = LadderGraphEditorService.AddSeriesNode(nw3, prog, LadderElementKind.CoilOut, tonr.Id, PlcPinNames.Q); qTonr.Operand = "%Q0.2";

        var rt = new PlcRuntimeEngine();
        rt.WriteTypedValue("%MD12", PlcValue.FromTimeMs(1000));

        // Chu kỳ 1: kích sườn lên TP (%I0.0=1) và nạp TOF (%I0.1=1), chạy TONR 0.3s (dt = 0.05s >= PT 50ms cho TP!)
        rt.Di[0] = true;
        rt.Di[1] = true;
        rt.Di[2] = true;
        rt.ExecuteScanCycle(prog, 0.05);

        // TP vòng quét kích hoạt đầu tiên BẮT BUỘC Q = true (không bị nuốt xung khi dt >= PT!)
        Assert.True(rt.Dq[0]);
        Assert.True(rt.Dq[1]);

        // Chu kỳ 2 (dt = 0.05s): TP đã đủ 50ms -> tắt; TOF sườn xuống (%I0.1=0) -> vòng quét sườn xuống BẮT BUỘC giữ Q = true!
        rt.Di[0] = false;
        rt.Di[1] = false;
        rt.Di[2] = false;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.False(rt.Dq[0]);
        Assert.True(rt.Dq[1]);

        // Chu kỳ 3 (dt = 0.05s): TOF đã hết 50ms -> tắt; đồng thời đổi PT của TONR động về T#0ms khi IN=false -> ET phải kẹp về 0 và Q=true
        rt.WriteTypedValue("%MD12", PlcValue.FromTimeMs(0));
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.False(rt.Dq[1]);
        Assert.Equal(0, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);
        Assert.True(rt.Dq[2]);
    }

    [Fact]
    public void CounterCTUD_SimultaneousRisingEdgeAtMaxBound_PreservesMaxBound()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "CTUD MaxBound Simultaneous Edge" };
        prog.Networks.Add(nw);

        var cCu = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO); cCu.Operand = "%I0.0";
        var ctud = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CounterCTUD, cCu.Id);
        ctud.DataType = "Int";
        LadderGraphEditorService.SetPinBinding(ctud, PlcPinNames.Pv, "32767", prog);
        LadderGraphEditorService.SetPinBinding(ctud, PlcPinNames.Cv, "%MW20", prog);

        var cCd = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO); cCd.Operand = "%I0.1";
        var cLd = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO); cLd.Operand = "%I0.2";
        LadderGraphEditorService.AttachBranchToPin(nw, ctud.Id, PlcPinNames.Cd, [cCd]);
        LadderGraphEditorService.AttachBranchToPin(nw, ctud.Id, PlcPinNames.Ld, [cLd]);

        var qQu = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, ctud.Id, PlcPinNames.Qu); qQu.Operand = "%Q0.0";

        var rt = new PlcRuntimeEngine();

        // Nạp CV = 32767 (maxBound của Int) qua chân LD
        rt.Di[2] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.Equal(32767, rt.ReadWordOrConstant("%MW20"));

        // Nhả LD, kích đồng thời sườn lên cả CU và CD tại CV == 32767 -> CV PHẢI giữ nguyên 32767!
        rt.Di[2] = false;
        rt.Di[0] = true;
        rt.Di[1] = true;
        rt.ExecuteScanCycle(prog, 0.05);

        Assert.Equal(32767, rt.ReadWordOrConstant("%MW20"));
        Assert.True(rt.Dq[0]);
    }

    [Fact]
    public void CtrlPwm_WiredContactOnEnablePin_TurnsOffPwmWhenContactFalse()
    {
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "CTRL_PWM Wired ENABLE" };
        prog.Networks.Add(nw);

        // EN nối trực tiếp Power Rail; ENABLE nối tiếp điểm %I0.0
        var pwm = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CtrlPwm);
        LadderGraphEditorService.SetPinBinding(pwm, PlcPinNames.Pwm, "1", prog);
        LadderGraphEditorService.SetPinBinding(pwm, PlcPinNames.Freq, "10.0", prog);
        LadderGraphEditorService.SetPinBinding(pwm, PlcPinNames.Status, "%MW20", prog);

        var cEnable = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cEnable.Operand = "%I0.0";
        LadderGraphEditorService.AttachBranchToPin(nw, pwm.Id, PlcPinNames.Enable, [cEnable]);

        var rt = new PlcRuntimeEngine();

        // Khi tiếp điểm %I0.0 = false -> PWM phải TẮT (Enabled == false)
        rt.Di[0] = false;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.True(rt.PwmChannels.TryGetValue(1, out var chOff));
        Assert.False(chOff.Enabled);

        // Khi tiếp điểm %I0.0 = true -> PWM phải BẬT (Enabled == true)
        rt.Di[0] = true;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.True(rt.PwmChannels[1].Enabled);

        // Tắt tiếp điểm %I0.0 = false -> PWM phải tắt lại
        rt.Di[0] = false;
        rt.ExecuteScanCycle(prog, 0.05);
        Assert.False(rt.PwmChannels[1].Enabled);
    }

    [Fact]
    public async Task PlcPinSchema_GetPins_IsThreadSafeUnderParallelCalls()
    {
        var allKinds = Enum.GetValues<LadderElementKind>();
        var exceptions = new ConcurrentBag<Exception>();

        var tasks = Enumerable.Range(0, 16).Select(_ => Task.Run(() =>
        {
            try
            {
                for (int round = 0; round < 50; round++)
                {
                    foreach (var k in allKinds)
                    {
                        var pins = PlcPinSchema.GetPins(k);
                        Assert.NotNull(pins);
                    }
                }
            }
            catch (Exception ex)
            {
                exceptions.Add(ex);
            }
        })).ToArray();

        await Task.WhenAll(tasks);
        Assert.Empty(exceptions);
    }

    [Fact]
    public void StartupMemoryClear_ClearsNonRetentiveExtendedStores_AndKeepsRetainedOnes()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "STR_KEEP", Address = "%MD40", DataType = "String", Retain = true });
        prog.Tags.Add(new PlcTagEntry { Name = "STR_DROP", Address = "%MD50", DataType = "String", Retain = false });
        prog.Tags.Add(new PlcTagEntry { Name = "PID_KEEP", Address = "%DB10", DataType = "PID_Compact", Retain = true });

        var rt = new PlcRuntimeEngine();
        rt.ExecuteScanCycle(prog, 0.05);
        rt.StringStore["%MD40"] = "RETAINED";
        rt.StringStore["%MD50"] = "VOLATILE";
        rt.DtlStore["%MD60"] = PlcDtlValue.FromDateTime(DateTime.UtcNow);
        rt.PidDbs["%DB10"] = new PlcPidCompactState();
        rt.PidDbs["%DB11"] = new PlcPidCompactState();
        rt.PwmChannels[1] = new PlcPwmChannelState { Channel = 1, OutputDqIndex = 0, Enabled = true };
        rt.HscChannels[1] = new PlcHscChannelState { Channel = 1, InputDiIndex = 0, CurrentValue = 99 };
        rt.ModbusDbs["%DB12"] = new PlcModbusState { Done = true };

        rt.NotifyStopToRunTransition();
        rt.ExecuteScanCycle(prog, 0.05);

        Assert.True(rt.StringStore.ContainsKey("%MD40"));
        Assert.False(rt.StringStore.ContainsKey("%MD50"));
        Assert.Empty(rt.DtlStore);
        Assert.True(rt.PidDbs.ContainsKey("%DB10"));
        Assert.False(rt.PidDbs.ContainsKey("%DB11"));
        Assert.Empty(rt.PwmChannels);
        Assert.Empty(rt.HscChannels);
        Assert.Empty(rt.ModbusDbs);
    }
}
