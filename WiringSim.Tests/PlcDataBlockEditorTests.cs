using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;
using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using Xunit;

namespace WiringSim.Tests;

/// <summary>
/// Bộ kiểm thử FEAT-002 Batch B1 (11 [Fact]: S31..S39, S43, S44) cho PlcDataBlockEditorService,
/// đồng nhất GetAllDataBlocks / Instance DB / Localization vi-en và khóa độ phủ MutationVersion++.
/// (S40..S42 là static parity audit UI WPF ↔ Avalonia, bổ sung ở Batch B2.)
/// </summary>
public sealed class PlcDataBlockEditorTests
{
    private static readonly MethodInfo ComputeLocalMutationStampMethod =
        typeof(PlcProgramModel).GetMethod("ComputeLocalMutationStamp", BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException("ComputeLocalMutationStamp not found on PlcProgramModel.");

    private static int GetLocalMutationStamp(PlcProgramModel program) =>
        (int)ComputeLocalMutationStampMethod.Invoke(program, null)!;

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

    private static LadderGraphNode AddMoveNode(
        LadderNetwork net,
        PlcProgramModel prog,
        string inExpr,
        string outExpr,
        string? afterNodeId = null)
    {
        var move = LadderGraphEditorService.AddSeriesNode(net, prog, LadderElementKind.Move, afterNodeId);
        LadderGraphEditorService.SetPinBinding(move, PlcPinNames.In, inExpr, prog);
        LadderGraphEditorService.SetPinBinding(move, PlcPinNames.Out1, outExpr, prog);
        return move;
    }

    private static PlcProgramModel CreateGraphNetworkWithMove(
        int netNum,
        string inExpr,
        string outExpr,
        out LadderNetwork net,
        out LadderNetworkGraph graph,
        out LadderGraphNode moveNode)
    {
        var prog = new PlcProgramModel();
        net = new LadderNetwork { Title = $"Network {netNum}" };
        prog.Networks.Add(net);
        moveNode = AddMoveNode(net, prog, inExpr, outExpr);
        graph = net.Graph!;
        return prog;
    }

    // ───────────────────────────────────────────────────────────────────────────
    // S31: Core CRUD & Cấp phát + Đối xứng khóa JSON Str.Plc.TabDb / Str.Plc.Db*
    // ───────────────────────────────────────────────────────────────────────────
    [Fact]
    public void S31_CoreCrudAllocation_AndLocalizationKeySymmetry()
    {
        var prog = new PlcProgramModel();
        // Chiếm dụng %DB1 bằng Instance DB của TON trong bảng Tags
        prog.EnsureTagExists("%DB1", "IEC_Timer_0_DB", "IEC_Timer", overwriteDataType: true);

        Assert.True(PlcDataBlockEditorService.TryAllocateNextGlobalDbNumber(prog, out int dbNum1));
        Assert.Equal(2, dbNum1);

        string suggested1 = PlcDataBlockEditorService.SuggestNextGlobalDbName(prog);
        Assert.Equal("Data_block_1", suggested1);

        var db2 = PlcDataBlockEditorService.AddGlobalDataBlock(prog, dbNum1, suggested1);
        Assert.Equal(2, db2.Number);
        Assert.Equal("Data_block_1", db2.Name);
        Assert.Equal(PlcDataBlockKind.Global, db2.Kind);
        Assert.True(db2.IsOptimized);

        // Kiểm tra SuggestNextGlobalDbName trên PlcProgramModel và cấp số tiếp theo
        Assert.Equal("Data_block_2", prog.SuggestNextGlobalDbName());
        Assert.True(PlcDataBlockEditorService.TryAllocateNextGlobalDbNumber(prog, out int dbNum2));
        Assert.Equal(3, dbNum2);

        // Lấp đầy tới biên MaxDbCount = 99
        for (int n = 3; n <= OperandResolver.MaxDbCount; n++)
            PlcDataBlockEditorService.AddGlobalDataBlock(prog, n, $"Data_block_{n}");

        Assert.False(PlcDataBlockEditorService.TryAllocateNextGlobalDbNumber(prog, out int overflowNum));
        Assert.Equal(0, overflowNum);

        // Kiểm tra đối xứng 1:1 khóa Str.Plc.TabDb & Str.Plc.Db* giữa Strings.vi.json và Strings.en.json
        string root = FindSolutionRoot();
        string viPath = Path.Combine(root, "WiringSim.Core", "Resources", "Strings.vi.json");
        string enPath = Path.Combine(root, "WiringSim.Core", "Resources", "Strings.en.json");

        var viMap = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(viPath))!;
        var enMap = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(enPath))!;

        var viDbKeys = viMap.Keys
            .Where(k => k == "Str.Plc.TabDb" || k.StartsWith("Str.Plc.Db", StringComparison.Ordinal))
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();
        var enDbKeys = enMap.Keys
            .Where(k => k == "Str.Plc.TabDb" || k.StartsWith("Str.Plc.Db", StringComparison.Ordinal))
            .OrderBy(k => k, StringComparer.Ordinal)
            .ToList();

