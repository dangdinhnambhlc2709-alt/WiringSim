using WiringSim.Models.Enums;

namespace WiringSim.Models.Plc;

public enum CloseTargetKind
{
    InputPin = 0,
    AfterOutputPin = 1,
    WireSplit = 2
}

/// <summary>
/// Điểm đích hợp lệ để thả đóng nhánh song song (chân BooleanFlow vào, sau chân BooleanFlow ra, hoặc cắt giữa một đoạn dây).
/// Dùng struct để đạt Zero-GC khi thu thập và hit-test theo khung hình 60-120 FPS.
/// </summary>
public readonly record struct CloseTarget(
    CloseTargetKind Kind,
    string TargetNodeId,
    string TargetPin,
    string? ConnectionId,
    SimPoint AnchorPoint);

/// <summary>
/// Kết quả kiểm tra tính hợp lệ của thao tác đóng nhánh song song (không tạo chu trình, không tự nối, không nối tắt RAIL -&gt; BranchJunction).
/// </summary>
public readonly record struct CloseValidateResult(
    bool IsValid,
    string? RejectReason = null);

/// <summary>
/// Dịch vụ đóng nhánh kéo-thả dùng chung (Zero-GC) cho cả Windows (WPF) và Android (Avalonia):
/// - Thu thập các điểm đích đóng nhánh hợp lệ vào buffer tái sử dụng.
/// - Kiểm tra toàn vẹn DAG (tự nối, RAIL -&gt; BranchJunction, hậu duệ, chu trình trên bản sao).
/// - Tính đường gấp khúc vuông góc xem trước tại chỗ vào mảng 4 phần tử.
/// - Điều phối thực thi đóng nhánh vào đồ thị chuẩn.
/// </summary>
public static class LadderBranchCloseService
{
    /// <summary>
    /// Thu thập toàn bộ điểm đích hợp lệ (chân BooleanFlow vào, sau chân BooleanFlow ra, và trung điểm dây không từ RAIL hay tailNodeId)
    /// vào <paramref name="reuseBuffer"/> để tái sử dụng bộ nhớ.
    /// </summary>
    public static void CollectTargets(
        LadderNetworkGraph graph,
        LadderNetworkLayout layout,
        string tailNodeId,
        string tailPin,
        List<CloseTarget> reuseBuffer)
    {
        ArgumentNullException.ThrowIfNull(reuseBuffer);
        reuseBuffer.Clear();
        if (graph is null || layout is null || string.IsNullOrWhiteSpace(tailNodeId))
            return;

        // 1. Thu thập các chân BooleanFlow vào & sau chân BooleanFlow ra trên từng nút
        var nodes = layout.Nodes;
        for (int i = 0; i < nodes.Count; i++)
        {
            var nl = nodes[i];
            if (nl.Node.Kind == LadderElementKind.OpenBranchStub)
                continue;
            if (nl.Node.Id.Equals(tailNodeId, StringComparison.OrdinalIgnoreCase))
                continue;

            var leftPins = nl.LeftPins;
            for (int p = 0; p < leftPins.Count; p++)
            {
                var pin = leftPins[p];
                if (pin.Category != PlcPinCategory.BooleanFlow ||
                    pin.Direction != PlcPinDirection.Input ||
                    !pin.AllowBranchWiring)
                    continue;

                var candidate = new CloseTarget(
                    CloseTargetKind.InputPin,
                    nl.Node.Id,
                    pin.PinName,
                    null,
                    new SimPoint(pin.AnchorX, pin.AnchorY));

                if (Validate(graph, tailNodeId, tailPin, in candidate).IsValid)
                    reuseBuffer.Add(candidate);
            }

            if (nl.Node.Kind != LadderElementKind.BranchJunction)
            {
                var rightPins = nl.RightPins;
                for (int p = 0; p < rightPins.Count; p++)
                {
                    var pin = rightPins[p];
                    if (pin.Category != PlcPinCategory.BooleanFlow ||
                        pin.Direction != PlcPinDirection.Output ||
                        !pin.AllowBranchWiring)
                        continue;

                    var candidate = new CloseTarget(
                        CloseTargetKind.AfterOutputPin,
                        nl.Node.Id,
                        pin.PinName,
                        null,
                        new SimPoint(pin.AnchorX, pin.AnchorY));

                    if (Validate(graph, tailNodeId, tailPin, in candidate).IsValid)
                        reuseBuffer.Add(candidate);
                }
            }
        }

        // 2. Thu thập trung điểm các đoạn dây hợp lệ (không xuất phát từ RAIL hay từ/tới tailNodeId)
        var wires = layout.Wires;
        for (int i = 0; i < wires.Count; i++)
        {
            var wire = wires[i];
            var conn = wire.Connection;
            if (conn.FromNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase))
                continue;
            if (conn.FromNodeId.Equals(tailNodeId, StringComparison.OrdinalIgnoreCase) ||
                conn.ToNodeId.Equals(tailNodeId, StringComparison.OrdinalIgnoreCase))
                continue;

            var toNode = graph.FindNode(conn.ToNodeId);
            if (toNode is null || toNode.Kind == LadderElementKind.OpenBranchStub)
                continue;

            var candidate = new CloseTarget(
                CloseTargetKind.WireSplit,
                conn.ToNodeId,
                conn.ToPin,
                conn.Id,
                wire.MidPoint);

            if (Validate(graph, tailNodeId, tailPin, in candidate).IsValid)
                reuseBuffer.Add(candidate);
        }
    }

    /// <summary>
    /// Kiểm tra hợp lệ cho một mục tiêu đóng nhánh: tự nối, cấm RAIL -&gt; BranchJunction, kiểm tra hậu duệ và kiểm tra chu trình trên bản sao.
    /// </summary>
    public static CloseValidateResult Validate(
        LadderNetworkGraph graph,
        string tailNodeId,
        string tailPin,
        in CloseTarget target)
    {
        if (graph is null || string.IsNullOrWhiteSpace(tailNodeId))
            return new CloseValidateResult(false, "Invalid graph or tail node.");

        bool tailIsRail = tailNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase);
        LadderGraphNode? tailNode = tailIsRail ? null : graph.FindNode(tailNodeId);
        if (!tailIsRail && tailNode is null)
            return new CloseValidateResult(false, "Tail node not found.");

        string effectiveFromId;
        string effectiveFromPin;
        bool effectiveFromRail;
        string? stubIdToRemove = null;

        if (!tailIsRail && tailNode!.Kind == LadderElementKind.OpenBranchStub)
        {
            LadderConnection? stubInc = FindIncomingPinConnection(graph, tailNode.Id, PlcPinNames.In);
            if (stubInc is null)
                return new CloseValidateResult(false, "OpenBranchStub has no incoming connection.");

            effectiveFromId = stubInc.FromNodeId;
            effectiveFromPin = stubInc.FromPin;
            effectiveFromRail = effectiveFromId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase);
            stubIdToRemove = tailNode.Id;
        }
        else if (tailIsRail)
        {
            effectiveFromId = LadderNetworkGraph.PowerRailNodeId;
            effectiveFromPin = PlcPinNames.Out;
            effectiveFromRail = true;
        }
        else
        {
            if (!PlcPinSchema.IsBooleanFlowOutputPin(tailNode!.Kind, tailPin))
                return new CloseValidateResult(false, "Tail pin is not a valid BooleanFlow output pin.");

            effectiveFromId = tailNode.Id;
            effectiveFromPin = tailPin;
            effectiveFromRail = false;
        }

        switch (target.Kind)
        {
            case CloseTargetKind.InputPin:
            {
                if (string.IsNullOrWhiteSpace(target.TargetNodeId))
                    return new CloseValidateResult(false, "Target node id is empty.");

                if (target.TargetNodeId.Equals(tailNodeId, StringComparison.OrdinalIgnoreCase) ||
                    target.TargetNodeId.Equals(effectiveFromId, StringComparison.OrdinalIgnoreCase))
                    return new CloseValidateResult(false, "Self-loop is not allowed.");

                var dstNode = graph.FindNode(target.TargetNodeId);
                if (dstNode is null || dstNode.Kind == LadderElementKind.OpenBranchStub)
                    return new CloseValidateResult(false, "Target node not found.");

                if (!PlcPinSchema.IsBooleanFlowInputPin(dstNode.Kind, target.TargetPin))
                    return new CloseValidateResult(false, "Target pin is not a BooleanFlow input pin.");

                if (effectiveFromRail && dstNode.Kind == LadderElementKind.BranchJunction)
                    return new CloseValidateResult(false, "Direct connection from RAIL to BranchJunction is forbidden.");

                if (graph.HasConnection(effectiveFromId, effectiveFromPin, dstNode.Id, target.TargetPin))
                    return new CloseValidateResult(false, "Connection already exists.");

                // Kiểm tra nhanh hậu duệ trước khi clone: nếu effectiveFromId đi tới được từ dstNode -> nối sẽ tạo chu trình
                if (!effectiveFromRail && IsDescendantOrSelf(graph, dstNode.Id, effectiveFromId))
                    return new CloseValidateResult(false, "Connection would introduce a cycle.");

                var preview = graph.Clone();
                if (stubIdToRemove is not null)
                    RemoveNodeAndEdges(preview, stubIdToRemove);
                preview.AddConnection(effectiveFromId, effectiveFromPin, dstNode.Id, target.TargetPin);
                if (!preview.TryTopologicalSort(out _, out _))
                    return new CloseValidateResult(false, "Connection would introduce a cycle.");

                return new CloseValidateResult(true);
            }

            case CloseTargetKind.AfterOutputPin:
            {
                if (string.IsNullOrWhiteSpace(target.TargetNodeId))
                    return new CloseValidateResult(false, "Target node id is empty.");

                if (target.TargetNodeId.Equals(tailNodeId, StringComparison.OrdinalIgnoreCase) ||
                    target.TargetNodeId.Equals(effectiveFromId, StringComparison.OrdinalIgnoreCase))
                    return new CloseValidateResult(false, "Self-loop is not allowed.");

                if (effectiveFromRail)
                    return new CloseValidateResult(false, "Direct merge from RAIL into BranchJunction is forbidden.");

                var dstNode = graph.FindNode(target.TargetNodeId);
                if (dstNode is null || dstNode.Kind is LadderElementKind.OpenBranchStub or LadderElementKind.BranchJunction)
                    return new CloseValidateResult(false, "Target node is not valid for after-output merge.");

                if (!PlcPinSchema.IsBooleanFlowOutputPin(dstNode.Kind, target.TargetPin))
                    return new CloseValidateResult(false, "Target pin is not a BooleanFlow output pin.");

                if (IsDescendantOrSelf(graph, dstNode.Id, effectiveFromId))
                    return new CloseValidateResult(false, "Closing branch onto an ancestor would create a cycle.");

                if (!LadderGraphEditorService.TryPreviewMergeAfterOutputPin(
                        graph, effectiveFromId, effectiveFromPin, dstNode.Id, target.TargetPin, stubIdToRemove))
                    return new CloseValidateResult(false, "Closing branch would introduce a cycle.");

                return new CloseValidateResult(true);
            }

            case CloseTargetKind.WireSplit:
            {
                if (string.IsNullOrWhiteSpace(target.ConnectionId))
                    return new CloseValidateResult(false, "Target connection id is empty.");

                if (effectiveFromRail)
                    return new CloseValidateResult(false, "Direct connection from RAIL to BranchJunction is forbidden.");

                var conn = FindConnectionById(graph, target.ConnectionId);
                if (conn is null)
                    return new CloseValidateResult(false, "Target connection not found.");

                if (conn.FromNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase))
                    return new CloseValidateResult(false, "Cannot split a wire originating directly from RAIL.");

                if (conn.FromNodeId.Equals(tailNodeId, StringComparison.OrdinalIgnoreCase) ||
                    conn.ToNodeId.Equals(tailNodeId, StringComparison.OrdinalIgnoreCase) ||
                    conn.FromNodeId.Equals(effectiveFromId, StringComparison.OrdinalIgnoreCase) ||
                    conn.ToNodeId.Equals(effectiveFromId, StringComparison.OrdinalIgnoreCase))
                    return new CloseValidateResult(false, "Self-loop or adjacent self-split is not allowed.");

                var nodeA = graph.FindNode(conn.FromNodeId);
                var nodeB = graph.FindNode(conn.ToNodeId);
                if (nodeA is null || nodeB is null || nodeB.Kind == LadderElementKind.OpenBranchStub)
                    return new CloseValidateResult(false, "Wire endpoints are invalid.");

                if (IsDescendantOrSelf(graph, nodeB.Id, effectiveFromId))
                    return new CloseValidateResult(false, "Splitting wire would introduce a cycle.");

                var preview = graph.Clone();
                if (stubIdToRemove is not null)
                    RemoveNodeAndEdges(preview, stubIdToRemove);

                var pConn = FindConnectionById(preview, target.ConnectionId);
                if (pConn is null)
                    return new CloseValidateResult(false, "Target connection not found in preview.");

                if (nodeB.Kind == LadderElementKind.BranchJunction)
                {
                    preview.AddConnection(effectiveFromId, effectiveFromPin, nodeB.Id, PlcPinNames.In);
                }
                else
                {
                    preview.Connections.Remove(pConn);
                    var pJunc = new LadderGraphNode
                    {
                        Kind = LadderElementKind.BranchJunction,
                        LayoutColumn = nodeA.LayoutColumn + 1,
                        LayoutRow = nodeA.LayoutRow
                    };
                    preview.Nodes.Add(pJunc);
                    preview.AddConnection(pConn.FromNodeId, pConn.FromPin, pJunc.Id, PlcPinNames.In);
                    preview.AddConnection(effectiveFromId, effectiveFromPin, pJunc.Id, PlcPinNames.In);
                    preview.AddConnection(pJunc.Id, PlcPinNames.Out, pConn.ToNodeId, pConn.ToPin);
                }

                if (!preview.TryTopologicalSort(out _, out _))
                    return new CloseValidateResult(false, "Splitting wire would introduce a cycle.");

                return new CloseValidateResult(true);
            }

            default:
                return new CloseValidateResult(false, "Unsupported target kind.");
        }
    }

    /// <summary>
    /// Tính 4 điểm đường gấp khúc vuông góc xem trước (Orthogonal Preview Polyline) tại chỗ vào mảng 4 phần tử truyền vào (Zero-GC).
    /// </summary>
    public static void BuildPreviewPoints(SimPoint anchor, SimPoint cursor, SimPoint[] reuseBuffer4)
    {
        ArgumentNullException.ThrowIfNull(reuseBuffer4);
        if (reuseBuffer4.Length < 4)
            throw new ArgumentException("Preview point buffer must have length >= 4.", nameof(reuseBuffer4));

        double midX = (anchor.X + cursor.X) * 0.5;
        reuseBuffer4[0] = anchor;
        reuseBuffer4[1] = new SimPoint(midX, anchor.Y);
        reuseBuffer4[2] = new SimPoint(midX, cursor.Y);
        reuseBuffer4[3] = cursor;
    }

    /// <summary>
    /// Điều phối thực thi đóng nhánh vào đồ thị thông qua các API chuẩn của <see cref="LadderGraphEditorService"/>.
    /// </summary>
    public static bool ApplyClose(
        LadderNetwork network,
        string tailNodeId,
        string tailPin,
        in CloseTarget target)
    {
        var graph = LadderGraphEditorService.EnsureEditableGraph(network);
        var check = Validate(graph, tailNodeId, tailPin, in target);
        if (!check.IsValid)
            return false;

        var tailNode = graph.FindNode(tailNodeId);
        bool isStub = tailNode is { Kind: LadderElementKind.OpenBranchStub };

        switch (target.Kind)
        {
            case CloseTargetKind.InputPin:
                if (isStub)
                    return LadderGraphEditorService.CloseEmptyBranch(network, tailNodeId, target.TargetNodeId, target.TargetPin, isAfterOutputPin: false);

                LadderGraphEditorService.ConnectPins(network, tailNodeId, tailPin, target.TargetNodeId, target.TargetPin);
                return true;

            case CloseTargetKind.AfterOutputPin:
                if (isStub)
                    return LadderGraphEditorService.CloseEmptyBranch(network, tailNodeId, target.TargetNodeId, target.TargetPin, isAfterOutputPin: true);

                LadderGraphEditorService.CloseOpenBranchAfterOutputPin(network, tailNodeId, tailPin, target.TargetNodeId, target.TargetPin);
                return true;

            case CloseTargetKind.WireSplit:
                if (string.IsNullOrWhiteSpace(target.ConnectionId))
                    return false;
                return LadderGraphEditorService.CloseOpenBranchOntoConnection(network, tailNodeId, tailPin, target.ConnectionId);

            default:
                return false;
        }
    }

    private static LadderConnection? FindIncomingPinConnection(LadderNetworkGraph graph, string nodeId, string pinName)
    {
        var conns = graph.Connections;
        for (int i = 0; i < conns.Count; i++)
        {
            var c = conns[i];
            if (c.ToNodeId.Equals(nodeId, StringComparison.OrdinalIgnoreCase) &&
                c.ToPin.Equals(pinName, StringComparison.OrdinalIgnoreCase))
                return c;
        }
        return null;
    }

    private static LadderConnection? FindConnectionById(LadderNetworkGraph graph, string connectionId)
    {
        var conns = graph.Connections;
        for (int i = 0; i < conns.Count; i++)
        {
            if (conns[i].Id.Equals(connectionId, StringComparison.OrdinalIgnoreCase))
                return conns[i];
        }
        return null;
    }

    private static void RemoveNodeAndEdges(LadderNetworkGraph graph, string nodeId)
    {
        graph.Connections.RemoveAll(c =>
            c.FromNodeId.Equals(nodeId, StringComparison.OrdinalIgnoreCase) ||
            c.ToNodeId.Equals(nodeId, StringComparison.OrdinalIgnoreCase));
        graph.Nodes.RemoveAll(n => n.Id.Equals(nodeId, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsDescendantOrSelf(LadderNetworkGraph graph, string startNodeId, string searchNodeId)
    {
        if (startNodeId.Equals(searchNodeId, StringComparison.OrdinalIgnoreCase))
            return true;

        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { startNodeId };
        var stack = new Stack<string>();
        stack.Push(startNodeId);
        var conns = graph.Connections;

        while (stack.Count > 0)
        {
            string cur = stack.Pop();
            for (int i = 0; i < conns.Count; i++)
            {
                var c = conns[i];
                if (!c.FromNodeId.Equals(cur, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (c.ToNodeId.Equals(searchNodeId, StringComparison.OrdinalIgnoreCase))
                    return true;
                if (visited.Add(c.ToNodeId))
                    stack.Push(c.ToNodeId);
            }
        }

        return false;
    }
}
