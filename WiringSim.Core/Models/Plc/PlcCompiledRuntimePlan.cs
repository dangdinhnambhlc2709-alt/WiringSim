using WiringSim.Models.Enums;

namespace WiringSim.Models.Plc;

/// <summary>
/// Kế hoạch thực thi đồ thị PLC đã biên dịch sẵn (CompiledNetwork / CompiledBlockPlan) cho vòng quét Zero-GC:
/// - Sắp xếp Topo một lần, ánh xạ mọi chân Pin sang chỉ số mảng nguyên (slot) trên mảng phẳng bool[].
/// - Lưu sẵn danh sách slot nguồn đầu vào, khóa chuỗi Overlay và bản sao LegacyProxy đồng bộ theo hash (0-alloc khi không đổi).
/// - Tự động phát hiện thay đổi cấu trúc đồ thị (thêm/xóa/đổi dây hoặc nút) và thay đổi toán hạng/chân để tái biên dịch tức thì.
/// </summary>
internal static class PlcDbKeyTable
{
    public const int PrebuiltCount = 100;
    private static readonly string[] _dbKeys = BuildKeys(string.Empty);
    private static readonly string[] _dbQKeys = BuildKeys(".Q");

    private static string[] BuildKeys(string suffix)
    {
        var arr = new string[PrebuiltCount];
        for (int i = 0; i < PrebuiltCount; i++)
            arr[i] = $"%DB{i}{suffix}";
        return arr;
    }

    public static string GetDbKey(int dbNumber) =>
        (uint)dbNumber < PrebuiltCount ? _dbKeys[dbNumber] : $"%DB{dbNumber}";

    public static string GetDbQKey(int dbNumber) =>
        (uint)dbNumber < PrebuiltCount ? _dbQKeys[dbNumber] : $"%DB{dbNumber}.Q";
}

internal sealed class CompiledBoolInputPin
{
    public required string PinName { get; init; }
    public required int PinSlot { get; init; }
    public required string PinKey { get; init; }
    public required int[] SourceSlots { get; init; }
    public required string[] ConnectionIds { get; init; }
}

internal sealed class CompiledNode
{
    public required LadderGraphNode Node { get; init; }
    public required LadderElementKind Kind { get; init; }
    public required string NodeId { get; init; }
    public required CompiledBoolInputPin[] BoolInputs { get; init; }

    public int IdxPrimary { get; init; } = -1;
    public int IdxIn { get; init; } = -1;
    public int IdxR { get; init; } = -1;
    public int IdxS { get; init; } = -1;
    public int IdxS1 { get; init; } = -1;
    public int IdxR1 { get; init; } = -1;
    public int IdxCu { get; init; } = -1;
    public int IdxCd { get; init; } = -1;
    public int IdxLd { get; init; } = -1;
    public int IdxEn { get; init; } = -1;
    public int IdxG { get; init; } = -1;
    public int IdxEnable { get; init; } = -1;

    public int OutSlotPrimary { get; init; } = -1;
    public int OutSlotSecondary { get; init; } = -1;
    public string OutPinKeyPrimary { get; init; } = string.Empty;
    public string OutPinKeySecondary { get; init; } = string.Empty;

    public required LadderNode LegacyProxy { get; set; }
    private int _lastContentHash;

    public void InitializeContentHash() => _lastContentHash = ComputeNodeContentHash(Node);

    /// <summary>
    /// Kiểm tra nhanh (0-alloc) xem Operand / DataType / Expression / Pins của nút có bị sửa trực tiếp hay không;
    /// nếu có thì đồng bộ lại LegacyProxy ngay lập tức.
    /// </summary>
    public void EnsureLegacyProxySynced()
    {
        int h = ComputeNodeContentHash(Node);
        if (h == _lastContentHash) return;
        _lastContentHash = h;
        LegacyProxy = LadderGraphMigration.ConvertGraphNodeToLegacyNode(Node);
    }

    private static int ComputeNodeContentHash(LadderGraphNode node)
    {
        var hc = new HashCode();
        hc.Add(node.Operand, StringComparer.Ordinal);
        hc.Add(node.SymbolName, StringComparer.Ordinal);
        hc.Add(node.DataType, StringComparer.Ordinal);
        hc.Add(node.Expression, StringComparer.Ordinal);
        hc.Add(node.Pins.Count);
        foreach (var kv in node.Pins)
        {
            hc.Add(kv.Key, StringComparer.OrdinalIgnoreCase);
            hc.Add(kv.Value.Expression, StringComparer.Ordinal);
            hc.Add(kv.Value.Negated);
        }
        return hc.ToHashCode();
    }
}

