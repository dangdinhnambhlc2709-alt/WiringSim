using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using WiringSim.UI.Services;

namespace WiringSim.UI.Helpers;

/// <summary>
/// Trợ giúp đồng bộ Win32 &amp; Per-Monitor V2 DPI cho mọi cửa sổ WiringSim:
/// - Tự động điều chỉnh kích thước &amp; căn giữa cửa sổ gọn trong vùng làm việc thực tế (rcWork) của màn hình ở mọi độ phân giải và mọi mức Scale (100%..250%+).
/// - Xử lý WM_GETMINMAXINFO theo đúng DPI hiện tại để Maximize không che Taskbar và MinTrackSize không vượt quá màn hình nhỏ.
/// - Xử lý DpiChanged &amp; DisplaySettingsChanged (hạ/tăng scale trực tiếp 125% ↔ 100%, chuyển màn hình đa DPI):
///   ép vẽ lại khung DWM/WPF đồng bộ (SWP_FRAMECHANGED + RedrawWindow + UpdateLayout) để tuyệt đối không sinh mảng đen.
/// </summary>
public static class WindowChromeHelper
{
    private const int WM_GETMINMAXINFO = 0x0024;
    private const int WM_DPICHANGED = 0x02E0;
    private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;
    private const int MDT_EFFECTIVE_DPI = 0;

    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;

    private const uint RDW_INVALIDATE = 0x0001;
    private const uint RDW_ERASE = 0x0004;
    private const uint RDW_ALLCHILDREN = 0x0080;
    private const uint RDW_UPDATENOW = 0x0100;
    private const uint RDW_FRAME = 0x0400;

    [StructLayout(LayoutKind.Sequential)]
    private struct WinPoint { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public WinPoint PtReserved;
        public WinPoint PtMaxSize;
        public WinPoint PtMaxPosition;
        public WinPoint PtMinTrackSize;
        public WinPoint PtMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinRect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo
    {
        public int CbSize;
        public WinRect RcMonitor;
        public WinRect RcWork;
        public int DwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(WinPoint pt, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out WinPoint lpPoint);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool RedrawWindow(IntPtr hWnd, IntPtr lprcUpdate, IntPtr hrgnUpdate, uint flags);

    public static void Attach(
        Window window,
        Border outerBorder,
        Border titleBarBorder,
        Border? statusBarBorder,
        Button maximizeRestoreButton,
        double preferredWidth = 0,
        double preferredHeight = 0,
        double nominalMinWidth = 680,
        double nominalMinHeight = 460,
        Action? onDisplayOrDpiChanged = null)
    {
        double prefW = preferredWidth > 0 ? preferredWidth : (double.IsNaN(window.Width) ? 1280 : window.Width);
        double prefH = preferredHeight > 0 ? preferredHeight : (double.IsNaN(window.Height) ? 800 : window.Height);

        bool initializedBounds = false;

        void RefreshDisplayAndDpiLayout(bool recenter)
        {
            if (!window.IsLoaded && !initializedBounds) return;
            FitWindowToCurrentWorkArea(window, prefW, prefH, nominalMinWidth, nominalMinHeight, fillRatio: 0.92, recenter: recenter);
            ForceRefreshNonClientAndRenderSurface(window);
            ApplyCornerAndBorderState(window, outerBorder, titleBarBorder, statusBarBorder, maximizeRestoreButton);
            onDisplayOrDpiChanged?.Invoke();
        }

        EventHandler displayChangedHandler = (_, _) =>
        {
            if (window.Dispatcher.HasShutdownStarted) return;
            window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => RefreshDisplayAndDpiLayout(recenter: false));
        };

        window.SourceInitialized += (_, _) =>
        {
            ThemeManager.ApplyWindowDwmDarkMode(window, ThemeManager.IsEffectiveDark);

            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd != IntPtr.Zero)
            {
                HwndSource.FromHwnd(hwnd)?.AddHook((IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled) =>
                    WindowProc(window, nominalMinWidth, nominalMinHeight, h, msg, wp, lp, ref handled));
            }

            // Căn chỉnh kích thước & vị trí ban đầu theo đúng rcWork + DPI thực của màn hình hiện tại
            initializedBounds = true;
            FitWindowToCurrentWorkArea(window, prefW, prefH, nominalMinWidth, nominalMinHeight, fillRatio: 0.92, recenter: true);
            ApplyCornerAndBorderState(window, outerBorder, titleBarBorder, statusBarBorder, maximizeRestoreButton);
            ForceRefreshNonClientAndRenderSurface(window);
            onDisplayOrDpiChanged?.Invoke();
        };

