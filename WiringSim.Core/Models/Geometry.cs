namespace WiringSim.Models;

/// <summary>
/// Tọa độ 2D độc lập nền tảng dùng trong tầng lõi WiringSim.Core.
/// </summary>
public readonly record struct SimPoint(double X, double Y)
{
    public static SimPoint Zero => new(0, 0);

    public double DistanceTo(SimPoint other)
    {
        double dx = X - other.X;
        double dy = Y - other.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    public static SimPoint operator +(SimPoint a, SimPoint b) => new(a.X + b.X, a.Y + b.Y);
    public static SimPoint operator -(SimPoint a, SimPoint b) => new(a.X - b.X, a.Y - b.Y);
}

/// <summary>
/// Hình chữ nhật 2D độc lập nền tảng dùng trong tầng lõi WiringSim.Core.
/// </summary>
public readonly record struct SimRect(double X, double Y, double Width, double Height)
{
    public static SimRect Empty => new(0, 0, 0, 0);

    public double Left => X;
    public double Top => Y;
    public double Right => X + Width;
    public double Bottom => Y + Height;

    public SimPoint TopLeft => new(Left, Top);
    public SimPoint TopRight => new(Right, Top);
    public SimPoint BottomLeft => new(Left, Bottom);
    public SimPoint BottomRight => new(Right, Bottom);
    public SimPoint Center => new(X + Width / 2.0, Y + Height / 2.0);

    public bool IsEmpty => Width <= 0 || Height <= 0;

    public bool Contains(SimPoint point) =>
        point.X >= Left && point.X <= Right && point.Y >= Top && point.Y <= Bottom;

    public bool Contains(double x, double y) =>
        x >= Left && x <= Right && y >= Top && y <= Bottom;

    public bool IntersectsWith(SimRect other) =>
        Left <= other.Right && Right >= other.Left && Top <= other.Bottom && Bottom >= other.Top;
}
