using Avalonia;
using Avalonia.Threading;

namespace WiringSim.Avalonia.Services;

/// <summary>
/// Quản lý vùng an toàn màn hình (Safe Area Insets tính theo dp) nhận từ Android WindowInsets
/// (DisplayCutout / Camera nốt ruồi / góc bo màn hình) để các cụm nút nổi HUD luôn hiển thị an toàn.
/// </summary>
public static class SafeAreaService
{
    public static Thickness Insets { get; private set; } = new(0);

    public static event Action<Thickness>? InsetsChanged;

    public static void UpdateInsets(double leftDp, double topDp, double rightDp, double bottomDp)
    {
        var next = new Thickness(
            Math.Max(0, leftDp),
            Math.Max(0, topDp),
            Math.Max(0, rightDp),
            Math.Max(0, bottomDp));

        if (next == Insets)
            return;

        Insets = next;
        Dispatcher.UIThread.Post(() => InsetsChanged?.Invoke(next));
    }
}