        Assert.NotEmpty(viDbKeys);
        Assert.Contains("Str.Plc.TabDb", viDbKeys);
        Assert.Equal(viDbKeys, enDbKeys);
        Assert.All(viDbKeys, k => Assert.False(string.IsNullOrWhiteSpace(viMap[k])));
        Assert.All(enDbKeys, k => Assert.False(string.IsNullOrWhiteSpace(enMap[k])));
    }

    // ───────────────────────────────────────────────────────────────────────────
    // S32: Core Validate trùng số/tên DB, định danh và trùng tên Field
    // ───────────────────────────────────────────────────────────────────────────
    [Fact]
    public void S32_CoreValidation_DuplicatesAndIdentifiers()
    {
        var prog = new PlcProgramModel();
        prog.EnsureTagExists("%DB1", "Timer_1_DB", "IEC_Timer", overwriteDataType: true);
        prog.Tags.Add(new PlcTagEntry { Name = "MotorStart", Address = "%I0.0", DataType = "Bool" });
        var db2 = PlcDataBlockEditorService.AddGlobalDataBlock(prog, 2, "MotorData");
        var fldSpeed = PlcDataBlockEditorService.AddField(prog, db2, "Speed", "Int", "100");

        // Số DB ngoài phạm vi 1..99
        Assert.False(PlcDataBlockEditorService.ValidateDataBlock(prog, 0, "ValidDb").IsValid);
        Assert.False(PlcDataBlockEditorService.ValidateDataBlock(prog, 100, "ValidDb").IsValid);

        // Trùng số với Instance DB và Global DB
        var dupInst = PlcDataBlockEditorService.ValidateDataBlock(prog, 1, "ValidDb");
        Assert.False(dupInst.IsValid);
        Assert.Equal("Str.Plc.DbErrNumberDuplicate", dupInst.ErrorKey);

        var dupGlobal = PlcDataBlockEditorService.ValidateDataBlock(prog, 2, "AnotherDb");
        Assert.False(dupGlobal.IsValid);
        Assert.Equal("Str.Plc.DbErrNumberDuplicate", dupGlobal.ErrorKey);

        // Trùng tên với DB khác, Tag thường, System Memory (FirstScan)
        Assert.Equal("Str.Plc.DbErrNameDuplicate",
            PlcDataBlockEditorService.ValidateDataBlock(prog, 3, "motordata").ErrorKey);
        Assert.Equal("Str.Plc.DbErrNameDuplicate",
            PlcDataBlockEditorService.ValidateDataBlock(prog, 3, "MotorStart").ErrorKey);
        Assert.Equal("Str.Plc.DbErrNameDuplicate",
            PlcDataBlockEditorService.ValidateDataBlock(prog, 3, "FirstScan").ErrorKey);

        // Định danh không hợp lệ (rỗng, bắt đầu bằng số, chứa dấu chấm hoặc dấu ngoặc kép)
        Assert.Equal("Str.Plc.DbErrInvalidName",
            PlcDataBlockEditorService.ValidateDataBlock(prog, 3, "").ErrorKey);
        Assert.Equal("Str.Plc.DbErrInvalidName",
            PlcDataBlockEditorService.ValidateDataBlock(prog, 3, "1BadName").ErrorKey);
        Assert.Equal("Str.Plc.DbErrInvalidName",
            PlcDataBlockEditorService.ValidateDataBlock(prog, 3, "Bad.Name").ErrorKey);
        Assert.Equal("Str.Plc.DbErrInvalidName",
            PlcDataBlockEditorService.ValidateDataBlock(prog, 3, "\"Quoted\"").ErrorKey);

        // Sửa chính DB đang có (giữ nguyên tên/số chính nó) → hợp lệ
        Assert.True(PlcDataBlockEditorService.ValidateDataBlock(prog, 2, "MotorData", editingDb: db2).IsValid);

        // Validate Field: trùng hoa/thường, định danh lỗi, sửa chính mình → hợp lệ
        Assert.Equal("Str.Plc.DbErrFieldDuplicate",
            PlcDataBlockEditorService.ValidateField(db2, "speed", "Int", "").ErrorKey);
        Assert.Equal("Str.Plc.DbErrInvalidFieldName",
            PlcDataBlockEditorService.ValidateField(db2, "Bad.Field", "Int", "").ErrorKey);
        Assert.True(PlcDataBlockEditorService.ValidateField(db2, "Speed", "Int", "200", editingField: fldSpeed).IsValid);
    }

    // ───────────────────────────────────────────────────────────────────────────
    // S33: Core Validate InitialValue & Non-optimized Layout / Manual Offset
    // ───────────────────────────────────────────────────────────────────────────
    [Fact]
    public void S33_CoreValidation_InitialValueAndNonOptimizedLayout()
    {
        // 1. ValidateInitialValue across S7-1200 types
        Assert.True(PlcDataBlockEditorService.ValidateInitialValue("Bool", "TRUE").IsValid);
        Assert.True(PlcDataBlockEditorService.ValidateInitialValue("Bool", "0").IsValid);
        Assert.False(PlcDataBlockEditorService.ValidateInitialValue("Bool", "abc").IsValid);

        Assert.True(PlcDataBlockEditorService.ValidateInitialValue("SInt", "-128").IsValid);
        Assert.True(PlcDataBlockEditorService.ValidateInitialValue("SInt", "127").IsValid);
        Assert.False(PlcDataBlockEditorService.ValidateInitialValue("SInt", "200").IsValid);
        Assert.False(PlcDataBlockEditorService.ValidateInitialValue("Int", "3.14").IsValid);

        Assert.True(PlcDataBlockEditorService.ValidateInitialValue("DInt", "-100000").IsValid);
        Assert.True(PlcDataBlockEditorService.ValidateInitialValue("Real", "12.5").IsValid);
        Assert.False(PlcDataBlockEditorService.ValidateInitialValue("Real", "NaN").IsValid);

        Assert.True(PlcDataBlockEditorService.ValidateInitialValue("Time", "T#5s").IsValid);
        Assert.True(PlcDataBlockEditorService.ValidateInitialValue("Time", "1500").IsValid);
        Assert.False(PlcDataBlockEditorService.ValidateInitialValue("Time", "abc").IsValid);

        Assert.True(PlcDataBlockEditorService.ValidateInitialValue("String", new string('A', 254)).IsValid);
        Assert.Equal("Str.Plc.DbErrStringTooLong",
            PlcDataBlockEditorService.ValidateInitialValue("String", new string('A', 255)).ErrorKey);

        Assert.True(PlcDataBlockEditorService.ValidateInitialValue("DTL", "DTL#2026-12-06-15:30:00").IsValid);
        Assert.False(PlcDataBlockEditorService.ValidateInitialValue("DTL", "DTL#2026-13-06-15:30:00").IsValid);

        // 2. ComputeNonOptimizedLayout khớp 100% OperandResolver.Resolve (dùng chung công thức ComputeNonOptimizedFieldOffset)
        var prog = new PlcProgramModel();
        var db = PlcDataBlockEditorService.AddGlobalDataBlock(prog, 2, "StdDb", isOptimized: false);
        PlcDataBlockEditorService.AddField(prog, db, "B0", "Bool");      // 0.0
        PlcDataBlockEditorService.AddField(prog, db, "B1", "Bool");      // 0.1
        PlcDataBlockEditorService.AddField(prog, db, "By", "Byte");      // 1.0 (sau byte Bool)
        PlcDataBlockEditorService.AddField(prog, db, "WordVal", "Int");  // 2.0 (căn lề 2 byte)
        PlcDataBlockEditorService.AddField(prog, db, "DblVal", "DInt");  // 4.0

        var layout = PlcDataBlockEditorService.ComputeNonOptimizedLayout(db, out int totalBytes);
        Assert.Equal(5, layout.Count);
        Assert.Equal(8, totalBytes);

        for (int i = 0; i < db.Fields.Count; i++)
        {
            var resolved = OperandResolver.Resolve($"\"{db.Name}\".{db.Fields[i].Name}", prog);
            Assert.True(resolved.IsValid);
            Assert.Equal(resolved.ByteOffset, layout[i].ByteOffset);
            Assert.Equal(resolved.BitOffset, layout[i].BitOffset);
            Assert.False(layout[i].IsOutOfRange);
            Assert.False(layout[i].HasOverlap);
        }

        // 3. Kiểm tra biên 0..255 & chồng lấn khi chỉnh tay manualByteOffset
        Assert.Equal("Str.Plc.DbErrOffsetOutOfRange",
            PlcDataBlockEditorService.ValidateField(db, "TooFar", "Int", "", manualByteOffset: 255).ErrorKey);
        Assert.Equal("Str.Plc.DbErrOffsetOverlap",
            PlcDataBlockEditorService.ValidateField(db, "OverlapWord", "Int", "", manualByteOffset: 2).ErrorKey);
        Assert.True(
            PlcDataBlockEditorService.ValidateField(db, "ManualOk", "Int", "", manualByteOffset: 20).IsValid);
    }

    // ───────────────────────────────────────────────────────────────────────────
    // S34: Core Lan truyền tham chiếu + S1 (IncrementStructureVersion + _localMutationVersion++)
    // ───────────────────────────────────────────────────────────────────────────
    [Fact]
    public void S34_CoreReferencePropagation_IncrementsStructureAndMutationVersions()
    {
        var prog = CreateGraphNetworkWithMove(1, "\"MotorData\".Speed", "%DB2.Speed", out var net1, out var graph, out var firstNode);
        // Thêm trường tên tương tự & DB số tương tự để xác nhận không bị ghi đè nhầm chuỗi con
        var untouchedNode = AddMoveNode(net1, prog, "\"MotorData\".SpeedMax", "%DB20.DBW0", afterNodeId: firstNode.Id);

        // Đồng thời đặt nhánh legacy MainBranch, Watch, Force, Tag
        var legacyNet = new LadderNetwork { Title = "Network 2" };
        legacyNet.MainBranch.Nodes.Add(new LadderNode
        {
            Kind = LadderElementKind.Move,
            Address = "\"MotorData\".Speed",
            OutputAddress = "%DB2.DBW0"
        });
        prog.Networks.Add(legacyNet);
        prog.WatchEntries.Add(new PlcWatchEntry { Expression = "\"MotorData\".Speed" });
        prog.ForceEntries.Add(new PlcForceEntry { Address = "%DB2.Speed" });
        prog.Tags.Add(new PlcTagEntry { Name = "RawAlias", Address = "%DB2.DBW0", DataType = "Int" });

        var db = PlcDataBlockEditorService.AddGlobalDataBlock(prog, 2, "MotorData", isOptimized: false);
        var fldSpeed = PlcDataBlockEditorService.AddField(prog, db, "Speed", "Int", "10");
        PlcDataBlockEditorService.AddField(prog, db, "SpeedMax", "Int", "50");

        int verBefore = graph.StructureVersion;
        int stampBefore = GetLocalMutationStamp(prog);

        // 1. Đổi tên DB: MotorData -> PumpData
        int renamedDbCount = PlcDataBlockEditorService.RenameDataBlock(prog, db, "PumpData");
        Assert.True(renamedDbCount > 1);
        Assert.Equal("PumpData", db.Name);
        Assert.True(graph.StructureVersion > verBefore);
        Assert.NotEqual(stampBefore, GetLocalMutationStamp(prog));

        int verAfterRenameDb = graph.StructureVersion;
        int stampAfterRenameDb = GetLocalMutationStamp(prog);

        // 2. Đổi số DB: %DB2 -> %DB5 (không được chạm %DB20.DBW0)
        int renumberedCount = PlcDataBlockEditorService.RenumberDataBlock(prog, db, 5);
        Assert.True(renumberedCount > 1);
        Assert.Equal(5, db.Number);
        Assert.True(graph.StructureVersion > verAfterRenameDb);
        Assert.NotEqual(stampAfterRenameDb, GetLocalMutationStamp(prog));

        int verAfterRenumber = graph.StructureVersion;
        int stampAfterRenumber = GetLocalMutationStamp(prog);

        // 3. Đổi tên Field: Speed -> TargetRpm (không được chạm SpeedMax)
        int renamedFldCount = PlcDataBlockEditorService.RenameField(prog, db, fldSpeed, "TargetRpm");
        Assert.True(renamedFldCount > 1);
        Assert.Equal("TargetRpm", fldSpeed.Name);
        Assert.True(graph.StructureVersion > verAfterRenumber);
        Assert.NotEqual(stampAfterRenumber, GetLocalMutationStamp(prog));

        // Kiểm tra từng vị trí sau cả 3 bước lan truyền
        Assert.Equal("\"PumpData\".TargetRpm", firstNode.Pins[PlcPinNames.In].Expression);
        Assert.Equal("%DB5.TargetRpm", firstNode.Pins[PlcPinNames.Out1].Expression);

        Assert.Equal("\"PumpData\".SpeedMax", untouchedNode.Pins[PlcPinNames.In].Expression);
        Assert.Equal("%DB20.DBW0", untouchedNode.Pins[PlcPinNames.Out1].Expression);

        Assert.Equal("\"PumpData\".TargetRpm", legacyNet.MainBranch.Nodes[0].Address);
        Assert.Equal("%DB5.DBW0", legacyNet.MainBranch.Nodes[0].OutputAddress);
        Assert.Equal("\"PumpData\".TargetRpm", prog.WatchEntries[0].Expression);
        Assert.Equal("%DB5.TargetRpm", prog.ForceEntries[0].Address);
        Assert.Equal("%DB5.DBW0", prog.Tags[0].Address);
    }

    // ───────────────────────────────────────────────────────────────────────────
    // S35: Core Cross-Reference khi xóa DB & Field
    // ───────────────────────────────────────────────────────────────────────────
    [Fact]
    public void S35_CoreCrossReference_DeleteDataBlockAndField()
    {
        var prog = CreateGraphNetworkWithMove(1, "\"RecipeDb\".Temp", "%MW10", out _, out _, out _);
        prog.WatchEntries.Add(new PlcWatchEntry { Expression = "\"RecipeDb\".Temp" });
        prog.ForceEntries.Add(new PlcForceEntry { Address = "%DB2.Temp" });

        var db = PlcDataBlockEditorService.AddGlobalDataBlock(prog, 2, "RecipeDb");
        var fldTemp = PlcDataBlockEditorService.AddField(prog, db, "Temp", "Int", "25");

        var dbUsages = PlcDataBlockEditorService.FindDataBlockUsages(prog, db);
        var fldUsages = PlcDataBlockEditorService.FindFieldUsages(prog, db, "Temp");

        Assert.Equal(3, dbUsages.Count);
        Assert.Equal(3, fldUsages.Count);
        Assert.Contains(dbUsages, u => u.LocationKind == "Network" && u.NetworkNumber == 1);
        Assert.Contains(dbUsages, u => u.LocationKind == "Watch");
        Assert.Contains(dbUsages, u => u.LocationKind == "Force");

        int stampBeforeDeleteField = GetLocalMutationStamp(prog);
        Assert.True(PlcDataBlockEditorService.DeleteField(prog, db, fldTemp));
        Assert.NotEqual(stampBeforeDeleteField, GetLocalMutationStamp(prog));

        var resAfterFieldDel = PlcProgramCompiler.Compile(prog);
        Assert.Contains(resAfterFieldDel.Diagnostics,
            d => d.IsError && d.Code == PlcDiagnosticCodes.DbMemberOrBlockNotFound);

        int stampBeforeDeleteDb = GetLocalMutationStamp(prog);
        Assert.True(PlcDataBlockEditorService.DeleteDataBlock(prog, db));
        Assert.NotEqual(stampBeforeDeleteDb, GetLocalMutationStamp(prog));
        Assert.Empty(prog.DataBlocks);

        var resAfterDbDel = PlcProgramCompiler.Compile(prog);
        Assert.Contains(resAfterDbDel.Diagnostics,
            d => d.IsError && d.Code == PlcDiagnosticCodes.DbMemberOrBlockNotFound);
    }

    // ───────────────────────────────────────────────────────────────────────────
    // S36: Core Toggle IsOptimized (R2: giữ nguyên ByteOffset/BitOffset, phát E-DB-001)
    // ───────────────────────────────────────────────────────────────────────────
    [Fact]
    public void S36_CoreToggleIsOptimized_PreservesOffsetsAndDetectsAbsoluteUsages()
    {
        var prog = CreateGraphNetworkWithMove(1, "%DB2.DBW10", "%MW20", out _, out _, out _);
        var db = PlcDataBlockEditorService.AddGlobalDataBlock(prog, 2, "SensorDb", isOptimized: false);
        var fld = PlcDataBlockEditorService.AddField(prog, db, "RawAdc", "Int", "123");
        PlcDataBlockEditorService.UpdateField(prog, db, fld, "Int", "123", false, manualByteOffset: 10, manualBitOffset: null, "");

        var absUsages = PlcDataBlockEditorService.FindAbsoluteOffsetUsages(prog, 2);
        Assert.Single(absUsages);
        Assert.True(absUsages[0].IsAbsoluteOffset);
        Assert.Equal("%DB2.DBW10", absUsages[0].Expression);

        // Chuyển sang Optimized: GIỮ nguyên ByteOffset = 10 (R2), nhưng biên dịch phát E-DB-001
        Assert.True(PlcDataBlockEditorService.SetOptimizedMode(prog, db, true));
        Assert.True(db.IsOptimized);
        Assert.Equal(10, fld.ByteOffset);

        var optCompile = PlcProgramCompiler.Compile(prog);
        Assert.Contains(optCompile.Diagnostics,
            d => d.IsError && d.Code == PlcDiagnosticCodes.DbOptimizedAbsoluteAccess);

        // Tắt lại Optimized -> Non-optimized: ByteOffset = 10 vẫn nguyên vẹn và biên dịch 0 lỗi
        Assert.True(PlcDataBlockEditorService.SetOptimizedMode(prog, db, false));
        Assert.False(db.IsOptimized);
        Assert.Equal(10, fld.ByteOffset);

        var stdCompile = PlcProgramCompiler.Compile(prog);
        Assert.Equal(0, stdCompile.ErrorCount);
    }

    // ───────────────────────────────────────────────────────────────────────────
    // S37: Core Hợp nhất Instance DB chỉ đọc (R1) & GetAllDataBlocks() (R4)
    // ───────────────────────────────────────────────────────────────────────────
    [Fact]
    public void S37_CoreReadOnlyInstanceDbs_AndGetAllDataBlocksReconciliation()
    {
        var prog = new PlcProgramModel();
        // Legacy Instance DBs khi DataBlocks rỗng
        prog.EnsureTagExists("%DB1", "IEC_Timer_0_DB", "IEC_Timer", overwriteDataType: true);
        prog.EnsureTagExists("%DB3", "IEC_Counter_0_DB", "IEC_Counter", overwriteDataType: true);

        // Khi DataBlocks rỗng: GetAllDataBlocks() trả kết quả nguyên vẹn như cũ
        var legacyOnly = prog.GetAllDataBlocks();
        Assert.Equal(2, legacyOnly.Count);
        Assert.Equal("%DB1", legacyOnly[0].Address);
        Assert.Equal("%DB3", legacyOnly[1].Address);

        // Bổ sung Instance DB %DB1 trùng số và Global DB %DB2 vào DataBlocks
        prog.CreateDataBlock(1, "IEC_Timer_0_DB", PlcDataBlockKind.Instance, isOptimized: true, ownerBlockRef: "IEC_Timer");
        PlcDataBlockEditorService.AddGlobalDataBlock(prog, 2, "PlantData", isOptimized: true);

        // R1: GetReadOnlyInstanceDataBlocks chỉ trả Instance DB (%DB1 khử trùng + %DB3), không có Global %DB2
        var readOnlyInstances = PlcDataBlockEditorService.GetReadOnlyInstanceDataBlocks(prog);
        Assert.Equal(2, readOnlyInstances.Count);
        Assert.Equal(1, readOnlyInstances[0].DbNumber);
        Assert.Equal(3, readOnlyInstances[1].DbNumber);
        Assert.Contains(readOnlyInstances[0].Members, m => m.Name == "ET");
        Assert.Contains(readOnlyInstances[1].Members, m => m.Name == "CV");
        Assert.DoesNotContain(readOnlyInstances, i => i.DbNumber == 2);

        // R4: GetAllDataBlocks() hợp nhất cả DataBlocks lẫn legacy, không trùng %DB1, đúng ánh xạ Global DB
        var mergedAll = prog.GetAllDataBlocks();
        Assert.Equal(3, mergedAll.Count);
        Assert.Equal(1, mergedAll.Count(e => e.Address == "%DB1"));
        var globalEntry = Assert.Single(mergedAll, e => e.Address == "%DB2");
        Assert.Equal("PlantData", globalEntry.Name);
        Assert.Equal("DB", globalEntry.DataType);
        Assert.Equal("Global DB", globalEntry.Comment);
        Assert.False(globalEntry.IsSystemGenerated);
    }

    // ───────────────────────────────────────────────────────────────────────────
    // S38: Core Runtime Live Value qua ReadWatchFormatted cho Optimized & Non-optimized DB
    // ───────────────────────────────────────────────────────────────────────────
    [Fact]
    public void S38_CoreRuntimeLiveValue_ReadWatchFormattedForGlobalDbs()
    {
        var prog = new PlcProgramModel();
        var optDb = PlcDataBlockEditorService.AddGlobalDataBlock(prog, 2, "OptDb", isOptimized: true);
        PlcDataBlockEditorService.AddField(prog, optDb, "Setpoint", "Int", "42");
        var stdDb = PlcDataBlockEditorService.AddGlobalDataBlock(prog, 3, "StdDb", isOptimized: false);
        PlcDataBlockEditorService.AddField(prog, stdDb, "Counter", "Int", "0");

        var net = new LadderNetwork { Title = "Network 1" };
        prog.Networks.Add(net);
        var m1 = AddMoveNode(net, prog, "77", "\"OptDb\".Setpoint");
        AddMoveNode(net, prog, "88", "\"StdDb\".Counter", afterNodeId: m1.Id);

        var rt = new PlcRuntimeEngine();
        // API-F2: đọc trước vòng quét đầu tiên thấy InitialValue = 42
        var preScan = rt.ReadWatchFormatted(prog, "\"OptDb\".Setpoint", PlcWatchFormat.Auto);
        Assert.True(preScan.IsValid);
        Assert.Equal("42", preScan.ValueText);

        rt.ExecuteScanCycle(prog, 50L);
        var optAfter = rt.ReadWatchFormatted(prog, "\"OptDb\".Setpoint", PlcWatchFormat.Auto);
        var stdAfter = rt.ReadWatchFormatted(prog, "\"StdDb\".Counter", PlcWatchFormat.Auto);
        Assert.True(optAfter.IsValid);
        Assert.Equal("77", optAfter.ValueText);
        Assert.True(stdAfter.IsValid);
        Assert.Equal("88", stdAfter.ValueText);
    }

    // ───────────────────────────────────────────────────────────────────────────
    // S39: JSON Round-Trip & Undo/Redo không sinh bản ghi giả (no-op returns 0 / false)
    // ───────────────────────────────────────────────────────────────────────────
    [Fact]
    public void S39_JsonRoundTrip_AndUndoRedoZeroPhantomSnapshots()
    {
        var prog = new PlcProgramModel();
        var optDb = PlcDataBlockEditorService.AddGlobalDataBlock(prog, 2, "OptCfg", isOptimized: true);
        var optFld = PlcDataBlockEditorService.AddField(prog, optDb, "Gain", "Real", "1.5", retain: true, comment: "PID gain");
        var stdDb = PlcDataBlockEditorService.AddGlobalDataBlock(prog, 3, "StdCfg", isOptimized: false);
        var stdFld = PlcDataBlockEditorService.AddField(prog, stdDb, "Limit", "Int", "500", retain: false, comment: "Max");
        PlcDataBlockEditorService.UpdateField(prog, stdDb, stdFld, "Int", "500", false, manualByteOffset: 12, manualBitOffset: null, "Max");

        // JSON round-trip bảo toàn 100% thuộc tính
        string json = PlcProgramSerializer.Serialize(prog);
        var restored = PlcProgramSerializer.Deserialize(json);
        Assert.NotNull(restored);
        Assert.Equal(2, restored!.DataBlocks.Count);

        var rOpt = restored.FindDataBlock(2)!;
        Assert.True(rOpt.IsOptimized);
        Assert.Equal("Gain", rOpt.Fields[0].Name);
        Assert.Equal("1.5", rOpt.Fields[0].InitialValue);
        Assert.True(rOpt.Fields[0].Retain);

        var rStd = restored.FindDataBlock(3)!;
        Assert.False(rStd.IsOptimized);
        Assert.Equal(12, rStd.Fields[0].ByteOffset);

        // Clone tách biệt hoàn toàn
        var cloned = prog.Clone();
        PlcDataBlockEditorService.RenameDataBlock(cloned, cloned.FindDataBlock(2)!, "ClonedOnly");
        Assert.Equal("OptCfg", prog.FindDataBlock(2)!.Name);

        // Mọi thao tác no-op đều trả 0 / false và không làm đổi ComputeLocalMutationStamp()
        int stampBeforeNoOp = GetLocalMutationStamp(prog);
        Assert.Equal(0, PlcDataBlockEditorService.RenameDataBlock(prog, optDb, "OptCfg"));
        Assert.Equal(0, PlcDataBlockEditorService.RenumberDataBlock(prog, optDb, 2));
        Assert.Equal(0, PlcDataBlockEditorService.RenameField(prog, optDb, optFld, "Gain"));
        Assert.False(PlcDataBlockEditorService.SetOptimizedMode(prog, optDb, true));
        Assert.False(PlcDataBlockEditorService.UpdateField(prog, stdDb, stdFld, "Int", "500", false, 12, null, "Max"));
        Assert.Equal(stampBeforeNoOp, GetLocalMutationStamp(prog));
    }

    // ───────────────────────────────────────────────────────────────────────────
    // S43: Core EnumerateDbMemberSuggestions lọc theo kiểu chân & thứ tự ổn định (R4)
    // ───────────────────────────────────────────────────────────────────────────
    [Fact]
    public void S43_CoreEnumerateDbMemberSuggestions_FiltersAndOrdersDeterministically()
    {
        var prog = new PlcProgramModel();
        // Cố tình thêm %DB5 trước %DB2 để kiểm tra sắp xếp ổn định theo DbNumber tăng dần
        var db5 = PlcDataBlockEditorService.AddGlobalDataBlock(prog, 5, "TankDb");
        PlcDataBlockEditorService.AddField(prog, db5, "Level", "Real");
        PlcDataBlockEditorService.AddField(prog, db5, "HighAlarm", "Bool");

        var db2 = PlcDataBlockEditorService.AddGlobalDataBlock(prog, 2, "DriveDb");
        PlcDataBlockEditorService.AddField(prog, db2, "RunCmd", "Bool");
        PlcDataBlockEditorService.AddField(prog, db2, "RampTime", "Time");
        PlcDataBlockEditorService.AddField(prog, db2, "Speed", "Int");

        // Không lọc: thứ tự DbNumber tăng dần (%DB2 rồi %DB5) -> thứ tự trường
        var all = PlcDataBlockEditorService.EnumerateDbMemberSuggestions(prog, null);
        Assert.Equal(
            new[] { "\"DriveDb\".RunCmd", "\"DriveDb\".RampTime", "\"DriveDb\".Speed", "\"TankDb\".Level", "\"TankDb\".HighAlarm" },
            all.Select(s => s.SymbolicOperand).ToArray());

        // Lọc theo Bool: đẩy 2 trường Bool lên đầu theo đúng thứ tự %DB2 -> %DB5
        var boolFirst = PlcDataBlockEditorService.EnumerateDbMemberSuggestions(prog, "Bool");
        Assert.Equal("\"DriveDb\".RunCmd", boolFirst[0].SymbolicOperand);
        Assert.Equal("\"TankDb\".HighAlarm", boolFirst[1].SymbolicOperand);

        // Lọc theo Time: đẩy Time lên đầu (rank 0), sau đó Int (rank 1), còn lại phía sau
        var timeFirst = PlcDataBlockEditorService.EnumerateDbMemberSuggestions(prog, "Time");
        Assert.Equal("\"DriveDb\".RampTime", timeFirst[0].SymbolicOperand);
        Assert.Equal("\"DriveDb\".Speed", timeFirst[1].SymbolicOperand);
    }

    // ───────────────────────────────────────────────────────────────────────────
    // S44: Khóa độ phủ setter MutationVersion++ trên model đang chạy
    // ───────────────────────────────────────────────────────────────────────────
    [Fact]
    public void S44_CoreSetterMutationVersion_InvalidatesOperandCacheImmediatelyOnActiveModel()
    {
        var prog = CreateGraphNetworkWithMove(1, "\"LiveDb\".ValA", "%MW10", out _, out var graph, out var moveNode);
        var db = PlcDataBlockEditorService.AddGlobalDataBlock(prog, 2, "LiveDb", isOptimized: false);
        var fld = PlcDataBlockEditorService.AddField(prog, db, "ValA", "Int", "0");
        fld.ByteOffset = 0;

        var rt = new PlcRuntimeEngine();
        // Khởi tạo _activeProgram + ghi giá trị khác nhau vào offset 0 (111) và offset 4 (222) của DB2 Non-optimized
        rt.ExecuteScanCycle(prog, 20L);
        rt.WriteTypedValue("%DB2.DBW0", PlcValue.FromInt(111));
        rt.WriteTypedValue("%DB2.DBW4", PlcValue.FromInt(222));

        // Warm-up cache trên model đang chạy
        rt.ExecuteScanCycle(prog, 20L);
        Assert.Equal(111, rt.ReadWordOrConstant("%MW10"));

        // 1. Sửa ByteOffset trực tiếp trên model đang chạy: 0 -> 4
        fld.ByteOffset = 4;
        rt.ExecuteScanCycle(prog, 20L);
        Assert.Equal(222, rt.ReadWordOrConstant("%MW10"));

        // 2. Sửa IsOptimized trực tiếp: false -> true (chuyển sang slot Optimized DB mới)
        db.IsOptimized = true;
        Assert.True(rt.TryModifyFromWatch(prog, "\"LiveDb\".ValA", "333", out _));
        rt.ExecuteScanCycle(prog, 20L);
        Assert.Equal(333, rt.ReadWordOrConstant("%MW10"));

        // 3. Sửa Name / Number / DataType / BitOffset đều đổi ComputeLocalMutationStamp() ngay lập tức
        int s0 = GetLocalMutationStamp(prog);
        fld.Name = "ValB";
        int s1 = GetLocalMutationStamp(prog);
        Assert.NotEqual(s0, s1);

        db.Name = "LiveDb2";
        int s2 = GetLocalMutationStamp(prog);
        Assert.NotEqual(s1, s2);

        db.Number = 4;
        int s3 = GetLocalMutationStamp(prog);
        Assert.NotEqual(s2, s3);

        fld.DataType = "Bool";
        int s4 = GetLocalMutationStamp(prog);
        Assert.NotEqual(s3, s4);

        fld.BitOffset = 3;
        int s5 = GetLocalMutationStamp(prog);
        Assert.NotEqual(s4, s5);

        // Chuyển sang Bool Non-optimized trên cùng PlcRuntimeEngine (không tạo mới) để xác nhận phân giải mới có hiệu lực ngay
        db.IsOptimized = false;
        fld.ByteOffset = 0;
        var net2 = new LadderNetwork { Title = "NW2 Bool Read" };
        prog.Networks.Clear();
        prog.Networks.Add(net2);
        var c = LadderGraphEditorService.AddSeriesNode(net2, prog, LadderElementKind.ContactNO);
        c.Operand = "\"LiveDb2\".ValB";
        var q = LadderGraphEditorService.AddSeriesNode(net2, prog, LadderElementKind.CoilOut, c.Id);
        q.Operand = "%M5.0";

        rt.WriteBit("%DB4.DBX0.3", true);
        rt.ExecuteScanCycle(prog, 20L);
        Assert.True(rt.ReadBit("%M5.0"));
    }

    // ───────────────────────────────────────────────────────────────────────────
    // S45: Guard Kind == Instance ở tầng Core trên đủ 8 hàm đột biến (BH-09)
    // ───────────────────────────────────────────────────────────────────────────
    [Fact]
    public void S45_InstanceDbMutationGuards_AllEightMethodsRejectWithoutSideEffects()
    {
        var dbMutProp = typeof(PlcDataBlock).GetProperty("MutationVersion", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("MutationVersion not found on PlcDataBlock.");
        var fldMutProp = typeof(PlcDbField).GetProperty("MutationVersion", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("MutationVersion not found on PlcDbField.");

        var prog = CreateGraphNetworkWithMove(1, "\"InstDb\".Val", "%DB1.Val", out _, out var graph, out var moveNode);
        var instDb = prog.CreateDataBlock(1, "InstDb", PlcDataBlockKind.Instance, isOptimized: false, ownerBlockRef: "TON");
        var existingField = new PlcDbField
        {
            Name = "Val",
            DataType = "Int",
            InitialValue = "10",
            Retain = false,
            ByteOffset = 0,
            BitOffset = null,
            Comment = "orig"
        };
        instDb.Fields.Add(existingField);
        prog.WatchEntries.Add(new PlcWatchEntry { Expression = "\"InstDb\".Val" });
        prog.ForceEntries.Add(new PlcForceEntry { Address = "%DB1.Val" });
        prog.Tags.Add(new PlcTagEntry { Name = "InstRef", Address = "%DB1.Val", DataType = "Int" });

        int stampBefore = GetLocalMutationStamp(prog);
        int dbMutBefore = (int)dbMutProp.GetValue(instDb)!;
        int fldMutBefore = (int)fldMutProp.GetValue(existingField)!;
        int structVerBefore = graph.StructureVersion;
        string inPinBefore = moveNode.Pins[PlcPinNames.In].Expression;
        string outPinBefore = moveNode.Pins[PlcPinNames.Out1].Expression;

        // Gọi đủ 8 hàm đột biến trên Instance DB
        Assert.Equal(0, PlcDataBlockEditorService.RenameDataBlock(prog, instDb, "RenamedInst"));
        Assert.Equal(0, PlcDataBlockEditorService.RenumberDataBlock(prog, instDb, 5));
        Assert.False(PlcDataBlockEditorService.SetOptimizedMode(prog, instDb, true));
        Assert.False(PlcDataBlockEditorService.DeleteDataBlock(prog, instDb));
        Assert.Throws<ArgumentException>(() => PlcDataBlockEditorService.AddField(prog, instDb, "NewFld", "Bool", "true"));
        Assert.Equal(0, PlcDataBlockEditorService.RenameField(prog, instDb, existingField, "RenamedVal"));
        Assert.False(PlcDataBlockEditorService.UpdateField(prog, instDb, existingField, "DInt", "99", true, 4, null, "changed"));
        Assert.False(PlcDataBlockEditorService.DeleteField(prog, instDb, existingField));

        // Model và tham chiếu giữ nguyên 100%
        Assert.Single(prog.DataBlocks);
        Assert.Same(instDb, prog.DataBlocks[0]);
        Assert.Equal("InstDb", instDb.Name);
        Assert.Equal(1, instDb.Number);
        Assert.False(instDb.IsOptimized);
        Assert.Single(instDb.Fields);
        Assert.Same(existingField, instDb.Fields[0]);
        Assert.Equal("Val", existingField.Name);
        Assert.Equal("Int", existingField.DataType);
        Assert.Equal("10", existingField.InitialValue);
        Assert.False(existingField.Retain);
        Assert.Equal(0, existingField.ByteOffset);
        Assert.Null(existingField.BitOffset);
        Assert.Equal("orig", existingField.Comment);

        Assert.Equal(inPinBefore, moveNode.Pins[PlcPinNames.In].Expression);
        Assert.Equal(outPinBefore, moveNode.Pins[PlcPinNames.Out1].Expression);
        Assert.Equal("\"InstDb\".Val", prog.WatchEntries[0].Expression);
        Assert.Equal("%DB1.Val", prog.ForceEntries[0].Address);
        Assert.Equal("%DB1.Val", prog.Tags.First(t => t.Name == "InstRef").Address);

        // Không bump MutationVersion / StructureVersion / stamp
        Assert.Equal(stampBefore, GetLocalMutationStamp(prog));
        Assert.Equal(dbMutBefore, (int)dbMutProp.GetValue(instDb)!);
        Assert.Equal(fldMutBefore, (int)fldMutProp.GetValue(existingField)!);
        Assert.Equal(structVerBefore, graph.StructureVersion);
    }

    // ───────────────────────────────────────────────────────────────────────────
    // S46: Instance DB khai báo trong program.DataBlocks chặn cấp phát/đổi số trùng %DBn (BH-02)
    // ───────────────────────────────────────────────────────────────────────────
    [Fact]
    public void S46_InstanceDbInDataBlocks_BlocksAllocationValidationAndRenumber()
    {
        var prog = new PlcProgramModel();
        // Chỉ khai báo Instance DB %DB1 trong program.DataBlocks (không thêm vào Tags/Networks)
        // để kiểm chứng trực tiếp vòng lặp duyệt program.DataBlocks trong CollectUsedDbNumbers.
        var instDb = prog.CreateDataBlock(1, "IEC_Timer_0_DB", PlcDataBlockKind.Instance, isOptimized: true, ownerBlockRef: "TON");
        Assert.Equal(PlcDataBlockKind.Instance, instDb.Kind);

        // 1. TryAllocateNextGlobalDbNumber phải bỏ qua %DB1, cấp %DB2
        Assert.True(PlcDataBlockEditorService.TryAllocateNextGlobalDbNumber(prog, out int allocated));
        Assert.Equal(2, allocated);

        var globalDb = PlcDataBlockEditorService.AddGlobalDataBlock(prog, 2, "MotorData");

        // 2. ValidateDataBlock từ chối tạo mới hoặc đổi Global DB sang %DB1
        var vNew = PlcDataBlockEditorService.ValidateDataBlock(prog, 1, "OtherGlobal");
        Assert.False(vNew.IsValid);
        Assert.Equal("Str.Plc.DbErrNumberDuplicate", vNew.ErrorKey);

        var vEdit = PlcDataBlockEditorService.ValidateDataBlock(prog, 1, globalDb.Name, editingDb: globalDb);
        Assert.False(vEdit.IsValid);
        Assert.Equal("Str.Plc.DbErrNumberDuplicate", vEdit.ErrorKey);

        // 3. RenumberDataBlock từ chối đổi Global DB %DB2 sang %DB1
        Assert.Throws<ArgumentException>(() => PlcDataBlockEditorService.RenumberDataBlock(prog, globalDb, 1));
        Assert.Equal(2, globalDb.Number);
    }

    // ───────────────────────────────────────────────────────────────────────────
    // S40: Parity tĩnh WPF ↔ Avalonia — Tab, Safe Area 4 cạnh, Theme & Localization
    // ───────────────────────────────────────────────────────────────────────────
    [Fact]
    public void S40_CrossPlatformParity_TabSafeAreaThemeAndLocalization()
    {
        string root = FindSolutionRoot();
        XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";

        static HashSet<string> CollectElementNames(string xamlPath, XNamespace xamlNs)
        {
            var doc = XDocument.Parse(File.ReadAllText(xamlPath));
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var el in doc.Descendants())
            {
                string? xName = (string?)el.Attribute(xamlNs + "Name");
                if (!string.IsNullOrWhiteSpace(xName)) names.Add(xName);
                string? plainName = (string?)el.Attribute("Name");
                if (!string.IsNullOrWhiteSpace(plainName)) names.Add(plainName);
            }
            return names;
        }

        // 1. Kiểm tra đủ control x:Name trên WPF & dialog PlcDataBlockDialog
        string wpfXamlPath = Path.Combine(root, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.xaml");
        string wpfDlgXamlPath = Path.Combine(root, "WiringSim", "UI", "Dialogs", "PlcDataBlockDialog.xaml");
        string wpfDlgCsPath = Path.Combine(root, "WiringSim", "UI", "Dialogs", "PlcDataBlockDialog.xaml.cs");
        string wpfCsText = File.ReadAllText(Path.Combine(root, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.xaml.cs"));
        string wpfDbCsText = File.ReadAllText(Path.Combine(root, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.DataBlocks.cs"));

        var wpfNames = CollectElementNames(wpfXamlPath, xNs);
        Assert.Contains("RbTabDataBlocks", wpfNames);
        Assert.Contains("DataBlockTableContainer", wpfNames);
        Assert.True(File.Exists(wpfDlgXamlPath));
        Assert.True(File.Exists(wpfDlgCsPath));
        Assert.Contains("class PlcDataBlockDialog", File.ReadAllText(wpfDlgCsPath));

        // 2. Kiểm tra đủ control x:Name / Name trên Avalonia
        string avAxamlPath = Path.Combine(root, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml");
        string avCsText = File.ReadAllText(Path.Combine(root, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml.cs"));
        string avDbCsText = File.ReadAllText(Path.Combine(root, "WiringSim.Avalonia", "Views", "PlcLadderView.DataBlocks.cs"));

        var avNames = CollectElementNames(avAxamlPath, xNs);
        Assert.Contains("BtnTabDataBlocks", avNames);
        Assert.Contains("TabDataBlocksPanel", avNames);
        Assert.Contains("DbEditorOverlay", avNames);
        Assert.Contains("DbFieldEditorOverlay", avNames);

        // 3. Kiểm tra ApplySafeAreaInsets phủ đủ 4 cạnh (Left, Top, Right, Bottom) cho panel & overlay DB
        int safeIdx = avCsText.IndexOf("private void ApplySafeAreaInsets(", StringComparison.Ordinal);
        Assert.True(safeIdx >= 0, "ApplySafeAreaInsets not found in PlcLadderView.axaml.cs");
        int safeEnd = avCsText.IndexOf("\n    }", safeIdx, StringComparison.Ordinal);
        string safeMethod = avCsText[safeIdx..(safeEnd > safeIdx ? safeEnd : avCsText.Length)];

        foreach (string target in new[] { "TabDataBlocksPanel", "DbEditorOverlay", "DbFieldEditorOverlay" })
        {
            string? line = safeMethod
                .Split('\n')
                .FirstOrDefault(l => l.Contains(target, StringComparison.Ordinal));
            Assert.NotNull(line);
            Assert.Contains("insets.Left", line);
            Assert.Contains("insets.Top", line);
            Assert.Contains("insets.Right", line);
            Assert.Contains("insets.Bottom", line);
        }

        // 4. Kiểm tra tồn tại OnThemeChanged & RefreshDbLiveValuesInPlace trên cả 2 nền tảng
        string wpfCombined = wpfCsText + "\n" + wpfDbCsText;
        string avCombined = avCsText + "\n" + avDbCsText;
        Assert.Contains("OnThemeChanged(", wpfCombined);
        Assert.Contains("RefreshDbLiveValuesInPlace(", wpfCombined);
        Assert.Contains("OnThemeChanged(", avCombined);
        Assert.Contains("RefreshDbLiveValuesInPlace(", avCombined);

        // 5. Kiểm tra khóa Localization Str.Plc.TabDb & Str.Plc.Db* đối xứng vi ↔ en và Avalonia gọi LocalizationManager.Get
        string viPath = Path.Combine(root, "WiringSim.Core", "Resources", "Strings.vi.json");
        string enPath = Path.Combine(root, "WiringSim.Core", "Resources", "Strings.en.json");
        var viMap = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(viPath))!;
        var enMap = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(enPath))!;

        var viKeys = viMap.Keys
            .Where(k => k.StartsWith("Str.Plc.TabDb", StringComparison.Ordinal) || k.StartsWith("Str.Plc.Db", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);
        var enKeys = enMap.Keys
            .Where(k => k.StartsWith("Str.Plc.TabDb", StringComparison.Ordinal) || k.StartsWith("Str.Plc.Db", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal);

        Assert.True(viKeys.Count > 0);
        Assert.True(viKeys.SetEquals(enKeys));
        Assert.Contains("LocalizationManager.Get(\"Str.Plc.TabDb\")", avCombined);
        Assert.Contains("LocalizationManager.Get(\"Str.Plc.Db", avCombined);
    }

    // ───────────────────────────────────────────────────────────────────────────
    // S41: Parity tĩnh WPF ↔ Avalonia — Diagnostics [E-DB-xxx] & Tap-to-Jump (R3)
    // ───────────────────────────────────────────────────────────────────────────
    [Fact]
    public void S41_CrossPlatformParity_DiagnosticsCodeAndTapToJump()
    {
        string root = FindSolutionRoot();

        string wpfTablesText = File.ReadAllText(Path.Combine(root, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.Tables.cs"));
        string wpfDbText = File.ReadAllText(Path.Combine(root, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.DataBlocks.cs"));
        string avCsText = File.ReadAllText(Path.Combine(root, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml.cs"));
        string avDbText = File.ReadAllText(Path.Combine(root, "WiringSim.Avalonia", "Views", "PlcLadderView.DataBlocks.cs"));

        // 1. Cả 2 nền tảng đọc PlcDiagnostic.Code để hiển thị tiền tố [Code]
        Assert.Contains("diag.Code", wpfTablesText);
        Assert.Contains("[{diag.Code}]", wpfTablesText);
        Assert.Contains("d.Code", avCsText);
        Assert.Contains("[{d.Code}]", avCsText);

        // 2. Cả 2 nền tảng gắn click/tap JumpToDiagnostic cho MỌI dòng chẩn đoán
        Assert.Contains("dBtn.Click += (_, _) => JumpToDiagnostic(diag);", wpfTablesText);
        Assert.Contains("diagBtn.Click += (_, _) => JumpToDiagnostic(capturedDiag);", avCsText);

        // 3. Cả 2 nền tảng đều có nhánh E-DB-* (NetworkNumber <= 0) chuyển sang tab Data Blocks
        Assert.Contains("\"E-DB-\"", wpfTablesText);
        Assert.Contains("diag.NetworkNumber <= 0", wpfTablesText);
        Assert.Contains("SelectDataBlockFromDiagnostic(diag)", wpfTablesText);
        Assert.Contains("SelectDataBlockInTab(", wpfDbText);

        Assert.Contains("\"E-DB-\"", avDbText);
        Assert.Contains("diag.NetworkNumber <= 0", avDbText);
        Assert.Contains("SelectDataBlockFromDiagnostic(diag)", avDbText);
        Assert.Contains("SelectDataBlockInTab(", avDbText);
    }

    // ───────────────────────────────────────────────────────────────────────────
    // S42: Parity tĩnh WPF ↔ Avalonia — Core-First Mutations & Suggestions (R4)
    // ───────────────────────────────────────────────────────────────────────────
    [Fact]
    public void S42_CrossPlatformParity_CoreFirstMutationsAndSuggestions()
    {
        string root = FindSolutionRoot();

        string wpfMainText = File.ReadAllText(Path.Combine(root, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.xaml.cs"));
        string wpfDbText = File.ReadAllText(Path.Combine(root, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.DataBlocks.cs"));
        string wpfDlgText = File.ReadAllText(Path.Combine(root, "WiringSim", "UI", "Dialogs", "PlcDataBlockDialog.xaml.cs"));
        string avMainText = File.ReadAllText(Path.Combine(root, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml.cs"));
        string avDbText = File.ReadAllText(Path.Combine(root, "WiringSim.Avalonia", "Views", "PlcLadderView.DataBlocks.cs"));

        // 1. Cả Autocomplete WPF lẫn BuildQuickTagAndConstChips Avalonia đều gọi EnumerateDbMemberSuggestions
        Assert.Contains("PlcDataBlockEditorService.EnumerateDbMemberSuggestions(", wpfMainText);
        Assert.Contains("PlcDataBlockEditorService.EnumerateDbMemberSuggestions(", avMainText);

        // 2. Mọi đột biến DB / Field & kiểm tra trên cả 2 nền tảng đều đi qua PlcDataBlockEditorService
        string wpfAllDb = wpfDbText + "\n" + wpfDlgText;
        string[] requiredServiceCalls =
        [
            "PlcDataBlockEditorService.AddGlobalDataBlock(",
            "PlcDataBlockEditorService.RenameDataBlock(",
            "PlcDataBlockEditorService.RenumberDataBlock(",
            "PlcDataBlockEditorService.SetOptimizedMode(",
            "PlcDataBlockEditorService.DeleteDataBlock(",
            "PlcDataBlockEditorService.AddField(",
            "PlcDataBlockEditorService.RenameField(",
            "PlcDataBlockEditorService.UpdateField(",
            "PlcDataBlockEditorService.DeleteField(",
            "PlcDataBlockEditorService.ComputeNonOptimizedLayout(",
            "PlcDataBlockEditorService.GetReadOnlyInstanceDataBlocks(",
            "PlcDataBlockEditorService.FindAbsoluteOffsetUsages(",
            "PlcDataBlockEditorService.FindDataBlockUsages(",
            "PlcDataBlockEditorService.FindFieldUsages(",
            "PlcDataBlockEditorService.ValidateDataBlock(",
            "PlcDataBlockEditorService.ValidateField("
        ];

        foreach (string call in requiredServiceCalls)
        {
            Assert.Contains(call, wpfAllDb);
            Assert.Contains(call, avDbText);
        }

        // 3. Không có đột biến DataBlocks thô bỏ qua Core service trong các tệp UI DB Editor
        Assert.DoesNotContain(".DataBlocks.Add(", wpfAllDb);
        Assert.DoesNotContain(".DataBlocks.Remove(", wpfAllDb);
        Assert.DoesNotContain(".DataBlocks.Add(", avDbText);
        Assert.DoesNotContain(".DataBlocks.Remove(", avDbText);
    }
}
