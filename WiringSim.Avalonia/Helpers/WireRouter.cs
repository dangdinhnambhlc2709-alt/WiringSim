using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using WiringSim.Models;
using WiringSim.Models.Enums;
using WiringSim.Models.Schematic;

namespace WiringSim.Avalonia.Helpers;

public readonly record struct CubicBezierSpan(
    Point P0,
    Point C1,
    Point C2,
    Point P3,
    Point MidPoint);

public readonly record struct WireCrossingJump(
    int SegmentIndex,
    double T,
    Point Intersection,
    double Radius);

public readonly record struct WireJunctionMarker(
    Point Position,
    WireModel RefWire);

public sealed class WireTopologyAnalysis
{
    public Dictionary<WireModel, List<WireCrossingJump>> JumpsByWire { get; } = new();
    public List<WireJunctionMarker> ImplicitJunctionDots { get; } = new();
}

/// <summary>
/// Bộ định tuyến &amp; dựng hình dây dẫn (WireRouter &amp; Spline Renderer):
/// - Chế độ Vuông góc (Orthogonal): Tự động né vật cản, phân làn song song, bo góc mượt 6px; tôn trọng Waypoints thủ công.
/// - Chế độ Đường cong (Smooth Curve): Áp dụng nội suy spline Catmull-Rom / Cubic Bezier trơn đi qua CHÍNH XÁC
///   điểm đầu, toàn bộ các điểm uốn Waypoints và điểm cuối cho TẤT CẢ dây trên màn hình (kể cả dây đã chỉnh sửa &amp; đang chọn!).
/// </summary>
public static class WireRouter
{
    private const double BaseStubLength = 18.0;
    private const double LaneSpacing = 12.0;
    private const double ObstaclePadding = 10.0;
    private const double CornerRadius = 6.0;

    private readonly record struct HorizontalSegment(double Y, double MinX, double MaxX);
    private readonly record struct VerticalSegment(double X, double MinY, double MaxY);

    private readonly record struct TopologySegment(
        int SegmentIndex,
        Point P1,
        Point P2,
        double Vx,
        double Vy,
        double Len,
        double MinX,
        double MinY,
        double MaxX,
        double MaxY,
        bool IsHoriz,
        bool IsVert);

    private readonly record struct TopologyWireEntry(
        WireModel Wire,
        Terminal NetRoot,
        double MinX,
        double MinY,
        double MaxX,
        double MaxY,
        int HorizStart,
        int HorizCount,
        int VertStart,
        int VertCount,
        int ObliqueStart,
        int ObliqueCount,
        bool HasTiltedHoriz,
        bool HasTiltedVert);

    public static void RouteAllWires(
        IReadOnlyList<WireModel> wires,
        IReadOnlyList<ElectricalComponent> components)
    {
        var usedHorizontals = new List<HorizontalSegment>();
        var usedVerticals = new List<VerticalSegment>();

        var obstacleRects = components
            .Where(c => c is not WiringSim.Models.Components.Control.WireJunctionComponent)
            .Select(c =>
            {
                Rect vb = c.GetVisualBounds().ToAvalonia();
                return new Rect(vb.X - ObstaclePadding, vb.Y - ObstaclePadding, vb.Width + ObstaclePadding * 2, vb.Height + ObstaclePadding * 2);
            })
            .ToList();

        foreach (var wire in wires)
        {
            if (wire.HasManualWaypoints)
            {
                wire.SyncRoutedPointsFromWaypoints();
                RegisterSegments(wire.RoutedPoints, usedHorizontals, usedVerticals);
            }
        }

        foreach (var wire in wires)
        {
            if (!wire.HasManualWaypoints)
            {
                wire.RoutedPoints = ComputeSingleWireRoute(wire, obstacleRects, usedHorizontals, usedVerticals).FromAvaloniaList();
            }
        }
    }

    /// <summary>
    /// Định tuyến tăng tiến khi kéo di chuyển 1 thiết bị: chỉ tính lại đường đi cho các dây nối trực tiếp vào thiết bị đó.
    /// </summary>
    public static void RouteDirtyWires(
        IReadOnlyList<WireModel> wires,
        IReadOnlyList<ElectricalComponent> components,
        ElectricalComponent dirtyComponent)
    {
        if (dirtyComponent is null || wires.Count == 0) return;
        RouteDirtyWiresCore(wires, components, dirtyComponent, null);
    }

    /// <summary>
    /// Định tuyến tăng tiến: CHỈ tính lại đường đi cho các dây có TerminalA.Owner hoặc TerminalB.Owner
    /// thuộc tập thiết bị đang di chuyển; giữ nguyên RoutedPoints của toàn bộ các dây không liên quan.
    /// </summary>
    public static void RouteDirtyWires(
        IReadOnlyList<WireModel> wires,
        IReadOnlyList<ElectricalComponent> components,
        IReadOnlySet<ElectricalComponent> dirtyComponents)
    {
        if (dirtyComponents is null || dirtyComponents.Count == 0 || wires.Count == 0)
            return;
        RouteDirtyWiresCore(wires, components, null, dirtyComponents);
    }

    private static void RouteDirtyWiresCore(
        IReadOnlyList<WireModel> wires,
        IReadOnlyList<ElectricalComponent> components,
        ElectricalComponent? singleDirty,
        IReadOnlySet<ElectricalComponent>? dirtyComponents)
    {
        bool IsOwnerDirty(ElectricalComponent owner) =>
            singleDirty is not null
                ? ReferenceEquals(owner, singleDirty)
                : dirtyComponents!.Contains(owner);

        List<WireModel>? dirtyAutoWires = null;
        for (int i = 0; i < wires.Count; i++)
        {
            var wire = wires[i];
            if (!IsOwnerDirty(wire.TerminalA.Owner) && !IsOwnerDirty(wire.TerminalB.Owner))
                continue;

            if (wire.HasManualWaypoints)
            {
                wire.SyncRoutedPointsFromWaypoints();
            }
            else
            {
                dirtyAutoWires ??= new List<WireModel>();
                dirtyAutoWires.Add(wire);
            }
        }

        if (dirtyAutoWires is null || dirtyAutoWires.Count == 0)
            return;

        var usedHorizontals = new List<HorizontalSegment>();
        var usedVerticals = new List<VerticalSegment>();
        for (int i = 0; i < wires.Count; i++)
        {
            var wire = wires[i];
            bool isDirty = IsOwnerDirty(wire.TerminalA.Owner) || IsOwnerDirty(wire.TerminalB.Owner);
            if ((!isDirty || wire.HasManualWaypoints) && wire.RoutedPoints.Count >= 2)
            {
                RegisterSegments(wire.RoutedPoints, usedHorizontals, usedVerticals);
            }
        }

        var obstacleRects = new List<Rect>(components.Count);
        for (int i = 0; i < components.Count; i++)
        {
            var c = components[i];
            if (c is WiringSim.Models.Components.Control.WireJunctionComponent) continue;
            Rect vb = c.GetVisualBounds().ToAvalonia();
            obstacleRects.Add(new Rect(vb.X - ObstaclePadding, vb.Y - ObstaclePadding, vb.Width + ObstaclePadding * 2, vb.Height + ObstaclePadding * 2));
        }

        for (int i = 0; i < dirtyAutoWires.Count; i++)
        {
            var wire = dirtyAutoWires[i];
            wire.RoutedPoints = ComputeSingleWireRoute(wire, obstacleRects, usedHorizontals, usedVerticals).FromAvaloniaList();
        }
    }

    /// <summary>
    /// Lấy danh sách điểm neo thực tế để vẽ và chỉnh sửa theo kiểu dây hiện hành:
    /// - Ở chế độ Đường cong: dùng [Start, ...Waypoints..., End] để không bị gãy thành góc vuông khi bấm chọn!
    /// - Ở chế độ Vuông góc: dùng toàn bộ RoutedPoints.
    /// </summary>
    public static List<Point> GetEffectiveAnchorPoints(WireModel wire, WireRoutingStyle style)
    {
        if (style == WireRoutingStyle.Curved)
        {
            var list = new List<Point>(wire.Waypoints.Count + 2)
            {
                new(wire.TerminalA.CanvasX, wire.TerminalA.CanvasY)
            };
            list.AddRange(wire.Waypoints.ToAvaloniaList());
            list.Add(new Point(wire.TerminalB.CanvasX, wire.TerminalB.CanvasY));
            return list;
        }

        return wire.RoutedPoints.Count >= 2
            ? wire.RoutedPoints.ToAvaloniaList()
            : [new Point(wire.TerminalA.CanvasX, wire.TerminalA.CanvasY), new Point(wire.TerminalB.CanvasX, wire.TerminalB.CanvasY)];
    }