internal readonly struct ConnectionSnapshot
{
    public readonly LadderConnection Ref;
    public readonly string Id;
    public readonly string FromNodeId;
    public readonly string FromPin;
    public readonly string ToNodeId;
    public readonly string ToPin;

    public ConnectionSnapshot(LadderConnection c)
    {
        Ref = c;
        Id = c.Id;
        FromNodeId = c.FromNodeId;
        FromPin = c.FromPin;
        ToNodeId = c.ToNodeId;
        ToPin = c.ToPin;
    }

    public bool Matches(LadderConnection c) =>
        ReferenceEquals(Ref, c) &&
        string.Equals(Id, c.Id, StringComparison.Ordinal) &&
        string.Equals(FromNodeId, c.FromNodeId, StringComparison.Ordinal) &&
        string.Equals(FromPin, c.FromPin, StringComparison.Ordinal) &&
        string.Equals(ToNodeId, c.ToNodeId, StringComparison.Ordinal) &&
        string.Equals(ToPin, c.ToPin, StringComparison.Ordinal);
}

internal sealed class CompiledNetwork
{
    public const int RailOutSlot = 0;
    public const string RailOutPinKey = "RAIL:OUT";

    public required LadderNetwork SourceNetwork { get; init; }
    public required LadderNetworkGraph EffectiveGraph { get; init; }
    public required bool UsedLegacyMainBranch { get; init; }
    public required int CapturedLegacyHash { get; init; }
    public required bool IsEmpty { get; init; }
    public required bool HasCycle { get; init; }
    public required CompiledNode[] SortedNodes { get; init; }
    public required bool[] PinSignals { get; init; }

    private readonly LadderGraphNode[] _capturedNodes;
    private readonly LadderElementKind[] _capturedKinds;
    private readonly string[] _capturedIds;
    private readonly ConnectionSnapshot[] _capturedConnections;

    private CompiledNetwork(
        LadderGraphNode[] capturedNodes,
        LadderElementKind[] capturedKinds,
        string[] capturedIds,
        ConnectionSnapshot[] capturedConnections)
    {
        _capturedNodes = capturedNodes;
        _capturedKinds = capturedKinds;
        _capturedIds = capturedIds;
        _capturedConnections = capturedConnections;
    }

    public bool IsStillValid()
    {
        if (UsedLegacyMainBranch)
        {
            if (SourceNetwork.Graph is not null) return false;
            return ComputeLegacyBranchHash(SourceNetwork.MainBranch) == CapturedLegacyHash;
        }

        var g = SourceNetwork.Graph;
        if (!ReferenceEquals(g, EffectiveGraph) || g is null)
            return false;

        var nodes = g.Nodes;
        if (nodes.Count != _capturedNodes.Length) return false;
        for (int i = 0; i < nodes.Count; i++)
        {
            var n = nodes[i];
            if (!ReferenceEquals(n, _capturedNodes[i]) ||
                n.Kind != _capturedKinds[i] ||
                !string.Equals(n.Id, _capturedIds[i], StringComparison.Ordinal))
                return false;
        }

        var conns = g.Connections;
        if (conns.Count != _capturedConnections.Length) return false;
        for (int i = 0; i < conns.Count; i++)
        {
            if (!_capturedConnections[i].Matches(conns[i]))
                return false;
        }

        return true;
    }

