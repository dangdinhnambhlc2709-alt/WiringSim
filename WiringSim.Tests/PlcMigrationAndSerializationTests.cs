using WiringSim.Models.Components.Control;
using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using WiringSim.Models.Presets;
using WiringSim.Models.Serialization;
using Xunit;

namespace WiringSim.Tests;

public class PlcMigrationAndSerializationTests
{
    [Fact]
    public void SchemaV2_JsonRoundTrip_IsFullyCompatibleBetweenWindowsAndMobile()
    {
        var prog = new PlcProgramModel();
        prog.Tags.Add(new PlcTagEntry { Name = "START", Address = "%I0.0", DataType = "Bool" });
        prog.Tags.Add(new PlcTagEntry { Name = "STOP", Address = "%I0.1", DataType = "Bool" });
        prog.Tags.Add(new PlcTagEntry { Name = "PT_SET", Address = "%MD12", DataType = "Time" });
        prog.Tags.Add(new PlcTagEntry { Name = "ET_OUT", Address = "%MD16", DataType = "Time" });

        var nw = new LadderNetwork { Title = "Cross-Platform Schema v2.0" };
        prog.Networks.Add(nw);

        var cStop = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.ContactNO); cStop.Operand = "%I0.1";
        var rs = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.FlipFlopRS, cStop.Id); rs.Operand = "%M2.0";
        var cStart = LadderGraphEditorService.CreateNode(prog, LadderElementKind.ContactNO); cStart.Operand = "%I0.0";
        LadderGraphEditorService.AttachBranchToPin(nw, rs.Id, PlcPinNames.S1, [cStart]);

        var ton = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.TimerTON, rs.Id, PlcPinNames.Q);
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Pt, "%MD12");
        LadderGraphEditorService.SetPinBinding(ton, PlcPinNames.Et, "%MD16");

        var q0 = LadderGraphEditorService.AddSeriesNode(nw, prog, LadderElementKind.CoilOut, ton.Id, PlcPinNames.Q); q0.Operand = "%Q0.0";

        // Lưu ra JSON v2.0 thuần (không kèm MainBranch cũ)
        string json = PlcProgramSerializer.Serialize(prog, indented: true, includeLegacyMainBranch: false);
        Assert.Contains("\"SchemaVersion\": \"2.0\"", json);
        Assert.Contains("\"FlipFlopRS\"", json);
        Assert.Contains("\"TimerTON\"", json);
        Assert.DoesNotContain("\"MainBranch\"", json);

        // Nạp lại từ JSON v2.0 và chạy mô phỏng
        var reloaded = PlcProgramSerializer.Deserialize(json);
        Assert.Equal("2.0", reloaded.SchemaVersion);
        Assert.Single(reloaded.Networks);
        Assert.NotNull(reloaded.Networks[0].Graph);
        Assert.True(PlcProgramCompiler.Compile(reloaded).Success);

        var rt = new PlcRuntimeEngine();
        rt.WriteTypedValue("%MD12", PlcValue.FromTimeMs(500));
        rt.Di[0] = true; // START -> RS.S1=1 -> Q=1 -> TON đếm
        rt.ExecuteScanCycle(reloaded, 0.25);
        Assert.False(rt.Dq[0]);
        Assert.Equal(250, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);

        rt.Di[0] = false; // RS vẫn giữ Q=1
        rt.ExecuteScanCycle(reloaded, 0.30);
        Assert.True(rt.Dq[0]);
        Assert.Equal(500, rt.ReadTypedValue("%MD16", PlcDataType.Time).AsTimeMs);
    }

    [Fact]
    public void LegacyV1Json_AutoMigratesToGraphV2_CompilesAndSimulatesIdentically()
    {
        // Giả lập file JSON v1 cũ (enum dạng số nguyên, chỉ có MainBranch + ParallelBlock + Param1/Param2/OutputAddress, không có SchemaVersion/Graph)
        const string legacyV1Json = """
        {
          "Tags": [
            { "Name": "START", "Address": "%I0.0", "DataType": "Bool" },
            { "Name": "STOP", "Address": "%I0.1", "DataType": "Bool" },
            { "Name": "MOTOR", "Address": "%Q0.0", "DataType": "Bool" },
            { "Name": "T1", "Address": "%DB1", "DataType": "IEC_Timer" }
          ],
          "Networks": [
            {
              "Id": "nw_v1",
              "Title": "Legacy Self-Holding Start/Stop + TON",
              "MainBranch": {
                "Id": "b_main",
                "Nodes": [
                  {
                    "Id": "par_1",
                    "Kind": 0,
                    "Branches": [
                      { "Id": "b1", "Nodes": [ { "Id": "c1", "Kind": 10, "Address": "%I0.0" } ] },
                      { "Id": "b2", "Nodes": [ { "Id": "c2", "Kind": 10, "Address": "%Q0.0" } ] }
                    ]
                  },
                  { "Id": "c3", "Kind": 11, "Address": "%I0.1" },
                  { "Id": "q1", "Kind": 13, "Address": "%Q0.0" }
                ]
              }
            },
            {
              "Id": "nw_v1_timer",
              "Title": "Legacy TON",
              "MainBranch": {
                "Id": "b_t",
                "Nodes": [
                  { "Id": "c4", "Kind": 10, "Address": "%Q0.0" },
                  { "Id": "t1", "Kind": 31, "Address": "%DB1", "Param1": "T#1s" },
                  { "Id": "q2", "Kind": 13, "Address": "%Q0.1" }
                ]
              }
            }
          ]
        }
        """;

        var migrated = PlcProgramSerializer.Deserialize(legacyV1Json);
        Assert.Equal("2.0", migrated.SchemaVersion);
        Assert.Equal(2, migrated.Networks.Count);
        Assert.NotNull(migrated.Networks[0].Graph);
        Assert.NotNull(migrated.Networks[1].Graph);

        var compile = PlcProgramCompiler.Compile(migrated);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics.Select(d => d.Message)));

        var rt = new PlcRuntimeEngine();
        // Bấm START (%I0.0=1) -> Q0.0=1 (tự giữ qua ParallelBlock đã migrate)
        rt.Di[0] = true;
        rt.ExecuteScanCycle(migrated, 0.4);
        Assert.True(rt.Dq[0]);
        Assert.False(rt.Dq[1]);

        // Nhả START -> vẫn tự giữ Q0.0=1, sau tổng 1.0s thì Q0.1=1
        rt.Di[0] = false;
        rt.ExecuteScanCycle(migrated, 0.6);
        Assert.True(rt.Dq[0]);
        Assert.True(rt.Dq[1]);

        // Bấm STOP (%I0.1=1) -> ngắt cả Q0.0 và Q0.1
        rt.Di[1] = true;
        rt.ExecuteScanCycle(migrated, 0.1);
        Assert.False(rt.Dq[0]);
        Assert.False(rt.Dq[1]);
    }

    [Fact]
    public void AllBuiltInPlcPresets_MigrateCompileSerializeAndRunCleanly()
    {
        var plcPresets = PresetCircuitFactory.Presets
            .Where(p => p.Key.StartsWith("PRESET_PLC_", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.NotEmpty(plcPresets);

        foreach (var preset in plcPresets)
        {
            var (comps, wires) = preset.Builder();
            var plc = comps.OfType<PlcControllerComponent>().Single();

            // 1. Biên dịch trực tiếp qua DAG Compiler mới
            var compileBefore = PlcProgramCompiler.Compile(plc.LoadedProgram);
            Assert.True(compileBefore.Success,
                $"Preset {preset.Key} failed compile before serialization: {string.Join(" | ", compileBefore.Diagnostics.Select(d => d.Message))}");

            // 2. Lưu/mở toàn bộ mạch qua CircuitSerializer (giống thao tác Save/Open trên Windows & Android)
            string circuitJson = CircuitSerializer.SerializeToJsonString(comps, wires, preset.Key, indented: false);
            var (loadedComps, _, _) = CircuitSerializer.DeserializeFromJsonString(circuitJson);
            var loadedPlc = loadedComps.OfType<PlcControllerComponent>().Single();

            Assert.Equal("2.0", loadedPlc.LoadedProgram.SchemaVersion);
            Assert.All(loadedPlc.LoadedProgram.Networks, nw => Assert.NotNull(nw.Graph));

            var compileAfter = PlcProgramCompiler.Compile(loadedPlc.LoadedProgram);
            Assert.True(compileAfter.Success,
                $"Preset {preset.Key} failed compile after CircuitSerializer round-trip: {string.Join(" | ", compileAfter.Diagnostics.Select(d => d.Message))}");

            // 3. Chạy thử 10 vòng quét không phát sinh lỗi runtime
            loadedPlc.Runtime.Di[0] = true;
            for (int i = 0; i < 10; i++)
                loadedPlc.Runtime.ExecuteScanCycle(loadedPlc.LoadedProgram, 0.1);

            Assert.Equal(0, loadedPlc.Runtime.LastErrorCode);
        }
    }

    [Fact]
    public void SimaticMlDemo_ImportsDirectlyIntoGraphV2_WithoutSyntheticHelperBits_AndSimulates()
    {
        string repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        string tagXml = Path.Combine(repoRoot, "Samples", "TiaPortal_V20_Demo", "Default_Tag_Table.xml");
        string ob1Xml = Path.Combine(repoRoot, "Samples", "TiaPortal_V20_Demo", "Main_OB1.xml");

        Assert.True(File.Exists(tagXml), $"Missing sample file: {tagXml}");
        Assert.True(File.Exists(ob1Xml), $"Missing sample file: {ob1Xml}");

        var importRes = SimaticMlImporter.ImportFiles([tagXml, ob1Xml]);
        Assert.True(importRes.Success, importRes.ErrorMessage);
        Assert.True(importRes.ImportedNetworkCount >= 4);

        // Xác nhận Network 2 (RS) nối trực tiếp vào Graph mà không sinh bit giả %M200.x
        var nw2Graph = importRes.Program.Networks[1].Graph;
        Assert.NotNull(nw2Graph);
        Assert.DoesNotContain(nw2Graph!.Nodes, n => n.Operand.StartsWith("%M200.", StringComparison.OrdinalIgnoreCase));

        // Bỏ NW5 (PID_3Step demo warning) khi biên dịch mô phỏng 4 network hợp lệ
        var runnable = importRes.Program.Clone();
        runnable.Networks.RemoveAll(n => n.ResolveEffectiveGraph().IsEmpty);
        var compile = PlcProgramCompiler.Compile(runnable);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics.Select(d => d.Message)));

        // Chạy mô phỏng đầy đủ: bấm START -> RS chốt SYS_ACTIVE -> sau 2.5s MID_INDICATOR=1 -> sau 5.0s STAGE2_OUT=1
        var rt = new PlcRuntimeEngine();
        string startAddr = runnable.Tags.First(t => t.Name == "START").Address;
        string midAddr = runnable.Tags.First(t => t.Name == "MID_INDICATOR").Address;
        string stage2Addr = runnable.Tags.First(t => t.Name == "STAGE2_OUT").Address;

        // Xác định chỉ số DI của START
        Assert.True(PlcAddressHelper.TryParseAddressParts(startAddr, out _, out _, out int byteOff, out int bitOff));
        rt.Di[byteOff * 8 + bitOff] = true;
        rt.ExecuteScanCycle(runnable, 1.0);
        Assert.False(rt.ReadBit(midAddr));
        Assert.False(rt.ReadBit(stage2Addr));

        // Nhả START -> mạch tự giữ + RS giữ SYS_ACTIVE, sau 1.5s nữa (tổng 2.5s: 2s <= ET <= 5s) -> MID_INDICATOR=1
        rt.Di[byteOff * 8 + bitOff] = false;
        rt.ExecuteScanCycle(runnable, 1.5);
        Assert.True(rt.ReadBit(midAddr));
        Assert.False(rt.ReadBit(stage2Addr));

        // Sau 2.5s nữa (tổng 5.0s) -> STAGE2_OUT=1
        rt.ExecuteScanCycle(runnable, 2.5);
        Assert.True(rt.ReadBit(stage2Addr));
    }
}