    /// <summary>
    /// Nội suy chuỗi đường cong Cubic Bezier trơn (Catmull-Rom Spline) đi qua chính xác mọi điểm neo [P_0, P_1, ..., P_{n-1}].
    /// Đồng thời tính sẵn tọa độ trung điểm thực tế t = 0.5 trên từng nhịp cong để hiển thị nút điều khiển [+].
    /// </summary>
    public static List<CubicBezierSpan> ComputeSmoothCurveSpans(
        IReadOnlyList<Point> rawAnchors,
        TerminalSide startSide,
        TerminalSide endSide,
        int bundleOffsetIndex = 0)
    {
        var spans = new List<CubicBezierSpan>();
        var pts = DeduplicatePoints(rawAnchors);
        if (pts.Count < 2) return spans;

        Vector vStartExit = SideToVector(startSide);
        Vector vEndExit = SideToVector(endSide);

        // Trường hợp chỉ có 2 điểm đầu-cuối (chưa đặt Waypoint): đường cong S mượt thoát theo hướng chân đấu nối
        if (pts.Count == 2)
        {
            Point p0 = pts[0];
            Point p3 = pts[1];
            double dist = Point.Distance(p0, p3);
            double tangentLen = Math.Clamp(dist * 0.42, 24.0, 150.0);

            Vector perp = new(-(p3.Y - p0.Y), p3.X - p0.X);
            if (perp.Length > 0.1) perp = perp.Normalize();
            double spread = ((bundleOffsetIndex % 5) - 2) * 4.5;

            Point c1 = p0 + vStartExit * tangentLen + perp * spread;
            Point c2 = p3 + vEndExit * tangentLen + perp * spread;
            Point mid = EvaluateCubicBezier(p0, c1, c2, p3, 0.5);
            spans.Add(new CubicBezierSpan(p0, c1, c2, p3, mid));
            return spans;
        }

        // Trường hợp có >= 3 điểm (có Waypoints): Nội suy Catmull-Rom Spline đi qua CHÍNH XÁC từng điểm uốn!
        int n = pts.Count;
        double startStub = Math.Clamp(Point.Distance(pts[0], pts[1]) * 0.5, 18.0, 70.0);
        double endStub = Math.Clamp(Point.Distance(pts[n - 2], pts[n - 1]) * 0.5, 18.0, 70.0);

        // Điểm ảo mở rộng hai đầu theo hướng thoát chân để tiếp tuyến đầu/cuối tự nhiên
        Point pMinus1 = pts[0] - vStartExit * startStub;
        Point pPlusN = pts[n - 1] - vEndExit * endStub;

        for (int i = 0; i < n - 1; i++)
        {
            Point pPrev = i == 0 ? pMinus1 : pts[i - 1];
            Point pCurr = pts[i];
            Point pNext = pts[i + 1];
            Point pNext2 = i + 2 < n ? pts[i + 2] : pPlusN;

            double segLen = Point.Distance(pCurr, pNext);
            Vector t1 = (pNext - pPrev) / 6.0;
            Vector t2 = (pNext2 - pCurr) / 6.0;

            // Giới hạn độ dài tay đòn tiếp tuyến tránh vọt lố khi 2 Waypoints quá gần nhau
            double maxHandle = segLen * 0.45;
            if (t1.Length > maxHandle && t1.Length > 0.001) t1 = t1 / t1.Length * maxHandle;
            if (t2.Length > maxHandle && t2.Length > 0.001) t2 = t2 / t2.Length * maxHandle;

            Point c1 = pCurr + t1;
            Point c2 = pNext - t2;
            Point mid = EvaluateCubicBezier(pCurr, c1, c2, pNext, 0.5);
            spans.Add(new CubicBezierSpan(pCurr, c1, c2, pNext, mid));
        }

        return spans;
    }

    public static StreamGeometry BuildWireGeometry(
        WireModel wire,
        WireRoutingStyle style,
        int bundleOffsetIndex = 0,
        IReadOnlyList<WireCrossingJump>? crossingJumps = null)
    {
        if (style == WireRoutingStyle.Curved)
        {
            var anchors = GetEffectiveAnchorPoints(wire, WireRoutingStyle.Curved);
            var spans = ComputeSmoothCurveSpans(anchors, wire.TerminalA.EffectiveSide, wire.TerminalB.EffectiveSide, bundleOffsetIndex);
            return BuildGeometryFromBezierSpans(spans);
        }

        return BuildOrthogonalGeometry(wire.RoutedPoints.ToAvaloniaList(), crossingJumps);
    }

    public static StreamGeometry BuildPreviewGeometry(
        IReadOnlyList<Point> previewPoints,
        TerminalSide startSide,
        TerminalSide endSide,
        WireRoutingStyle style)
    {
        if (style == WireRoutingStyle.Curved)
        {
            var spans = ComputeSmoothCurveSpans(previewPoints, startSide, endSide, 0);
            return BuildGeometryFromBezierSpans(spans);
        }

        return BuildOrthogonalGeometry(previewPoints);
    }

