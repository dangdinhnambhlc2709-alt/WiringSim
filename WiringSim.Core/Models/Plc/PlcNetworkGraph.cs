using System.Text.Json.Serialization;
using WiringSim.Models.Enums;

namespace WiringSim.Models.Plc;

/// <summary>
/// Giá trị / toán hạng gán trực tiếp trên một chân (Pin) của phần tử Ladder:
/// - Với chân ValueParameter: hằng số trực tiếp (T#3s, 5, 16#FF, 10.5) HOẶC địa chỉ Tag (%MW2, %MD12, %DB1.ET, "SPEED").
/// - Với chân BooleanFlow phụ (R, LD, S1, R1, CD...): có thể gán trực tiếp 1 bit Tag khi không nối dây tiếp điểm.
/// </summary>
public sealed class PlcPinBinding
{
    public string Expression { get; set; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string SymbolName { get; set; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Negated { get; set; }

    public PlcPinBinding() { }

    public PlcPinBinding(string expression, string symbolName = "", bool negated = false)
    {
        Expression = expression ?? string.Empty;
        SymbolName = symbolName ?? string.Empty;
        Negated = negated;
    }

    public PlcPinBinding Clone() => new()
    {
        Expression = Expression,
        SymbolName = SymbolName,
        Negated = Negated
    };
}

/// <summary>
/// Một nút (AST / Graph Node) trong đồ thị có hướng của Network chuẩn Siemens TIA Portal.
/// </summary>
public sealed class LadderGraphNode
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public LadderElementKind Kind { get; set; } = LadderElementKind.ContactNO;

    /// <summary>Toán hạng đỉnh khối: %I0.0 (Contact), %Q0.0 (Coil), %M2.0 (RS/SR), %DB1 (Timer/Counter/Trig/PID/Modbus) hoặc Label.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string Operand { get; set; } = string.Empty;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string SymbolName { get; set; } = string.Empty;

    /// <summary>Kiểu dữ liệu chọn cho khối (Int, DInt, Real, Time, Word, DWord...).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string DataType { get; set; } = string.Empty;

    /// <summary>Danh sách chân chuẩn hóa theo tên chân TIA Portal (PT, ET, PV, CV, IN1, IN2, IN3, IN, OUT, OUT1, OUT2, R, S1, R1, CD, LD...).</summary>
    [JsonObjectCreationHandling(JsonObjectCreationHandling.Populate)]
    public Dictionary<string, PlcPinBinding> Pins { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Biểu thức riêng cho khối CALCULATE (VD: "IN1 * IN2 + IN3").</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string Expression { get; set; } = string.Empty;

    /// <summary>Gợi ý tọa độ hàng/cột giúp cả Windows và Mobile bố trí đồng nhất.</summary>
    public int LayoutRow { get; set; }
    public int LayoutColumn { get; set; }

    [JsonIgnore]
    public bool IsOutputOrAction => PlcInstructionCatalog.IsOutputOrAction(Kind);

    [JsonIgnore]
    public bool IsTimer => Kind is
        LadderElementKind.TimerTP or LadderElementKind.TimerTON or LadderElementKind.TimerTOF or LadderElementKind.TimerTONR;

    [JsonIgnore]
    public bool IsCounter => Kind is
        LadderElementKind.CounterCTU or LadderElementKind.CounterCTD or LadderElementKind.CounterCTUD;

    [JsonIgnore]
    public bool RequiresInstanceDb => PlcPinSchema.RequiresInstanceDb(Kind);

    public string GetPinExpression(string pinName)
    {
        if (Pins.TryGetValue(pinName, out var b) && b is not null)
            return b.Expression ?? string.Empty;
        return string.Empty;
    }

    public PlcPinBinding? GetPinBinding(string pinName) =>
        Pins.TryGetValue(pinName, out var b) ? b : null;

    public void SetPin(string pinName, string expression, string symbolName = "", bool negated = false)
    {
        if (string.IsNullOrWhiteSpace(expression) && !negated)
        {
            Pins.Remove(pinName);
            return;
        }
        Pins[pinName] = new PlcPinBinding(expression.Trim(), symbolName, negated);
    }

    public IEnumerable<KeyValuePair<string, PlcPinBinding>> GetOrderedExtraPins(string prefix, int startIndex)
    {
        var list = new List<(int Index, KeyValuePair<string, PlcPinBinding> Pair)>();
        foreach (var kv in Pins)
        {
            if (kv.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(kv.Key[prefix.Length..], out int idx) &&
                idx >= startIndex)
            {
                list.Add((idx, kv));
            }
        }
        list.Sort((a, b) => a.Index.CompareTo(b.Index));
        foreach (var item in list)
            yield return item.Pair;
    }

    public LadderGraphNode Clone(bool regenerateIds = false)
    {
        var copy = new LadderGraphNode
        {
            Id = regenerateIds ? Guid.NewGuid().ToString("N")[..8] : Id,
            Kind = Kind,
            Operand = Operand,
            SymbolName = SymbolName,
            DataType = DataType,
            Expression = Expression,
            LayoutRow = LayoutRow,
            LayoutColumn = LayoutColumn
        };
        foreach (var kv in Pins)
            copy.Pins[kv.Key] = kv.Value.Clone();
        return copy;
    }
}

/// <summary>
/// Cạnh có hướng nối dòng tín hiệu Boolean giữa 2 chân (Pin) trong đồ thị Network:
/// - Hỗ trợ rẽ nhánh song song (1 chân ra nối nhiều cạnh đi) và gộp nhánh OR (nhiều cạnh vào cùng 1 chân vào).
/// </summary>
public sealed class LadderConnection
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string FromNodeId { get; set; } = LadderNetworkGraph.PowerRailNodeId;
    public string FromPin { get; set; } = PlcPinNames.Out;
    public string ToNodeId { get; set; } = string.Empty;
    public string ToPin { get; set; } = PlcPinNames.In;

    public LadderConnection() { }

    public LadderConnection(string fromNodeId, string fromPin, string toNodeId, string toPin, string? id = null)
    {
        if (!string.IsNullOrWhiteSpace(id)) Id = id;
        FromNodeId = fromNodeId;
        FromPin = fromPin;
        ToNodeId = toNodeId;
        ToPin = toPin;
    }

    public LadderConnection Clone(bool regenerateIds = false) => new()
    {
        Id = regenerateIds ? Guid.NewGuid().ToString("N")[..8] : Id,
        FromNodeId = FromNodeId,
        FromPin = FromPin,
        ToNodeId = ToNodeId,
        ToPin = ToPin
    };
}

/// <summary>
/// Đồ thị có hướng (DAG) biểu diễn trọn vẹn một Network Ladder theo chuẩn Siemens TIA Portal:
/// PowerRail ("RAIL".OUT) → các phần tử nối tiếp → các nhánh rẽ song song ở bất kỳ vị trí nào (trước tiếp điểm, trước chân khối hàm, hoặc sau ngõ ra Q/QU/QD/ENO).
/// </summary>
public sealed class LadderNetworkGraph
{
    public const string PowerRailNodeId = "RAIL";

