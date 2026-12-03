using System.Xml.Linq;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using Xunit;

namespace WiringSim.Tests;

/// <summary>
/// Bộ kiểm thử chéo tự động Windows (WPF) ↔ Mobile/Android (Avalonia):
/// 1. Round-trip đồng bộ JSON Schema v2.0 khép kín giữa Windows và Mobile (kể cả chỉnh sửa từ Mobile mở lại trên Windows).
/// 2. Đối chiếu tuyệt đối 100 chu kỳ quét PlcRuntimeEngine (LivePinStates, LiveConnectionStates, ET, CV, %Q, %M).
/// 3. Rà soát tự động đầy đủ tính năng của trình soạn thảo Mobile (Mở/Đóng nhánh, chân phụ R/S1/R1/CD/LD, đủ nhóm khối hàm, Tag Picker).
/// </summary>
public class CrossPlatformSyncTests
{
    /// <summary>
    /// Dựng bài toán tổng hợp chuẩn Siemens TIA Portal dùng chung cho cả kiểm thử chéo và chụp ảnh nghiệm thu:
    /// - NW1: Khối RS (nhánh vào R &amp; S1) cấp %M0.2 ("RUN_OK") + nhánh song song CTU (CU nhận xung, R nhận tiếp điểm thường đóng --|/|--).
    /// - NW2: Tiếp điểm %M0.2 -> TON 1 (PT đọc động từ %MD12 "TIME 1") -> rẽ nhánh sau Q sang cuộn hút %Q0.0 ("M1") và TON 2 (PT=%MD16) -> %Q0.1 ("M2").
    /// - NW3: 2 khối MUL mắc song song từ thanh nguồn trái chuyển SET_T1 (%MD4 * 1000 -> %MD12) &amp; SET_T2 (%MD8 * 1000 -> %MD16).
    /// </summary>
    public static PlcProgramModel BuildCompositeAcceptanceProgram(
        out string rsId,
        out string ctuId,
        out string ton1Id,
        out string ton2Id,
        out string mul1Id,
        out string mul2Id,
        out string startContactId)
    {
        var prog = new PlcProgramModel
        {
            SchemaVersion = "2.0"
        };

        // Đăng ký bảng PLC Tags chuẩn
        prog.EnsureTagExists("%I0.0", "START_BTN", "Bool");
        prog.EnsureTagExists("%I0.1", "STOP_BTN", "Bool");
        prog.EnsureTagExists("%I0.2", "PULSE_IN", "Bool");
        prog.EnsureTagExists("%I0.3", "CNT_RUN_EN", "Bool");
        prog.EnsureTagExists("%M2.2", "RUN_OK", "Bool");
        prog.EnsureTagExists("%M2.0", "LATCH_Q", "Bool");
        prog.EnsureTagExists("%Q0.0", "M1", "Bool");
        prog.EnsureTagExists("%Q0.1", "M2", "Bool");
        prog.EnsureTagExists("%Q0.3", "BATCH_OK", "Bool");
        prog.EnsureTagExists("%MW30", "BATCH_CV", "Int");
        prog.EnsureTagExists("%MD4", "SET_T1", "DInt");
        prog.EnsureTagExists("%MD8", "SET_T2", "DInt");
        prog.EnsureTagExists("%MD12", "TIME 1", "Time");
        prog.EnsureTagExists("%MD16", "TIME 2", "Time");
        prog.EnsureTagExists("%MD20", "ET_T1", "Time");
        prog.EnsureTagExists("%MD24", "ET_T2", "Time");

        // =====================================================================
        // Network 1: RS (nhánh vào cả R và S1) + CTU (nhánh vào CU và NC vào R)
        // =====================================================================
        var nw1 = new LadderNetwork
        {
            Title = "RS Latch & Batch Counter (CTU)",
            Comment = "RS uu tien Set (R=%I0.1, S1=%I0.0) -> RUN_OK; CTU dem xung %I0.2, Reset bang tiep diem thuong dong %I0.3"
        };
        prog.Networks.Add(nw1);

        var cStopR = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.ContactNO);
        cStopR.Operand = "%I0.1";
        cStopR.SymbolName = "STOP_BTN";