    /// <summary>
    /// Phân tích toàn bộ giao cắt dây trên mạch điện (chế độ Vuông góc):
    /// - No Contact (2 dây thuộc 2 nút điện độc lập cắt nhau): tạo cầu nhảy bán nguyệt (Wire Bridge Arc) trên dây ngang (hoặc dây sau).
    /// - Contact (các dây cùng nút điện rẽ nhánh T ngoài chân linh kiện): phát hiện điểm nối bổ sung để vẽ chấm tròn đặc.
    /// </summary>
    public static WireTopologyAnalysis AnalyzeWireTopology(
        IReadOnlyList<WireModel> wires,
        IReadOnlyList<ElectricalComponent> components,
        WireRoutingStyle style)
    {
        var result = new WireTopologyAnalysis();
        if (style != WireRoutingStyle.Orthogonal || wires.Count < 2)
            return result;

        // 1. Gom nhóm nút điện (Union-Find theo Terminal) để phân biệt tuyệt đối Contact vs No Contact
        var parent = new Dictionary<Terminal, Terminal>();
        Terminal FindRoot(Terminal t)
        {
            if (!parent.TryGetValue(t, out var p) || p == t)
            {
                parent[t] = t;
                return t;
            }
            var root = FindRoot(p);
            parent[t] = root;
            return root;
        }
        void Union(Terminal a, Terminal b)
        {
            var ra = FindRoot(a);
            var rb = FindRoot(b);
            if (ra != rb) parent[ra] = rb;
        }

        foreach (var w in wires)
            Union(w.TerminalA, w.TerminalB);

        // Danh sách tọa độ chân linh kiện & nút Junction hiện hữu để tránh vẽ trùng cầu nhảy đè lên chân thiết bị
        var terminalCoords = new List<Point>();
        var junctionCoords = new List<Point>();
        foreach (var comp in components)
        {
            if (comp is WiringSim.Models.Components.Control.WireJunctionComponent junc)
            {
                junctionCoords.Add(new Point(junc.NodeTerminal.CanvasX, junc.NodeTerminal.CanvasY));
            }
            else
            {
                foreach (var t in comp.Terminals)
                    terminalCoords.Add(new Point(t.CanvasX, t.CanvasY));
            }
        }

        bool IsNearAny(Point pt, List<Point> list, double radiusSq)
        {
            for (int k = 0; k < list.Count; k++)
            {
                double dx = pt.X - list[k].X;
                double dy = pt.Y - list[k].Y;
                if (dx * dx + dy * dy <= radiusSq) return true;
            }
            return false;
        }

        void AddJump(WireModel targetWire, int segIdx, double t, Point hit, double radius)
        {
            if (!result.JumpsByWire.TryGetValue(targetWire, out var list))
            {
                list = new List<WireCrossingJump>();
                result.JumpsByWire[targetWire] = list;
            }
            // Tránh nhân đôi cầu nhảy nếu 2 đoạn dây trùng nhau tại cùng 1 giao điểm
            for (int k = 0; k < list.Count; k++)
            {
                if (list[k].SegmentIndex == segIdx && Point.Distance(list[k].Intersection, hit) < 4.0)
                    return;
            }
            list.Add(new WireCrossingJump(segIdx, t, hit, radius));
        }

        void AddImplicitJunction(Point pt, WireModel refWire)
        {
            if (IsNearAny(pt, junctionCoords, 64.0) || IsNearAny(pt, terminalCoords, 64.0))
                return;
            for (int k = 0; k < result.ImplicitJunctionDots.Count; k++)
            {
                if (Point.Distance(result.ImplicitJunctionDots[k].Position, pt) < 6.0)
                    return;
            }
            result.ImplicitJunctionDots.Add(new WireJunctionMarker(pt, refWire));
        }

        // 2. Tiền tính AABB cấp dây + tách đoạn Ngang / Đứng / Xiên một lần O(W·S), sau đó cắt tỉa cặp dây bằng AABB
        var horizSegments = new List<TopologySegment>(wires.Count * 2);
        var vertSegments = new List<TopologySegment>(wires.Count * 2);
        var obliqueSegments = new List<TopologySegment>();
        var wireEntries = new List<TopologyWireEntry>(wires.Count);

        for (int i = 0; i < wires.Count; i++)
        {
            var w = wires[i];
            var pts = w.RoutedPoints;
            if (pts.Count < 2) continue;

            var netRoot = FindRoot(w.TerminalA);
            int hStart = horizSegments.Count;
            int vStart = vertSegments.Count;
            int oStart = obliqueSegments.Count;
            bool hasTiltedHoriz = false;
            bool hasTiltedVert = false;
            double wMinX = double.PositiveInfinity;
            double wMinY = double.PositiveInfinity;
            double wMaxX = double.NegativeInfinity;
            double wMaxY = double.NegativeInfinity;
            int validSegCount = 0;

            for (int s = 0; s < pts.Count - 1; s++)
            {
                Point p1 = pts[s].ToAvalonia();
                Point p2 = pts[s + 1].ToAvalonia();
                double vx = p2.X - p1.X;
                double vy = p2.Y - p1.Y;
                double lenSq = vx * vx + vy * vy;
                if (lenSq < 64.0) continue; // len < 8.0

                double len = Math.Sqrt(lenSq);
                double minX = Math.Min(p1.X, p2.X) - 0.5;
                double maxX = Math.Max(p1.X, p2.X) + 0.5;
                double minY = Math.Min(p1.Y, p2.Y) - 0.5;
                double maxY = Math.Max(p1.Y, p2.Y) + 0.5;

                if (minX < wMinX) wMinX = minX;
                if (maxX > wMaxX) wMaxX = maxX;
                if (minY < wMinY) wMinY = minY;
                if (maxY > wMaxY) wMaxY = maxY;

                bool isHoriz = Math.Abs(vy) <= 0.8 && Math.Abs(vx) > 2.0;
                bool isVert = Math.Abs(vx) <= 0.8 && Math.Abs(vy) > 2.0;
                var seg = new TopologySegment(s, p1, p2, vx, vy, len, minX, minY, maxX, maxY, isHoriz, isVert);

                if (isHoriz)
                {
                    horizSegments.Add(seg);
                    if (Math.Abs(vy) >= 1e-4) hasTiltedHoriz = true;
                }
                else if (isVert)
                {
                    vertSegments.Add(seg);
                    if (Math.Abs(vx) >= 1e-4) hasTiltedVert = true;
                }
                else
                {
                    obliqueSegments.Add(seg);
                }

                validSegCount++;
            }

            if (validSegCount == 0) continue;

            wireEntries.Add(new TopologyWireEntry(
                w,
                netRoot,
                wMinX,
                wMinY,
                wMaxX,
                wMaxY,
                hStart,
                horizSegments.Count - hStart,
                vStart,
                vertSegments.Count - vStart,
                oStart,
                obliqueSegments.Count - oStart,
                hasTiltedHoriz,
                hasTiltedVert));
        }

        void ProcessSegmentPair(WireModel wA, in TopologySegment segA, WireModel wB, in TopologySegment segB, bool sameNet)
        {
            if (segA.MaxX < segB.MinX || segB.MaxX < segA.MinX || segA.MaxY < segB.MinY || segB.MaxY < segA.MinY)
                return;

            if (!TryIntersectSegments(segA.P1, segA.P2, segB.P1, segB.P2, out double tA, out double tB, out Point hit))
                return;

            double distFromAEnds = Math.Min(tA, 1.0 - tA) * segA.Len;
            double distFromBEnds = Math.Min(tB, 1.0 - tB) * segB.Len;

            if (sameNet)
            {
                // Hai dây cùng nút điện gặp nhau dạng ngã ba T (một đầu/góc chạm vào thân dây kia, không đè lên chân linh kiện) -> Chấm tròn nối điện (Contact)
                bool aAtEnd = distFromAEnds < 3.5;
                bool bAtEnd = distFromBEnds < 3.5;
                if (aAtEnd != bAtEnd && Math.Max(distFromAEnds, distFromBEnds) >= 6.0)
                {
                    AddImplicitJunction(hit, wA.StrokeWidth >= wB.StrokeWidth ? wA : wB);
                }
                return;
            }

            // Hai dây độc lập cắt nhau (No Contact): yêu cầu giao điểm nằm gọn trong lòng cả 2 đoạn và cách xa nút/chân thiết bị
            if (distFromAEnds < 6.0 || distFromBEnds < 6.0)
                return;
            if (IsNearAny(hit, junctionCoords, 81.0) || IsNearAny(hit, terminalCoords, 81.0))
                return;

            // Chỉ vẽ cầu nhảy (crossing jump) khi 2 dây cắt nhau vuông góc (hoặc cắt chéo rõ rệt >= ~20°)
            double crossSin = Math.Abs(segA.Vx * segB.Vy - segA.Vy * segB.Vx) / (segA.Len * segB.Len);
            if (crossSin < 0.34)
                return;

            // Chuẩn sơ đồ điện IEC/IEEE: dây nằm ngang vẽ cầu nhảy bán nguyệt vắt qua dây đứng!
            if (segA.IsHoriz && segB.IsVert)
            {
                double r = Math.Clamp(5.5 + wB.StrokeWidth * 0.45, 5.5, 7.8);
                AddJump(wA, segA.SegmentIndex, tA, hit, r);
            }
            else if (segB.IsHoriz && segA.IsVert)
            {
                double r = Math.Clamp(5.5 + wA.StrokeWidth * 0.45, 5.5, 7.8);
                AddJump(wB, segB.SegmentIndex, tB, hit, r);
            }
            else
            {
                // Dây chéo cắt dây thẳng hoặc 2 dây chéo: dây vẽ sau nhảy qua dây vẽ trước
                double r = Math.Clamp(5.5 + wA.StrokeWidth * 0.45, 5.5, 7.8);
                AddJump(wB, segB.SegmentIndex, tB, hit, r);
            }
        }

        for (int i = 0; i < wireEntries.Count; i++)
        {
            var eA = wireEntries[i];
            for (int j = i + 1; j < wireEntries.Count; j++)
            {
                var eB = wireEntries[j];
                if (eA.MaxX < eB.MinX || eB.MaxX < eA.MinX || eA.MaxY < eB.MinY || eB.MaxY < eA.MinY)
                    continue;

                bool sameNet = eA.NetRoot == eB.NetRoot;

                for (int ia = 0; ia < eA.HorizCount; ia++)
                {
                    var segA = horizSegments[eA.HorizStart + ia];
                    for (int ib = 0; ib < eB.VertCount; ib++)
                    {
                        var segB = vertSegments[eB.VertStart + ib];
                        ProcessSegmentPair(eA.Wire, in segA, eB.Wire, in segB, sameNet);
                    }
                }

                for (int ia = 0; ia < eA.VertCount; ia++)
                {
                    var segA = vertSegments[eA.VertStart + ia];
                    for (int ib = 0; ib < eB.HorizCount; ib++)
                    {
                        var segB = horizSegments[eB.HorizStart + ib];
                        ProcessSegmentPair(eA.Wire, in segA, eB.Wire, in segB, sameNet);
                    }
                }

                if (eA.ObliqueCount > 0)
                {
                    for (int ia = 0; ia < eA.ObliqueCount; ia++)
                    {
                        var segA = obliqueSegments[eA.ObliqueStart + ia];
                        for (int ib = 0; ib < eB.HorizCount; ib++)
                        {
                            var segB = horizSegments[eB.HorizStart + ib];
                            ProcessSegmentPair(eA.Wire, in segA, eB.Wire, in segB, sameNet);
                        }
                        for (int ib = 0; ib < eB.VertCount; ib++)
                        {
                            var segB = vertSegments[eB.VertStart + ib];
                            ProcessSegmentPair(eA.Wire, in segA, eB.Wire, in segB, sameNet);
                        }
                        for (int ib = 0; ib < eB.ObliqueCount; ib++)
                        {
                            var segB = obliqueSegments[eB.ObliqueStart + ib];
                            ProcessSegmentPair(eA.Wire, in segA, eB.Wire, in segB, sameNet);
                        }
                    }
                }

                if (eB.ObliqueCount > 0)
                {
                    for (int ia = 0; ia < eA.HorizCount; ia++)
                    {
                        var segA = horizSegments[eA.HorizStart + ia];
                        for (int ib = 0; ib < eB.ObliqueCount; ib++)
                        {
                            var segB = obliqueSegments[eB.ObliqueStart + ib];
                            ProcessSegmentPair(eA.Wire, in segA, eB.Wire, in segB, sameNet);
                        }
                    }
                    for (int ia = 0; ia < eA.VertCount; ia++)
                    {
                        var segA = vertSegments[eA.VertStart + ia];
                        for (int ib = 0; ib < eB.ObliqueCount; ib++)
                        {
                            var segB = obliqueSegments[eB.ObliqueStart + ib];
                            ProcessSegmentPair(eA.Wire, in segA, eB.Wire, in segB, sameNet);
                        }
                    }
                }

                if (sameNet)
                {
                    if (eA.HasTiltedHoriz || eB.HasTiltedHoriz)
                    {
                        for (int ia = 0; ia < eA.HorizCount; ia++)
                        {
                            var segA = horizSegments[eA.HorizStart + ia];
                            for (int ib = 0; ib < eB.HorizCount; ib++)
                            {
                                var segB = horizSegments[eB.HorizStart + ib];
                                ProcessSegmentPair(eA.Wire, in segA, eB.Wire, in segB, sameNet: true);
                            }
                        }
                    }
                    if (eA.HasTiltedVert || eB.HasTiltedVert)
                    {
                        for (int ia = 0; ia < eA.VertCount; ia++)
                        {
                            var segA = vertSegments[eA.VertStart + ia];
                            for (int ib = 0; ib < eB.VertCount; ib++)
                            {
                                var segB = vertSegments[eB.VertStart + ib];
                                ProcessSegmentPair(eA.Wire, in segA, eB.Wire, in segB, sameNet: true);
                            }
                        }
                    }
                }
            }
        }

        // 3. Phát hiện nhánh T khi >= 2 dây CÙNG NÚT ĐIỆN (sameNet) gặp nhau tại 1 góc nội bộ (tuyệt đối không gộp khác nút điện!)
        var nonTerminalVertexCounts = new Dictionary<(Terminal NetRoot, int X, int Y), (Point Pos, int Count, WireModel RefWire)>();
        foreach (var w in wires)
        {
            var pts = w.RoutedPoints;
            if (pts.Count < 3) continue;
            var netRoot = FindRoot(w.TerminalA);
            for (int i = 1; i < pts.Count - 1; i++)
            {
                Point p = pts[i].ToAvalonia();
                if (IsNearAny(p, junctionCoords, 64.0) || IsNearAny(p, terminalCoords, 64.0))
                    continue;
                var key = (netRoot, (int)Math.Round(p.X / 2.0), (int)Math.Round(p.Y / 2.0));
                if (nonTerminalVertexCounts.TryGetValue(key, out var prev))
                    nonTerminalVertexCounts[key] = (prev.Pos, prev.Count + 1, w.StrokeWidth > prev.RefWire.StrokeWidth ? w : prev.RefWire);
                else
                    nonTerminalVertexCounts[key] = (p, 1, w);
            }
        }
        foreach (var entry in nonTerminalVertexCounts.Values)
        {
            if (entry.Count >= 2)
                AddImplicitJunction(entry.Pos, entry.RefWire);
        }

        return result;
    }

