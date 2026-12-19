using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Components.Loads;
using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using WiringSim.Models.Schematic;
using WiringSim.Models.Serialization;
using Xunit;

namespace WiringSim.Tests;

/// <summary>
/// Bộ kiểm thử ổn định hóa giao diện &amp; hiệu năng cho FEAT-004 (S50..S58).
/// Theo DEV-14: kiểm thử logic &amp; parity tĩnh headless trên net8.0.
/// </summary>
public sealed class UiStabilizationTests
{
    [Fact]
    public void S50_UndoDedup_SavedAtExcluded_AndNoSpuriousUndo()
    {
        // (a) Kiểm chứng CircuitSerializer(includeTimestamp: false) dùng DateTime.UnixEpoch
        //     và CircuitHistoryManager.Reset/RecordSnapshot khử trùng 100%, không sinh undo giả.
        var plc = new PlcControllerComponent { X = 120, Y = 120 };
        var lamp = new PilotLightComponent { X = 560, Y = 160 };
        var wire = new WireModel(plc.DqTerminals[0], lamp.X1, WireColorPreset.Red_L1_DCPlus);
        var sym = new SchematicSymbol(SchematicSymbolType.Fuse, "FU1", 40, 60) { X = 140, Y = 200 };

        string epochJson1 = CircuitSerializer.SerializeToJsonString(
            [plc, lamp], [wire], title: "FEAT004_S50", indented: false, [sym], [], includeTimestamp: false);
        string epochJson2 = CircuitSerializer.SerializeToJsonString(
            [plc, lamp], [wire], title: "FEAT004_S50", indented: false, [sym], [], includeTimestamp: false);

        Assert.Equal(epochJson1, epochJson2);
        var epochDto = JsonSerializer.Deserialize<CircuitDocumentDto>(epochJson1);
        Assert.NotNull(epochDto);
        Assert.Equal(DateTime.UnixEpoch, epochDto!.SavedAt);

        var history = new CircuitHistoryManager();
        history.Reset([plc, lamp], [wire], [sym], []);

        int stateChangedCount = 0;
        history.StateChanged += () => stateChangedCount++;

        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);

        for (int i = 0; i < 4; i++)
        {
            bool recorded = history.RecordSnapshot([plc, lamp], [wire], [sym], []);
            Assert.False(recorded);
        }

        Assert.False(history.CanUndo);
        Assert.False(history.CanRedo);
        Assert.Equal(0, stateChangedCount);

        // Thay đổi thật -> RecordSnapshot trả true; gọi lại ngay với cùng trạng thái -> trả false
        plc.DraftProgram.SystemMemoryByte = 15;
        plc.DraftProgram.EnsureTagExists("%M15.0", "SYS_FIRST_SCAN", "Bool");
        Assert.True(history.RecordSnapshot([plc, lamp], [wire], [sym], []));
        Assert.True(history.CanUndo);
        Assert.Equal(1, stateChangedCount);

        Assert.False(history.RecordSnapshot([plc, lamp], [wire], [sym], []));
        Assert.Equal(1, stateChangedCount);

        // (b) SerializeToJsonString(..., includeTimestamp: true) giữ timestamp thực;
        //     Deserialize đọc lại chuẩn cả JSON epoch lẫn JSON có SavedAt thực (tương thích ngược).
        DateTime beforeSave = DateTime.Now.AddSeconds(-5);
        string fileJson = CircuitSerializer.SerializeToJsonString(
            [plc, lamp], [wire], title: "FEAT004_Save", indented: true, [sym], [], includeTimestamp: true);
        DateTime afterSave = DateTime.Now.AddSeconds(5);

        var fileDto = JsonSerializer.Deserialize<CircuitDocumentDto>(fileJson);
        Assert.NotNull(fileDto);
        Assert.NotEqual(DateTime.UnixEpoch, fileDto!.SavedAt);
        Assert.InRange(fileDto.SavedAt, beforeSave, afterSave);

        // Round-trip JSON có SavedAt = UnixEpoch
        var fromEpoch = CircuitSerializer.DeserializeFullFromJsonString(epochJson1);
        Assert.Equal("FEAT004_S50", fromEpoch.Title);
        Assert.Equal(2, fromEpoch.Components.Count);
        Assert.Single(fromEpoch.Wires);
        Assert.Single(fromEpoch.SchematicSymbols);

