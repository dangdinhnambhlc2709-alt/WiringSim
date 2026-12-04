using WiringSim.Models.Enums;

namespace WiringSim.Models.Plc;

/// <summary>
/// Dịch vụ biên tập đồ thị mạch Ladder dùng chung cho cả Windows (WPF) và Mobile/Android (Avalonia):
/// - Tạo nút chuẩn hóa theo PlcPinSchema + tự động cấp phát %DB tiếp theo và đăng ký vào PlcProgramModel.Tags.
/// - Nối tiếp (Series), rẽ nhánh song song (Parallel Branch) ở bất kỳ vị trí nào (trước tiếp điểm, trước chân khối hàm, hoặc sau ngõ ra Q/QU/QD/ENO).
/// - Gán biểu thức hằng số hoặc Tag cho từng chân Pin.
/// </summary>
public static class LadderGraphEditorService
{
    /// <summary>
    /// Tạo một nút đồ thị mới với đầy đủ chân chuẩn TIA Portal.
    /// Nếu là khối cần Instance DB (Timer, Counter, R_TRIG/F_TRIG, PID, PWM, HSC, Modbus) và autoAllocateDb=true,
    /// tự động cấp phát %DB tiếp theo và đăng ký vào PlcProgramModel.Tags dùng chung cho cả Windows và Android.
    /// </summary>
    public static LadderGraphNode CreateNode(
        PlcProgramModel program,
        LadderElementKind kind,
        bool autoAllocateDb = true,
        string? customDbName = null)
    {
        ArgumentNullException.ThrowIfNull(program);

        // Tạo nút mẫu chuẩn từ catalog nhưng chưa tự cấp phát DB để kiểm soát đồng bộ hoàn toàn tại đây
        var legacyTemplate = PlcInstructionCatalog.CreateDefaultNode(kind, program, allocateDbTag: false);
        var node = LadderGraphMigration.ConvertLegacyNodeToGraphNode(legacyTemplate);

        // Chuẩn hóa giá trị mặc định cho CTU/CTD/CTUD/TONR/RS/SR (để chân Boolean phụ rỗng mặc định nếu không gán cứng)
        if (kind is LadderElementKind.FlipFlopRS or LadderElementKind.FlipFlopSR)
        {
            node.Operand = string.IsNullOrWhiteSpace(node.Operand) ? "%M2.0" : node.Operand;
            node.Pins.Remove(PlcPinNames.S1);
            node.Pins.Remove(PlcPinNames.R1);
        }
        else if (kind == LadderElementKind.TimerTONR)
        {
            node.Pins.Remove(PlcPinNames.R);
        }
        else if (kind is LadderElementKind.CounterCTU or LadderElementKind.CounterCTD or LadderElementKind.CounterCTUD)
        {
            node.Pins.Remove(PlcPinNames.R);
            node.Pins.Remove(PlcPinNames.Ld);
            node.Pins.Remove(PlcPinNames.Cd);
        }

        if (PlcPinSchema.RequiresInstanceDb(kind))
        {
            if (autoAllocateDb)
                AllocateAndRegisterInstanceDb(program, node, customDbName);
            else
                node.Operand = "<???>";
        }

        return node;
    }

    /// <summary>
    /// Tự động cấp phát địa chỉ %DBn tiếp theo chưa được sử dụng và đăng ký bản ghi Tag tương ứng vào PlcProgramModel.Tags.
    /// Dùng thống nhất giữa Windows và Mobile/Android.
    /// </summary>
    public static string AllocateAndRegisterInstanceDb(
        PlcProgramModel program,
        LadderGraphNode node,
        string? customDbName = null)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(node);

        int dbNum = program.AllocateNextDbNumber();
        string dbAddr = $"%DB{dbNum}";
        string dbType = PlcPinSchema.GetInstanceDbDataType(node.Kind);

        string dbName = !string.IsNullOrWhiteSpace(customDbName)
            ? PlcAddressHelper.StripQuotes(customDbName.Trim())
            : SuggestDefaultDbName(program, node.Kind, dbNum);