    private static bool TryIntersectSegments(
        Point p1, Point p2, Point p3, Point p4,
        out double t, out double u, out Point intersection)
    {
        t = 0; u = 0; intersection = default;

        double minAx = Math.Min(p1.X, p2.X) - 0.5;
        double maxAx = Math.Max(p1.X, p2.X) + 0.5;
        double minAy = Math.Min(p1.Y, p2.Y) - 0.5;
        double maxAy = Math.Max(p1.Y, p2.Y) + 0.5;
        double minBx = Math.Min(p3.X, p4.X) - 0.5;
        double maxBx = Math.Max(p3.X, p4.X) + 0.5;
        double minBy = Math.Min(p3.Y, p4.Y) - 0.5;
        double maxBy = Math.Max(p3.Y, p4.Y) + 0.5;
        if (maxAx < minBx || maxBx < minAx || maxAy < minBy || maxBy < minAy)
            return false;

        double rX = p2.X - p1.X;
        double rY = p2.Y - p1.Y;
        double sX = p4.X - p3.X;
        double sY = p4.Y - p3.Y;
        double denom = rX * sY - rY * sX;
        if (Math.Abs(denom) < 1e-4) return false; // Song song hoặc trùng nhau

        double qpX = p3.X - p1.X;
        double qpY = p3.Y - p1.Y;
        t = (qpX * sY - qpY * sX) / denom;
        u = (qpX * rY - qpY * rX) / denom;
        if (t < 0.0 || t > 1.0 || u < 0.0 || u > 1.0)
            return false;

        intersection = new Point(p1.X + t * rX, p1.Y + t * rY);
        return true;
    }

    private static StreamGeometry BuildGeometryFromBezierSpans(IReadOnlyList<CubicBezierSpan> spans)
    {
        var geometry = new StreamGeometry();
        if (spans.Count == 0) return geometry;

        using var ctx = geometry.Open();
        ctx.BeginFigure(spans[0].P0, isFilled: false);
        foreach (var sp in spans)
        {
            ctx.CubicBezierTo(sp.C1, sp.C2, sp.P3);
        }
        ctx.EndFigure(false);
        return geometry;
    }