    public List<LadderGraphNode> Nodes { get; set; } = new();
    public List<LadderConnection> Connections { get; set; } = new();

    /// <summary>
    /// Phiên bản cấu trúc đồ thị (tăng mỗi khi thêm/xóa/nối/ngắt/sắp xếp nút hoặc dây),
    /// dùng làm khóa cache cho LadderNetworkLayout mà không serialize ra JSON.
    /// </summary>
    [JsonIgnore]
    public int StructureVersion { get; private set; }

    public void IncrementStructureVersion() => StructureVersion++;

    [JsonIgnore]
    public bool IsEmpty => Nodes.Count == 0;

    public LadderGraphNode? FindNode(string? nodeId)
    {
        if (string.IsNullOrWhiteSpace(nodeId)) return null;
        return Nodes.FirstOrDefault(n => n.Id.Equals(nodeId, StringComparison.OrdinalIgnoreCase));
    }

    public IEnumerable<LadderConnection> GetIncomingConnections(string nodeId, string? toPin = null) =>
        Connections.Where(c =>
            c.ToNodeId.Equals(nodeId, StringComparison.OrdinalIgnoreCase) &&
            (toPin is null || c.ToPin.Equals(toPin, StringComparison.OrdinalIgnoreCase)));

    public IEnumerable<LadderConnection> GetOutgoingConnections(string nodeId, string? fromPin = null) =>
        Connections.Where(c =>
            c.FromNodeId.Equals(nodeId, StringComparison.OrdinalIgnoreCase) &&
            (fromPin is null || c.FromPin.Equals(fromPin, StringComparison.OrdinalIgnoreCase)));

