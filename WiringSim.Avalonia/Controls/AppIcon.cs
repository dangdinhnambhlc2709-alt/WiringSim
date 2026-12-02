using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace WiringSim.Avalonia.Controls;

/// <summary>
/// Biểu tượng Vector chuẩn hóa (24x24 viewBox, nét vẽ 1.75px bo tròn đầu nét).
/// Tự động kế thừa màu chữ (Foreground) của Button / Panel cha để hiển thị sắc nét trên cả Dark &amp; Light Mode.
/// </summary>
public sealed class AppIcon : Control
{
    public static readonly StyledProperty<Geometry?> DataProperty =
        AvaloniaProperty.Register<AppIcon, Geometry?>(nameof(Data));

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<AppIcon>();

    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<AppIcon, double>(nameof(StrokeThickness), 1.75);

    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    static AppIcon()
    {
        AffectsRender<AppIcon>(DataProperty, ForegroundProperty, StrokeThicknessProperty);
    }

    public AppIcon()
    {
        Width = 18;
        Height = 18;
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Center;
        IsHitTestVisible = false;
    }

    public override void Render(DrawingContext context)
    {
        Geometry? geom = Data;
        if (geom is null || Bounds.Width <= 0 || Bounds.Height <= 0)
            return;

        double size = Math.Min(Bounds.Width, Bounds.Height);
        double scale = size / 24.0;
        double offsetX = (Bounds.Width - 24.0 * scale) / 2.0;
        double offsetY = (Bounds.Height - 24.0 * scale) / 2.0;

        IBrush strokeBrush = Foreground ?? Brushes.White;
        // Giữ độ dày nét ổn định ~1.75px bất kể kích thước icon (14x14 hay 18x18)
        double scaledThickness = StrokeThickness / Math.Max(scale, 0.2);

        IPen pen = new Pen(
            strokeBrush,
            scaledThickness,
            lineCap: PenLineCap.Round,
            lineJoin: PenLineJoin.Round);

        Matrix m = Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offsetX, offsetY);
        using (context.PushTransform(m))
        {
            context.DrawGeometry(null, pen, geom);
        }
    }

    /// <summary>Tạo nhanh AppIcon từ khóa tài nguyên trong AppIcons.axaml dùng trong code-behind.</summary>
    public static AppIcon FromResource(string resourceKey, double size = 18, IBrush? foreground = null, double strokeThickness = 1.75)
    {
        var icon = new AppIcon
        {
            Width = size,
            Height = size,
            StrokeThickness = strokeThickness,
            Data = ResolveGeometry(resourceKey)
        };
        if (foreground is not null)
            icon.Foreground = foreground;
        return icon;
    }

    public static Geometry? ResolveGeometry(string resourceKey)
    {
        if (Application.Current is not null &&
            Application.Current.TryGetResource(resourceKey, null, out object? res) &&
            res is Geometry g)
        {
            return g;
        }
        return null;
    }
}