    public static CompiledNetwork Compile(LadderNetwork network)
    {
        bool usedLegacy = network.Graph is null;
        int legacyHash = usedLegacy ? ComputeLegacyBranchHash(network.MainBranch) : 0;
        var graph = network.ResolveEffectiveGraph();

        var capturedNodes = new LadderGraphNode[graph.Nodes.Count];
        var capturedKinds = new LadderElementKind[graph.Nodes.Count];
        var capturedIds = new string[graph.Nodes.Count];
        for (int i = 0; i < graph.Nodes.Count; i++)
        {
            var n = graph.Nodes[i];
            capturedNodes[i] = n;
            capturedKinds[i] = n.Kind;
            capturedIds[i] = n.Id;
        }

        var capturedConns = new ConnectionSnapshot[graph.Connections.Count];
        for (int i = 0; i < graph.Connections.Count; i++)
            capturedConns[i] = new ConnectionSnapshot(graph.Connections[i]);

        if (graph.IsEmpty)
        {
            return new CompiledNetwork(capturedNodes, capturedKinds, capturedIds, capturedConns)
            {
                SourceNetwork = network,
                EffectiveGraph = graph,
                UsedLegacyMainBranch = usedLegacy,
                CapturedLegacyHash = legacyHash,
                IsEmpty = true,
                HasCycle = false,
                SortedNodes = Array.Empty<CompiledNode>(),
                PinSignals = new bool[1]
            };
        }

        if (!graph.TryTopologicalSort(out var sorted, out _))
        {
            return new CompiledNetwork(capturedNodes, capturedKinds, capturedIds, capturedConns)
            {
                SourceNetwork = network,
                EffectiveGraph = graph,
                UsedLegacyMainBranch = usedLegacy,
                CapturedLegacyHash = legacyHash,
                IsEmpty = false,
                HasCycle = true,
                SortedNodes = Array.Empty<CompiledNode>(),
                PinSignals = new bool[1]
            };
        }

        // Gán chỉ số slot nguyên cho RAIL:OUT (slot 0) và mọi chân BooleanFlow Output / Input của từng nút
        int nextSlot = 1;
        var outSlotMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            [RailOutPinKey] = RailOutSlot
        };

        var primaryOutSlots = new int[sorted.Count];
        var secondaryOutSlots = new int[sorted.Count];
        var primaryOutKeys = new string[sorted.Count];
        var secondaryOutKeys = new string[sorted.Count];

        for (int i = 0; i < sorted.Count; i++)
        {
            var n = sorted[i];
            string primaryOutPin = PlcPinSchema.GetPrimaryFlowOutputPin(n.Kind);
            string pKey = PlcRuntimeEngine.MakePinKey(n.Id, primaryOutPin);
            int pSlot = nextSlot++;
            outSlotMap[pKey] = pSlot;
            primaryOutSlots[i] = pSlot;
            primaryOutKeys[i] = pKey;

            if (n.Kind == LadderElementKind.CounterCTUD)
            {
                string qdKey = PlcRuntimeEngine.MakePinKey(n.Id, PlcPinNames.Qd);
                int qdSlot = nextSlot++;
                outSlotMap[qdKey] = qdSlot;
                secondaryOutSlots[i] = qdSlot;
                secondaryOutKeys[i] = qdKey;
            }
            else
            {
                secondaryOutSlots[i] = -1;
                secondaryOutKeys[i] = string.Empty;
            }

            // Đăng ký thêm mọi chân BooleanFlow Output khác nếu có
            var outPins = PlcPinSchema.GetBooleanFlowOutputPins(n.Kind);
            for (int p = 0; p < outPins.Count; p++)
            {
                string key = PlcRuntimeEngine.MakePinKey(n.Id, outPins[p].Name);
                if (!outSlotMap.ContainsKey(key))
                    outSlotMap[key] = nextSlot++;
            }
        }