        // Round-trip JSON có SavedAt hiện hành
        var fromReal = CircuitSerializer.DeserializeFullFromJsonString(fileJson);
        Assert.Equal("FEAT004_Save", fromReal.Title);
        Assert.Equal(2, fromReal.Components.Count);
        Assert.Single(fromReal.Wires);
        Assert.Single(fromReal.SchematicSymbols);
        var restoredPlc = Assert.Single(fromReal.Components.OfType<PlcControllerComponent>());
        Assert.Equal(15, restoredPlc.DraftProgram.SystemMemoryByte);

        // Tương thích ngược với JSON file cũ mang SavedAt thực cố định trong quá khứ
        var legacyNode = JsonNode.Parse(fileJson)!.AsObject();
        legacyNode["SavedAt"] = "2025-06-15T09:30:00";
        string legacyTimestampJson = legacyNode.ToJsonString();
        var legacyDto = JsonSerializer.Deserialize<CircuitDocumentDto>(legacyTimestampJson);
        Assert.NotNull(legacyDto);
        Assert.Equal(new DateTime(2025, 6, 15, 9, 30, 0), legacyDto!.SavedAt);
        var fromLegacy = CircuitSerializer.DeserializeFromJsonString(legacyTimestampJson);
        Assert.Equal("FEAT004_Save", fromLegacy.Title);
        Assert.Equal(2, fromLegacy.Components.Count);
        Assert.Single(fromLegacy.Wires);