    private static StreamGeometry BuildOrthogonalGeometry(
        IReadOnlyList<Point> points,
        IReadOnlyList<WireCrossingJump>? crossingJumps = null)
    {
        var geometry = new StreamGeometry();
        if (points.Count < 2) return geometry;

        // Tiền tính các góc bo mượt (cornerEnter / cornerExit) cho mỗi đỉnh nội bộ
        int n = points.Count;
        var enterPts = new Point[n];
        var exitPts = new Point[n];
        var isRounded = new bool[n];
        enterPts[0] = points[0];
        exitPts[0] = points[0];
        enterPts[n - 1] = points[n - 1];
        exitPts[n - 1] = points[n - 1];

        for (int i = 1; i < n - 1; i++)
        {
            Vector v1 = new(points[i].X - points[i - 1].X, points[i].Y - points[i - 1].Y);
            Vector v2 = new(points[i + 1].X - points[i].X, points[i + 1].Y - points[i].Y);
            double len1 = v1.Length;
            double len2 = v2.Length;
            if (len1 > 3.0 && len2 > 3.0)
            {
                double r = Math.Min(CornerRadius, Math.Min(len1, len2) * 0.38);
                v1 = v1.Normalize();
                v2 = v2.Normalize();
                enterPts[i] = points[i] - v1 * r;
                exitPts[i] = points[i] + v2 * r;
                isRounded[i] = true;
            }
            else
            {
                enterPts[i] = points[i];
                exitPts[i] = points[i];
            }
        }

        using var ctx = geometry.Open();
        ctx.BeginFigure(points[0], isFilled: false);

        for (int s = 0; s < n - 1; s++)
        {
            Point segStart = exitPts[s];
            Point segEnd = enterPts[s + 1];

            // Chèn cầu nhảy bán nguyệt (Wire Bridge Arc) nếu đoạn s có giao cắt No Contact
            if (crossingJumps is { Count: > 0 })
            {
                List<WireCrossingJump>? segJumps = null;
                for (int k = 0; k < crossingJumps.Count; k++)
                {
                    if (crossingJumps[k].SegmentIndex == s)
                    {
                        segJumps ??= new List<WireCrossingJump>(2);
                        segJumps.Add(crossingJumps[k]);
                    }
                }

                if (segJumps is { Count: > 0 })
                {
                    segJumps.Sort((a, b) => a.T.CompareTo(b.T));
                    Vector segVec = new(segEnd.X - segStart.X, segEnd.Y - segStart.Y);
                    double usableLen = segVec.Length;
                    if (usableLen > 8.0)
                    {
                        Vector dir = segVec / usableLen;
                        // Chọn hướng vòng cung vồng lên phía trên (trong hệ tọa độ Y đi xuống, hướng lên là normalY < 0)
                        double nx = -dir.Y;
                        double ny = dir.X;
                        if (ny > 0.001 || (Math.Abs(ny) <= 0.001 && nx > 0))
                        {
                            nx = -nx;
                            ny = -ny;
                        }
                        double cross = dir.X * ny - dir.Y * nx;
                        SweepDirection sweep = cross < 0 ? SweepDirection.Clockwise : SweepDirection.CounterClockwise;

                        double cursorAlong = 0.0;
                        for (int j = 0; j < segJumps.Count; j++)
                        {
                            var jp = segJumps[j];
                            Vector toJump = new(jp.Intersection.X - segStart.X, jp.Intersection.Y - segStart.Y);
                            double centerAlong = toJump * dir;
                            double maxLeft = centerAlong - cursorAlong - 0.5;
                            double maxRight = usableLen - centerAlong - 0.5;
                            if (j + 1 < segJumps.Count)
                            {
                                Vector toNext = new(segJumps[j + 1].Intersection.X - segStart.X, segJumps[j + 1].Intersection.Y - segStart.Y);
                                double nextCenter = toNext * dir;
                                maxRight = Math.Min(maxRight, (nextCenter - centerAlong) * 0.48);
                            }

                            double r = Math.Min(jp.Radius, Math.Min(maxLeft, maxRight));
                            if (r < 3.0) continue;

                            Point arcStart = segStart + dir * (centerAlong - r);
                            Point arcEnd = segStart + dir * (centerAlong + r);
                            ctx.LineTo(arcStart);
                            ctx.ArcTo(arcEnd, new Size(r, r), 0.0, isLargeArc: false, sweep);
                            cursorAlong = centerAlong + r;
                        }
                    }
                }
            }

            ctx.LineTo(segEnd);

            if (s + 1 < n - 1 && isRounded[s + 1])
            {
                ctx.QuadraticBezierTo(points[s + 1], exitPts[s + 1]);
            }
        }

        ctx.EndFigure(false);
        return geometry;
    }

    /// <summary>
    /// Tìm điểm gần nhất nằm trên thân sợi dây dẫn (phục vụ bắt dính &amp; tách dây tạo điểm rẽ nhánh T-Junction).
    /// Trả về khoảng cách từ point tới dây, tọa độ hình chiếu exact trên dây và chỉ số đoạn/nhịp (splitIndex).
    /// </summary>
    public static double FindClosestPointOnWire(
        Point queryPt,
        WireModel wire,
        WireRoutingStyle style,
        out Point closestPoint,
        out int splitIndex)
    {
        closestPoint = queryPt;
        splitIndex = 0;

        if (style == WireRoutingStyle.Curved)
        {
            var anchors = GetEffectiveAnchorPoints(wire, WireRoutingStyle.Curved);
            var spans = ComputeSmoothCurveSpans(anchors, wire.TerminalA.EffectiveSide, wire.TerminalB.EffectiveSide);
            double minDist = double.MaxValue;

            for (int s = 0; s < spans.Count; s++)
            {
                var sp = spans[s];
                for (int step = 0; step <= 20; step++)
                {
                    double t = step / 20.0;
                    Point sample = EvaluateCubicBezier(sp.P0, sp.C1, sp.C2, sp.P3, t);
                    double d = Point.Distance(queryPt, sample);
                    if (d < minDist)
                    {
                        minDist = d;
                        splitIndex = s;
                        closestPoint = sample;
                    }
                }
            }
            return minDist;
        }

        var poly = wire.RoutedPoints;
        if (poly.Count < 2) return double.MaxValue;

        double bestDist = double.MaxValue;
        for (int i = 0; i < poly.Count - 1; i++)
        {
            Point a = poly[i].ToAvalonia();
            Point b = poly[i + 1].ToAvalonia();
            Vector ab = b - a;
            double lenSq = ab.SquaredLength;
            Vector aq = queryPt - a;
            Point proj = lenSq < 0.0001
                ? a
                : a + ab * Math.Clamp((aq * ab) / lenSq, 0.0, 1.0);

            double d = Point.Distance(queryPt, proj);
            if (d < bestDist)
            {
                bestDist = d;
                splitIndex = i;
                closestPoint = proj;
            }
        }
        return bestDist;
    }

    public static int FindNearestSpanIndex(
        Point clickPt,
        WireModel wire,
        WireRoutingStyle style,
        out Point bestPointOnWire)
    {
        bestPointOnWire = clickPt;
        if (style == WireRoutingStyle.Curved)
        {
            var anchors = GetEffectiveAnchorPoints(wire, WireRoutingStyle.Curved);
            var spans = ComputeSmoothCurveSpans(anchors, wire.TerminalA.EffectiveSide, wire.TerminalB.EffectiveSide);
            int bestSpan = 0;
            double minDist = double.MaxValue;

            for (int s = 0; s < spans.Count; s++)
            {
                var sp = spans[s];
                for (int step = 0; step <= 16; step++)
                {
                    double t = step / 16.0;
                    Point sample = EvaluateCubicBezier(sp.P0, sp.C1, sp.C2, sp.P3, t);
                    double d = Point.Distance(clickPt, sample);
                    if (d < minDist)
                    {
                        minDist = d;
                        bestSpan = s;
                        bestPointOnWire = sample;
                    }
                }
            }
            return bestSpan;
        }

        return FindNearestSegmentIndex(clickPt, wire.RoutedPoints.ToAvaloniaList(), out bestPointOnWire);
    }

    public static int FindNearestSegmentIndex(Point p, IReadOnlyList<Point> poly, out Point projected)
    {
        projected = p;
        if (poly.Count < 2) return 0;

        int bestIdx = 0;
        double bestDist = double.MaxValue;

        for (int i = 0; i < poly.Count - 1; i++)
        {
            Point a = poly[i];
            Point b = poly[i + 1];
            Vector ab = b - a;
            double lenSq = ab.SquaredLength;
            Vector ap = p - a;
            Point proj = lenSq < 0.0001
                ? a
                : a + ab * Math.Clamp((ap * ab) / lenSq, 0.0, 1.0);

            double d = Point.Distance(p, proj);
            if (d < bestDist)
            {
                bestDist = d;
                bestIdx = i;
                projected = proj;
            }
        }

        return bestIdx;
    }

    private static Point EvaluateCubicBezier(Point p0, Point c1, Point c2, Point p3, double t)
    {
        double u = 1.0 - t;
        double b0 = u * u * u;
        double b1 = 3.0 * u * u * t;
        double b2 = 3.0 * u * t * t;
        double b3 = t * t * t;
        return new Point(
            b0 * p0.X + b1 * c1.X + b2 * c2.X + b3 * p3.X,
            b0 * p0.Y + b1 * c1.Y + b2 * c2.Y + b3 * p3.Y);
    }

    private static List<Point> DeduplicatePoints(IReadOnlyList<Point> raw)
    {
        var res = new List<Point>(raw.Count);
        foreach (var pt in raw)
        {
            if (res.Count == 0 || Point.Distance(pt, res[^1]) > 0.5)
                res.Add(pt);
        }
        return res;
    }