        // Gom cạnh đầu vào theo (ToNodeId:ToPin) một lần duy nhất lúc biên dịch
        var incomingByPin = new Dictionary<string, List<LadderConnection>>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < graph.Connections.Count; i++)
        {
            var conn = graph.Connections[i];
            string dstKey = PlcRuntimeEngine.MakePinKey(conn.ToNodeId, conn.ToPin);
            if (!incomingByPin.TryGetValue(dstKey, out var list))
            {
                list = new List<LadderConnection>(2);
                incomingByPin[dstKey] = list;
            }
            list.Add(conn);
        }

        var compiledNodes = new CompiledNode[sorted.Count];
        for (int i = 0; i < sorted.Count; i++)
        {
            var n = sorted[i];
            string primaryInPin = PlcPinSchema.GetPrimaryFlowInputPin(n.Kind);
            var flowInDefs = PlcPinSchema.GetBooleanFlowInputPins(n.Kind);
            var boolInputs = new CompiledBoolInputPin[flowInDefs.Count];

            int idxPrimary = -1, idxIn = -1, idxR = -1, idxS = -1, idxS1 = -1, idxR1 = -1;
            int idxCu = -1, idxCd = -1, idxLd = -1, idxEn = -1, idxG = -1, idxEnable = -1;

            for (int p = 0; p < flowInDefs.Count; p++)
            {
                string pinName = flowInDefs[p].Name;
                string pinKey = PlcRuntimeEngine.MakePinKey(n.Id, pinName);
                int pinSlot = nextSlot++;

                int[] srcSlots;
                string[] connIds;
                if (incomingByPin.TryGetValue(pinKey, out var edges) && edges.Count > 0)
                {
                    var validSlots = new List<int>(edges.Count);
                    var validIds = new List<string>(edges.Count);
                    for (int e = 0; e < edges.Count; e++)
                    {
                        var edge = edges[e];
                        string srcKey = edge.FromNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase)
                            ? RailOutPinKey
                            : PlcRuntimeEngine.MakePinKey(edge.FromNodeId, edge.FromPin);
                        if (outSlotMap.TryGetValue(srcKey, out int sSlot))
                        {
                            validSlots.Add(sSlot);
                            validIds.Add(edge.Id);
                        }
                    }
                    srcSlots = validSlots.Count > 0 ? validSlots.ToArray() : Array.Empty<int>();
                    connIds = validIds.Count > 0 ? validIds.ToArray() : Array.Empty<string>();
                }
                else
                {
                    srcSlots = Array.Empty<int>();
                    connIds = Array.Empty<string>();
                }

                boolInputs[p] = new CompiledBoolInputPin
                {
                    PinName = pinName,
                    PinSlot = pinSlot,
                    PinKey = pinKey,
                    SourceSlots = srcSlots,
                    ConnectionIds = connIds
                };

                if (pinName.Equals(primaryInPin, StringComparison.OrdinalIgnoreCase)) idxPrimary = p;
                if (pinName.Equals(PlcPinNames.In, StringComparison.OrdinalIgnoreCase)) idxIn = p;
                else if (pinName.Equals(PlcPinNames.R, StringComparison.OrdinalIgnoreCase)) idxR = p;
                else if (pinName.Equals(PlcPinNames.S, StringComparison.OrdinalIgnoreCase)) idxS = p;
                else if (pinName.Equals(PlcPinNames.S1, StringComparison.OrdinalIgnoreCase)) idxS1 = p;
                else if (pinName.Equals(PlcPinNames.R1, StringComparison.OrdinalIgnoreCase)) idxR1 = p;
                else if (pinName.Equals(PlcPinNames.Cu, StringComparison.OrdinalIgnoreCase)) idxCu = p;
                else if (pinName.Equals(PlcPinNames.Cd, StringComparison.OrdinalIgnoreCase)) idxCd = p;
                else if (pinName.Equals(PlcPinNames.Ld, StringComparison.OrdinalIgnoreCase)) idxLd = p;
                else if (pinName.Equals(PlcPinNames.En, StringComparison.OrdinalIgnoreCase)) idxEn = p;
                else if (pinName.Equals(PlcPinNames.G, StringComparison.OrdinalIgnoreCase)) idxG = p;
                else if (pinName.Equals(PlcPinNames.Enable, StringComparison.OrdinalIgnoreCase)) idxEnable = p;
            }

            var cn = new CompiledNode
            {
                Node = n,
                Kind = n.Kind,
                NodeId = n.Id,
                BoolInputs = boolInputs,
                IdxPrimary = idxPrimary,
                IdxIn = idxIn,
                IdxR = idxR,
                IdxS = idxS,
                IdxS1 = idxS1,
                IdxR1 = idxR1,
                IdxCu = idxCu,
                IdxCd = idxCd,
                IdxLd = idxLd,
                IdxEn = idxEn,
                IdxG = idxG,
                IdxEnable = idxEnable,
                OutSlotPrimary = primaryOutSlots[i],
                OutSlotSecondary = secondaryOutSlots[i],
                OutPinKeyPrimary = primaryOutKeys[i],
                OutPinKeySecondary = secondaryOutKeys[i],
                LegacyProxy = LadderGraphMigration.ConvertGraphNodeToLegacyNode(n)
            };
            cn.InitializeContentHash();
            compiledNodes[i] = cn;
        }

        return new CompiledNetwork(capturedNodes, capturedKinds, capturedIds, capturedConns)
        {
            SourceNetwork = network,
            EffectiveGraph = graph,
            UsedLegacyMainBranch = usedLegacy,
            CapturedLegacyHash = legacyHash,
            IsEmpty = false,
            HasCycle = false,
            SortedNodes = compiledNodes,
            PinSignals = new bool[nextSlot]
        };
    }

    private static int ComputeLegacyBranchHash(LadderBranch? branch)
    {
        var hc = new HashCode();
        WalkLegacy(branch, ref hc);
        return hc.ToHashCode();

        static void WalkLegacy(LadderBranch? b, ref HashCode h)
        {
            if (b is null) return;
            h.Add(b.Nodes.Count);
            for (int i = 0; i < b.Nodes.Count; i++)
            {
                var n = b.Nodes[i];
                h.Add(n.Id, StringComparer.Ordinal);
                h.Add(n.Kind);
                h.Add(n.Address, StringComparer.Ordinal);
                h.Add(n.DataType, StringComparer.Ordinal);
                h.Add(n.Param1, StringComparer.Ordinal);
                h.Add(n.Param2, StringComparer.Ordinal);
                h.Add(n.ExtraParam, StringComparer.Ordinal);
                h.Add(n.OutputAddress, StringComparer.Ordinal);
                if (n.ExtraInputs is not null)
                {
                    h.Add(n.ExtraInputs.Count);
                    for (int k = 0; k < n.ExtraInputs.Count; k++) h.Add(n.ExtraInputs[k], StringComparer.Ordinal);
                }
                if (n.ExtraOutputs is not null)
                {
                    h.Add(n.ExtraOutputs.Count);
                    for (int k = 0; k < n.ExtraOutputs.Count; k++) h.Add(n.ExtraOutputs[k], StringComparer.Ordinal);
                }
                if (n.Branches is not null)
                {
                    h.Add(n.Branches.Count);
                    for (int k = 0; k < n.Branches.Count; k++) WalkLegacy(n.Branches[k], ref h);
                }
            }
        }
    }
}