        node.Operand = dbAddr;
        node.SymbolName = dbName;
        program.EnsureTagExists(dbAddr, dbName, dbType, overwriteDataType: true);
        return dbAddr;
    }

    private static string SuggestDefaultDbName(PlcProgramModel program, LadderElementKind kind, int dbNum) => kind switch
    {
        LadderElementKind.CtrlPwm => $"CTRL_PWM_DB_{dbNum}",
        LadderElementKind.CtrlHsc => $"CTRL_HSC_DB_{dbNum}",
        LadderElementKind.PidCompact => $"PID_Compact_{dbNum}",
        LadderElementKind.ModbusCommLoad => $"Modbus_Comm_Load_DB_{dbNum}",
        LadderElementKind.ModbusMaster => $"Modbus_Master_DB_{dbNum}",
        LadderElementKind.ModbusTcpClient => $"MB_CLIENT_DB_{dbNum}",
        LadderElementKind.RTrig or LadderElementKind.FTrig => program.SuggestNextDbName(isTimer: false, isTrig: true),
        LadderElementKind.CounterCTU or LadderElementKind.CounterCTD or LadderElementKind.CounterCTUD =>
            program.SuggestNextDbName(isTimer: false, isTrig: false),
        _ => program.SuggestNextDbName(isTimer: true, isTrig: false)
    };

    /// <summary>
    /// Đảm bảo Network đã sẵn sàng ở chế độ đồ thị (nếu đang là v1 MainBranch sẽ tự migrate sang Graph).
    /// </summary>
    public static LadderNetworkGraph EnsureEditableGraph(LadderNetwork network)
    {
        ArgumentNullException.ThrowIfNull(network);
        LadderGraphMigration.MigrateNetworkToGraph(network, overwriteExistingGraph: false);
        network.Graph ??= new LadderNetworkGraph();
        return network.Graph;
    }

    /// <summary>
    /// Thêm một nút nối tiếp sau chân đầu ra (mặc định nối từ thanh nguồn trái RAIL.OUT nếu afterNodeId=null).
    /// </summary>
    public static LadderGraphNode AddSeriesNode(
        LadderNetwork network,
        PlcProgramModel program,
        LadderElementKind kind,
        string? afterNodeId = null,
        string? afterPin = null,
        bool autoAllocateDb = true,
        string? customDbName = null)
    {
        var graph = EnsureEditableGraph(network);
        var newNode = CreateNode(program, kind, autoAllocateDb, customDbName);
        return AddSeriesNode(network, newNode, afterNodeId, afterPin);
    }

    public static LadderGraphNode AddSeriesNode(
        LadderNetwork network,
        LadderGraphNode newNode,
        string? afterNodeId = null,
        string? afterPin = null)
    {
        var graph = EnsureEditableGraph(network);
        string srcId = string.IsNullOrWhiteSpace(afterNodeId) ? LadderNetworkGraph.PowerRailNodeId : afterNodeId;
        string srcPin;

        if (srcId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase))
        {
            srcPin = PlcPinNames.Out;
            newNode.LayoutColumn = 0;
            newNode.LayoutRow = graph.Nodes.Count == 0 ? 0 : graph.Nodes.Max(n => n.LayoutRow) + 1;
        }
        else
        {
            var prevNode = graph.FindNode(srcId)
                ?? throw new InvalidOperationException($"Source node '{srcId}' not found in network.");
            srcPin = string.IsNullOrWhiteSpace(afterPin)
                ? PlcPinSchema.GetPrimaryFlowOutputPin(prevNode.Kind)
                : afterPin;
            newNode.LayoutColumn = prevNode.LayoutColumn + 1;
            newNode.LayoutRow = prevNode.LayoutRow;
        }

        if (graph.FindNode(newNode.Id) is null)
            graph.Nodes.Add(newNode);

        string dstPin = PlcPinSchema.GetPrimaryFlowInputPin(newNode.Kind);
        graph.AddConnection(srcId, srcPin, newNode.Id, dstPin);
        graph.IncrementStructureVersion();
        return newNode;
    }

    /// <summary>
    /// Rẽ nhánh song song ngay SAU một chân đầu ra Boolean bất kỳ (RAIL.OUT, Contact.OUT, Q, QU, QD, ENO, Junction.OUT).
    /// </summary>
    public static LadderGraphNode OpenParallelBranchAfterPin(
        LadderNetwork network,
        string sourceNodeId,
        string sourcePin,
        LadderGraphNode branchFirstNode,
        string? targetFirstPin = null)
    {
        var graph = EnsureEditableGraph(network);
        string srcId = string.IsNullOrWhiteSpace(sourceNodeId) ? LadderNetworkGraph.PowerRailNodeId : sourceNodeId;
        string srcPin = string.IsNullOrWhiteSpace(sourcePin) ? PlcPinNames.Out : sourcePin;

        int existingOutCount = graph.GetOutgoingConnections(srcId, srcPin).Count();
        if (srcId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase))
        {
            branchFirstNode.LayoutColumn = 0;
            branchFirstNode.LayoutRow = existingOutCount;
        }
        else
        {
            var srcNode = graph.FindNode(srcId)
                ?? throw new InvalidOperationException($"Source node '{srcId}' not found.");
            if (!PlcPinSchema.IsBooleanFlowOutputPin(srcNode.Kind, srcPin))
                throw new InvalidOperationException($"Pin '{srcPin}' on {srcNode.Kind} is not a BooleanFlow output pin.");

            branchFirstNode.LayoutColumn = srcNode.LayoutColumn + 1;
            branchFirstNode.LayoutRow = srcNode.LayoutRow + existingOutCount;
        }

        if (graph.FindNode(branchFirstNode.Id) is null)
            graph.Nodes.Add(branchFirstNode);

        string dstPin = string.IsNullOrWhiteSpace(targetFirstPin)
            ? PlcPinSchema.GetPrimaryFlowInputPin(branchFirstNode.Kind)
            : targetFirstPin;

        ConnectPins(network, srcId, srcPin, branchFirstNode.Id, dstPin);
        graph.IncrementStructureVersion();
        return branchFirstNode;
    }

    /// <summary>
    /// Rẽ nhánh song song TRƯỚC một chân đầu vào Boolean bất kỳ (trước tiếp điểm hoặc trước chân khối hàm như RS.R, RS.S1, SR.S, SR.R1, TONR.R, CTU.R, CTD.LD, CTUD.CU/CD/R/LD, EN).
    /// Nối một chuỗi phần tử nối tiếp (từ sourceNodeId.sourcePin — mặc định PowerRail) đi vào thẳng (targetNodeId, targetPin) tạo thành phép OR song song.
    /// </summary>
    public static void AttachBranchToPin(
        LadderNetwork network,
        string targetNodeId,
        string targetPin,
        IReadOnlyList<LadderGraphNode> seriesNodes,
        string sourceNodeId = LadderNetworkGraph.PowerRailNodeId,
        string sourcePin = PlcPinNames.Out)
    {
        var graph = EnsureEditableGraph(network);
        var targetNode = graph.FindNode(targetNodeId)
            ?? throw new InvalidOperationException($"Target node '{targetNodeId}' not found.");

        if (!PlcPinSchema.IsBooleanFlowInputPin(targetNode.Kind, targetPin))
            throw new InvalidOperationException($"Pin '{targetPin}' on {targetNode.Kind} is not a BooleanFlow input pin.");

        if (seriesNodes is null || seriesNodes.Count == 0)
        {
            ConnectPins(network, sourceNodeId, sourcePin, targetNodeId, targetPin);
            return;
        }

        int existingBranches = graph.GetIncomingConnections(targetNodeId, targetPin).Count();
        int row = targetNode.LayoutRow + existingBranches;
        int baseCol = Math.Max(0, targetNode.LayoutColumn - seriesNodes.Count);

        string curFromId = sourceNodeId;
        string curFromPin = sourcePin;

        for (int i = 0; i < seriesNodes.Count; i++)
        {
            var step = seriesNodes[i];
            step.LayoutRow = row;
            step.LayoutColumn = baseCol + i;
            if (graph.FindNode(step.Id) is null)
                graph.Nodes.Add(step);

            string stepIn = PlcPinSchema.GetPrimaryFlowInputPin(step.Kind);
            ConnectPins(network, curFromId, curFromPin, step.Id, stepIn);

            curFromId = step.Id;
            curFromPin = PlcPinSchema.GetPrimaryFlowOutputPin(step.Kind);
        }

        ConnectPins(network, curFromId, curFromPin, targetNodeId, targetPin);
        graph.IncrementStructureVersion();
    }

    /// <summary>
    /// Chèn nút gộp nhánh song song (BranchJunction) để đóng nhiều nhánh song song thành 1 đường dây chung trước khi đi tiếp.
    /// </summary>
    public static LadderGraphNode InsertMergeJunction(
        LadderNetwork network,
        IReadOnlyList<(string NodeId, string PinName)> branchTailPins)
    {
        var graph = EnsureEditableGraph(network);
        int maxCol = 0;
        int minRow = int.MaxValue;
        foreach (var (nId, _) in branchTailPins)
        {
            var n = graph.FindNode(nId);
            if (n is not null)
            {
                if (n.LayoutColumn + 1 > maxCol) maxCol = n.LayoutColumn + 1;
                if (n.LayoutRow < minRow) minRow = n.LayoutRow;
            }
        }

        var junction = new LadderGraphNode
        {
            Kind = LadderElementKind.BranchJunction,
            LayoutColumn = maxCol,
            LayoutRow = minRow == int.MaxValue ? 0 : minRow
        };
        graph.Nodes.Add(junction);

        foreach (var (nId, pin) in branchTailPins)
            ConnectPins(network, nId, pin, junction.Id, PlcPinNames.In);

        graph.IncrementStructureVersion();
        return junction;
    }

    /// <summary>
    /// Kết nối có kiểm tra giữa 1 chân BooleanFlow đầu ra và 1 chân BooleanFlow đầu vào (ngăn ngừa tạo vòng lặp chu trình).
    /// </summary>
    public static LadderConnection ConnectPins(
        LadderNetwork network,
        string fromNodeId,
        string fromPin,
        string toNodeId,
        string toPin)
    {
        var graph = EnsureEditableGraph(network);

        if (!fromNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase))
        {
            var fromNode = graph.FindNode(fromNodeId)
                ?? throw new InvalidOperationException($"Source node '{fromNodeId}' not found.");
            if (!PlcPinSchema.IsBooleanFlowOutputPin(fromNode.Kind, fromPin))
                throw new InvalidOperationException($"Pin '{fromPin}' on {fromNode.Kind} is not a BooleanFlow output pin.");
        }

        var toNode = graph.FindNode(toNodeId)
            ?? throw new InvalidOperationException($"Target node '{toNodeId}' not found.");
        if (!PlcPinSchema.IsBooleanFlowInputPin(toNode.Kind, toPin))
            throw new InvalidOperationException($"Pin '{toPin}' on {toNode.Kind} is not a BooleanFlow input pin.");

        if (fromNodeId.Equals(toNodeId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Self-loop connection is not allowed in a Ladder DAG.");

        var conn = graph.AddConnection(fromNodeId, fromPin, toNodeId, toPin);

        // Đảm bảo đồ thị vẫn là DAG không chu trình
        if (!graph.TryTopologicalSort(out _, out _))
        {
            graph.Connections.Remove(conn);
            throw new InvalidOperationException($"Connection {fromNodeId}.{fromPin} -> {toNodeId}.{toPin} would introduce a cycle.");
        }

        graph.IncrementStructureVersion();
        return conn;
    }

    /// <summary>
    /// Gán hằng số trực tiếp HOẶC địa chỉ Tag (%MW, %MD, %DB, ký hiệu biến) vào một chân Pin chuẩn hóa.
    /// </summary>
    public static void SetPinBinding(
        LadderGraphNode node,
        string pinName,
        string? expression,
        PlcProgramModel? program = null,
        bool negated = false,
        LadderNetworkGraph? graph = null)
    {
        ArgumentNullException.ThrowIfNull(node);
        string trimmed = (expression ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed) && !negated)
        {
            if (node.Pins.Remove(pinName))
                graph?.IncrementStructureVersion();
            return;
        }

        bool hadKey = node.Pins.ContainsKey(pinName);
        string normalized = trimmed;
        if (PlcAddressHelper.IsAbsoluteAddress(trimmed))
            normalized = PlcAddressHelper.NormalizeAddress(trimmed);

        string symbol = program is not null ? program.ResolveTagName(normalized) : string.Empty;
        node.SetPin(pinName, normalized, symbol, negated);
        if (!hadKey)
            graph?.IncrementStructureVersion();
    }

    /// <summary>
    /// Xóa một nút khỏi đồ thị; nếu bridgeSeries=true và nút có đầu vào/đầu ra nối tiếp đơn giản thì tự nối liền mạch hai phía.
    /// Cấm nối tắt từ RAIL vào BranchJunction (hoặc khi chân đích đã có cạnh vào khác), và tự rút gọn BranchJunction thừa còn ≤ 1 đầu vào.
    /// </summary>
    public static bool RemoveNode(LadderNetwork network, string nodeId, bool bridgeSeries = true)
    {
        var graph = EnsureEditableGraph(network);
        var node = graph.FindNode(nodeId);
        if (node is null) return false;

        var incoming = graph.GetIncomingConnections(nodeId).ToList();
        var outgoing = graph.GetOutgoingConnections(nodeId).ToList();

        if (bridgeSeries && incoming.Count > 0 && outgoing.Count > 0)
        {
            string primaryIn = PlcPinSchema.GetPrimaryFlowInputPin(node.Kind);
            string primaryOut = PlcPinSchema.GetPrimaryFlowOutputPin(node.Kind);
            var mainIn = incoming.Where(c => c.ToPin.Equals(primaryIn, StringComparison.OrdinalIgnoreCase)).ToList();
            var mainOut = outgoing.Where(c => c.FromPin.Equals(primaryOut, StringComparison.OrdinalIgnoreCase)).ToList();

            foreach (var inc in mainIn)
            {
                bool fromRail = inc.FromNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase);
                foreach (var outc in mainOut)
                {
                    if (inc.FromNodeId.Equals(outc.ToNodeId, StringComparison.OrdinalIgnoreCase))
                        continue;

                    var targetNode = graph.FindNode(outc.ToNodeId);
                    // Cấm nối tắt RAIL -> BranchJunction (sẽ làm đầu ra luôn = true)
                    if (fromRail && targetNode is { Kind: LadderElementKind.BranchJunction })
                        continue;

                    // Cấm nối tắt vào chân đích đã có sẵn nhánh song song khác đi vào
                    bool targetPinHasOtherIncoming = graph.Connections.Any(c =>
                        c.ToNodeId.Equals(outc.ToNodeId, StringComparison.OrdinalIgnoreCase) &&
                        c.ToPin.Equals(outc.ToPin, StringComparison.OrdinalIgnoreCase) &&
                        !c.FromNodeId.Equals(nodeId, StringComparison.OrdinalIgnoreCase));
                    if (targetPinHasOtherIncoming)
                        continue;

                    graph.AddConnection(inc.FromNodeId, inc.FromPin, outc.ToNodeId, outc.ToPin);
                }
            }
        }

        graph.Connections.RemoveAll(c =>
            c.FromNodeId.Equals(nodeId, StringComparison.OrdinalIgnoreCase) ||
            c.ToNodeId.Equals(nodeId, StringComparison.OrdinalIgnoreCase));
        graph.Nodes.Remove(node);

        CollapseRedundantJunctions(graph);
        graph.IncrementStructureVersion();
        return true;
    }

    /// <summary>
    /// Rút gọn các nút BranchJunction thừa sau khi xóa nhánh:
    /// - Nếu còn đúng 1 đầu vào: nối thẳng nguồn đó tới toàn bộ đích đi ra và xóa BranchJunction.
    /// - Nếu không còn đầu vào nào: xóa BranchJunction rỗng và các cạnh đi ra của nó.
    /// </summary>
    private static void CollapseRedundantJunctions(LadderNetworkGraph graph)
    {
        bool changed = true;
        while (changed)
        {
            changed = false;
            var junctions = graph.Nodes
                .Where(n => n.Kind == LadderElementKind.BranchJunction &&
                            n.Operand is not ("__EMPTY_PARALLEL__" or "__EMPTY_SUBBRANCH__"))
                .ToList();

            foreach (var j in junctions)
            {
                var jIn = graph.GetIncomingConnections(j.Id).ToList();
                var jOut = graph.GetOutgoingConnections(j.Id).ToList();

                if (jIn.Count == 0)
                {
                    graph.Connections.RemoveAll(c =>
                        c.FromNodeId.Equals(j.Id, StringComparison.OrdinalIgnoreCase) ||
                        c.ToNodeId.Equals(j.Id, StringComparison.OrdinalIgnoreCase));
                    graph.Nodes.Remove(j);
                    changed = true;
                    break;
                }

                if (jIn.Count == 1)
                {
                    var onlyIn = jIn[0];
                    foreach (var o in jOut)
                    {
                        if (!onlyIn.FromNodeId.Equals(o.ToNodeId, StringComparison.OrdinalIgnoreCase))
                            graph.AddConnection(onlyIn.FromNodeId, onlyIn.FromPin, o.ToNodeId, o.ToPin);
                    }

                    graph.Connections.RemoveAll(c =>
                        c.FromNodeId.Equals(j.Id, StringComparison.OrdinalIgnoreCase) ||
                        c.ToNodeId.Equals(j.Id, StringComparison.OrdinalIgnoreCase));
                    graph.Nodes.Remove(j);
                    changed = true;
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Chèn xen 1 phần tử mới vào đúng giữa một dây dẫn LadderConnection đang chọn.
    /// </summary>
    public static LadderGraphNode InsertNodeOnConnection(
        LadderNetwork network,
        string connectionId,
        LadderGraphNode newNode)
    {
        var graph = EnsureEditableGraph(network);
        var conn = graph.Connections.FirstOrDefault(c => c.Id.Equals(connectionId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Connection '{connectionId}' not found.");

        string origFromId = conn.FromNodeId;
        string origFromPin = conn.FromPin;
        string origToId = conn.ToNodeId;
        string origToPin = conn.ToPin;

        graph.Connections.Remove(conn);

        if (graph.FindNode(newNode.Id) is null)
            graph.Nodes.Add(newNode);

        string inPin = PlcPinSchema.GetPrimaryFlowInputPin(newNode.Kind);
        string outPin = PlcPinSchema.GetPrimaryFlowOutputPin(newNode.Kind);

        ConnectPins(network, origFromId, origFromPin, newNode.Id, inPin);
        ConnectPins(network, newNode.Id, outPin, origToId, origToPin);
        graph.IncrementStructureVersion();
        return newNode;
    }

    /// <summary>
    /// Mở nhánh song song ngay tại điểm bắt đầu của một dây dẫn hoặc ngay trước một nút (tách từ nguồn cấp của nút/dây đó).
    /// </summary>
    public static LadderGraphNode OpenParallelBranchFromSourceOf(
        LadderNetwork network,
        string? referenceNodeId,
        string? referenceConnectionId,
        LadderGraphNode branchFirstNode)
    {
        var graph = EnsureEditableGraph(network);
        string srcNodeId = LadderNetworkGraph.PowerRailNodeId;
        string srcPin = PlcPinNames.Out;

        if (!string.IsNullOrWhiteSpace(referenceConnectionId))
        {
            var conn = graph.Connections.FirstOrDefault(c => c.Id.Equals(referenceConnectionId, StringComparison.OrdinalIgnoreCase));
            if (conn is not null)
            {
                srcNodeId = conn.FromNodeId;
                srcPin = conn.FromPin;
            }
        }
        else if (!string.IsNullOrWhiteSpace(referenceNodeId))
        {
            var refNode = graph.FindNode(referenceNodeId);
            if (refNode is not null)
            {
                // Nếu đang chọn khối hàm / tiếp điểm có đầu ra -> tách nhánh song song từ cùng nguồn cấp vào nút đó (giống mở nhánh song song TIA Portal)
                var inc = graph.GetIncomingConnections(refNode.Id, PlcPinSchema.GetPrimaryFlowInputPin(refNode.Kind)).FirstOrDefault();
                if (inc is not null)
                {
                    srcNodeId = inc.FromNodeId;
                    srcPin = inc.FromPin;
                }
            }
        }

        return OpenParallelBranchAfterPin(network, srcNodeId, srcPin, branchFirstNode);
    }

    /// <summary>
    /// Đóng một nhánh đang hở (openTailNodeId.openTailPin) và ghép nối vào phía SAU chân đầu ra của một nút bất kỳ (VD: sau chân Q của TON hoặc sau tiếp điểm).
    /// Nếu nút đích đã có dây đi ra, tự động chèn 1 BranchJunction để tạo điểm gộp OR chuẩn TIA Portal (giống Ảnh 6).
    /// Thao tác đảm bảo tính nguyên tử: kiểm tra không tạo chu trình trước khi thay đổi đồ thị.
    /// </summary>
    public static void CloseOpenBranchAfterOutputPin(
        LadderNetwork network,
        string openTailNodeId,
        string openTailPin,
        string mergeAfterNodeId,
        string mergeAfterPin)
    {
        var graph = EnsureEditableGraph(network);
        if (openTailNodeId.Equals(mergeAfterNodeId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Cannot merge a branch onto itself.");

        var mergeNode = graph.FindNode(mergeAfterNodeId)
            ?? throw new InvalidOperationException($"Merge target node '{mergeAfterNodeId}' not found.");

        if (!PlcPinSchema.IsBooleanFlowOutputPin(mergeNode.Kind, mergeAfterPin))
            throw new InvalidOperationException($"Pin '{mergeAfterPin}' on {mergeNode.Kind} is not a BooleanFlow output pin.");

        bool tailFromRail = openTailNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase);
        if (!tailFromRail)
        {
            var tailNode = graph.FindNode(openTailNodeId)
                ?? throw new InvalidOperationException($"Open branch tail node '{openTailNodeId}' not found.");
            if (!PlcPinSchema.IsBooleanFlowOutputPin(tailNode.Kind, openTailPin))
                throw new InvalidOperationException($"Pin '{openTailPin}' on {tailNode.Kind} is not a BooleanFlow output pin.");
        }

        var existingOuts = graph.GetOutgoingConnections(mergeAfterNodeId, mergeAfterPin).ToList();

        // Nếu phía sau nút đích đã là 1 BranchJunction -> nối thẳng nhánh đang hở vào Junction đó (ConnectPins đã tự rollback khi có chu trình)
        if (existingOuts.Count == 1)
        {
            var nextNode = graph.FindNode(existingOuts[0].ToNodeId);
            if (nextNode is { Kind: LadderElementKind.BranchJunction })
            {
                ConnectPins(network, openTailNodeId, openTailPin, nextNode.Id, PlcPinNames.In);
                return;
            }
        }

        // Kiểm tra tính không chu trình trên bản sao xem trước TRƯỚC khi thay đổi đồ thị thật
        var preview = graph.Clone();
        var previewJunction = new LadderGraphNode
        {
            Kind = LadderElementKind.BranchJunction,
            LayoutColumn = mergeNode.LayoutColumn + 1,
            LayoutRow = mergeNode.LayoutRow
        };
        preview.Nodes.Add(previewJunction);
        foreach (var oldConn in preview.GetOutgoingConnections(mergeAfterNodeId, mergeAfterPin).ToList())
        {
            oldConn.FromNodeId = previewJunction.Id;
            oldConn.FromPin = PlcPinNames.Out;
        }
        preview.AddConnection(mergeAfterNodeId, mergeAfterPin, previewJunction.Id, PlcPinNames.In);
        preview.AddConnection(openTailNodeId, openTailPin, previewJunction.Id, PlcPinNames.In);

        if (!preview.TryTopologicalSort(out _, out _))
            throw new InvalidOperationException($"Closing branch '{openTailNodeId}.{openTailPin}' onto '{mergeAfterNodeId}.{mergeAfterPin}' would create a cycle in the Ladder graph.");

        // Hợp lệ: áp dụng thay đổi vào đồ thị thật
        var junction = new LadderGraphNode
        {
            Kind = LadderElementKind.BranchJunction,
            LayoutColumn = mergeNode.LayoutColumn + 1,
            LayoutRow = mergeNode.LayoutRow
        };
        graph.Nodes.Add(junction);

        // Chuyển các cạnh đi ra cũ của mergeAfterNode sang đi ra từ junction
        foreach (var oldConn in existingOuts)
        {
            oldConn.FromNodeId = junction.Id;
            oldConn.FromPin = PlcPinNames.Out;
        }

        ConnectPins(network, mergeAfterNodeId, mergeAfterPin, junction.Id, PlcPinNames.In);
        ConnectPins(network, openTailNodeId, openTailPin, junction.Id, PlcPinNames.In);
        graph.IncrementStructureVersion();
    }

    /// <summary>
    /// Đổi nhanh loại tiếp điểm tại chỗ (--||--, --|/|--, --|P|--, --|N|--) giữ nguyên Operand, SymbolName và toàn bộ dây nối đồ thị.
    /// Khi đổi sang --|P|-- hoặc --|N|--, tự động cấp phát bit nhớ %M tự do (tránh System/Clock Memory và mọi địa chỉ đã sử dụng).
    /// </summary>
    public static bool SwitchContactKind(LadderGraphNode node, LadderElementKind targetKind, PlcProgramModel? program = null)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!IsSwitchableContact(node.Kind) || !IsSwitchableContact(targetKind))
            return false;

        node.Kind = targetKind;
        if (targetKind is LadderElementKind.EdgePositive or LadderElementKind.EdgeNegative)
        {
            if (string.IsNullOrWhiteSpace(node.GetPinExpression(PlcPinNames.MBit)))
                node.SetPin(PlcPinNames.MBit, AllocateFreeMemoryBit(program));
        }
        else
        {
            node.Pins.Remove(PlcPinNames.MBit);
        }
        return true;
    }

    /// <summary>
    /// Tìm và cấp phát bit nhớ %M đầu tiên chưa được sử dụng trong chương trình (tránh System Memory, Clock Memory, bảng Tags và mọi toán hạng trong các Network).
    /// </summary>
    public static string AllocateFreeMemoryBit(PlcProgramModel? program, int startByte = 10)
    {
        var usedBits = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var reservedBytes = new HashSet<int>();

        void MarkMemoryAddress(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return;
            string norm = PlcAddressHelper.NormalizeAddress(raw.Trim());
            if (!PlcAddressHelper.TryParseAddressParts(norm, out string area, out string operandType, out int byteOff, out int bitOff))
                return;
            if (!area.Equals("M", StringComparison.OrdinalIgnoreCase))
                return;

            if (operandType.Equals("Bit", StringComparison.OrdinalIgnoreCase))
            {
                usedBits.Add($"%M{byteOff}.{bitOff}");
            }
            else if (operandType.Equals("Byte", StringComparison.OrdinalIgnoreCase))
            {
                reservedBytes.Add(byteOff);
            }
            else if (operandType.Equals("Word", StringComparison.OrdinalIgnoreCase))
            {
                reservedBytes.Add(byteOff);
                reservedBytes.Add(byteOff + 1);
            }
            else if (operandType.Equals("DWord", StringComparison.OrdinalIgnoreCase))
            {
                for (int k = 0; k < 4; k++)
                    reservedBytes.Add(byteOff + k);
            }
        }

        void MarkLegacyBranch(LadderBranch? branch)
        {
            if (branch is null) return;
            foreach (var n in branch.Nodes)
            {
                MarkMemoryAddress(n.Address);
                MarkMemoryAddress(n.Param1);
                MarkMemoryAddress(n.Param2);
                MarkMemoryAddress(n.ExtraParam);
                MarkMemoryAddress(n.OutputAddress);
                if (n.ExtraInputs is not null)
                    foreach (var ex in n.ExtraInputs) MarkMemoryAddress(ex);
                if (n.ExtraOutputs is not null)
                    foreach (var ex in n.ExtraOutputs) MarkMemoryAddress(ex);
                if (n.Branches is not null)
                    foreach (var sub in n.Branches) MarkLegacyBranch(sub);
            }
        }

        if (program is not null)
        {
            if (program.EnableSystemMemory)
                reservedBytes.Add(program.SystemMemoryByte);
            if (program.EnableClockMemory)
                reservedBytes.Add(program.ClockMemoryByte);

            foreach (var tag in program.Tags)
                MarkMemoryAddress(tag.Address);

            foreach (var net in program.EnumerateAllNetworks())
            {
                if (net.Graph is not null)
                {
                    foreach (var n in net.Graph.Nodes)
                    {
                        MarkMemoryAddress(n.Operand);
                        foreach (var pin in n.Pins.Values)
                            MarkMemoryAddress(pin.Expression);
                    }
                }
                MarkLegacyBranch(net.MainBranch);
            }
        }
        else
        {
            reservedBytes.Add(0);
            reservedBytes.Add(1);
        }

        int clampedStart = Math.Clamp(startByte, 0, 255);
        for (int pass = 0; pass < 2; pass++)
        {
            int fromByte = pass == 0 ? clampedStart : 0;
            int toByte = pass == 0 ? 255 : clampedStart - 1;
            for (int b = fromByte; b <= toByte; b++)
            {
                if (reservedBytes.Contains(b)) continue;
                for (int bit = 0; bit < 8; bit++)
                {
                    string candidate = $"%M{b}.{bit}";
                    if (!usedBits.Contains(candidate))
                        return candidate;
                }
            }
        }

        return "%M255.7";
    }

    public static bool IsSwitchableContact(LadderElementKind kind) => kind is
        LadderElementKind.ContactNO or
        LadderElementKind.ContactNC or
        LadderElementKind.EdgePositive or
        LadderElementKind.EdgeNegative;

    /// <summary>
    /// Thêm 1 chân đầu vào mở rộng (IN3, IN4...) cho các khối hỗ trợ đa đầu vào (ADD, MUL, MIN, MAX, AND, OR, XOR, MUX).
    /// </summary>
    public static string? AddExtraInputPin(LadderGraphNode node, LadderNetworkGraph? graph = null)
    {
        if (!PlcInstructionCatalog.SupportsMultiInput(node.Kind) || node.Kind == LadderElementKind.Calculate)
            return null;

        int startIdx = node.Kind == LadderElementKind.WordMux ? 2 : 3;
        int nextIdx = startIdx;
        while (node.Pins.ContainsKey($"IN{nextIdx}")) nextIdx++;
        if (nextIdx > 16) return null;

        string pinName = $"IN{nextIdx}";
        node.SetPin(pinName, "0");
        graph?.IncrementStructureVersion();
        return pinName;
    }

    /// <summary>
    /// Thêm 1 chân đầu ra mở rộng (OUT2, OUT3...) cho khối MOVE.
    /// </summary>
    public static string? AddExtraOutputPin(LadderGraphNode node, LadderNetworkGraph? graph = null)
    {
        if (!PlcInstructionCatalog.SupportsMultiOutput(node.Kind))
            return null;

        int nextIdx = 2;
        while (node.Pins.ContainsKey($"OUT{nextIdx}")) nextIdx++;
        if (nextIdx > 16) return null;

        string pinName = $"OUT{nextIdx}";
        node.SetPin(pinName, "%MW6");
        graph?.IncrementStructureVersion();
        return pinName;
    }
}