    private static List<Point> ComputeSingleWireRoute(
        WireModel wire,
        List<Rect> obstacles,
        List<HorizontalSegment> usedH,
        List<VerticalSegment> usedV)
    {
        var tA = wire.TerminalA;
        var tB = wire.TerminalB;
        Point pA = new(tA.CanvasX, tA.CanvasY);
        Point pB = new(tB.CanvasX, tB.CanvasY);

        // Nếu một hoặc cả hai đầu là Nút rẽ nhánh T-Junction: đi dây gọn trực tiếp vào tâm nút (không thừa đoạn stub)
        bool aIsJunc = tA.Owner is WiringSim.Models.Components.Control.WireJunctionComponent;
        bool bIsJunc = tB.Owner is WiringSim.Models.Components.Control.WireJunctionComponent;
        if (aIsJunc || bIsJunc)
        {
            if (Math.Abs(pA.X - pB.X) < 1.0 || Math.Abs(pA.Y - pB.Y) < 1.0)
            {
                List<Point> straight = [pA, pB];
                RegisterSegments(straight, usedH, usedV);
                return straight;
            }

            // Chọn điểm gập góc L tôn trọng hướng thoát của đầu là chân thiết bị
            Point corner;
            if (!aIsJunc)
            {
                corner = tA.EffectiveSide is TerminalSide.Top or TerminalSide.Bottom
                    ? new Point(pA.X, pB.Y)
                    : new Point(pB.X, pA.Y);
            }
            else if (!bIsJunc)
            {
                corner = tB.EffectiveSide is TerminalSide.Top or TerminalSide.Bottom
                    ? new Point(pB.X, pA.Y)
                    : new Point(pA.X, pB.Y);
            }
            else
            {
                corner = new Point(pB.X, pA.Y);
            }
            var juncRoute = SimplifyCollinear([pA, corner, pB]);
            RegisterSegments(juncRoute, usedH, usedV);
            return juncRoute;
        }

        TerminalSide sideA = tA.EffectiveSide;
        TerminalSide sideB = tB.EffectiveSide;
        Vector dirA = SideToVector(sideA);
        Vector dirB = SideToVector(sideB);

        if (Math.Abs(pA.X - pB.X) < 0.5 &&
            ((sideA == TerminalSide.Bottom && sideB == TerminalSide.Top && pB.Y > pA.Y) ||
             (sideA == TerminalSide.Top && sideB == TerminalSide.Bottom && pA.Y > pB.Y)))
        {
            double minY = Math.Min(pA.Y, pB.Y) + 4;
            double maxY = Math.Max(pA.Y, pB.Y) - 4;
            if (!IntersectsVerticalObstacle(pA.X, minY, maxY, obstacles, tA.Owner, tB.Owner) &&
                !ConflictsVertical(pA.X, minY, maxY, usedV))
            {
                usedV.Add(new VerticalSegment(pA.X, minY, maxY));
                return [pA, pB];
            }
        }

        if (sideA == sideB && Math.Abs(pA.Y - pB.Y) < 0.5 &&
            sideA is TerminalSide.Top or TerminalSide.Bottom)
        {
            double sign = sideA == TerminalSide.Top ? -1.0 : 1.0;
            double candidateY = pA.Y + sign * BaseStubLength;
            candidateY = FindFreeHorizontalLane(candidateY, Math.Min(pA.X, pB.X), Math.Max(pA.X, pB.X), usedH, obstacles, sign);

            var uTurn = SimplifyCollinear([pA, new Point(pA.X, candidateY), new Point(pB.X, candidateY), pB]);
            RegisterSegments(uTurn, usedH, usedV);
            return uTurn;
        }

        Point stubA = pA + dirA * BaseStubLength;
        Point stubB = pB + dirB * BaseStubLength;

        double midY = (stubA.Y + stubB.Y) / 2.0;
        double minX = Math.Min(stubA.X, stubB.X);
        double maxX = Math.Max(stubA.X, stubB.X);

        bool horizontalBlocked = IntersectsHorizontalObstacle(midY, minX, maxX, obstacles);
        bool verticalA_Blocked = IntersectsVerticalObstacle(stubA.X, Math.Min(stubA.Y, midY), Math.Max(stubA.Y, midY), obstacles, tA.Owner, tB.Owner);
        bool verticalB_Blocked = IntersectsVerticalObstacle(stubB.X, Math.Min(midY, stubB.Y), Math.Max(midY, stubB.Y), obstacles, tA.Owner, tB.Owner);

        if (!horizontalBlocked && !verticalA_Blocked && !verticalB_Blocked)
        {
            // Tìm làn ngang song song vừa thoáng đoạn ngang vừa tránh chồng lấn / chạm góc với các đoạn đứng sẵn có
            double laneY = FindFreeHorizontalLaneForZRoute(
                midY, pA, pB, stubA, stubB, usedH, usedV, obstacles, tA.Owner, tB.Owner,
                preferredSign: stubB.Y >= stubA.Y ? 1.0 : -1.0);
            double laneXA = stubA.X;
            double laneXB = stubB.X;

            double legAMinY = Math.Min(stubA.Y, laneY) + 4.0;
            double legAMaxY = Math.Max(stubA.Y, laneY) - 4.0;
            if (legAMaxY - legAMinY > 8.0 && ConflictsVertical(laneXA, legAMinY, legAMaxY, usedV))
                laneXA = FindFreeVerticalLane(stubA.X, legAMinY, legAMaxY, usedV, obstacles);

            double legBMinY = Math.Min(laneY, stubB.Y) + 4.0;
            double legBMaxY = Math.Max(laneY, stubB.Y) - 4.0;
            if (legBMaxY - legBMinY > 8.0 && ConflictsVertical(laneXB, legBMinY, legBMaxY, usedV))
                laneXB = FindFreeVerticalLane(stubB.X, legBMinY, legBMaxY, usedV, obstacles);

            // Nếu laneXA/laneXB vừa dịch sang làn đứng mới, kiểm tra lại lần nữa để chắc chắn đoạn ngang không đè dây cũ
            double finalMinX = Math.Min(laneXA, laneXB);
            double finalMaxX = Math.Max(laneXA, laneXB);
            if (finalMaxX - finalMinX >= 1.0 && ConflictsHorizontal(laneY, finalMinX, finalMaxX, usedH))
            {
                laneY = FindFreeHorizontalLane(laneY, finalMinX, finalMaxX, usedH, obstacles, stubB.Y >= stubA.Y ? 1.0 : -1.0);
            }

            var raw = new List<Point> { pA };
            if (Math.Abs(laneXA - pA.X) > 0.5)
            {
                raw.Add(stubA);
                raw.Add(new Point(laneXA, stubA.Y));
            }
            raw.Add(new Point(laneXA, laneY));
            raw.Add(new Point(laneXB, laneY));
            if (Math.Abs(laneXB - pB.X) > 0.5)
            {
                raw.Add(new Point(laneXB, stubB.Y));
                raw.Add(stubB);
            }
            raw.Add(pB);

            var clean = SimplifyCollinear(raw);
            RegisterSegments(clean, usedH, usedV);
            return clean;
        }

        double candidateSideY1 = FindClearHorizontalCorridor(stubA.Y, minX, maxX, obstacles);
        double laneSideY1 = FindFreeHorizontalLane(candidateSideY1, minX, maxX, usedH, obstacles, 1.0);

        double corridorX = FindClearVerticalCorridor((stubA.X + stubB.X) / 2.0, Math.Min(laneSideY1, stubB.Y), Math.Max(laneSideY1, stubB.Y), obstacles);
        corridorX = FindFreeVerticalLane(corridorX, Math.Min(laneSideY1, stubB.Y), Math.Max(laneSideY1, stubB.Y), usedV, obstacles);

        double laneSideY2 = FindFreeHorizontalLane(stubB.Y, Math.Min(corridorX, stubB.X), Math.Max(corridorX, stubB.X), usedH, obstacles, dirB.Y >= 0 ? 1.0 : -1.0);

        var detour = SimplifyCollinear(
        [
            pA,
            new Point(pA.X, laneSideY1),
            new Point(corridorX, laneSideY1),
            new Point(corridorX, laneSideY2),
            new Point(pB.X, laneSideY2),
            pB
        ]);

        RegisterSegments(detour, usedH, usedV);
        return detour;
    }

    private static Vector SideToVector(TerminalSide side) => side switch
    {
        TerminalSide.Top => new Vector(0, -1),
        TerminalSide.Bottom => new Vector(0, 1),
        TerminalSide.Left => new Vector(-1, 0),
        TerminalSide.Right => new Vector(1, 0),
        _ => new Vector(0, 1)
    };