        // (c) Kiểm tĩnh mã nguồn Tables.cs & Advanced.cs:
        //     mọi PushUndoSnapshot() trong 4 hàm F1/F2 đều có chốt diff bảo vệ ngay trước đó.
        string root = FindSolutionRoot();
        string tablesPath = Path.Combine(root, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.Tables.cs");
        string advancedPath = Path.Combine(root, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.Advanced.cs");

        string tablesStripped = StripCommentsAndStrings(File.ReadAllText(tablesPath));
        string advancedStripped = StripCommentsAndStrings(File.ReadAllText(advancedPath));

        string applyMemBody = ExtractMethodBody(tablesStripped, "private void ApplyMemConfigFromPopup()");
        string buildTagBody = ExtractMethodBody(tablesStripped, "private Border BuildTagDataRow(");
        string buildWatchBody = ExtractMethodBody(tablesStripped, "private Border BuildWatchDataRow(");
        string buildForceBody = ExtractMethodBody(advancedStripped, "private Border BuildForceDataRow(");
        string stopModeBody = ExtractMethodBody(advancedStripped, "private void OnStopOutputModeChanged(");

        // F1: ApplyMemConfigFromPopup kiểm diff đủ 6 trường trước PushUndoSnapshot() và không gọi UpdateMemConfigPreviews() trước chốt !changed
        int memPushIdx = applyMemBody.IndexOf("PushUndoSnapshot()", StringComparison.Ordinal);
        Assert.True(memPushIdx > 0, "ApplyMemConfigFromPopup must call PushUndoSnapshot()");
        string beforeMemPush = applyMemBody[..memPushIdx];
        Assert.Contains("EnableSystemMemory", beforeMemPush);
        Assert.Contains("SystemMemoryByte", beforeMemPush);
        Assert.Contains("EnableClockMemory", beforeMemPush);
        Assert.Contains("ClockMemoryByte", beforeMemPush);
        Assert.Contains("MaxCycleTimeMs", beforeMemPush);
        Assert.Contains("StopOutputMode", beforeMemPush);
        Assert.Contains("if (!changed)", beforeMemPush);
        Assert.DoesNotContain("UpdateMemConfigPreviews()", beforeMemPush);
        Assert.Contains("UpdateMemConfigPreviews()", applyMemBody[memPushIdx..]);

        // OnStopOutputModeChanged ủy quyền trực tiếp cho ApplyMemConfigFromPopup sau guard _updatingMemConfigUi
        Assert.Contains("_updatingMemConfigUi", stopModeBody);
        Assert.Contains("ApplyMemConfigFromPopup()", stopModeBody);
        Assert.DoesNotContain("PushUndoSnapshot()", stopModeBody);

        // F2: Mọi điểm gọi PushUndoSnapshot() trong cả 4 hàm đều có chốt diff cục bộ bảo vệ
        AssertEveryPushUndoHasDiffGuard("ApplyMemConfigFromPopup", applyMemBody);
        AssertEveryPushUndoHasDiffGuard("BuildTagDataRow", buildTagBody);
        AssertEveryPushUndoHasDiffGuard("BuildWatchDataRow", buildWatchBody);
        AssertEveryPushUndoHasDiffGuard("BuildForceDataRow", buildForceBody);

        // Xác nhận tbAddr trong BuildTagDataRow đã gộp đường commit (không lặp khối diff NormalizeAddress ở onEnter)
        int addrNormalizeCalls = CountOccurrences(buildTagBody, "PlcProgramModel.NormalizeAddress(");
        Assert.Equal(2, addrNormalizeCalls); // 1 lần kiểm isDb đầu hàm + 1 lần trong CommitTagAddress

        // Xác nhận BuildWatchDataRow không gọi PushUndoSnapshot cho IsSelectedForModify / ModifyValue
        Assert.Equal(2, CountOccurrences(buildWatchBody, "PushUndoSnapshot()"));
        Assert.Equal(4, CountOccurrences(buildForceBody, "PushUndoSnapshot()"));
    }

    private static void AssertEveryPushUndoHasDiffGuard(string methodName, string methodBody)
    {
        const string token = "PushUndoSnapshot()";
        int searchFrom = 0;
        int count = 0;

        while (true)
        {
            int idx = methodBody.IndexOf(token, searchFrom, StringComparison.Ordinal);
            if (idx < 0) break;
            count++;

            // Cắt ngữ cảnh cục bộ ngay trước PushUndoSnapshot() (lùi tối đa về ranh giới lambda/callback trước đó)
            int windowStart = Math.Max(0, idx - 600);
            int lambdaBoundary = methodBody.LastIndexOf("=>", idx, idx - windowStart, StringComparison.Ordinal);
            int sliceStart = lambdaBoundary >= 0 ? lambdaBoundary : windowStart;
            string preceding = methodBody[sliceStart..idx];

            bool hasIf = preceding.Contains("if (", StringComparison.Ordinal) ||
                         preceding.Contains("if(", StringComparison.Ordinal);
            bool hasDiffOp = preceding.Contains("!=", StringComparison.Ordinal) ||
                             preceding.Contains("==", StringComparison.Ordinal) ||
                             preceding.Contains(".Equals(", StringComparison.Ordinal) ||
                             preceding.Contains("string.Equals(", StringComparison.Ordinal) ||
                             preceding.Contains("!changed", StringComparison.Ordinal);

            Assert.True(
                hasIf && hasDiffOp,
                $"{methodName}: PushUndoSnapshot() #{count} is missing a local diff guard before it.");

            // Nếu dùng nhánh early-return (==, string.Equals không phủ định, !changed) thì phải có return trước PushUndoSnapshot()
            bool isNegatedIfBlock = preceding.Contains("!=", StringComparison.Ordinal) ||
                                    preceding.Contains("!.Equals(", StringComparison.Ordinal) ||
                                    preceding.Contains("!chosen.Equals(", StringComparison.Ordinal) ||
                                    preceding.Contains("!string.Equals(", StringComparison.Ordinal);
            if (!isNegatedIfBlock)
            {
                Assert.True(
                    preceding.Contains("return;", StringComparison.Ordinal),
                    $"{methodName}: PushUndoSnapshot() #{count} uses equality/!changed guard without early return.");
            }

            searchFrom = idx + token.Length;
        }

        Assert.True(count > 0, $"{methodName}: expected at least one PushUndoSnapshot() call.");
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        int idx = 0;
        while ((idx = text.IndexOf(value, idx, StringComparison.Ordinal)) >= 0)
        {
            count++;
            idx += value.Length;
        }
        return count;
    }

    private static string FindSolutionRoot()
    {
        string? startDir = AppContext.BaseDirectory;
        if (string.IsNullOrWhiteSpace(startDir))
            startDir = Path.GetDirectoryName(typeof(UiStabilizationTests).Assembly.Location);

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

            if (c == '/' && i + 1 < src.Length && src[i + 1] == '/')
            {
                i += 2;
                while (i < src.Length && src[i] != '\n')
                    i++;
                sb.Append(' ');
                continue;
            }

            if (c == '/' && i + 1 < src.Length && src[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < src.Length && !(src[i] == '*' && src[i + 1] == '/'))
                    i++;
                i = Math.Min(src.Length, i + 2);
                sb.Append(' ');
                continue;
            }

            if (((c == '$' && i + 2 < src.Length && src[i + 1] == '@' && src[i + 2] == '"') ||
                 (c == '@' && i + 2 < src.Length && src[i + 1] == '$' && src[i + 2] == '"')))
            {
                i += 3;
                sb.Append(' ');
                SkipInterpolatedString(src, ref i, sb, isVerbatim: true);
                continue;
            }

            if (c == '$' && i + 1 < src.Length && src[i + 1] == '"')
            {
                i += 2;
                sb.Append(' ');
                SkipInterpolatedString(src, ref i, sb, isVerbatim: false);
                continue;
            }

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
