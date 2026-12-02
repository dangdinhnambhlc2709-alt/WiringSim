using System.Windows;
using WiringSim.Models;

namespace WiringSim.UI.Helpers;

/// <summary>
/// Extension methods chuyển đổi qua lại giữa kiểu hình học độc lập nền tảng (SimPoint / SimRect)
/// của WiringSim.Core và kiểu hình học của Windows WPF (System.Windows.Point / System.Windows.Rect).
/// </summary>
public static class WpfGeometryExtensions
{
    public static Point ToWpf(this SimPoint p) => new(p.X, p.Y);
    public static SimPoint FromWpf(this Point p) => new(p.X, p.Y);

    public static Rect ToWpf(this SimRect r) => new(r.X, r.Y, r.Width, r.Height);
    public static SimRect FromWpf(this Rect r) => new(r.X, r.Y, r.Width, r.Height);

    public static List<Point> ToWpfList(this IEnumerable<SimPoint> points) =>
        points.Select(p => new Point(p.X, p.Y)).ToList();

    public static List<SimPoint> FromWpfList(this IEnumerable<Point> points) =>
        points.Select(p => new SimPoint(p.X, p.Y)).ToList();
}