        var rs = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.FlipFlopRS, cStopR.Id, PlcPinNames.Out);
        rs.Operand = "%M2.0";
        rs.SymbolName = "LATCH_Q";
        rsId = rs.Id;

        var cStartS1 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cStartS1.Operand = "%I0.0";
        cStartS1.SymbolName = "START_BTN";
        startContactId = cStartS1.Id;
        LadderGraphEditorService.AttachBranchToPin(nw1, rs.Id, PlcPinNames.S1, [cStartS1]);

        var qRunOk = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.CoilOut, rs.Id, PlcPinNames.Q);
        qRunOk.Operand = "%M2.2";
        qRunOk.SymbolName = "RUN_OK";

        // Nhánh song song từ thanh nguồn trái cho CTU (CU <- %I0.2, R <- --|/|-- %I0.3)
        var cPulse = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cPulse.Operand = "%I0.2";
        cPulse.SymbolName = "PULSE_IN";
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw1, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, cPulse);

        var ctu = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.CounterCTU, cPulse.Id, PlcPinNames.Out);
        LadderGraphEditorService.SetPinBinding(ctu, PlcPinNames.Pv, "5", prog);
        LadderGraphEditorService.SetPinBinding(ctu, PlcPinNames.Cv, "%MW30", prog);
        ctuId = ctu.Id;

        var cResetNc = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNC);
        cResetNc.Operand = "%I0.3";
        cResetNc.SymbolName = "CNT_RUN_EN";
        LadderGraphEditorService.AttachBranchToPin(nw1, ctu.Id, PlcPinNames.R, [cResetNc]);

        var qBatch = LadderGraphEditorService.AddSeriesNode(nw1, prog, LadderElementKind.CoilOut, ctu.Id, PlcPinNames.Q);
        qBatch.Operand = "%Q0.3";
        qBatch.SymbolName = "BATCH_OK";

        // =====================================================================
        // Network 2: Cascading TON (PT động từ %MD12) rẽ nhánh sau Q -> Coil & TON 2
        // =====================================================================
        var nw2 = new LadderNetwork
        {
            Title = "Dynamic PT Cascading Timers (TON -> TON)",
            Comment = "TON1 doc PT dong tu %MD12 (TIME 1), re nhanh sau Q cap cho M1 (%Q0.0) va TON2 (%Q0.1)"
        };
        prog.Networks.Add(nw2);

        var cRun = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.ContactNO);
        cRun.Operand = "%M2.2";
        cRun.SymbolName = "RUN_OK";

        var ton1 = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.TimerTON, cRun.Id, PlcPinNames.Out);
        LadderGraphEditorService.SetPinBinding(ton1, PlcPinNames.Pt, "%MD12", prog);
        LadderGraphEditorService.SetPinBinding(ton1, PlcPinNames.Et, "%MD20", prog);
        ton1Id = ton1.Id;

        var qM1 = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.CoilOut, ton1.Id, PlcPinNames.Q);
        qM1.Operand = "%Q0.0";
        qM1.SymbolName = "M1";

        // Rẽ nhánh song song ngay sau TON1.Q sang TON2
        var ton2 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.TimerTON);
        LadderGraphEditorService.SetPinBinding(ton2, PlcPinNames.Pt, "%MD16", prog);
        LadderGraphEditorService.SetPinBinding(ton2, PlcPinNames.Et, "%MD24", prog);
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw2, ton1.Id, PlcPinNames.Q, ton2);
        ton2Id = ton2.Id;

        var qM2 = LadderGraphEditorService.AddSeriesNode(nw2, prog, LadderElementKind.CoilOut, ton2.Id, PlcPinNames.Q);
        qM2.Operand = "%Q0.1";
        qM2.SymbolName = "M2";

        // =====================================================================
        // Network 3: 2 khối MUL mắc song song từ thanh nguồn trái (giống Ảnh 2 & 4 TIA Portal)
        // =====================================================================
        var nw3 = new LadderNetwork
        {
            Title = "Scale Time Presets (Parallel MUL)",
            Comment = "Nhan thoi gian dat (giay) x 1000 -> ms luu vao %MD12 va %MD16"
        };
        prog.Networks.Add(nw3);

        var mul1 = LadderGraphEditorService.AddSeriesNode(nw3, prog, LadderElementKind.MathMul);
        mul1.DataType = "DInt";
        LadderGraphEditorService.SetPinBinding(mul1, PlcPinNames.In1, "%MD4", prog);
        LadderGraphEditorService.SetPinBinding(mul1, PlcPinNames.In2, "1000", prog);
        LadderGraphEditorService.SetPinBinding(mul1, PlcPinNames.Out, "%MD12", prog);
        mul1Id = mul1.Id;

        var mul2 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.MathMul);
        mul2.DataType = "DInt";
        LadderGraphEditorService.SetPinBinding(mul2, PlcPinNames.In1, "%MD8", prog);
        LadderGraphEditorService.SetPinBinding(mul2, PlcPinNames.In2, "1000", prog);
        LadderGraphEditorService.SetPinBinding(mul2, PlcPinNames.Out, "%MD16", prog);
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw3, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, mul2);
        mul2Id = mul2.Id;

        return prog;
    }

    [Fact]
    public void RoundTrip_WindowsToMobile_EditOnMobile_BackToWindows_PreservesSchemaAndCompiles()
    {
        // 1. Windows tạo mạch tổng hợp & xuất JSON Schema v2.0 qua PlcControllerComponent
        var winProg = BuildCompositeAcceptanceProgram(
            out string rsId, out string ctuId, out string ton1Id, out string ton2Id,
            out _, out _, out _);

        var winCompile = PlcProgramCompiler.Compile(winProg);
        Assert.True(winCompile.Success, string.Join(" | ", winCompile.Diagnostics.Select(d => d.Message)));

        var winPlc = new PlcControllerComponent();
        winPlc.DraftProgram = winProg;
        winPlc.CommitDownloadedProgram(winProg);
        string exportedFromWindows = PlcProgramSerializer.Serialize(winPlc.DraftProgram, includeLegacyMainBranch: false);
        Assert.Contains("\"SchemaVersion\":\"2.0\"", exportedFromWindows, StringComparison.OrdinalIgnoreCase);

        // 2. Nạp sang phía Mobile (PlcControllerComponent dùng chung Core)
        var mobileProg = PlcProgramSerializer.Deserialize(exportedFromWindows);
        Assert.NotNull(mobileProg);
        Assert.Equal("2.0", mobileProg!.SchemaVersion);
        Assert.Equal(3, mobileProg.Networks.Count);

        var mobileCompileBefore = PlcProgramCompiler.Compile(mobileProg);
        Assert.True(mobileCompileBefore.Success, string.Join(" | ", mobileCompileBefore.Diagnostics.Select(d => d.Message)));

        // Kiểm tra cấu trúc chân phụ & DB giữ nguyên 100%
        var mobNw1 = mobileProg.Networks[0].ResolveEffectiveGraph();
        Assert.NotNull(mobNw1.FindNode(rsId));
        Assert.NotNull(mobNw1.FindNode(ctuId));
        Assert.Contains(mobNw1.Connections, c => c.ToNodeId == rsId && c.ToPin == PlcPinNames.R);
        Assert.Contains(mobNw1.Connections, c => c.ToNodeId == rsId && c.ToPin == PlcPinNames.S1);
        Assert.Contains(mobNw1.Connections, c => c.ToNodeId == ctuId && c.ToPin == PlcPinNames.Cu);
        Assert.Contains(mobNw1.Connections, c => c.ToNodeId == ctuId && c.ToPin == PlcPinNames.R);

        // 3. Thực hiện chỉnh sửa từ phía Mobile: thêm Tag mới & mở nhánh song song bypass TON1 đóng vào sau TON1.Q
        mobileProg.EnsureTagExists("%I0.4", "MANUAL_BYPASS", "Bool");
        var mobNw2 = mobileProg.Networks[1];
        var bypassContact = LadderGraphEditorService.CreateNode(mobileProg, LadderElementKind.ContactNO);
        bypassContact.Operand = "%I0.4";
        bypassContact.SymbolName = "MANUAL_BYPASS";

        LadderGraphEditorService.OpenParallelBranchFromSourceOf(mobNw2, ton1Id, null, bypassContact);
        LadderGraphEditorService.CloseOpenBranchAfterOutputPin(mobNw2, bypassContact.Id, PlcPinNames.Out, ton1Id, PlcPinNames.Q);
        // Gán thêm tham số PT cho TON2 từ Mobile
        var mobTon2 = mobNw2.ResolveEffectiveGraph().FindNode(ton2Id)!;
        LadderGraphEditorService.SetPinBinding(mobTon2, PlcPinNames.Pt, "%MD16", mobileProg);

        var mobileCompileAfter = PlcProgramCompiler.Compile(mobileProg);
        Assert.True(mobileCompileAfter.Success, string.Join(" | ", mobileCompileAfter.Diagnostics.Select(d => d.Message)));

        // 4. Xuất JSON từ Mobile -> mở ngược lại trên Windows
        string exportedFromMobile = PlcProgramSerializer.Serialize(mobileProg, includeLegacyMainBranch: false);
        var reopenedOnWindows = PlcProgramSerializer.Deserialize(exportedFromMobile);
        Assert.NotNull(reopenedOnWindows);

        var winReopenCompile = PlcProgramCompiler.Compile(reopenedOnWindows!);
        Assert.True(winReopenCompile.Success, string.Join(" | ", winReopenCompile.Diagnostics.Select(d => d.Message)));

        // Khẳng định mọi Tag, nhánh bypass và Junction tạo từ Mobile xuất hiện nguyên vẹn trên Windows
        Assert.Contains(reopenedOnWindows.Tags, t => t.Address == "%I0.4" && t.Name == "MANUAL_BYPASS");
        var reopenedNw2Graph = reopenedOnWindows.Networks[1].ResolveEffectiveGraph();
        Assert.Contains(reopenedNw2Graph.Nodes, n => n.Operand == "%I0.4" && n.SymbolName == "MANUAL_BYPASS");
        Assert.Contains(reopenedNw2Graph.Nodes, n => n.Kind == LadderElementKind.BranchJunction);
    }

    [Fact]
    public void ScanCycle_100Cycles_WindowsAndMobileProduceBitExactStates_BeforeAndAfterCrossEdit()
    {
        var winProg = BuildCompositeAcceptanceProgram(
            out string rsId, out string ctuId, out string ton1Id, out string ton2Id,
            out _, out _, out _);

        string jsonV2 = PlcProgramSerializer.Serialize(winProg, includeLegacyMainBranch: false);
        var mobileProg = PlcProgramSerializer.Deserialize(jsonV2)!;

        var rtWin = new PlcRuntimeEngine();
        var rtMob = new PlcRuntimeEngine();

        // Nạp giá trị đặt động: SET_T1 = 1 (s -> 1000ms), SET_T2 = 1 (s -> 1000ms)
        rtWin.WriteTypedValue("%MD4", PlcValue.FromDInt(1));
        rtWin.WriteTypedValue("%MD8", PlcValue.FromDInt(1));
        rtMob.WriteTypedValue("%MD4", PlcValue.FromDInt(1));
        rtMob.WriteTypedValue("%MD8", PlcValue.FromDInt(1));

        // Chạy 100 vòng quét liên tục (dt = 0.05s => 5.0 giây mô phỏng) và đối chiếu TỪNG CHU KỲ
        for (int cycle = 0; cycle < 100; cycle++)
        {
            bool start = cycle is >= 2 and <= 6;
            bool stop = cycle is >= 85 and <= 90;
            bool pulse = cycle >= 5 && cycle <= 30 && (cycle % 4 == 0); // > 5 sườn lên cho CTU (PV=5)
            bool cntRunEnable = cycle >= 1; // %I0.3 = 1 -> tiếp điểm NC vào CTU.R = 0 (không reset)

            ApplyInputs(rtWin, start, stop, pulse, cntRunEnable, bypass: false);
            ApplyInputs(rtMob, start, stop, pulse, cntRunEnable, bypass: false);

            rtWin.ExecuteScanCycle(winProg, 0.05);
            rtMob.ExecuteScanCycle(mobileProg, 0.05);

            // Đối chiếu tuyệt đối toàn bộ LivePinStates & LiveConnectionStates
            Assert.Equal(rtWin.LivePinStates.Count, rtMob.LivePinStates.Count);
            foreach (var (k, v) in rtWin.LivePinStates)
            {
                Assert.True(rtMob.LivePinStates.TryGetValue(k, out bool mv), $"Missing LivePinState '{k}' at cycle {cycle}");
                Assert.Equal(v, mv);
            }

            Assert.Equal(rtWin.LiveConnectionStates.Count, rtMob.LiveConnectionStates.Count);
            foreach (var (k, v) in rtWin.LiveConnectionStates)
            {
                Assert.True(rtMob.LiveConnectionStates.TryGetValue(k, out bool mv), $"Missing LiveConnectionState '{k}' at cycle {cycle}");
                Assert.Equal(v, mv);
            }

            // Đối chiếu ET, CV, giá trị MUL (%MD12, %MD16) và các bit %Q, %M
            Assert.Equal(rtWin.ReadWordOrConstant("%MD12"), rtMob.ReadWordOrConstant("%MD12"));
            Assert.Equal(rtWin.ReadWordOrConstant("%MD16"), rtMob.ReadWordOrConstant("%MD16"));
            Assert.Equal(rtWin.ReadWordOrConstant("%MD20"), rtMob.ReadWordOrConstant("%MD20"));
            Assert.Equal(rtWin.ReadWordOrConstant("%MD24"), rtMob.ReadWordOrConstant("%MD24"));
            Assert.Equal(rtWin.ReadWordOrConstant("%MW30"), rtMob.ReadWordOrConstant("%MW30"));
            Assert.Equal(rtWin.ReadBit("%M2.2"), rtMob.ReadBit("%M2.2"));
            Assert.Equal(rtWin.ReadBit("%M2.0"), rtMob.ReadBit("%M2.0"));
            Assert.Equal(rtWin.Dq[0], rtMob.Dq[0]);
            Assert.Equal(rtWin.Dq[1], rtMob.Dq[1]);
            Assert.Equal(rtWin.Dq[3], rtMob.Dq[3]);

            // Kiểm chứng mốc hoạt động logic thực tế giữa chừng:
            if (cycle == 55)
            {
                // Sau 55 * 0.05s = 2.75s: RS đã chốt RUN_OK, CTU >= 5 -> BATCH_OK, TON1 (1s) xong -> M1=1, TON2 (1s) xong -> M2=1
                Assert.Equal(1000, rtWin.ReadWordOrConstant("%MD12"));
                Assert.Equal(1000, rtWin.ReadWordOrConstant("%MD16"));
                Assert.True(rtWin.ReadBit("%M2.2"));
                Assert.True(rtWin.Dq[0]);
                Assert.True(rtWin.Dq[1]);
                Assert.True(rtWin.Dq[3]);
                Assert.True(rtWin.ReadWordOrConstant("%MW30") >= 5);
                Assert.True(rtWin.GetLivePinState(rsId, PlcPinNames.Q));
                Assert.True(rtWin.GetLivePinState(ctuId, PlcPinNames.Q));
                Assert.True(rtWin.GetLivePinState(ton1Id, PlcPinNames.Q));
                Assert.True(rtWin.GetLivePinState(ton2Id, PlcPinNames.Q));
            }
        }

        // Sau khi chỉnh sửa từ Mobile (thêm nhánh bypass %I0.4 đóng vào sau TON1.Q) và mở lại trên Windows -> chạy lại 100 chu kỳ đối chiếu!
        mobileProg.EnsureTagExists("%I0.4", "MANUAL_BYPASS", "Bool");
        var bypass = LadderGraphEditorService.CreateNode(mobileProg, LadderElementKind.ContactNO);
        bypass.Operand = "%I0.4";
        LadderGraphEditorService.OpenParallelBranchFromSourceOf(mobileProg.Networks[1], ton1Id, null, bypass);
        LadderGraphEditorService.CloseOpenBranchAfterOutputPin(mobileProg.Networks[1], bypass.Id, PlcPinNames.Out, ton1Id, PlcPinNames.Q);

        var winAfterEdit = PlcProgramSerializer.Deserialize(PlcProgramSerializer.Serialize(mobileProg, includeLegacyMainBranch: false))!;
        var rtWin2 = new PlcRuntimeEngine();
        var rtMob2 = new PlcRuntimeEngine();
        rtWin2.WriteTypedValue("%MD4", PlcValue.FromDInt(5)); // TON1 = 5000ms
        rtWin2.WriteTypedValue("%MD8", PlcValue.FromDInt(1)); // TON2 = 1000ms
        rtMob2.WriteTypedValue("%MD4", PlcValue.FromDInt(5));
        rtMob2.WriteTypedValue("%MD8", PlcValue.FromDInt(1));

        for (int cycle = 0; cycle < 100; cycle++)
        {
            bool start = cycle is >= 1 and <= 4;
            bool bypassOn = cycle is >= 10 and <= 40; // Kích bypass trước khi TON1 đủ 5s
            ApplyInputs(rtWin2, start, stop: false, pulse: false, cntRunEn: true, bypass: bypassOn);
            ApplyInputs(rtMob2, start, stop: false, pulse: false, cntRunEn: true, bypass: bypassOn);

            rtWin2.ExecuteScanCycle(winAfterEdit, 0.05);
            rtMob2.ExecuteScanCycle(mobileProg, 0.05);

            Assert.Equal(rtWin2.Dq[0], rtMob2.Dq[0]);
            Assert.Equal(rtWin2.Dq[1], rtMob2.Dq[1]);
            Assert.Equal(rtWin2.ReadWordOrConstant("%MD20"), rtMob2.ReadWordOrConstant("%MD20"));
            Assert.Equal(rtWin2.ReadWordOrConstant("%MD24"), rtMob2.ReadWordOrConstant("%MD24"));

            if (cycle == 12)
            {
                // TON1 chưa đủ 5s nhưng nhánh bypass từ Mobile đang ON -> M1 (%Q0.0) bật ngay lập tức
                Assert.False(rtWin2.GetLivePinState(ton1Id, PlcPinNames.Q));
                Assert.True(rtWin2.Dq[0]);
            }
        }
    }

    [Fact]
    public void MobileEditor_HasFullFeatureParityWithWindows_BranchesSecondaryPinsBlocksAndTagPicker()
    {
        // 1. Kiểm tra tự động file XAML và code-behind của Mobile (Avalonia PlcLadderView)
        string repoRoot = FindSolutionRoot();
        string axamlPath = Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml");
        string csPath = Path.Combine(repoRoot, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml.cs");

        Assert.True(File.Exists(axamlPath), $"Missing {axamlPath}");
        Assert.True(File.Exists(csPath), $"Missing {csPath}");

        string axamlText = File.ReadAllText(axamlPath);
        string csText = File.ReadAllText(csPath);

        // Nút điều khiển bắt buộc trên thanh công cụ cảm ứng Mobile
        foreach (string requiredName in new[]
        {
            "BtnUndo", "BtnRedo", "BtnOpenBranch", "BtnCloseBranch",
            "BtnOpenBlockPicker", "BtnDeleteSelection", "BtnAddNetwork",
            "BtnThemeToggle", "QuickTagChipsHost", "DynamicPinEditorsHost", "ContactSwitchChipsHost"
        })
        {
            Assert.Contains($"x:Name=\"{requiredName}\"", axamlText);
        }

        // Toàn bộ nhóm lệnh bắt buộc phải có mặt trên Mobile (tiếp điểm, cuộn dây, RS/SR, Timer, Counter, Math/Move, Compare)
        var xdoc = XDocument.Parse(axamlText);
        var tags = xdoc.Descendants()
            .Select(el => (string?)el.Attribute("Tag"))
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .ToHashSet(StringComparer.Ordinal);

        string[] requiredInstructions =
        [
            "ContactNO", "ContactNC", "EdgePositive", "EdgeNegative",
            "CoilOut", "CoilNegate", "CoilSet", "CoilReset",
            "FlipFlopRS", "FlipFlopSR",
            "TimerTON", "TimerTOF", "TimerTP", "TimerTONR",
            "CounterCTU", "CounterCTD", "CounterCTUD",
            "MathAdd", "MathSub", "MathMul", "MathDiv", "Move",
            "CmpEqual", "CmpNotEqual", "CmpGreater", "CmpLess", "CmpGreaterOrEqual", "CmpLessOrEqual"
        ];
        foreach (string instr in requiredInstructions)
            Assert.Contains(instr, tags);

        // Xác nhận Mobile dùng 100% lõi chung (không còn hàm CreateDefaultNode cục bộ)
        Assert.DoesNotContain("CreateDefaultNode(", csText);
        Assert.Contains("LadderGraphEditorService", csText);
        Assert.Contains("LadderGraphLayoutEngine.ComputeLayout", csText);
        Assert.Contains("CloseOpenBranchAfterOutputPin", csText);
        Assert.Contains("SwitchContactKind", csText);

        // 2. Xác nhận nối mạch vào toàn bộ chân phụ BooleanFlow (R, S1, R1, CD, LD) qua cùng API dùng chung
        var prog = new PlcProgramModel();
        var nw = new LadderNetwork { Title = "Secondary Boolean Pins Audit" };
        prog.Networks.Add(nw);

        var sr = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.FlipFlopSR);
        sr.Operand = "%M3.0";
        var cR1 = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
        cR1.Operand = "%I0.1";
        LadderGraphEditorService.AttachBranchToPin(nw, sr.Id, PlcPinNames.R1, [cR1]);

        var ctud = LadderGraphEditorService.CreateNode(prog, LadderElementKind.CounterCTUD);
        LadderGraphEditorService.OpenParallelBranchAfterPin(nw, LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out, ctud);
        foreach (string pin in new[] { PlcPinNames.Cd, PlcPinNames.R, PlcPinNames.Ld })
        {
            var c = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO);
            c.Operand = "%I0.2";
            LadderGraphEditorService.AttachBranchToPin(nw, ctud.Id, pin, [c]);
        }

        var compile = PlcProgramCompiler.Compile(prog);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics.Select(d => d.Message)));

        var layout = LadderGraphLayoutEngine.ComputeLayout(nw.ResolveEffectiveGraph(), 640);
        Assert.NotNull(layout.NodeMap[sr.Id].FindPin(PlcPinNames.R1));
        Assert.NotNull(layout.NodeMap[ctud.Id].FindPin(PlcPinNames.Cd));
        Assert.NotNull(layout.NodeMap[ctud.Id].FindPin(PlcPinNames.R));
        Assert.NotNull(layout.NodeMap[ctud.Id].FindPin(PlcPinNames.Ld));
        Assert.NotNull(layout.NodeMap[ctud.Id].FindPin(PlcPinNames.Qu));
        Assert.NotNull(layout.NodeMap[ctud.Id].FindPin(PlcPinNames.Qd));
    }

    private static void ApplyInputs(PlcRuntimeEngine rt, bool start, bool stop, bool pulse, bool cntRunEn, bool bypass)
    {
        rt.Di[0] = start;
        rt.Di[1] = stop;
        rt.Di[2] = pulse;
        rt.Di[3] = cntRunEn;
        rt.Di[4] = bypass;
    }

    private static string FindSolutionRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "WiringSim.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate WiringSim.sln from test base directory.");
    }
}