    private static double FindFreeHorizontalLaneForZRoute(
        double preferredY,
        Point pA,
        Point pB,
        Point stubA,
        Point stubB,
        List<HorizontalSegment> usedH,
        List<VerticalSegment> usedV,
        List<Rect> obstacles,
        ElectricalComponent ownerA,
        ElectricalComponent ownerB,
        double preferredSign)
    {
        double minX = Math.Min(stubA.X, stubB.X);
        double maxX = Math.Max(stubA.X, stubB.X);
        if (maxX - minX < 1.0) return preferredY;

        double? fallbackHorizOnly = null;

        for (int step = 0; step <= 24; step++)
        {
            int[] signs = step == 0 ? [0] : [(int)preferredSign, -(int)preferredSign];
            foreach (int s in signs)
            {
                double y = preferredY + s * step * LaneSpacing;
                if (ConflictsHorizontal(y, minX, maxX, usedH) || IntersectsHorizontalObstacle(y, minX, maxX, obstacles))
                    continue;

                // Đảm bảo đoạn đứng từ pA -> y và pB -> y không đi xuyên vật cản hoặc đè/chạm góc với dây đã đi
                double aMinY = Math.Min(pA.Y, y) + 6.0;
                double aMaxY = Math.Max(pA.Y, y) - 2.0;
                double bMinY = Math.Min(pB.Y, y) + 2.0;
                double bMaxY = Math.Max(pB.Y, y) - 6.0;
                if (pA.Y > y) { aMinY = y + 2.0; aMaxY = pA.Y - 6.0; }
                if (pB.Y < y) { bMinY = pB.Y + 6.0; bMaxY = y - 2.0; }

                bool obsA = aMaxY > aMinY && IntersectsVerticalObstacle(stubA.X, aMinY, aMaxY, obstacles, ownerA, ownerB);
                bool obsB = bMaxY > bMinY && IntersectsVerticalObstacle(stubB.X, bMinY, bMaxY, obstacles, ownerA, ownerB);
                if (obsA || obsB) continue;

                fallbackHorizOnly ??= y;

                bool vConfA = aMaxY > aMinY && ConflictsVertical(stubA.X, aMinY, aMaxY, usedV);
                bool vConfB = bMaxY > bMinY && ConflictsVertical(stubB.X, bMinY, bMaxY, usedV);
                if (!vConfA && !vConfB)
                    return y;
            }
        }

        return fallbackHorizOnly ?? preferredY;
    }

    private static double FindFreeHorizontalLane(double preferredY, double minX, double maxX, List<HorizontalSegment> usedH, List<Rect> obstacles, double preferredSign)
    {
        if (maxX - minX < 1.0) return preferredY;
        for (int step = 0; step <= 24; step++)
        {
            int[] signs = step == 0 ? [0] : [(int)preferredSign, -(int)preferredSign];
            foreach (int s in signs)
            {
                double y = preferredY + s * step * LaneSpacing;
                if (!ConflictsHorizontal(y, minX, maxX, usedH) && !IntersectsHorizontalObstacle(y, minX, maxX, obstacles))
                    return y;
            }
        }
        return preferredY;
    }

    private static double FindFreeVerticalLane(double preferredX, double minY, double maxY, List<VerticalSegment> usedV, List<Rect> obstacles)
    {
        if (maxY - minY < 1.0) return preferredX;
        for (int step = 0; step <= 24; step++)
        {
            int[] signs = step == 0 ? [0] : [1, -1];
            foreach (int s in signs)
            {
                double x = preferredX + s * step * LaneSpacing;
                if (!ConflictsVertical(x, minY, maxY, usedV) && !IntersectsVerticalObstacle(x, minY, maxY, obstacles, null, null))
                    return x;
            }
        }
        return preferredX;
    }

    private static double FindClearHorizontalCorridor(double startY, double minX, double maxX, List<Rect> obstacles)
    {
        for (int step = 0; step <= 25; step++)
        {
            foreach (int sign in step == 0 ? new[] { 0 } : new[] { 1, -1 })
            {
                double y = startY + sign * step * 12.0;
                if (!IntersectsHorizontalObstacle(y, minX, maxX, obstacles)) return y;
            }
        }
        return startY;
    }

    private static double FindClearVerticalCorridor(double startX, double minY, double maxY, List<Rect> obstacles)
    {
        for (int step = 0; step <= 35; step++)
        {
            foreach (int sign in step == 0 ? new[] { 0 } : new[] { -1, 1 })
            {
                double x = startX + sign * step * 14.0;
                if (!IntersectsVerticalObstacle(x, minY, maxY, obstacles, null, null)) return x;
            }
        }
        return startX;
    }

    private static bool ConflictsHorizontal(double y, double minX, double maxX, List<HorizontalSegment> usedH) =>
        usedH.Any(seg => Math.Abs(seg.Y - y) < LaneSpacing - 0.8 && Math.Max(minX, seg.MinX) < Math.Min(maxX, seg.MaxX) + 6.0);

    private static bool ConflictsVertical(double x, double minY, double maxY, List<VerticalSegment> usedV) =>
        usedV.Any(seg => Math.Abs(seg.X - x) < LaneSpacing - 0.8 && Math.Max(minY, seg.MinY) < Math.Min(maxY, seg.MaxY) + 6.0);

    private static bool IntersectsHorizontalObstacle(double y, double minX, double maxX, List<Rect> obstacles) =>
        obstacles.Any(r => y > r.Top + 2 && y < r.Bottom - 2 && maxX > r.Left + 2 && minX < r.Right - 2);

    private static bool IntersectsVerticalObstacle(double x, double minY, double maxY, List<Rect> obstacles, ElectricalComponent? ignoreA, ElectricalComponent? ignoreB)
    {
        Rect? rectA = ignoreA?.GetVisualBounds().ToAvalonia();
        Rect? rectB = ignoreB?.GetVisualBounds().ToAvalonia();
        foreach (var r in obstacles)
        {
            if (rectA.HasValue && Math.Abs(r.Left - (rectA.Value.X - ObstaclePadding)) < 0.5 && Math.Abs(r.Top - (rectA.Value.Y - ObstaclePadding)) < 0.5) continue;
            if (rectB.HasValue && Math.Abs(r.Left - (rectB.Value.X - ObstaclePadding)) < 0.5 && Math.Abs(r.Top - (rectB.Value.Y - ObstaclePadding)) < 0.5) continue;
            if (x > r.Left + 2 && x < r.Right - 2 && maxY > r.Top + 2 && minY < r.Bottom - 2) return true;
        }
        return false;
    }

    private static void RegisterSegments(IReadOnlyList<SimPoint> pts, List<HorizontalSegment> usedH, List<VerticalSegment> usedV)
    {
        for (int i = 0; i < pts.Count - 1; i++)
        {
            SimPoint a = pts[i];
            SimPoint b = pts[i + 1];
            if (Math.Abs(a.Y - b.Y) < 0.5 && Math.Abs(a.X - b.X) > 2.0)
                usedH.Add(new HorizontalSegment(a.Y, Math.Min(a.X, b.X), Math.Max(a.X, b.X)));
            else if (Math.Abs(a.X - b.X) < 0.5 && Math.Abs(a.Y - b.Y) > 2.0)
                usedV.Add(new VerticalSegment(a.X, Math.Min(a.Y, b.Y), Math.Max(a.Y, b.Y)));
        }
    }

    private static void RegisterSegments(List<Point> pts, List<HorizontalSegment> usedH, List<VerticalSegment> usedV)
    {
        for (int i = 0; i < pts.Count - 1; i++)
        {
            Point a = pts[i];
            Point b = pts[i + 1];
            if (Math.Abs(a.Y - b.Y) < 0.5 && Math.Abs(a.X - b.X) > 2.0)
                usedH.Add(new HorizontalSegment(a.Y, Math.Min(a.X, b.X), Math.Max(a.X, b.X)));
            else if (Math.Abs(a.X - b.X) < 0.5 && Math.Abs(a.Y - b.Y) > 2.0)
                usedV.Add(new VerticalSegment(a.X, Math.Min(a.Y, b.Y), Math.Max(a.Y, b.Y)));
        }
    }