    public bool HasConnection(string fromNodeId, string fromPin, string toNodeId, string toPin) =>
        Connections.Any(c =>
            c.FromNodeId.Equals(fromNodeId, StringComparison.OrdinalIgnoreCase) &&
            c.FromPin.Equals(fromPin, StringComparison.OrdinalIgnoreCase) &&
            c.ToNodeId.Equals(toNodeId, StringComparison.OrdinalIgnoreCase) &&
            c.ToPin.Equals(toPin, StringComparison.OrdinalIgnoreCase));

    public LadderConnection AddConnection(string fromNodeId, string fromPin, string toNodeId, string toPin)
    {
        var existing = Connections.FirstOrDefault(c =>
            c.FromNodeId.Equals(fromNodeId, StringComparison.OrdinalIgnoreCase) &&
            c.FromPin.Equals(fromPin, StringComparison.OrdinalIgnoreCase) &&
            c.ToNodeId.Equals(toNodeId, StringComparison.OrdinalIgnoreCase) &&
            c.ToPin.Equals(toPin, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) return existing;

        var conn = new LadderConnection(fromNodeId, fromPin, toNodeId, toPin);
        Connections.Add(conn);
        StructureVersion++;
        return conn;
    }

    /// <summary>
    /// Sắp xếp topo các nút theo thứ tự thực thi xác định (Kahn's Algorithm, phá hòa bằng LayoutColumn → LayoutRow → thứ tự gốc).
    /// Trả về false nếu phát hiện nút có Id rỗng, trùng Id, hoặc đồ thị chứa chu trình (cycle).
    /// Khi có chu trình, cycleNodeIds chỉ chứa đúng các nút thực sự thuộc thành phần liên thông mạnh (SCC) tạo chu trình.
    /// </summary>
    public bool TryTopologicalSort(out List<LadderGraphNode> sorted, out List<string> cycleNodeIds)
    {
        sorted = new List<LadderGraphNode>(Nodes.Count);
        cycleNodeIds = new List<string>();
        if (Nodes.Count == 0) return true;

        var nodeById = new Dictionary<string, LadderGraphNode>(StringComparer.OrdinalIgnoreCase);
        var originalOrder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var inDegree = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var adj = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        bool hasInvalidOrDuplicateId = false;
        for (int i = 0; i < Nodes.Count; i++)
        {
            var n = Nodes[i];
            if (string.IsNullOrWhiteSpace(n.Id))
            {
                hasInvalidOrDuplicateId = true;
                cycleNodeIds.Add($"<empty:{i}>");
                continue;
            }
            if (!nodeById.TryAdd(n.Id, n))
            {
                hasInvalidOrDuplicateId = true;
                if (!cycleNodeIds.Contains(n.Id, StringComparer.OrdinalIgnoreCase))
                    cycleNodeIds.Add(n.Id);
                continue;
            }

            originalOrder[n.Id] = i;
            inDegree[n.Id] = 0;
            adj[n.Id] = new List<string>();
        }

        if (hasInvalidOrDuplicateId)
            return false;

        // Loại cạnh trùng giữa cùng cặp nút để tính inDegree chính xác
        var edgeSet = new HashSet<(string Src, string Dst)>();
        foreach (var c in Connections)
        {
            if (c.FromNodeId.Equals(PowerRailNodeId, StringComparison.OrdinalIgnoreCase)) continue;
            if (!nodeById.ContainsKey(c.FromNodeId) || !nodeById.ContainsKey(c.ToNodeId)) continue;
            if (c.FromNodeId.Equals(c.ToNodeId, StringComparison.OrdinalIgnoreCase))
            {
                cycleNodeIds.Add(nodeById[c.FromNodeId].Id);
                return false;
            }
            string srcKey = nodeById[c.FromNodeId].Id;
            string dstKey = nodeById[c.ToNodeId].Id;
            if (edgeSet.Add((srcKey, dstKey)))
            {
                adj[srcKey].Add(dstKey);
                inDegree[dstKey]++;
            }
        }

        int CompareNodes(string idA, string idB)
        {
            var a = nodeById[idA];
            var b = nodeById[idB];
            int cmp = a.LayoutColumn.CompareTo(b.LayoutColumn);
            if (cmp != 0) return cmp;
            cmp = a.LayoutRow.CompareTo(b.LayoutRow);
            if (cmp != 0) return cmp;
            return originalOrder[idA].CompareTo(originalOrder[idB]);
        }

        var ready = new List<string>();
        foreach (var kv in inDegree)
        {
            if (kv.Value == 0) ready.Add(kv.Key);
        }
        ready.Sort(CompareNodes);

        while (ready.Count > 0)
        {
            string curId = ready[0];
            ready.RemoveAt(0);
            sorted.Add(nodeById[curId]);

            foreach (string nextId in adj[curId])
            {
                inDegree[nextId]--;
                if (inDegree[nextId] == 0)
                {
                    ready.Add(nextId);
                    ready.Sort(CompareNodes);
                }
            }
        }

        if (sorted.Count != nodeById.Count)
        {
            // Dùng Tarjan SCC trên tập nút còn lại để chỉ trả về đúng các nút nằm trong chu trình (loại nút phụ thuộc phía sau)
            var remaining = new HashSet<string>(
                inDegree.Where(kv => kv.Value > 0).Select(kv => kv.Key),
                StringComparer.OrdinalIgnoreCase);

            var collectedCycleIds = cycleNodeIds;
            var indexMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var lowLink = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var onStack = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var stack = new Stack<string>();
            int nextIndex = 0;

            void StrongConnect(string v)
            {
                indexMap[v] = nextIndex;
                lowLink[v] = nextIndex;
                nextIndex++;
                stack.Push(v);
                onStack.Add(v);

                foreach (string w in adj[v])
                {
                    if (!remaining.Contains(w)) continue;
                    if (!indexMap.ContainsKey(w))
                    {
                        StrongConnect(w);
                        lowLink[v] = Math.Min(lowLink[v], lowLink[w]);
                    }
                    else if (onStack.Contains(w))
                    {
                        lowLink[v] = Math.Min(lowLink[v], indexMap[w]);
                    }
                }

                if (lowLink[v] == indexMap[v])
                {
                    var scc = new List<string>();
                    while (true)
                    {
                        string w = stack.Pop();
                        onStack.Remove(w);
                        scc.Add(w);
                        if (w.Equals(v, StringComparison.OrdinalIgnoreCase)) break;
                    }

                    if (scc.Count > 1)
                    {
                        collectedCycleIds.AddRange(scc);
                    }
                }
            }

            foreach (string id in remaining)
            {
                if (!indexMap.ContainsKey(id))
                    StrongConnect(id);
            }

            return false;
        }

        return true;
    }

    public LadderNetworkGraph Clone(bool regenerateIds = false)
    {
        var copy = new LadderNetworkGraph();
        var idMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var n in Nodes)
        {
            var nc = n.Clone(regenerateIds);
            idMap[n.Id] = nc.Id;
            copy.Nodes.Add(nc);
        }

        foreach (var c in Connections)
        {
            var cc = c.Clone(regenerateIds);
            if (regenerateIds)
            {
                if (!cc.FromNodeId.Equals(PowerRailNodeId, StringComparison.OrdinalIgnoreCase) &&
                    idMap.TryGetValue(cc.FromNodeId, out var newFrom))
                    cc.FromNodeId = newFrom;
                if (idMap.TryGetValue(cc.ToNodeId, out var newTo))
                    cc.ToNodeId = newTo;
            }
            copy.Connections.Add(cc);
        }

        return copy;
    }
}