internal sealed class CompiledBlockPlan
{
    public CompiledNetwork[] CompiledNetworks { get; private set; } = Array.Empty<CompiledNetwork>();
    public Dictionary<string, int> LabelMap { get; } = new(StringComparer.OrdinalIgnoreCase);
    private int _capturedLabelHash;
    private bool _hasLabels;

    public void EnsureUpToDate(List<LadderNetwork> networks)
    {
        bool rebuiltAny = false;
        if (CompiledNetworks.Length != networks.Count)
        {
            CompiledNetworks = new CompiledNetwork[networks.Count];
            for (int i = 0; i < networks.Count; i++)
                CompiledNetworks[i] = CompiledNetwork.Compile(networks[i]);
            rebuiltAny = true;
        }
        else
        {
            for (int i = 0; i < networks.Count; i++)
            {
                var existing = CompiledNetworks[i];
                if (!ReferenceEquals(existing.SourceNetwork, networks[i]) || !existing.IsStillValid())
                {
                    CompiledNetworks[i] = CompiledNetwork.Compile(networks[i]);
                    rebuiltAny = true;
                }
            }
        }

        if (rebuiltAny)
        {
            RebuildLabelMap();
        }
        else if (_hasLabels)
        {
            int curLabelHash = ComputeLabelHash();
            if (curLabelHash != _capturedLabelHash)
                RebuildLabelMap();
        }
    }

    private void RebuildLabelMap()
    {
        LabelMap.Clear();
        _hasLabels = false;
        var hc = new HashCode();
        for (int i = 0; i < CompiledNetworks.Length; i++)
        {
            var nodes = CompiledNetworks[i].SortedNodes;
            for (int j = 0; j < nodes.Length; j++)
            {
                var cn = nodes[j];
                if (cn.Kind == LadderElementKind.Label)
                {
                    _hasLabels = true;
                    string op = cn.Node.Operand;
                    hc.Add(i);
                    hc.Add(op, StringComparer.Ordinal);
                    if (!string.IsNullOrWhiteSpace(op))
                        LabelMap.TryAdd(op.Trim(), i);
                }
            }
        }
        _capturedLabelHash = hc.ToHashCode();
    }

    private int ComputeLabelHash()
    {
        var hc = new HashCode();
        for (int i = 0; i < CompiledNetworks.Length; i++)
        {
            var nodes = CompiledNetworks[i].SortedNodes;
            for (int j = 0; j < nodes.Length; j++)
            {
                var cn = nodes[j];
                if (cn.Kind == LadderElementKind.Label)
                {
                    hc.Add(i);
                    hc.Add(cn.Node.Operand, StringComparer.Ordinal);
                }
            }
        }
        return hc.ToHashCode();
    }
}
