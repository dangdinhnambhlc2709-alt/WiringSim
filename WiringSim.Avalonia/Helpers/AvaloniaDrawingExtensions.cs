using Avalonia;
using Avalonia.Media;

namespace WiringSim.Avalonia.Helpers;

/// <summary>
/// Font đa nền tảng nhúng dưới dạng AvaloniaResource (thay thế Segoe UI và Consolas trên Android).
/// </summary>
public static class AppFonts
{
    public static readonly FontFamily Inter = new("avares://WiringSim.Avalonia/Assets/Fonts#Inter");
    public static readonly FontFamily JetBrainsMono = new("avares://WiringSim.Avalonia/Assets/Fonts#JetBrains Mono");
}

/// <summary>
/// Lớp tương thích DrawingContext giữa WPF và Avalonia 11 giúp tái sử dụng nguyên vẹn 300+ lệnh vẽ đồ họa v1.4.0.
/// </summary>
public static class AvaloniaDrawingExtensions
{
    /// <summary>
    /// Tương thích chữ ký WPF <c>dc.DrawRoundedRectangle(brush, pen, rect, radiusX, radiusY)</c>.
    /// </summary>
    public static void DrawRoundedRectangle(
        this DrawingContext dc,
        IBrush? brush,
        IPen? pen,
        Rect rect,
        double radiusX,
        double radiusY)
    {
        dc.DrawRectangle(brush, pen, rect, radiusX, radiusY);
    }

    /// <summary>
    /// Đẩy phép xoay quanh tâm (centerX, centerY) theo chiều kim đồng hồ (độ) và trả về IDisposable để tự động khôi phục.
    /// </summary>
    public static IDisposable PushRotate(
        this DrawingContext dc,
        double angleDegrees,
        double centerX,
        double centerY)
    {
        double radians = angleDegrees * Math.PI / 180.0;
        Matrix matrix =
            Matrix.CreateTranslation(-centerX, -centerY) *
            Matrix.CreateRotation(radians) *
            Matrix.CreateTranslation(centerX, centerY);
        return dc.PushTransform(matrix);
    }

    /// <summary>
    /// Đẩy đồng thời phép Lật (Flip H/V) và Xoay quanh tâm (centerX, centerY), trả về IDisposable.
    /// Thứ tự áp dụng khớp 100% với TransformGroup của WPF (ScaleTransform trước, RotateTransform sau).
    /// </summary>
    public static IDisposable PushFlipAndRotate(
        this DrawingContext dc,
        double angleDegrees,
        bool flipHorizontal,
        bool flipVertical,
        double centerX,
        double centerY)
    {
        Matrix matrix = Matrix.CreateTranslation(-centerX, -centerY);
        if (flipHorizontal || flipVertical)
        {
            matrix *= Matrix.CreateScale(flipHorizontal ? -1.0 : 1.0, flipVertical ? -1.0 : 1.0);
        }
        if (Math.Abs(angleDegrees) > 1e-6)
        {
            matrix *= Matrix.CreateRotation(angleDegrees * Math.PI / 180.0);
        }
        matrix *= Matrix.CreateTranslation(centerX, centerY);
        return dc.PushTransform(matrix);
    }
}
