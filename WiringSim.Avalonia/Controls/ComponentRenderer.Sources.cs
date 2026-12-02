using WiringSim.Avalonia.Helpers;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using WiringSim.Models;
using WiringSim.Models.Components.Sources;
using WiringSim.Avalonia.Services;
using WiringSim.Core.Services;

namespace WiringSim.Avalonia.Controls;

/// <summary>
/// Phần vẽ vector sát thực tế cho nhóm Nguồn cấp (DC PSU tổ ong/DIN-rail, Nguồn AC 1 Pha &amp; 3 Pha):
/// - Giữ nguyên 100% Width/Height, tọa độ chân Terminal và các vùng bấm ComponentHitZone (DC_MINUS, DC_PLUS, DC_CYCLE).
/// </summary>
public static partial class ComponentRenderer
{
    private static void DrawDcSource(
        DrawingContext dc,
        DcSourceComponent src,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        // 1. Vỏ kim loại nhôm xám công nghiệp kiểu bộ nguồn DIN-rail / tổ ong (MeanWell NDR / HDR)
        Rect shell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        IBrush metalShell = src.IsBurnedOut
            ? BurnedBodyBrush
            : CreateVerticalGradient("#CBD5E1", "#8C9BB0");
        IPen shellBorder = CreatePen(theme.IsDark ? "#94A3B8" : "#475569", 1.25);
        dc.DrawRoundedRectangle(metalShell, shellBorder, shell, 6.5, 6.5);

        // Vát sáng mép trên vỏ nhôm
        dc.DrawLine(CreatePen("#99FFFFFF", 1.0), new Point(shell.Left + 5, shell.Top + 1.0), new Point(shell.Right - 5, shell.Top + 1.0));

        // 2. Dải khe tản nhiệt tổ ong/rãnh kim loại ở đỉnh nguồn
        Rect ventBand = new(shell.Left + 5, shell.Top + 4, shell.Width - 10, 9.5);
        dc.DrawRoundedRectangle(CreateSolid("#334155"), CreatePen("#475569", 0.7), ventBand, 2.2, 2.2);
        IPen ventSlotPen = CreatePen("#0F172A", 1.4);
        for (double vx = ventBand.Left + 5; vx < ventBand.Right - 4; vx += 5.5)
        {
            dc.DrawLine(ventSlotPen, new Point(vx, ventBand.Top + 2.0), new Point(vx, ventBand.Bottom - 2.0));
        }

        // Nhãn DC PSU & Đèn LED báo nguồn DC OK xanh lá có quầng sáng
        var brandFt = FormatText("DC PSU", 8.2, BoldTypeface, CreateSolid("#0F172A"), dpiScale);
        dc.DrawText(brandFt, new Point(shell.Left + 7, ventBand.Bottom + 3.0));

        Point ledPt = new(shell.Right - 11.5, ventBand.Bottom + 8.0);
        dc.DrawEllipse(CreateRadialGlow("#9922C55E", "#0022C55E"), null, ledPt, 8.0, 8.0);
        dc.DrawEllipse(CreateSolid("#22C55E"), CreatePen("#DCFCE7", 0.85), ledPt, 3.2, 3.2);
        var okFt = FormatText("OK", 6.4, BoldTypeface, CreateSolid("#15803D"), dpiScale);
        dc.DrawText(okFt, new Point(ledPt.X - okFt.Width - 5.5, ledPt.Y - okFt.Height / 2.0));

        // 3. Màn hình hiển thị điện áp & hai nút chỉnh - / + (GIỮ NGUYÊN Rect HitZones!)
        Rect screen = new(body.X + 30, body.Y + 31, body.Width - 60, 28);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#070D17", "#111A2B"), CreatePen("#334155", 1.2), screen, 4.5, 4.5);
        dc.DrawLine(CreatePen("#28FFFFFF", 0.9), new Point(screen.Left + 3, screen.Top + 1.2), new Point(screen.Right - 3, screen.Top + 1.2));

        var voltText = FormatText($"{src.OutputVoltage:0}VDC", 12.2, MonoTypeface, CreateSolid("#38BDF8"), dpiScale);
        dc.DrawText(voltText, new Point(screen.X + (screen.Width - voltText.Width) / 2.0, screen.Y + (screen.Height - voltText.Height) / 2.0));

        Rect btnMinus = new(body.X + 7, body.Y + 33, 20, 24);
        Rect btnPlus = new(body.Right - 27, body.Y + 33, 20, 24);
        DrawBeveledMicroButton(dc, btnMinus, "−", dpiScale);
        DrawBeveledMicroButton(dc, btnPlus, "+", dpiScale);

        // 4. Cầu đấu ốc vít kim loại +V / -V ở đáy bộ nguồn
        Rect termDeck = new(shell.Left + 2.5, body.Bottom - 26.0, shell.Width - 5.0, 24.5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#1E293B", "#0F172A"), CreatePen("#334155", 0.9), termDeck, 4.5, 4.5);

        // Vách ngăn cách điện giữa +V và -V
        double midX = body.X + body.Width / 2.0;
        dc.DrawLine(CreatePen("#475569", 1.4), new Point(midX, termDeck.Top + 2), new Point(midX, termDeck.Bottom - 2));

        double plusX = src.X + src.PlusTerminal.RelX;
        double minusX = src.X + src.MinusTerminal.RelX;
        double screwY = termDeck.Bottom - 8.5;

        DrawMetallicScrewHead(dc, new Point(plusX, screwY), screwRadius: 4.0, wellRadius: 5.1, darkHousing: true);
        DrawMetallicScrewHead(dc, new Point(minusX, screwY), screwRadius: 4.0, wellRadius: 5.1, darkHousing: true);

        var plusFt = FormatText("+V", 7.6, BoldTypeface, CreateSolid("#F87171"), dpiScale);
        var minusFt = FormatText("−V", 7.6, BoldTypeface, CreateSolid("#CBD5E1"), dpiScale);
        dc.DrawText(plusFt, new Point(plusX - plusFt.Width / 2.0, termDeck.Top + 1.5));
        dc.DrawText(minusFt, new Point(minusX - minusFt.Width / 2.0, termDeck.Top + 1.5));

        DrawSelectionOverlay(dc, src, body, isSelected, isHovered);

        hitZones.Add(new ComponentHitZone(src, btnMinus, "DC_MINUS", AllowedInDesignMode: true));
        hitZones.Add(new ComponentHitZone(src, btnPlus, "DC_PLUS", AllowedInDesignMode: true));
        hitZones.Add(new ComponentHitZone(src, screen, "DC_CYCLE", AllowedInDesignMode: true));
    }

    private static void DrawAc1PhaseSource(
        DrawingContext dc,
        Ac1PhaseSourceComponent src,
        Rect body,
        CanvasThemeColors theme,
        bool isSimulating,
        bool isSelected,
        bool isHovered,
        double dpiScale)
    {
        // 1. Khối cấp nguồn tủ điện 1 pha màu xám đậm công nghiệp
        Rect shell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        IBrush shellFill = src.IsBurnedOut
            ? BurnedBodyBrush
            : CreateVerticalGradient("#2D3646", "#151B26");
        dc.DrawRoundedRectangle(shellFill, CreatePen(theme.IsDark ? "#526075" : "#334155", 1.3), shell, 6.5, 6.5);

        // Vạch cảnh báo điện áp AC màu vàng-cam ở mép trên
        dc.DrawRoundedRectangle(CreateHorizontalGradient("#D97706", "#FBBF24"), null, new Rect(shell.Left + 6, shell.Top + 4.5, shell.Width - 12, 3.2), 1.5, 1.5);

        // Tiêu đề AC 1~ & LED trạng thái (Đỏ khi mất pha, Xanh khi cấp nguồn)
        dc.DrawText(FormatText("AC 1~ FEED", 8.0, BoldTypeface, CreateSolid("#FDE68A"), dpiScale), new Point(shell.Left + 8, shell.Top + 11.0));
        Point ledPt = new(shell.Right - 11.5, shell.Top + 16.0);
        if (src.IsPhaseL1Lost)
        {
            dc.DrawEllipse(CreateRadialGlow("#CCEF4444", "#00EF4444"), null, ledPt, 8.5, 8.5);
            dc.DrawEllipse(CreateSolid("#EF4444"), CreatePen("#FEE2E2", 0.8), ledPt, 3.6, 3.6);
        }
        else if (isSimulating)
        {
            dc.DrawEllipse(CreateRadialGlow("#9922C55E", "#0022C55E"), null, ledPt, 8.0, 8.0);
            dc.DrawEllipse(CreateSolid("#22C55E"), CreatePen("#DCFCE7", 0.8), ledPt, 3.4, 3.4);
        }
        else
        {
            dc.DrawEllipse(CreateSolid("#475569"), CreatePen("#64748B", 0.7), ledPt, 3.2, 3.2);
        }

        // 2. Ô hiển thị thông số nguồn / Cảnh báo mất pha
        Rect screen = new(shell.Left + 8, shell.Top + 26.5, shell.Width - 16, 26.5);
        dc.DrawRoundedRectangle(
            CreateSolid(src.IsPhaseL1Lost ? "#3B1115" : "#0A101B"),
            CreatePen(src.IsPhaseL1Lost ? "#EF4444" : "#475569", src.IsPhaseL1Lost ? 1.3 : 1.0),
            screen, 4.0, 4.0);

        string label = src.IsPhaseL1Lost ? $"X {LocalizationManager.Get("Str.Vis.LostLine")}" : $"{src.OutputVoltage:0}V ~ 50Hz";
        var txt = FormatText(label, src.IsPhaseL1Lost ? 8.6 : 10.6, MonoTypeface, CreateSolid(src.IsPhaseL1Lost ? "#FCA5A5" : "#FDE68A"), dpiScale);
        dc.DrawText(txt, new Point(screen.X + (screen.Width - txt.Width) / 2.0, screen.Y + (screen.Height - txt.Height) / 2.0));

        // 3. Cầu đấu ốc vít kim loại L / N ở đáy khối nguồn
        Rect termDeck = new(shell.Left + 2.5, body.Bottom - 29.0, shell.Width - 5.0, 27.5);
        dc.DrawRoundedRectangle(CreateSolid("#0B0F17"), CreatePen("#334155", 0.85), termDeck, 4.5, 4.5);

        double midX = body.X + body.Width / 2.0;
        dc.DrawRectangle(CreateHorizontalGradient("#475569", "#1E293B"), null, new Rect(midX - 1.4, termDeck.Top + 1, 2.8, termDeck.Height - 2));

        double lx = src.X + src.LineTerminal.RelX;
        double nx = src.X + src.NeutralTerminal.RelX;
        double screwY = termDeck.Bottom - 8.5;

        // Kẹp & vít pha L
        Rect lPlate = new(lx - 8, screwY - 5.4, 16, 10.8);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#7A889B", "#475569"), CreatePen("#1E293B", 0.7), lPlate, 2, 2);
        DrawMetallicScrewHead(dc, new Point(lx, screwY), screwRadius: 3.9, wellRadius: 5.0, darkHousing: true);

        // Kẹp & vít trung tính N
        Rect nPlate = new(nx - 8, screwY - 5.4, 16, 10.8);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#7A889B", "#475569"), CreatePen("#1E293B", 0.7), nPlate, 2, 2);
        DrawMetallicScrewHead(dc, new Point(nx, screwY), screwRadius: 3.9, wellRadius: 5.0, darkHousing: true);

        // Nhãn pha có chỉ thị mất pha trực quan
        string lTag = src.IsPhaseL1Lost ? "L X" : "L";
        var lFt = FormatText(lTag, 8.0, BoldTypeface, CreateSolid("#F87171"), dpiScale);
        var nFt = FormatText("N", 8.0, BoldTypeface, CreateSolid("#60A5FA"), dpiScale);
        dc.DrawText(lFt, new Point(lx - lFt.Width / 2.0, termDeck.Top + 1.5));
        dc.DrawText(nFt, new Point(nx - nFt.Width / 2.0, termDeck.Top + 1.5));

        DrawSelectionOverlay(dc, src, body, isSelected, isHovered);
    }

    private static void DrawAc3PhaseSource(
        DrawingContext dc,
        Ac3PhaseSourceComponent src,
        Rect body,
        CanvasThemeColors theme,
        bool isSimulating,
        bool isSelected,
        bool isHovered,
        double dpiScale)
    {
        // 1. Khối thanh cái cấp nguồn 3 pha công nghiệp (5 chân: L1, L2, L3, N, PE)
        Rect shell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        IBrush shellFill = src.IsBurnedOut
            ? BurnedBodyBrush
            : CreateVerticalGradient("#2D3646", "#151B26");
        dc.DrawRoundedRectangle(shellFill, CreatePen(theme.IsDark ? "#526075" : "#334155", 1.3), shell, 6.5, 6.5);

        // Thanh nhận diện 3 pha vàng cam công nghiệp
        dc.DrawRoundedRectangle(CreateHorizontalGradient("#D97706", "#FACC15"), null, new Rect(shell.Left + 6, shell.Top + 4.5, shell.Width - 12, 3.2), 1.5, 1.5);

        bool anyLost = src.IsL1Lost || src.IsL2Lost || src.IsL3Lost;
        double phaseV = Math.Round(src.LineVoltage / Math.Sqrt(3.0), 0);
        string hdrText = $"3~ {src.LineVoltage:0}V/{phaseV:0}V • 50Hz";
        dc.DrawText(FormatText(hdrText, 9.4, BoldTypeface, CreateSolid("#FDE68A"), dpiScale), new Point(shell.Left + 9, shell.Top + 11.0));

        // Đèn LED tổng trạng thái nguồn 3 pha
        Point ledPt = new(shell.Right - 13.0, shell.Top + 16.5);
        if (anyLost)
        {
            dc.DrawEllipse(CreateRadialGlow("#CCEF4444", "#00EF4444"), null, ledPt, 9.0, 9.0);
            dc.DrawEllipse(CreateSolid("#EF4444"), CreatePen("#FEE2E2", 0.9), ledPt, 3.8, 3.8);
        }
        else if (isSimulating)
        {
            dc.DrawEllipse(CreateRadialGlow("#9922C55E", "#0022C55E"), null, ledPt, 8.5, 8.5);
            dc.DrawEllipse(CreateSolid("#22C55E"), CreatePen("#DCFCE7", 0.9), ledPt, 3.6, 3.6);
        }
        else
        {
            dc.DrawEllipse(CreateSolid("#475569"), CreatePen("#64748B", 0.7), ledPt, 3.4, 3.4);
        }

        // 2. Khoang cầu đấu 5 cực có vách ngăn cách điện & thanh cái màu chuẩn IEC
        Rect termDeck = new(shell.Left + 3.0, shell.Top + 28.0, shell.Width - 6.0, shell.Bottom - shell.Top - 30.5);
        dc.DrawRoundedRectangle(CreateSolid("#0B0F17"), CreatePen("#334155", 0.9), termDeck, 4.5, 4.5);

        // 4 vách ngăn pha giữa 5 cực (x = 40, 80, 120, 160)
        for (int p = 1; p < 5; p++)
        {
            double bx = body.X + p * 40.0;
            dc.DrawRectangle(CreateHorizontalGradient("#475569", "#1E293B"), null, new Rect(bx - 1.3, termDeck.Top + 1, 2.6, termDeck.Height - 2));
        }

        (Terminal Term, string BarHex, string TextHex, bool IsLost)[] poles =
        [
            (src.L1Terminal, "#EF4444", "#FCA5A5", src.IsL1Lost),
            (src.L2Terminal, "#CA8A04", "#FDE047", src.IsL2Lost),
            (src.L3Terminal, "#2563EB", "#93C5FD", src.IsL3Lost),
            (src.NeutralTerminal, "#64748B", "#CBD5E1", false),
            (src.PeTerminal, "#16A34A", "#86EFAC", false)
        ];

        double screwY = termDeck.Bottom - 9.5;
        foreach (var (term, barHex, txtHex, isLost) in poles)
        {
            double cx = src.X + term.RelX;

            // Hộp nhãn pha màu chuẩn trên đầu mỗi cực (chuyển sang đỏ kèm ✕ khi giả lập mất pha)
            Rect badge = new(cx - 14.0, termDeck.Top + 4.5, 28.0, 16.0);
            dc.DrawRoundedRectangle(
                CreateSolid(isLost ? "#7F1D1D" : "#161E2E"),
                CreatePen(isLost ? "#EF4444" : barHex, isLost ? 1.3 : 1.1),
                badge, 3.0, 3.0);

            string tag = isLost ? "X" : term.Name;
            var lbl = FormatText(tag, 8.2, BoldTypeface, CreateSolid(isLost ? "#FEE2E2" : txtHex), dpiScale);
            dc.DrawText(lbl, new Point(cx - lbl.Width / 2.0, badge.Y + (badge.Height - lbl.Height) / 2.0));

            // Thanh dẫn đồng/màu pha nối từ nhãn xuống cầu đấu ốc vít
            if (isLost)
            {
                IPen lostPen = CreateDashedPen("#EF4444", 1.6, isDot: true);
                dc.DrawLine(lostPen, new Point(cx, badge.Bottom + 1), new Point(cx, screwY - 6));
            }
            else
            {
                dc.DrawLine(CreatePen(barHex, 2.8), new Point(cx, badge.Bottom + 1), new Point(cx, screwY - 6));
            }

            // Cầu đấu ốc vít kim loại 4 cạnh
            Rect plate = new(cx - 8.2, screwY - 5.4, 16.4, 10.8);
            dc.DrawRoundedRectangle(CreateVerticalGradient("#7A889B", "#475569"), CreatePen("#1E293B", 0.75), plate, 2.0, 2.0);
            DrawMetallicScrewHead(dc, new Point(cx, screwY), screwRadius: 3.9, wellRadius: 5.0, darkHousing: true);
        }

        DrawSelectionOverlay(dc, src, body, isSelected, isHovered);
    }

    private static void DrawBeveledMicroButton(DrawingContext dc, Rect rect, string text, double dpiScale)
    {
        dc.DrawRoundedRectangle(CreateSolid("#44000000"), null, new Rect(rect.X, rect.Y + 1.2, rect.Width, rect.Height), 4, 4);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#334155", "#1E293B"), CreatePen("#64748B", 0.9), rect, 4, 4);
        dc.DrawLine(CreatePen("#44FFFFFF", 0.8), new Point(rect.Left + 2, rect.Top + 1.0), new Point(rect.Right - 2, rect.Top + 1.0));
        var ft = FormatText(text, 9.5, BoldTypeface, Brushes.White, dpiScale);
        dc.DrawText(ft, new Point(rect.X + (rect.Width - ft.Width) / 2.0, rect.Y + (rect.Height - ft.Height) / 2.0 - 0.5));
    }
}