        window.DpiChanged += (_, _) =>
        {
            window.Dispatcher.BeginInvoke(DispatcherPriority.Render, () => RefreshDisplayAndDpiLayout(recenter: false));
        };

        window.StateChanged += (_, _) =>
        {
            ApplyCornerAndBorderState(window, outerBorder, titleBarBorder, statusBarBorder, maximizeRestoreButton);
            if (window.WindowState != WindowState.Minimized)
            {
                window.Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
                {
                    ForceRefreshNonClientAndRenderSurface(window);
                    onDisplayOrDpiChanged?.Invoke();
                });
            }
        };

        SystemEvents.DisplaySettingsChanged += displayChangedHandler;
        window.Closed += (_, _) => SystemEvents.DisplaySettingsChanged -= displayChangedHandler;
    }

    /// <summary>
    /// Đảm bảo cửa sổ (chính hoặc nổi) luôn nằm trọn trong vùng làm việc thực tế (rcWork) của màn hình hiện tại
    /// ở mọi tỷ lệ scale (100%..250%+) và mọi độ phân giải.
    /// </summary>
    public static void FitWindowToCurrentWorkArea(
        Window window,
        double preferredWidth,
        double preferredHeight,
        double nominalMinWidth,
        double nominalMinHeight,
        double fillRatio = 0.92,
        bool recenter = false)
    {
        if (window.WindowState == WindowState.Minimized) return;

        var (workDip, workPx, _, _) = GetMonitorMetrics(window);
        if (workDip.Width <= 100 || workDip.Height <= 100) return;

        // Tự động hạ MinWidth / MinHeight nếu màn hình (sau scale) nhỏ hơn mức danh định
        double safeMinW = Math.Min(nominalMinWidth, Math.Max(320.0, Math.Floor(workDip.Width - 16.0)));
        double safeMinH = Math.Min(nominalMinHeight, Math.Max(260.0, Math.Floor(workDip.Height - 16.0)));
        if (Math.Abs(window.MinWidth - safeMinW) > 0.5) window.MinWidth = safeMinW;
        if (Math.Abs(window.MinHeight - safeMinH) > 0.5) window.MinHeight = safeMinH;

        if (window.WindowState == WindowState.Maximized)
        {
            // Đồng bộ trực tiếp khung Maximized với rcWork vật lý mới (chống mảng đen khi hạ scale 125% -> 100%)
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd != IntPtr.Zero)
            {
                int wPx = Math.Max(200, workPx.Right - workPx.Left);
                int hPx = Math.Max(150, workPx.Bottom - workPx.Top);
                SetWindowPos(hwnd, IntPtr.Zero, workPx.Left, workPx.Top, wPx, hPx, SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
            }
            return;
        }

        double maxW = Math.Floor(workDip.Width * (recenter ? fillRatio : 1.0));
        double maxH = Math.Floor(workDip.Height * (recenter ? fillRatio : 1.0));

        double targetW = recenter
            ? Math.Clamp(preferredWidth, safeMinW, Math.Max(safeMinW, maxW))
            : Math.Clamp(double.IsNaN(window.Width) ? window.ActualWidth : window.Width, safeMinW, Math.Max(safeMinW, workDip.Width));
        double targetH = recenter
            ? Math.Clamp(preferredHeight, safeMinH, Math.Max(safeMinH, maxH))
            : Math.Clamp(double.IsNaN(window.Height) ? window.ActualHeight : window.Height, safeMinH, Math.Max(safeMinH, workDip.Height));

        window.Width = Math.Round(targetW);
        window.Height = Math.Round(targetH);

        if (recenter)
        {
            window.Left = Math.Round(workDip.Left + Math.Max(0.0, (workDip.Width - window.Width) / 2.0));
            window.Top = Math.Round(workDip.Top + Math.Max(0.0, (workDip.Height - window.Height) / 2.0));
        }
        else
        {
            double curL = double.IsNaN(window.Left) ? workDip.Left : window.Left;
            double curT = double.IsNaN(window.Top) ? workDip.Top : window.Top;
            double maxLeft = Math.Max(workDip.Left, workDip.Right - window.Width);
            double maxTop = Math.Max(workDip.Top, workDip.Bottom - window.Height);
            window.Left = Math.Round(Math.Clamp(curL, workDip.Left, maxLeft));
            window.Top = Math.Round(Math.Clamp(curT, workDip.Top, maxTop));
        }
    }

    /// <summary>
    /// Ràng buộc mọi hộp thoại phụ (VFD Keypad, Cài đặt, Cập nhật, Call Options, Calculate, Define Tag...)
    /// luôn nằm gọn trong màn hình ở mọi tỷ lệ DPI (kể cả 150%–250% trên laptop 1080p/768p).
    /// </summary>
    public static void AttachDialogDpiClamp(Window dialog)
    {
        void ClampNow()
        {
            var (workDip, _, _, _) = GetMonitorMetrics(dialog.Owner ?? dialog);
            if (workDip.Width <= 100 || workDip.Height <= 100) return;

            dialog.MaxWidth = Math.Max(320.0, Math.Floor(workDip.Width * 0.94));
            dialog.MaxHeight = Math.Max(260.0, Math.Floor(workDip.Height * 0.94));

            dialog.UpdateLayout();

            double w = dialog.ActualWidth > 10 ? dialog.ActualWidth : (double.IsNaN(dialog.Width) ? 480 : dialog.Width);
            double h = dialog.ActualHeight > 10 ? dialog.ActualHeight : (double.IsNaN(dialog.Height) ? 360 : dialog.Height);
            w = Math.Min(w, dialog.MaxWidth);
            h = Math.Min(h, dialog.MaxHeight);

            double left = double.IsNaN(dialog.Left) ? workDip.Left + (workDip.Width - w) / 2.0 : dialog.Left;
            double top = double.IsNaN(dialog.Top) ? workDip.Top + (workDip.Height - h) / 2.0 : dialog.Top;
            dialog.Left = Math.Round(Math.Clamp(left, workDip.Left, Math.Max(workDip.Left, workDip.Right - w)));
            dialog.Top = Math.Round(Math.Clamp(top, workDip.Top, Math.Max(workDip.Top, workDip.Bottom - h)));
        }

        dialog.Loaded += (_, _) => ClampNow();
        dialog.DpiChanged += (_, _) => dialog.Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
        {
            ClampNow();
            ForceRefreshNonClientAndRenderSurface(dialog);
        });
    }

    /// <summary>
    /// Buộc đồng bộ lại khung Win32 / DWM và bề mặt vẽ WPF sau khi đổi DPI hoặc thay đổi độ phân giải màn hình,
    /// khắc phục hoàn toàn lỗi mảng đen trên cửa sổ WindowStyle="None" + WindowChrome.
    /// </summary>
    public static void ForceRefreshNonClientAndRenderSurface(Window window)
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd != IntPtr.Zero)
            {
                SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
                RedrawWindow(hwnd, IntPtr.Zero, IntPtr.Zero,
                    RDW_INVALIDATE | RDW_ERASE | RDW_FRAME | RDW_ALLCHILDREN | RDW_UPDATENOW);
            }

            window.InvalidateMeasure();
            window.InvalidateArrange();
            window.InvalidateVisual();
            window.UpdateLayout();
        }
        catch
        {
            // Bỏ qua an toàn nếu cửa sổ đang đóng
        }
    }

    public static void ApplyCornerAndBorderState(
        Window window,
        Border outerBorder,
        Border titleBarBorder,
        Border? statusBarBorder,
        Button maximizeRestoreButton)
    {
        if (window.WindowState == WindowState.Minimized)
        {
            // Giữ nguyên khung viền khi thu nhỏ xuống Taskbar để khôi phục mượt không nháy viền
            return;
        }

        if (window.WindowState == WindowState.Maximized)
        {
            ThemeManager.ApplyWindowCornerPreference(window, ThemeManager.DWMWCP_DONOTROUND);
            outerBorder.Margin = new Thickness(0);
            outerBorder.BorderThickness = new Thickness(0);
            outerBorder.CornerRadius = new CornerRadius(0);
            titleBarBorder.CornerRadius = new CornerRadius(0);
            if (statusBarBorder is not null) statusBarBorder.CornerRadius = new CornerRadius(0);
            maximizeRestoreButton.Content = "❐";
        }
        else
        {
            ThemeManager.ApplyWindowCornerPreference(window, ThemeManager.DWMWCP_ROUND);
            outerBorder.Margin = new Thickness(0);
            outerBorder.BorderThickness = new Thickness(1);
            outerBorder.CornerRadius = new CornerRadius(8);
            titleBarBorder.CornerRadius = new CornerRadius(7, 7, 0, 0);
            if (statusBarBorder is not null) statusBarBorder.CornerRadius = new CornerRadius(0, 0, 7, 7);
            maximizeRestoreButton.Content = "☐";
        }
    }

    private static (Rect WorkDip, WinRect WorkPx, double ScaleX, double ScaleY) GetMonitorMetrics(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        IntPtr monitor = IntPtr.Zero;
        if (hwnd != IntPtr.Zero)
            monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);

        if (monitor == IntPtr.Zero)
        {
            WinPoint pt = default;
            if (GetCursorPos(out var cur)) pt = cur;
            monitor = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
        }

        double scaleX = 1.0, scaleY = 1.0;
        if (monitor != IntPtr.Zero)
        {
            try
            {
                if (GetDpiForMonitor(monitor, MDT_EFFECTIVE_DPI, out uint dx, out uint dy) == 0 && dx > 0 && dy > 0)
                {
                    scaleX = dx / 96.0;
                    scaleY = dy / 96.0;
                }
            }
            catch
            {
                // Fallback bên dưới
            }
        }

        if (Math.Abs(scaleX - 1.0) < 0.001 && hwnd != IntPtr.Zero)
        {
            try
            {
                uint winDpi = GetDpiForWindow(hwnd);
                if (winDpi > 0)
                    scaleX = scaleY = winDpi / 96.0;
            }
            catch
            {
                var dpi = VisualTreeHelper.GetDpi(window);
                if (dpi.DpiScaleX > 0) scaleX = dpi.DpiScaleX;
                if (dpi.DpiScaleY > 0) scaleY = dpi.DpiScaleY;
            }
        }

        if (monitor != IntPtr.Zero)
        {
            var info = new MonitorInfo { CbSize = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(monitor, ref info))
            {
                WinRect work = info.RcWork;
                double left = work.Left / scaleX;
                double top = work.Top / scaleY;
                double w = (work.Right - work.Left) / scaleX;
                double h = (work.Bottom - work.Top) / scaleY;
                return (new Rect(left, top, Math.Max(1, w), Math.Max(1, h)), work, scaleX, scaleY);
            }
        }

        Rect fallback = SystemParameters.WorkArea;
        WinRect fbPx = new()
        {
            Left = (int)Math.Round(fallback.Left * scaleX),
            Top = (int)Math.Round(fallback.Top * scaleY),
            Right = (int)Math.Round(fallback.Right * scaleX),
            Bottom = (int)Math.Round(fallback.Bottom * scaleY)
        };
        return (fallback, fbPx, scaleX, scaleY);
    }

    private static IntPtr WindowProc(
        Window window,
        double nominalMinWidth,
        double nominalMinHeight,
        IntPtr hwnd,
        int msg,
        IntPtr wParam,
        IntPtr lParam,
        ref bool handled)
    {
        if (msg == WM_GETMINMAXINFO)
        {
            IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (monitor != IntPtr.Zero)
            {
                var info = new MonitorInfo { CbSize = Marshal.SizeOf<MonitorInfo>() };
                if (GetMonitorInfo(monitor, ref info))
                {
                    var mmi = Marshal.PtrToStructure<MinMaxInfo>(lParam);
                    WinRect work = info.RcWork;
                    WinRect mon = info.RcMonitor;

                    int workW = Math.Abs(work.Right - work.Left);
                    int workH = Math.Abs(work.Bottom - work.Top);

                    mmi.PtMaxPosition.X = Math.Abs(work.Left - mon.Left);
                    mmi.PtMaxPosition.Y = Math.Abs(work.Top - mon.Top);
                    mmi.PtMaxSize.X = workW;
                    mmi.PtMaxSize.Y = workH;

                    // Tính MinTrackSize theo đúng DPI hiện tại và không bao giờ vượt quá rcWork
                    double scaleX = 1.0, scaleY = 1.0;
                    try
                    {
                        if (GetDpiForMonitor(monitor, MDT_EFFECTIVE_DPI, out uint dx, out uint dy) == 0 && dx > 0 && dy > 0)
                        {
                            scaleX = dx / 96.0;
                            scaleY = dy / 96.0;
                        }
                    }
                    catch { }

                    int minPxW = (int)Math.Round(nominalMinWidth * scaleX);
                    int minPxH = (int)Math.Round(nominalMinHeight * scaleY);
                    mmi.PtMinTrackSize.X = Math.Min(minPxW, Math.Max(320, workW));
                    mmi.PtMinTrackSize.Y = Math.Min(minPxH, Math.Max(260, workH));

                    Marshal.StructureToPtr(mmi, lParam, true);
                    handled = true;
                }
            }
        }
        else if (msg == WM_DPICHANGED)
        {
            // Để WPF xử lý gốc trước (handled = false), sau đó ép đồng bộ khung & vẽ lại để tuyệt đối không sinh mảng đen
            window.Dispatcher.BeginInvoke(DispatcherPriority.Render, () =>
            {
                ForceRefreshNonClientAndRenderSurface(window);
            });
        }

        return IntPtr.Zero;
    }
}
