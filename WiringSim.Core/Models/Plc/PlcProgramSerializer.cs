using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WiringSim.Models.Plc;

/// <summary>
/// Bộ lưu/nạp JSON thống nhất (Schema v2.0) dùng chung cho cả Windows (WPF) và Mobile/Android (Avalonia).
/// - Khi lưu: tự động chuẩn hóa mọi Network sang LadderNetworkGraph (SchemaVersion = "2.0").
/// - Khi đọc: hỗ trợ đầy đủ cả file Schema v2.0 (enum dạng chuỗi, Graph DAG) lẫn file Schema v1 cũ (enum dạng số, MainBranch/ParallelBlock) và tự động nâng cấp sang Graph v2.0.
/// </summary>
public static class PlcProgramSerializer
{
    public static readonly JsonSerializerOptions IndentedOptions = CreateOptions(writeIndented: true);
    public static readonly JsonSerializerOptions CompactOptions = CreateOptions(writeIndented: false);

    private static JsonSerializerOptions CreateOptions(bool writeIndented)
    {
        var opts = new JsonSerializerOptions
        {
            WriteIndented = writeIndented,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };
        opts.Converters.Add(new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: true));
        return opts;
    }

    /// <summary>
    /// Tuần tự hóa chương trình PLC sang JSON Schema v2.0 dùng chung Windows ↔ Mobile.
    /// </summary>
    /// <param name="program">Chương trình PLC nguồn.</param>
    /// <param name="indented">Định dạng xuống dòng thụt lề cho tệp .json độc lập.</param>
    /// <param name="includeLegacyMainBranch">Giữ lại MainBranch song song với Graph (tùy chọn cho giai đoạn chuyển tiếp UI cũ; mặc định false để xuất JSON v2.0 thuần).</param>
    public static string Serialize(PlcProgramModel program, bool indented = false, bool includeLegacyMainBranch = false)
    {
        ArgumentNullException.ThrowIfNull(program);

        var snapshot = program.Clone();
        LadderGraphMigration.MigrateProgramToGraph(snapshot, overwriteExistingGraphs: false);
        snapshot.SchemaVersion = LadderGraphMigration.CurrentSchemaVersion;

        if (!includeLegacyMainBranch)
        {
            foreach (var net in snapshot.EnumerateAllNetworks())
                net.MainBranch = null!;
        }

        return JsonSerializer.Serialize(snapshot, indented ? IndentedOptions : CompactOptions);
    }

    /// <summary>
    /// Giải tuần tự hóa JSON chương trình PLC (hỗ trợ cả Schema v2.0 lẫn Schema v1 cũ), tự động nâng cấp sang Graph v2.0.
    /// </summary>
    public static PlcProgramModel Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new InvalidDataException("Empty PLC program JSON.");

        var parsed = JsonSerializer.Deserialize<PlcProgramModel>(json, IndentedOptions)
                     ?? throw new InvalidDataException("Invalid PLC program JSON.");

        foreach (var net in parsed.EnumerateAllNetworks())
        {
            net.MainBranch ??= new LadderBranch();
            if (net.Graph is not null)
            {
                foreach (var node in net.Graph.Nodes)
                {
                    if (node.Pins is null)
                    {
                        node.Pins = new Dictionary<string, PlcPinBinding>(StringComparer.OrdinalIgnoreCase);
                    }
                    else if (!ReferenceEquals(node.Pins.Comparer, StringComparer.OrdinalIgnoreCase))
                    {
                        var normalized = new Dictionary<string, PlcPinBinding>(StringComparer.OrdinalIgnoreCase);
                        foreach (var kv in node.Pins)
                            normalized[kv.Key] = kv.Value;
                        node.Pins = normalized;
                    }
                }
            }
        }

        LadderGraphMigration.MigrateProgramToGraph(parsed, overwriteExistingGraphs: false);
        return parsed;
    }

    public static void SaveToFile(string filePath, PlcProgramModel program, bool includeLegacyMainBranch = false)
    {
        string json = Serialize(program, indented: true, includeLegacyMainBranch: includeLegacyMainBranch);
        File.WriteAllText(filePath, json);
    }

    public static PlcProgramModel LoadFromFile(string filePath)
    {
        string json = File.ReadAllText(filePath);
        return Deserialize(json);
    }
}
