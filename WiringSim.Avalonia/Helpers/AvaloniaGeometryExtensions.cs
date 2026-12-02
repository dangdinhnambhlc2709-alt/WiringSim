using Avalonia;
using WiringSim.Models;

namespace WiringSim.Avalonia.Helpers;

/// <summary>
/// Extension methods chuyển đổi qua lại giữa kiểu hình học tầng lõi (SimPoint / SimRect)
/// và kiểu hình học của Avalonia UI (Avalonia.Point / Avalonia.Rect).
/// </summary>
public static class AvaloniaGeometryExtensions
{
    public static Point ToAvalonia(this SimPoint p) => new(p.X, p.Y);
    public static SimPoint FromAvalonia(this Point p) => new(p.X, p.Y);

    public static Rect ToAvalonia(this SimRect r) => new(r.X, r.Y, r.Width, r.Height);
    public static SimRect FromAvalonia(this Rect r) => new(r.X, r.Y, r.Width, r.Height);

    public static List<Point> ToAvaloniaList(this IEnumerable<SimPoint> points) =>
        points.Select(p => new Point(p.X, p.Y)).ToList();

    public static List<SimPoint> FromAvaloniaList(this IEnumerable<Point> points) =>
        points.Select(p => new SimPoint(p.X, p.Y)).ToList();
}
