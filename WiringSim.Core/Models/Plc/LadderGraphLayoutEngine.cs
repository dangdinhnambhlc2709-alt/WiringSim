using WiringSim.Models.Enums;

namespace WiringSim.Models.Plc;

public enum LadderPinVisualSide
{
    Left = 0,
    Right = 1
}

/// <summary>
/// Tọa độ neo 2D của một chân (Pin) trên nút đồ thị Ladder trong không gian Canvas của Network.
/// </summary>
public sealed record LadderPinLayout(
    string NodeId,
    string PinName,
    PlcPinDirection Direction,
    PlcPinCategory Category,
    LadderPinVisualSide Side,
    double AnchorX,
    double AnchorY,
    double StubEndX,
    bool IsRequired,
    bool AllowBranchWiring);

/// <summary>
/// Khung bố cục 2D của một phần tử Ladder (Tiếp điểm, Cuộn hút, Khối hàm nhiều chân, hoặc BranchJunction).
/// </summary>
public sealed class LadderNodeLayout
{
    public required LadderGraphNode Node { get; init; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public double PrimaryFlowY { get; set; }
    public bool IsInlineGlyph { get; set; }
    public bool IsJunction { get; set; }
    public bool IsRightAlignedOutput { get; set; }
    public int Column { get; set; }
    public int Row { get; set; }

    public List<LadderPinLayout> LeftPins { get; } = new();
    public List<LadderPinLayout> RightPins { get; } = new();

    public LadderPinLayout? FindPin(string pinName) =>
        LeftPins.FirstOrDefault(p => p.PinName.Equals(pinName, StringComparison.OrdinalIgnoreCase))
        ?? RightPins.FirstOrDefault(p => p.PinName.Equals(pinName, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Đường dây vuông góc (Orthogonal Polyline) nối hai chân BooleanFlow trong đồ thị Network.
/// </summary>
public sealed record LadderWireLayout(
    LadderConnection Connection,
    IReadOnlyList<SimPoint> Points,
    SimPoint MidPoint);

/// <summary>
/// Điểm neo nút mũi tên "Đóng nhánh" (Close Branch Arrow — giống Ảnh 5 &amp; 6 TIA Portal) cho nhánh đang hở.
/// </summary>
public sealed record LadderOpenBranchAnchor(
    string TailNodeId,
    string TailPin,
    double X,
    double Y);

/// <summary>
/// Kết quả bố cục 2D hoàn chỉnh của một Network Ladder — dùng chung 100% giữa Windows (WPF) và Mobile/Android (Avalonia).
/// </summary>
public sealed class LadderNetworkLayout
{
    public double Width { get; set; }
    public double Height { get; set; }
    public double RailX { get; set; } = 16.0;
    public double RailTopY { get; set; } = 10.0;
    public double RailBottomY { get; set; } = 90.0;

    public List<LadderNodeLayout> Nodes { get; } = new();
    public List<LadderWireLayout> Wires { get; } = new();
    public List<LadderOpenBranchAnchor> OpenBranches { get; } = new();

    public Dictionary<string, LadderNodeLayout> NodeMap { get; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Bộ tính toán bố cục 2D trực giao (Orthogonal 2D Layout Engine) chuẩn Siemens TIA Portal dùng chung cho cả WPF và Avalonia:
/// - Thanh nguồn trái liền mạch (Power Rail).
/// - Khối hàm hộp đứng nhiều chân (RS, SR, TON/TOF/TP/TONR, CTU/CTD/CTUD, ADD/SUB/MUL/DIV, MOVE, CMP...) với nhãn tham số đặt gọn bên ngoài chân cam.
/// - Tiếp điểm / cuộn hút nội dòng căn đều, cuộn hút cuối nhánh căn phải đẹp mắt, tự động định tuyến dây trực giao tránh chồng chéo.
/// - Tự động phát hiện các nhánh đang hở để đặt nút mũi tên đóng nhánh (Close Branch) giống TIA Portal.
/// </summary>
public static class LadderGraphLayoutEngine
{
    public const double RailX = 16.0;
    public const double TopPadding = 22.0;
    public const double BottomPadding = 26.0;
    public const double RightPadding = 34.0;

    public const double InlineWidth = 86.0;
    public const double InlineHeight = 46.0;
    public const double InlineWireOffsetY = 34.0;

    public const double BoxWidth = 108.0;
    public const double BoxHeaderHeight = 40.0;
    public const double BoxPinRowHeight = 26.0;
    public const double BoxBottomPad = 8.0;
    public const double ParamStubLength = 18.0;
    public const double LeftParamGutter = 92.0;
    public const double RightParamGutter = 92.0;
    public const double HorizontalGap = 38.0;
    public const double VerticalGap = 24.0;
    public const double TopAddressMargin = 38.0; // Chỗ cho %DB1 / "T1" / Thẻ giá trị Online T#0MS

    public static bool IsRightAlignedTerminalOutput(LadderElementKind kind) => kind is
        LadderElementKind.CoilOut or LadderElementKind.CoilNegate or
        LadderElementKind.CoilSet or LadderElementKind.CoilReset or
        LadderElementKind.CoilEdgePositive or LadderElementKind.CoilEdgeNegative or
        LadderElementKind.CoilTP or LadderElementKind.CoilTON or
        LadderElementKind.CoilTOF or LadderElementKind.CoilTONR or
        LadderElementKind.CoilRT or LadderElementKind.CoilPT or
        LadderElementKind.SetBitField or LadderElementKind.ResetBitField or
        LadderElementKind.Jump or LadderElementKind.JumpNot or LadderElementKind.Return;

    public static LadderNetworkLayout ComputeLayout(LadderNetworkGraph graph, double minCanvasWidth = 720.0)
    {
        var layout = new LadderNetworkLayout { RailX = RailX };
        if (graph is null || graph.IsEmpty)
        {
            layout.Width = Math.Max(minCanvasWidth, 420.0);
            layout.Height = 96.0;
            layout.RailTopY = 12.0;
            layout.RailBottomY = 82.0;
            return layout;
        }

        if (!graph.TryTopologicalSort(out var sorted, out _))
            sorted = graph.Nodes.ToList();

        var incomingByNode = new Dictionary<string, List<LadderConnection>>(StringComparer.OrdinalIgnoreCase);
        var outgoingByNode = new Dictionary<string, List<LadderConnection>>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in sorted)
        {
            incomingByNode[n.Id] = new List<LadderConnection>();
            outgoingByNode[n.Id] = new List<LadderConnection>();
        }

        foreach (var c in graph.Connections)
        {
            if (incomingByNode.TryGetValue(c.ToNodeId, out var inList)) inList.Add(c);
            if (!c.FromNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase) &&
                outgoingByNode.TryGetValue(c.FromNodeId, out var outList))
                outList.Add(c);
        }

        // 1. Tính kích thước sơ bộ & phân loại pin cho từng nút
        var nodeLayouts = new List<LadderNodeLayout>(sorted.Count);
        foreach (var node in sorted)
        {
            var nl = MeasureNode(node, outgoingByNode[node.Id].Count == 0);
            nodeLayouts.Add(nl);
            layout.Nodes.Add(nl);
            layout.NodeMap[node.Id] = nl;
        }

        // 2. Tính cột (Column) theo đường đi dài nhất từ PowerRail
        int maxNonTerminalCol = 0;
        foreach (var nl in nodeLayouts)
        {
            int col = 0;
            foreach (var inc in incomingByNode[nl.Node.Id])
            {
                if (!inc.FromNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase) &&
                    layout.NodeMap.TryGetValue(inc.FromNodeId, out var srcNl))
                {
                    col = Math.Max(col, srcNl.Column + 1);
                }
            }
            nl.Column = col;
            if (!nl.IsRightAlignedOutput && col > maxNonTerminalCol)
                maxNonTerminalCol = col;
        }

        // Căn cột cho các cuộn hút cuối nhánh (chỉ căn phải khi có ít nhất 1 phần tử điều kiện/hàm phía trước)
        int terminalCol = Math.Max(maxNonTerminalCol + 1, 2);
        foreach (var nl in nodeLayouts)
        {
            if (nl.IsRightAlignedOutput && nl.Column < terminalCol)
                nl.Column = terminalCol;
        }

        // 3. Tính tọa độ X theo bề rộng thực tế lớn nhất của mỗi cột (tính cả lề nhãn tham số trái/phải của hộp hàm)
        var colLeftMargin = new Dictionary<int, double>();
        var colBoxWidth = new Dictionary<int, double>();
        var colRightMargin = new Dictionary<int, double>();

        foreach (var nl in nodeLayouts)
        {
            int c = nl.Column;
            double lm = nl.LeftPins.Any(p => p.Category == PlcPinCategory.ValueParameter) ? LeftParamGutter : 0.0;
            double rm = nl.RightPins.Any(p => p.Category == PlcPinCategory.ValueParameter) ? RightParamGutter : 0.0;
            colLeftMargin[c] = Math.Max(colLeftMargin.GetValueOrDefault(c), lm);
            colBoxWidth[c] = Math.Max(colBoxWidth.GetValueOrDefault(c), nl.Width);
            colRightMargin[c] = Math.Max(colRightMargin.GetValueOrDefault(c), rm);
        }

        var distinctCols = colBoxWidth.Keys.OrderBy(c => c).ToList();
        var colX = new Dictionary<int, double>();
        double curX = RailX + 34.0;
        foreach (int c in distinctCols)
        {
            curX += colLeftMargin[c];
            colX[c] = curX;
            curX += colBoxWidth[c] + colRightMargin[c] + HorizontalGap;
        }

        // Kéo cột cuộn hút cuối nhánh sang sát lề phải viewport (tràn viền giống TIA Portal Ảnh 1–4)
        double naturalWidth = Math.Max(curX + RightPadding, minCanvasWidth);
        if (distinctCols.Count > 1 &&
            nodeLayouts.Any(n => n.IsRightAlignedOutput) &&
            distinctCols[^1] == terminalCol)
        {
            double desiredTermX = naturalWidth - RightPadding - colBoxWidth[terminalCol] - 28.0;
            if (desiredTermX > colX[terminalCol])
                colX[terminalCol] = desiredTermX;
        }

        foreach (var nl in nodeLayouts)
            nl.X = colX[nl.Column];

        // 4. Tính tọa độ Y trực giao tránh chồng chéo, giữ nhánh chính nằm ngang thẳng hàng & nhánh song song rơi xuống gọn gàng
        var colBottomY = new Dictionary<int, double>();
        var assignedFlowY = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        // Sắp xếp duyệt theo nhánh chính trước để đảm bảo nhánh đầu tiên (Row 0) nằm trên cùng
        var orderedForY = nodeLayouts
            .OrderBy(n => n.Column)
            .ThenBy(n => n.Node.LayoutRow)
            .ToList();

        double GetMinAllowedTopForNode(LadderNodeLayout nl)
        {
            double minTop = TopPadding + TopAddressMargin;
            // Kiểm tra khoảng cột [Column] (và lân cận nếu có lề nhãn tham số) để không bao giờ đè nhau
            if (colBottomY.TryGetValue(nl.Column, out double existingBottom))
                minTop = Math.Max(minTop, existingBottom + VerticalGap + TopAddressMargin);
            return minTop;
        }

        // Lưu xem đầu ra (srcNodeId, srcPin) đã gán đứa con đầu tiên nằm ngang cùng hàng hay chưa
        var primaryLineTaken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var nl in orderedForY)
        {
            var inc = incomingByNode[nl.Node.Id];
            double desiredPrimaryFlowY = -1.0;

            if (inc.Count > 0)
            {
                // Ưu tiên bám theo đường dây vào chân chính (primary input pin)
                string primaryIn = PlcPinSchema.GetPrimaryFlowInputPin(nl.Node.Kind);
                var mainEdge = inc.FirstOrDefault(c => c.ToPin.Equals(primaryIn, StringComparison.OrdinalIgnoreCase)) ?? inc[0];
                string srcKey = $"{mainEdge.FromNodeId}:{mainEdge.FromPin}";

                if (mainEdge.FromNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase))
                {
                    // Nhánh bắt đầu từ PowerRail: nếu hàng đầu chưa dùng thì đặt ở trên cùng, ngược lại rơi xuống dưới toàn bộ khối trước đó
                    double globalBottom = colBottomY.Count > 0 ? colBottomY.Values.Max() : TopPadding;
                    double targetTop = primaryLineTaken.Add(srcKey)
                        ? TopPadding + TopAddressMargin
                        : globalBottom + VerticalGap + TopAddressMargin;
                    desiredPrimaryFlowY = targetTop + GetPrimaryFlowLocalOffsetY(nl);
                }
                else if (layout.NodeMap.TryGetValue(mainEdge.FromNodeId, out var srcNl))
                {
                    var outPinLayout = srcNl.FindPin(mainEdge.FromPin);
                    double srcPinY = outPinLayout is not null ? outPinLayout.AnchorY : srcNl.PrimaryFlowY;

                    if (primaryLineTaken.Add(srcKey))
                    {
                        // Con đầu tiên của (srcNode, srcPin): đi thẳng ngang cùng cao độ Y
                        desiredPrimaryFlowY = srcPinY;
                    }
                    else
                    {
                        // Nhánh rẽ song song thứ 2, 3... từ cùng 1 chân ra: rơi xuống dưới vùng đang chiếm dụng!
                        double occupiedBelow = srcNl.Y + srcNl.Height;
                        foreach (var kv in colBottomY)
                        {
                            if (kv.Key >= nl.Column)
                                occupiedBelow = Math.Max(occupiedBelow, kv.Value);
                        }
                        double targetTop = occupiedBelow + VerticalGap + TopAddressMargin;
                        desiredPrimaryFlowY = targetTop + GetPrimaryFlowLocalOffsetY(nl);
                    }
                }
            }

            double localFlowOff = GetPrimaryFlowLocalOffsetY(nl);
            double minTop = GetMinAllowedTopForNode(nl);
            double computedTop = desiredPrimaryFlowY > 0 ? Math.Max(minTop, desiredPrimaryFlowY - localFlowOff) : minTop;

            nl.Y = computedTop;
            nl.PrimaryFlowY = nl.Y + localFlowOff;
            assignedFlowY[nl.Node.Id] = nl.PrimaryFlowY;

            // Cập nhật lại tọa độ tuyệt đối của tất cả Pin trên nút này
            FinalizePinCoordinates(nl);

            double nodeBottom = nl.Y + nl.Height;
            colBottomY[nl.Column] = Math.Max(colBottomY.GetValueOrDefault(nl.Column), nodeBottom);
        }

        // Căn lại các nhánh nguồn phụ nối trực tiếp vào chân Boolean phụ (VD: RS.S1, SR.R1, TONR.R, CTU.R, CTUD.CD/LD)
        // nếu nhánh phụ chỉ có 1 nút độc lập bắt nguồn từ PowerRail và chưa bị va chạm
        foreach (var nl in nodeLayouts)
        {
            if (nl.IsInlineGlyph || nl.IsJunction) continue;
            string primaryIn = PlcPinSchema.GetPrimaryFlowInputPin(nl.Node.Kind);
            foreach (var pin in nl.LeftPins.Where(p => p.Category == PlcPinCategory.BooleanFlow && !p.PinName.Equals(primaryIn, StringComparison.OrdinalIgnoreCase)))
            {
                var pinInEdges = incomingByNode[nl.Node.Id]
                    .Where(c => c.ToPin.Equals(pin.PinName, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (pinInEdges.Count == 1 &&
                    layout.NodeMap.TryGetValue(pinInEdges[0].FromNodeId, out var feeder) &&
                    outgoingByNode[feeder.Node.Id].Count == 1 &&
                    incomingByNode[feeder.Node.Id].All(c => c.FromNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase)))
                {
                    double targetY = pin.AnchorY - GetPrimaryFlowLocalOffsetY(feeder);
                    if (targetY > feeder.Y)
                    {
                        bool overlapsAny = nodeLayouts.Any(other =>
                            other != feeder &&
                            other.Column == feeder.Column &&
                            !(targetY + feeder.Height + 12 < other.Y || targetY > other.Y + other.Height + 12));
                        if (!overlapsAny)
                        {
                            feeder.Y = targetY;
                            feeder.PrimaryFlowY = feeder.Y + GetPrimaryFlowLocalOffsetY(feeder);
                            FinalizePinCoordinates(feeder);
                        }
                    }
                }
            }
        }

        // 5. Định tuyến toàn bộ dây dẫn trực giao (Orthogonal Polyline Routing)
        var trunkXBySourcePin = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        foreach (var conn in graph.Connections)
        {
            if (!layout.NodeMap.TryGetValue(conn.ToNodeId, out var dstNl)) continue;
            var dstPin = dstNl.FindPin(conn.ToPin);
            if (dstPin is null) continue;

            SimPoint pEnd = new(dstPin.AnchorX, dstPin.AnchorY);
            SimPoint pStart;
            double branchTrunkX;

            if (conn.FromNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase))
            {
                pStart = new SimPoint(RailX, pEnd.Y);
                var pts = new List<SimPoint> { pStart, pEnd };
                layout.Wires.Add(new LadderWireLayout(conn, pts, new SimPoint((pStart.X + pEnd.X) * 0.5, pStart.Y)));
                continue;
            }

            if (!layout.NodeMap.TryGetValue(conn.FromNodeId, out var srcNl)) continue;
            var srcPin = srcNl.FindPin(conn.FromPin);
            if (srcPin is null) continue;

            pStart = new SimPoint(srcPin.AnchorX, srcPin.AnchorY);
            string srcKey = $"{conn.FromNodeId}:{conn.FromPin}";

            if (Math.Abs(pStart.Y - pEnd.Y) < 1.5)
            {
                var pts = new List<SimPoint> { pStart, pEnd };
                layout.Wires.Add(new LadderWireLayout(conn, pts, new SimPoint((pStart.X + pEnd.X) * 0.5, pStart.Y)));
            }
            else
            {
                if (!trunkXBySourcePin.TryGetValue(srcKey, out branchTrunkX))
                {
                    double srcRightClear = srcPin.AnchorX + (srcNl.RightPins.Any(p => p.Category == PlcPinCategory.ValueParameter) ? RightParamGutter * 0.72 : 18.0);
                    double dstLeftClear = dstPin.AnchorX - (dstNl.LeftPins.Any(p => p.Category == PlcPinCategory.ValueParameter) ? LeftParamGutter * 0.78 : 18.0);
                    branchTrunkX = dstLeftClear > srcRightClear
                        ? srcRightClear + Math.Min(16.0, (dstLeftClear - srcRightClear) * 0.45)
                        : (pStart.X + pEnd.X) * 0.5;
                    trunkXBySourcePin[srcKey] = branchTrunkX;
                }

                var pts = new List<SimPoint>
                {
                    pStart,
                    new(branchTrunkX, pStart.Y),
                    new(branchTrunkX, pEnd.Y),
                    pEnd
                };
                var mid = new SimPoint(branchTrunkX, (pStart.Y + pEnd.Y) * 0.5);
                layout.Wires.Add(new LadderWireLayout(conn, pts, mid));
            }
        }

        // 6. Phát hiện nhánh đang hở để đặt nút mũi tên đóng nhánh (Close Branch Arrow — Ảnh 5 & 6)
        foreach (var nl in nodeLayouts)
        {
            if (nl.IsJunction || nl.Node.IsOutputOrAction || nl.Node.Kind == LadderElementKind.Label || nl.Node.Kind == LadderElementKind.EmptyBox)
                continue;
            if (outgoingByNode[nl.Node.Id].Count == 0)
            {
                string outPinName = PlcPinSchema.GetPrimaryFlowOutputPin(nl.Node.Kind);
                var outPin = nl.FindPin(outPinName);
                double ax = (outPin?.AnchorX ?? (nl.X + nl.Width)) + 16.0;
                double ay = outPin?.AnchorY ?? nl.PrimaryFlowY;
                layout.OpenBranches.Add(new LadderOpenBranchAnchor(nl.Node.Id, outPinName, ax, ay));
            }
        }

        // 7. Tính kích thước tổng thể của Canvas và chiều dài thanh nguồn trái liền mạch
        double maxX = naturalWidth;
        double maxY = 80.0;
        double minRailY = double.MaxValue;
        double maxRailY = 0.0;

        foreach (var nl in nodeLayouts)
        {
            double rMargin = nl.RightPins.Any(p => p.Category == PlcPinCategory.ValueParameter) ? RightParamGutter : 24.0;
            maxX = Math.Max(maxX, nl.X + nl.Width + rMargin + RightPadding);
            maxY = Math.Max(maxY, nl.Y + nl.Height + BottomPadding);
            minRailY = Math.Min(minRailY, nl.Y - 12.0);
            maxRailY = Math.Max(maxRailY, nl.Y + nl.Height + 6.0);
        }

        foreach (var w in layout.Wires)
        {
            foreach (var p in w.Points)
            {
                maxX = Math.Max(maxX, p.X + RightPadding);
                maxY = Math.Max(maxY, p.Y + BottomPadding);
            }
        }

        layout.Width = Math.Max(maxX, minCanvasWidth);
        layout.Height = Math.Max(maxY, 108.0);
        layout.RailTopY = Math.Max(8.0, Math.Min(16.0, minRailY));
        layout.RailBottomY = Math.Max(layout.Height - 10.0, maxRailY);

        return layout;
    }

    private static LadderNodeLayout MeasureNode(LadderGraphNode node, bool hasNoOutgoing)
    {
        if (node.Kind == LadderElementKind.BranchJunction)
        {
            var j = new LadderNodeLayout
            {
                Node = node,
                Width = 8.0,
                Height = 8.0,
                IsJunction = true,
                IsInlineGlyph = false
            };
            j.LeftPins.Add(new LadderPinLayout(node.Id, PlcPinNames.In, PlcPinDirection.Input, PlcPinCategory.BooleanFlow, LadderPinVisualSide.Left, 0, 4, 0, true, true));
            j.RightPins.Add(new LadderPinLayout(node.Id, PlcPinNames.Out, PlcPinDirection.Output, PlcPinCategory.BooleanFlow, LadderPinVisualSide.Right, 8, 4, 8, false, true));
            return j;
        }

        bool isInline = PlcInstructionCatalog.IsInlineGlyph(node.Kind);
        if (isInline)
        {
            var inl = new LadderNodeLayout
            {
                Node = node,
                Width = InlineWidth,
                Height = InlineHeight,
                IsInlineGlyph = true,
                IsRightAlignedOutput = hasNoOutgoing && IsRightAlignedTerminalOutput(node.Kind)
            };
            string inPin = PlcPinSchema.GetPrimaryFlowInputPin(node.Kind);
            string outPin = PlcPinSchema.GetPrimaryFlowOutputPin(node.Kind);
            inl.LeftPins.Add(new LadderPinLayout(node.Id, inPin, PlcPinDirection.Input, PlcPinCategory.BooleanFlow, LadderPinVisualSide.Left, 0, InlineWireOffsetY, 0, true, true));
            inl.RightPins.Add(new LadderPinLayout(node.Id, outPin, PlcPinDirection.Output, PlcPinCategory.BooleanFlow, LadderPinVisualSide.Right, InlineWidth, InlineWireOffsetY, InlineWidth, false, true));
            return inl;
        }

        // Khối hàm hộp đứng nhiều chân chuẩn TIA Portal
        var schemaPins = PlcPinSchema.GetPins(node.Kind);
        var leftDefs = new List<PlcPinDefinition>();
        var rightDefs = new List<PlcPinDefinition>();

        // 1. Chân BooleanFlow trước (trên cùng của hộp), sau đó đến chân ValueParameter
        foreach (var p in schemaPins.Where(p => p.Category == PlcPinCategory.BooleanFlow && p.Direction == PlcPinDirection.Input))
            leftDefs.Add(p);
        foreach (var p in schemaPins.Where(p => p.Category == PlcPinCategory.ValueParameter && p.Direction == PlcPinDirection.Input))
            leftDefs.Add(p);

        // Chân mở rộng IN3..INn (ADD, MUL, CALCULATE, MUX...)
        if (PlcInstructionCatalog.SupportsMultiInput(node.Kind))
        {
            int startIdx = node.Kind == LadderElementKind.WordMux ? 2 : 3;
            foreach (var extra in node.GetOrderedExtraPins("IN", startIdx))
            {
                if (!leftDefs.Any(d => d.Name.Equals(extra.Key, StringComparison.OrdinalIgnoreCase)))
                    leftDefs.Add(new PlcPinDefinition(extra.Key, PlcPinDirection.Input, PlcPinCategory.ValueParameter, "Int", IsRequired: false, AllowDirectOperand: true, AllowLiteralConstant: true));
            }
        }

        foreach (var p in schemaPins.Where(p => p.Category == PlcPinCategory.BooleanFlow && p.Direction == PlcPinDirection.Output))
            rightDefs.Add(p);
        foreach (var p in schemaPins.Where(p => p.Category == PlcPinCategory.ValueParameter && p.Direction is PlcPinDirection.Output or PlcPinDirection.InOut))
            rightDefs.Add(p);

        // Chân mở rộng OUT2..OUTn (MOVE)
        if (PlcInstructionCatalog.SupportsMultiOutput(node.Kind))
        {
            foreach (var extra in node.GetOrderedExtraPins("OUT", 2))
            {
                if (!rightDefs.Any(d => d.Name.Equals(extra.Key, StringComparison.OrdinalIgnoreCase)))
                    rightDefs.Add(new PlcPinDefinition(extra.Key, PlcPinDirection.Output, PlcPinCategory.ValueParameter, "Int", IsRequired: false, AllowDirectOperand: true, MustBeWritable: true));
            }
        }

        int maxRows = Math.Max(1, Math.Max(leftDefs.Count, rightDefs.Count));
        double h = BoxHeaderHeight + maxRows * BoxPinRowHeight + BoxBottomPad;

        var box = new LadderNodeLayout
        {
            Node = node,
            Width = BoxWidth,
            Height = h,
            IsInlineGlyph = false,
            IsRightAlignedOutput = hasNoOutgoing && IsRightAlignedTerminalOutput(node.Kind)
        };

        for (int i = 0; i < leftDefs.Count; i++)
        {
            var d = leftDefs[i];
            double localY = BoxHeaderHeight + i * BoxPinRowHeight + BoxPinRowHeight * 0.5;
            double stubX = d.Category == PlcPinCategory.ValueParameter ? -ParamStubLength : 0.0;
            box.LeftPins.Add(new LadderPinLayout(node.Id, d.Name, d.Direction, d.Category, LadderPinVisualSide.Left, 0, localY, stubX, d.IsRequired, d.AllowBranchWiring));
        }

        for (int i = 0; i < rightDefs.Count; i++)
        {
            var d = rightDefs[i];
            double localY = BoxHeaderHeight + i * BoxPinRowHeight + BoxPinRowHeight * 0.5;
            double stubX = d.Category == PlcPinCategory.ValueParameter ? BoxWidth + ParamStubLength : BoxWidth;
            box.RightPins.Add(new LadderPinLayout(node.Id, d.Name, d.Direction, d.Category, LadderPinVisualSide.Right, BoxWidth, localY, stubX, d.IsRequired, d.AllowBranchWiring));
        }

        return box;
    }

    private static double GetPrimaryFlowLocalOffsetY(LadderNodeLayout nl)
    {
        if (nl.IsJunction) return 4.0;
        if (nl.IsInlineGlyph) return InlineWireOffsetY;
        string primaryIn = PlcPinSchema.GetPrimaryFlowInputPin(nl.Node.Kind);
        var p = nl.LeftPins.FirstOrDefault(x => x.PinName.Equals(primaryIn, StringComparison.OrdinalIgnoreCase)) ?? nl.LeftPins.FirstOrDefault();
        return p is not null ? (p.AnchorY - nl.Y > 0 && nl.Y > 0 ? p.AnchorY - nl.Y : BoxHeaderHeight + BoxPinRowHeight * 0.5) : BoxHeaderHeight + BoxPinRowHeight * 0.5;
    }

    private static void FinalizePinCoordinates(LadderNodeLayout nl)
    {
        if (nl.IsJunction)
        {
            for (int i = 0; i < nl.LeftPins.Count; i++)
                nl.LeftPins[i] = nl.LeftPins[i] with { AnchorX = nl.X + nl.Width * 0.5, AnchorY = nl.PrimaryFlowY, StubEndX = nl.X };
            for (int i = 0; i < nl.RightPins.Count; i++)
                nl.RightPins[i] = nl.RightPins[i] with { AnchorX = nl.X + nl.Width * 0.5, AnchorY = nl.PrimaryFlowY, StubEndX = nl.X + nl.Width };
            return;
        }

        if (nl.IsInlineGlyph)
        {
            for (int i = 0; i < nl.LeftPins.Count; i++)
                nl.LeftPins[i] = nl.LeftPins[i] with { AnchorX = nl.X, AnchorY = nl.Y + InlineWireOffsetY, StubEndX = nl.X };
            for (int i = 0; i < nl.RightPins.Count; i++)
                nl.RightPins[i] = nl.RightPins[i] with { AnchorX = nl.X + nl.Width, AnchorY = nl.Y + InlineWireOffsetY, StubEndX = nl.X + nl.Width };
            return;
        }

        for (int i = 0; i < nl.LeftPins.Count; i++)
        {
            var p = nl.LeftPins[i];
            double ay = nl.Y + BoxHeaderHeight + i * BoxPinRowHeight + BoxPinRowHeight * 0.5;
            double sx = p.Category == PlcPinCategory.ValueParameter ? nl.X - ParamStubLength : nl.X;
            nl.LeftPins[i] = p with { AnchorX = nl.X, AnchorY = ay, StubEndX = sx };
        }

        for (int i = 0; i < nl.RightPins.Count; i++)
        {
            var p = nl.RightPins[i];
            double ay = nl.Y + BoxHeaderHeight + i * BoxPinRowHeight + BoxPinRowHeight * 0.5;
            double sx = p.Category == PlcPinCategory.ValueParameter ? nl.X + nl.Width + ParamStubLength : nl.X + nl.Width;
            nl.RightPins[i] = p with { AnchorX = nl.X + nl.Width, AnchorY = ay, StubEndX = sx };
        }
    }
}