    public static List<Point> SimplifyCollinear(List<Point> pts)
    {
        if (pts.Count <= 2) return pts;
        var clean = new List<Point> { pts[0] };
        for (int i = 1; i < pts.Count; i++)
        {
            if (Point.Distance(pts[i], clean[^1]) < 0.5) continue;
            if (clean.Count >= 2)
            {
                Point p0 = clean[^2];
                Point p1 = clean[^1];
                Point p2 = pts[i];
                bool sameX = Math.Abs(p0.X - p1.X) < 0.5 && Math.Abs(p1.X - p2.X) < 0.5;
                bool sameY = Math.Abs(p0.Y - p1.Y) < 0.5 && Math.Abs(p1.Y - p2.Y) < 0.5;
                if (sameX || sameY) { clean[^1] = p2; continue; }
            }
            clean.Add(pts[i]);
        }
        return clean;
    }

    // =========================================================================
    // TÁI SỬ DỤNG ĐỊNH TUYẾN VUÔNG GÓC & CẦU NHẢY GIAO CẮT CHO MẠCH NGUYÊN LÝ IEC
    // =========================================================================

    public sealed class SchematicWireTopologyAnalysis
    {
        public Dictionary<SchematicWire, List<WireCrossingJump>> JumpsByWire { get; } = new();
        public List<(Point Position, SchematicWire RefWire)> ImplicitJunctionDots { get; } = new();
    }

    public static void RouteAllSchematicWires(
        IReadOnlyList<SchematicWire> wires,
        IReadOnlyList<SchematicSymbol> symbols)
    {
        foreach (var wire in wires)
        {
            if (wire.HasManualWaypoints)
            {
                wire.SyncRoutedPointsFromWaypoints();
                continue;
            }

            Point a = new(wire.PinA.CanvasX, wire.PinA.CanvasY);
            Point b = new(wire.PinB.CanvasX, wire.PinB.CanvasY);

            if (Math.Abs(a.X - b.X) < 0.8 || Math.Abs(a.Y - b.Y) < 0.8)
            {
                wire.RoutedPoints = [a.FromAvalonia(), b.FromAvalonia()];
                continue;
            }

            // Tự động bẻ góc vuông sạch sẽ bám theo hướng thoát chân của ký hiệu IEC
            var sideA = wire.PinA.EffectiveSide;
            var sideB = wire.PinB.EffectiveSide;
            bool aVert = sideA is TerminalSide.Top or TerminalSide.Bottom;
            bool bVert = sideB is TerminalSide.Top or TerminalSide.Bottom;

            List<Point> pts;
            if (aVert && bVert)
            {
                double midY = Math.Round(((a.Y + b.Y) / 2.0) / 10.0) * 10.0;
                pts = [a, new Point(a.X, midY), new Point(b.X, midY), b];
            }
            else if (!aVert && !bVert)
            {
                double midX = Math.Round(((a.X + b.X) / 2.0) / 10.0) * 10.0;
                pts = [a, new Point(midX, a.Y), new Point(midX, b.Y), b];
            }
            else if (aVert)
            {
                pts = [a, new Point(a.X, b.Y), b];
            }
            else
            {
                pts = [a, new Point(b.X, a.Y), b];
            }

            wire.RoutedPoints = SimplifyCollinear(pts).FromAvaloniaList();
        }
    }

    public static SchematicWireTopologyAnalysis AnalyzeSchematicTopology(
        IReadOnlyList<SchematicWire> wires,
        IReadOnlyList<SchematicSymbol> symbols)
    {
        var result = new SchematicWireTopologyAnalysis();
        if (wires.Count < 2) return result;

        // Gom nút điện nguyên lý bằng Union-Find trên SchematicPin
        var parent = new Dictionary<SchematicPin, SchematicPin>();
        SchematicPin Find(SchematicPin p)
        {
            if (!parent.TryGetValue(p, out var r) || r == p) { parent[p] = p; return p; }
            return parent[p] = Find(r);
        }
        void Union(SchematicPin a, SchematicPin b)
        {
            var ra = Find(a); var rb = Find(b);
            if (ra != rb) parent[ra] = rb;
        }
        foreach (var w in wires) Union(w.PinA, w.PinB);

        var pinCoords = new List<Point>();
        foreach (var sym in symbols)
        {
            foreach (var p in sym.Pins)
                pinCoords.Add(new Point(p.CanvasX, p.CanvasY));
        }

        bool IsNearPin(Point pt)
        {
            for (int k = 0; k < pinCoords.Count; k++)
            {
                double dx = pt.X - pinCoords[k].X;
                double dy = pt.Y - pinCoords[k].Y;
                if (dx * dx + dy * dy <= 49.0) return true;
            }
            return false;
        }

        void AddJump(SchematicWire target, int segIdx, double t, Point hit, double radius)
        {
            if (!result.JumpsByWire.TryGetValue(target, out var list))
            {
                list = new List<WireCrossingJump>();
                result.JumpsByWire[target] = list;
            }
            for (int k = 0; k < list.Count; k++)
            {
                if (list[k].SegmentIndex == segIdx && Point.Distance(list[k].Intersection, hit) < 4.0)
                    return;
            }
            list.Add(new WireCrossingJump(segIdx, t, hit, radius));
        }

        void AddDot(Point pt, SchematicWire refWire)
        {
            if (IsNearPin(pt)) return;
            for (int k = 0; k < result.ImplicitJunctionDots.Count; k++)
            {
                if (Point.Distance(result.ImplicitJunctionDots[k].Position, pt) < 5.0) return;
            }
            result.ImplicitJunctionDots.Add((pt, refWire));
        }

        for (int i = 0; i < wires.Count; i++)
        {
            var wA = wires[i];
            var ptsA = wA.RoutedPoints;
            if (ptsA.Count < 2) continue;
            var netA = Find(wA.PinA);

            for (int j = i + 1; j < wires.Count; j++)
            {
                var wB = wires[j];
                var ptsB = wB.RoutedPoints;
                if (ptsB.Count < 2) continue;
                var netB = Find(wB.PinA);
                bool sameNet = netA == netB;

                for (int sa = 0; sa < ptsA.Count - 1; sa++)
                {
                    Point a1 = ptsA[sa].ToAvalonia(), a2 = ptsA[sa + 1].ToAvalonia();
                    Vector va = a2 - a1;
                    double lenA = va.Length;
                    if (lenA < 6.0) continue;

                    for (int sb = 0; sb < ptsB.Count - 1; sb++)
                    {
                        Point b1 = ptsB[sb].ToAvalonia(), b2 = ptsB[sb + 1].ToAvalonia();
                        Vector vb = b2 - b1;
                        double lenB = vb.Length;
                        if (lenB < 6.0) continue;

                        if (!TryIntersectSegments(a1, a2, b1, b2, out double tA, out double tB, out Point hit))
                            continue;

                        double distA = Math.Min(tA, 1.0 - tA) * lenA;
                        double distB = Math.Min(tB, 1.0 - tB) * lenB;

                        if (sameNet)
                        {
                            bool aAtEnd = distA < 3.0;
                            bool bAtEnd = distB < 3.0;
                            if (aAtEnd != bAtEnd && Math.Max(distA, distB) >= 5.0)
                                AddDot(hit, wA);
                            continue;
                        }

                        if (distA < 5.0 || distB < 5.0 || IsNearPin(hit))
                            continue;

                        bool aHoriz = Math.Abs(va.Y) <= 0.8 && Math.Abs(va.X) > 2.0;
                        bool bVert = Math.Abs(vb.X) <= 0.8 && Math.Abs(vb.Y) > 2.0;
                        bool bHoriz = Math.Abs(vb.Y) <= 0.8 && Math.Abs(vb.X) > 2.0;
                        bool aVert = Math.Abs(va.X) <= 0.8 && Math.Abs(va.Y) > 2.0;

                        if (aHoriz && bVert)
                            AddJump(wA, sa, tA, hit, 5.5);
                        else if (bHoriz && aVert)
                            AddJump(wB, sb, tB, hit, 5.5);
                        else
                            AddJump(wB, sb, tB, hit, 5.5);
                    }
                }
            }
        }

        return result;
    }

    public static StreamGeometry BuildSchematicWireGeometry(
        SchematicWire wire,
        IReadOnlyList<WireCrossingJump>? crossingJumps = null)
    {
        var pts = wire.RoutedPoints.Count >= 2
            ? wire.RoutedPoints.ToAvaloniaList()
            : [new Point(wire.PinA.CanvasX, wire.PinA.CanvasY), new Point(wire.PinB.CanvasX, wire.PinB.CanvasY)];
        return BuildOrthogonalGeometry(pts, crossingJumps);
    }
}
