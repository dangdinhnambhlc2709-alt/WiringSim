using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace WiringSim.UI.Controls;

/// <summary>
/// Component thanh công cụ cuộn ngang dùng chung cho toàn dự án WiringSim (MainWindow &amp; PlcLadderEditorControl):
/// - Cố định 1 hàng duy nhất, giữ nguyên kích thước mọi nút (không co méo hay cắt chữ).
/// - Khi cửa sổ thu hẹp vượt quá tổng bề rộng các nút, tự động hiện thanh trượt ngang mảnh 5px gọn gàng.
/// - Hỗ trợ lăn chuột ngang mượt mà (Wheel hoặc Shift + Wheel) và vuốt ngang trên trackpad.
/// </summary>
public sealed class HorizontalScrollToolbar : ScrollViewer
{
    public HorizontalScrollToolbar()
    {
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        CanContentScroll = false;
        PanningMode = PanningMode.HorizontalOnly;
        Focusable = false;
        VerticalAlignment = VerticalAlignment.Center;
        SetResourceReference(StyleProperty, "SlimHorizontalScrollViewerStyle");
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        if (ScrollableWidth > 0.5)
        {
            double step = -e.Delta * 0.45;
            double target = Math.Clamp(HorizontalOffset + step, 0.0, ScrollableWidth);
            ScrollToHorizontalOffset(target);
            e.Handled = true;
            return;
        }

        base.OnPreviewMouseWheel(e);
    }
}
