using WiringSim.Avalonia.Helpers;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Enums;
using WiringSim.Avalonia.Services;
using WiringSim.Core.Services;

namespace WiringSim.Avalonia.Controls;

/// <summary>
/// Phần vẽ vector độ phân giải cao cho nhóm Aptomat (MCB 1P &amp; MCB 3P) theo phong cách công nghiệp Schneider Acti9 / LS.
/// Giữ nguyên 100% kích thước (Width/Height), tọa độ chân Terminal và vùng bấm ComponentHitZone ("MCB_TOGGLE").
/// </summary>
public static partial class ComponentRenderer
{
    private static void DrawMcb(
        DrawingContext dc,
        ElectricalComponent comp,
        bool isOn,
        bool isTripped,
        int poles,
        bool isThreePhase,
        McbCurveType curveType,
        int ratedAmps,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        // 1. Thân vỏ nhựa công nghiệp màu trắng xám có tạo khối 3D nổi (giữ sắc nét trên cả Dark & Light Mode)
        Rect shellRect = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        IBrush shellFill = comp.IsBurnedOut
            ? BurnedBodyBrush
            : CreateVerticalGradient("#F4F7FA", "#D3DCE6");
        IPen shellBorder = CreatePen(theme.IsDark ? "#94A3B8" : "#475569", 1.25);
        dc.DrawRoundedRectangle(shellFill, shellBorder, shellRect, 7, 7);

        // 2. Hai bậc hốc đấu dây âm trên / dưới (Top & Bottom Terminal Shoulders)
        const double shoulderH = 15.6;
        Rect topBay = new(shellRect.X + 1.0, shellRect.Y + 1.0, shellRect.Width - 2.0, shoulderH);
        Rect botBay = new(shellRect.X + 1.0, shellRect.Bottom - 1.0 - shoulderH, shellRect.Width - 2.0, shoulderH);

        if (!comp.IsBurnedOut)
        {
            dc.DrawRoundedRectangle(CreateVerticalGradient("#BFCAD8", "#D6DFE9"), null, topBay, 5.5, 5.5);
            dc.DrawRoundedRectangle(CreateVerticalGradient("#D6DFE9", "#B4C0CF"), null, botBay, 5.5, 5.5);
        }

        // 3. Mặt trước nhô cao chuẩn DIN-rail (Protruding Front Escutcheon)
        Rect frontDeck = new(shellRect.X + 1.0, topBay.Bottom - 0.5, shellRect.Width - 2.0, botBay.Top - topBay.Bottom + 1.0);
        if (!comp.IsBurnedOut)
        {
            dc.DrawRectangle(CreateVerticalGradient("#F9FBFD", "#E1E8F0"), null, frontDeck);
            // Viền sáng cạnh trên & viền bóng cạnh dưới tạo độ nổi 3D cho mặt hộp
            dc.DrawLine(CreatePen("#FFFFFF", 1.0), new Point(frontDeck.Left + 1, frontDeck.Top + 0.6), new Point(frontDeck.Right - 1, frontDeck.Top + 0.6));
            dc.DrawLine(CreatePen("#94A3B8", 1.0), new Point(frontDeck.Left + 1, frontDeck.Bottom - 0.6), new Point(frontDeck.Right - 1, frontDeck.Bottom - 0.6));
            dc.DrawLine(CreatePen("#A8B5C4", 0.85), new Point(frontDeck.Left + 1, frontDeck.Top - 0.4), new Point(frontDeck.Right - 1, frontDeck.Top - 0.4));
            dc.DrawLine(CreatePen("#FFFFFF", 0.85), new Point(frontDeck.Left + 1, frontDeck.Bottom + 0.4), new Point(frontDeck.Right - 1, frontDeck.Bottom + 0.4));
        }

        // 4. Rãnh chia cực 3D (đậm và rõ rệt giữa các cực ở bản 3P, mảnh tinh tế ở bản 1P+N)
        double poleW = body.Width / poles;
        for (int p = 1; p < poles; p++)
        {
            double xDiv = body.X + poleW * p;
            // Vách ngăn hồ quang trên hốc đấu dây trên/dưới
            dc.DrawLine(CreatePen("#64748B", isThreePhase ? 1.8 : 1.3), new Point(xDiv, topBay.Top + 1), new Point(xDiv, topBay.Bottom));
            dc.DrawLine(CreatePen("#F8FAFC", 0.8), new Point(xDiv + 1.2, topBay.Top + 1.5), new Point(xDiv + 1.2, topBay.Bottom - 1));

            dc.DrawLine(CreatePen("#64748B", isThreePhase ? 1.8 : 1.3), new Point(xDiv, botBay.Top), new Point(xDiv, botBay.Bottom - 1));
            dc.DrawLine(CreatePen("#F8FAFC", 0.8), new Point(xDiv + 1.2, botBay.Top + 1), new Point(xDiv + 1.2, botBay.Bottom - 1.5));

            // Đường rãnh ghép module chạy dọc mặt trước
            dc.DrawLine(CreatePen(isThreePhase ? "#94A3B8" : "#BAC5D3", isThreePhase ? 1.1 : 0.85), new Point(xDiv, frontDeck.Top + 1), new Point(xDiv, frontDeck.Bottom - 1));
            dc.DrawLine(CreatePen("#FFFFFF", 0.8), new Point(xDiv + 1.0, frontDeck.Top + 1), new Point(xDiv + 1.0, frontDeck.Bottom - 1));
        }

        // 5. Hốc bắt vít & đầu ốc vít kim loại 4 cạnh căn đúng tọa độ chân Terminal
        foreach (var term in comp.Terminals)
        {
            double tx = comp.X + term.RelX;
            bool isTop = term.Side == TerminalSide.Top;
            double cy = isTop ? (topBay.Top + topBay.Height * 0.50) : (botBay.Top + botBay.Height * 0.50);

            // Hốc trụ âm bằng nhựa bao quanh ốc vít
            Rect pocket = new(tx - 7.6, cy - 6.6, 15.2, 13.2);
            dc.DrawRoundedRectangle(CreateVerticalGradient("#94A3B8", "#CBD5E1"), CreatePen("#64748B", 0.75), pocket, 3.6, 3.6);

            DrawMetallicScrewHead(dc, new Point(tx, cy), screwRadius: 4.0, wellRadius: 5.2, darkHousing: false);

            // Ký hiệu số cực in chìm bên cạnh hốc vít (1,3,5 trên / 2,4,6 dưới)
            var pinFt = FormatText(term.Id, 6.8, BoldTypeface, CreateSolid("#334155"), dpiScale);
            double lblX = tx + 8.6;
            if (lblX + pinFt.Width > shellRect.Right - 2.0)
                lblX = tx - 8.6 - pinFt.Width;
            dc.DrawText(pinFt, new Point(lblX, cy - pinFt.Height / 2.0));
        }

        // 6. Vạch nhận diện dòng thiết bị công nghiệp & nhãn dòng định mức/đặc tuyến (C16, C32...)
        Rect brandStripe = new(frontDeck.Left + 5, frontDeck.Top + 2.0, frontDeck.Width - 10, 2.2);
        dc.DrawRoundedRectangle(CreateHorizontalGradient("#16A34A", "#059669"), null, brandStripe, 1.1, 1.1);

        double ratingRowTop = brandStripe.Bottom + 1.4;
        string curveLabel = $"{curveType}{ratedAmps}";
        var curveFt = FormatText(curveLabel, isThreePhase ? 9.8 : 9.4, BoldTypeface, CreateSolid("#0F172A"), dpiScale);
        dc.DrawText(curveFt, new Point(frontDeck.Left + 6, ratingRowTop));

        // Thông số điện áp & dòng cắt 6000A đóng khung chuẩn IEC 60898
        string voltSpec = isThreePhase ? "400V~" : "230V~";
        var voltFt = FormatText(voltSpec, 6.8, BoldTypeface, CreateSolid("#475569"), dpiScale);
        double voltY = ratingRowTop + (curveFt.Height - voltFt.Height) / 2.0 + 0.3;
        if (isThreePhase)
        {
            double specX = frontDeck.Left + 6 + curveFt.Width + 6;
            dc.DrawText(voltFt, new Point(specX, voltY));

            // Khung đóng hộp chuẩn [6000] bên phải
            var kaFt = FormatText("6000", 6.3, MonoTypeface, CreateSolid("#1E293B"), dpiScale);
            Rect kaBox = new(frontDeck.Right - kaFt.Width - 10, ratingRowTop + 1.4, kaFt.Width + 5, 9.6);
            dc.DrawRoundedRectangle(CreateSolid("#FFFFFF"), CreatePen("#475569", 0.8), kaBox, 1.5, 1.5);
            dc.DrawText(kaFt, new Point(kaBox.X + 2.5, kaBox.Y + (kaBox.Height - kaFt.Height) / 2.0));
        }
        else
        {
            dc.DrawText(voltFt, new Point(frontDeck.Right - voltFt.Width - 6, voltY));
        }

        // 7. Ô cửa sổ chỉ thị trạng thái cơ khí (Đỏ = ON, Xanh lá = OFF, Vàng/Cam = TRIP)
        Rect statusWin = new(body.X + 7, body.Y + 34.8, body.Width - 14, 11.8);
        dc.DrawRoundedRectangle(CreateSolid("#0F172A"), CreatePen("#475569", 0.9), statusWin, 2.5, 2.5);

        Rect flagRect = new(statusWin.X + 1.1, statusWin.Y + 1.1, statusWin.Width - 2.2, statusWin.Height - 2.2);
        IBrush flagFill = isTripped
            ? CreateVerticalGradient("#FBBF24", "#EA580C")
            : (isOn ? CreateVerticalGradient("#EF4444", "#B91C1C") : CreateVerticalGradient("#22C55E", "#15803D"));
        dc.DrawRoundedRectangle(flagFill, null, flagRect, 1.8, 1.8);

        // Vệt bóng kính nhẹ phía trên cửa sổ chỉ thị
        dc.DrawLine(CreatePen("#55FFFFFF", 0.9), new Point(flagRect.Left + 1.5, flagRect.Top + 1.0), new Point(flagRect.Right - 1.5, flagRect.Top + 1.0));

        string statusStr = isTripped ? "TRIP!" : (isOn ? "I • ON" : "O • OFF");
        IBrush statusTextBrush = isTripped ? CreateSolid("#1C1917") : Brushes.White;
        var stTxt = FormatText(statusStr, 7.6, BoldTypeface, statusTextBrush, dpiScale);
        dc.DrawText(stTxt, new Point(flagRect.X + (flagRect.Width - stTxt.Width) / 2.0, flagRect.Y + (flagRect.Height - stTxt.Height) / 2.0 - 0.3));

        // 8. Hốc cần gạt & Cần gạt nhựa nổi 3D (GIỮ NGUYÊN Rect leverSlot làm ComponentHitZone!)
        Rect leverSlot = new(body.X + 8, body.Y + 49, body.Width - 16, 38);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#0F172A", "#1E293B"), CreatePen("#64748B", 1.0), leverSlot, 4, 4);

        // Vẽ từng khoang cần gạt tách biệt theo từng cực (thấy rõ 3 khoang cực trên MCB 3P)
        double innerSlotPad = 2.0;
        double gap = isThreePhase ? 2.6 : 2.2;
        double cellW = (leverSlot.Width - innerSlotPad * 2 - gap * (poles - 1)) / poles;
        for (int p = 0; p < poles; p++)
        {
            double cx0 = leverSlot.X + innerSlotPad + p * (cellW + gap);
            Rect cellRect = new(cx0, leverSlot.Y + 2.0, cellW, leverSlot.Height - 4.0);
            dc.DrawRoundedRectangle(CreateVerticalGradient("#090E17", "#233044"), CreatePen("#334155", 0.7), cellRect, 2.5, 2.5);

            // Ký hiệu I / O khắc chìm trong khoang cực
            var markI = FormatText("I", 6.2, BoldTypeface, CreateSolid("#475569"), dpiScale);
            var markO = FormatText("O", 6.2, BoldTypeface, CreateSolid("#475569"), dpiScale);
            dc.DrawText(markI, new Point(cellRect.X + (cellRect.Width - markI.Width) / 2.0, cellRect.Top + 0.8));
            dc.DrawText(markO, new Point(cellRect.X + (cellRect.Width - markO.Width) / 2.0, cellRect.Bottom - markO.Height - 0.5));
        }

        // Tính tọa độ cần gạt rõ rệt cho 3 vị trí cơ khí: ON (trên), TRIP (giữa), OFF (dưới)
        double barHeight = 11.5;
        double handleY = isOn
            ? leverSlot.Y + 2.8
            : (isTripped ? leverSlot.Y + (leverSlot.Height - barHeight) / 2.0 : leverSlot.Bottom - barHeight - 2.8);

        // Cuống cần gạt 3D nối từ trục trống bên trong ra thanh tay gạt ở từng cực
        for (int p = 0; p < poles; p++)
        {
            double cx0 = leverSlot.X + innerSlotPad + p * (cellW + gap);
            double stemW = Math.Max(10.0, cellW - 6.0);
            double stemX = cx0 + (cellW - stemW) / 2.0;
            double stemY = isOn
                ? handleY + barHeight - 2.0
                : (isTripped ? leverSlot.Y + 8.5 : leverSlot.Y + 7.5);
            double stemH = isOn
                ? (leverSlot.Bottom - 7.0) - stemY
                : (isTripped ? leverSlot.Height - 17.0 : (handleY + 2.0) - stemY);

            if (stemH > 2.0)
            {
                Rect stemRect = new(stemX, stemY, stemW, stemH);
                IBrush stemFill = isTripped
                    ? CreateVerticalGradient("#9A3412", "#431407")
                    : (isOn ? CreateVerticalGradient("#1E293B", "#0F172A") : CreateVerticalGradient("#0F172A", "#334155"));
                dc.DrawRoundedRectangle(stemFill, CreatePen("#475569", 0.7), stemRect, 2, 2);
            }
        }

        // Bóng đổ 3D của cần gạt xuống khoang âm
        double shadowOffsetY = isOn ? 3.2 : (isTripped ? 2.2 : -2.6);
        Rect handleShadow = new(leverSlot.X + 3.0, handleY + shadowOffsetY, leverSlot.Width - 6.0, barHeight);
        dc.DrawRoundedRectangle(CreateSolid("#77000000"), null, handleShadow, 3.2, 3.2);

        // Thanh cần gạt nhựa nổi 3D (thanh liên động liền khối nối 3 cực ở MCB 3P)
        Rect handleBar = new(leverSlot.X + 2.5, handleY, leverSlot.Width - 5.0, barHeight);
        IBrush handleFill = isTripped
            ? CreateVerticalGradient("#F97316", "#C2410C")
            : (isOn ? CreateVerticalGradient("#3B4759", "#0F172A") : CreateVerticalGradient("#475569", "#1E293B"));
        IPen handleEdge = isTripped
            ? CreatePen("#FEF08A", 1.1)
            : (isOn ? CreatePen("#94A3B8", 1.0) : CreatePen("#64748B", 0.95));
        dc.DrawRoundedRectangle(handleFill, handleEdge, handleBar, 3.2, 3.2);

        // Gờ sáng 3D mép trên + vân chống trượt (knurling ridges) trên mặt thanh gạt
        dc.DrawLine(CreatePen("#88FFFFFF", 1.0), new Point(handleBar.Left + 3, handleBar.Top + 1.4), new Point(handleBar.Right - 3, handleBar.Top + 1.4));
        dc.DrawLine(CreatePen("#44000000", 0.9), new Point(handleBar.Left + 4, handleBar.Top + 5.6), new Point(handleBar.Right - 4, handleBar.Top + 5.6));
        dc.DrawLine(CreatePen("#33FFFFFF", 0.7), new Point(handleBar.Left + 4, handleBar.Top + 6.6), new Point(handleBar.Right - 4, handleBar.Top + 6.6));

        // Chốt thép liên động hai đầu thanh gạt cho bản 3P
        if (isThreePhase)
        {
            double pinY = handleBar.Y + handleBar.Height / 2.0;
            dc.DrawEllipse(CreateSolid("#CBD5E1"), CreatePen("#334155", 0.7), new Point(handleBar.Left + 4.5, pinY), 1.8, 1.8);
            dc.DrawEllipse(CreateSolid("#CBD5E1"), CreatePen("#334155", 0.7), new Point(handleBar.Right - 4.5, pinY), 1.8, 1.8);
        }

        // Vạch màu nhấn trạng thái tinh tế trên gờ thanh gạt
        string accentBarHex = isTripped ? "#FEF08A" : (isOn ? "#EF4444" : "#22C55E");
        dc.DrawRoundedRectangle(CreateSolid(accentBarHex), null, new Rect(handleBar.X + handleBar.Width * 0.34, handleBar.Bottom - 2.6, handleBar.Width * 0.32, 1.7), 0.8, 0.8);

        // 9. Giữ nguyên viền Selected / Hovered / Burned nổi lên trên vỏ để phản hồi tương tác rõ ràng
        if (comp.IsBurnedOut)
            dc.DrawRoundedRectangle(null, BurnedBorderPen, body, 8, 8);
        else if (isSelected)
            dc.DrawRoundedRectangle(null, SelectedBorderPen, body, 8, 8);
        else if (isHovered)
            dc.DrawRoundedRectangle(null, HoveredBorderPen, body, 8, 8);

        hitZones.Add(new ComponentHitZone(comp, leverSlot, "MCB_TOGGLE", AllowedInDesignMode: false));
    }

    /// <summary>
    /// Dựng đồ họa sát thực tế cho Aptomat khối công nghiệp MCCB 3 Pha (Mitsubishi NF / LS ABS / Schneider NSX):
    /// - Thân vỏ nhựa khối đen/xám đậm có 4 vít bắt mặt nạ và vách ngăn pha sâu.
    /// - Cầu đấu thanh đồng bản to kèm ốc lục giác kim loại ở 2 đầu (căn đúng lưới 20px: 40 / 80 / 120).
    /// - Cần gạt lớn đổ bóng 3D chuyển dịch rõ rệt giữa 3 trạng thái ON / OFF / TRIP.
    /// - Nút nhấn cơ khí TEST (đỏ/vàng) có ComponentHitZone riêng ("MCCB_TEST_TRIP").
    /// </summary>
    private static void DrawMccb(
        DrawingContext dc,
        MccbComponent mccb,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        bool isOn = mccb.IsOn;
        bool isTripped = mccb.IsTripped;

        // 1. Khối thân vỏ ngoài màu đen / xám đậm công nghiệp
        Rect shell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        IBrush shellFill = mccb.IsBurnedOut
            ? BurnedBodyBrush
            : CreateVerticalGradient("#2B3340", "#121720");
        IPen shellPen = CreatePen(theme.IsDark ? "#526075" : "#334155", 1.35);
        dc.DrawRoundedRectangle(shellFill, shellPen, shell, 7.5, 7.5);

        // 2. Hai khoang cầu đấu thanh đồng bản to ở đầu trên & đầu dưới (y = 0..24 & bottom-24..bottom)
        const double busBayH = 24.0;
        Rect topBusBay = new(shell.X + 2.0, shell.Y + 1.5, shell.Width - 4.0, busBayH);
        Rect botBusBay = new(shell.X + 2.0, shell.Bottom - 1.5 - busBayH, shell.Width - 4.0, busBayH);
        dc.DrawRoundedRectangle(CreateSolid("#0B0F17"), null, topBusBay, 5.5, 5.5);
        dc.DrawRoundedRectangle(CreateSolid("#0B0F17"), null, botBusBay, 5.5, 5.5);

        // Vách ngăn cách điện hồ quang sâu giữa 3 pha (tại x = 60, 100) và vách biên (x = 20, 140)
        double[] dividerXs = [body.X + 20, body.X + 60, body.X + 100, body.X + 140];
        foreach (double dx in dividerXs)
        {
            double wWall = (dx == body.X + 60 || dx == body.X + 100) ? 4.2 : 2.6;
            IBrush wallBrush = CreateHorizontalGradient("#475569", "#1E293B");
            dc.DrawRectangle(wallBrush, CreatePen("#090D14", 0.6), new Rect(dx - wWall / 2.0, topBusBay.Top, wWall, busBayH + 1.5));
            dc.DrawRectangle(wallBrush, CreatePen("#090D14", 0.6), new Rect(dx - wWall / 2.0, botBusBay.Top - 1.5, wWall, busBayH + 1.5));
        }

        // Thanh đồng cái (Copper Busbar Lugs) & Ốc lục giác kim loại tại 6 chân (40, 80, 120)
        foreach (var term in mccb.Terminals)
        {
            double tx = mccb.X + term.RelX;
            bool isTop = term.Side == TerminalSide.Top;
            double busY = isTop ? (topBusBay.Top + 3.0) : (botBusBay.Top + 3.0);
            double busH = busBayH - 6.0;

            // Thanh đồng bản to màu đồng đỏ/vàng kim loại
            Rect copperLug = new(tx - 11.5, busY, 23.0, busH);
            IBrush copperFill = CreateHorizontalGradient("#B45309", "#F59E0B");
            dc.DrawRoundedRectangle(copperFill, CreatePen("#78350F", 0.9), copperLug, 2.2, 2.2);
            dc.DrawLine(CreatePen("#88FDE68A", 1.1), new Point(copperLug.Left + 2, copperLug.Top + 1.5), new Point(copperLug.Right - 2, copperLug.Top + 1.5));

            // Ốc lục giác (Hex Bolt) kim loại bắt thanh đồng
            Point boltCenter = new(tx, copperLug.Y + copperLug.Height / 2.0);
            DrawHexBoltHead(dc, boltCenter, radius: 5.1);
        }

        // 3. Mặt nạ khối công nghiệp nổi ở giữa (y = 26..122)
        Rect faceRect = new(shell.X + 4.5, topBusBay.Bottom + 1.5, shell.Width - 9.0, botBusBay.Top - topBusBay.Bottom - 3.0);
        dc.DrawRoundedRectangle(CreateSolid("#66000000"), null, new Rect(faceRect.X, faceRect.Y + 1.8, faceRect.Width, faceRect.Height), 5, 5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#333C4B", "#1A202C"), CreatePen("#526075", 1.0), faceRect, 5, 5);
        dc.DrawLine(CreatePen("#64748B", 0.9), new Point(faceRect.Left + 4, faceRect.Top + 0.9), new Point(faceRect.Right - 4, faceRect.Top + 0.9));

        // 4 vít bắt nắp mặt nạ ở 4 góc MCCB
        Point[] cornerScrews =
        [
            new(faceRect.Left + 6.5, faceRect.Top + 6.5),
            new(faceRect.Right - 6.5, faceRect.Top + 6.5),
            new(faceRect.Left + 6.5, faceRect.Bottom - 6.5),
            new(faceRect.Right - 6.5, faceRect.Bottom - 6.5)
        ];
        foreach (var cs in cornerScrews)
        {
            dc.DrawEllipse(CreateSolid("#111827"), CreatePen("#475569", 0.7), cs, 2.6, 2.6);
            dc.DrawEllipse(CreateSolid("#94A3B8"), null, cs, 1.4, 1.4);
        }

        // Nhãn cực pha nhỏ gọn dọc mép trên & dưới mặt nạ (1/L1..6/T3)
        (double RelX, string TopLbl, string BotLbl, string Hex)[] phaseTags =
        [
            (40, "1/L1", "2/T1", "#F87171"),
            (80, "3/L2", "4/T2", "#FACC15"),
            (120, "5/L3", "6/T3", "#60A5FA")
        ];
        foreach (var (rx, topLbl, botLbl, hex) in phaseTags)
        {
            double px = mccb.X + rx;
            var tFt = FormatText(topLbl, 6.7, BoldTypeface, CreateSolid(hex), dpiScale);
            var bFt = FormatText(botLbl, 6.7, BoldTypeface, CreateSolid(hex), dpiScale);
            dc.DrawText(tFt, new Point(px - tFt.Width / 2.0, faceRect.Top + 2.2));
            dc.DrawText(bFt, new Point(px - bFt.Width / 2.0, faceRect.Bottom - bFt.Height - 2.0));
        }

        // 4. Tem nhãn thông số kỹ thuật công nghiệp (MCCB 3P • 250A • Icu 36kA)
        Rect plate = new(faceRect.Left + 8, faceRect.Top + 12.0, faceRect.Width - 16, 19.0);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#1E293B", "#0F172A"), CreatePen("#475569", 0.9), plate, 3.0, 3.0);
        dc.DrawRoundedRectangle(CreateHorizontalGradient("#0284C7", "#38BDF8"), null, new Rect(plate.Left + 2, plate.Top + 2, 3.0, plate.Height - 4), 1.2, 1.2);

        var seriesFt = FormatText("MCCB 3P", 7.4, BoldTypeface, CreateSolid("#38BDF8"), dpiScale);
        dc.DrawText(seriesFt, new Point(plate.Left + 8, plate.Top + 1.5));
        var specSubFt = FormatText("Ui 690V • 36kA", 6.0, MonoTypeface, CreateSolid("#94A3B8"), dpiScale);
        dc.DrawText(specSubFt, new Point(plate.Left + 8, plate.Bottom - specSubFt.Height - 1.2));

        var ampFt = FormatText($"{mccb.RatedAmps}A", 10.8, BoldTypeface, Brushes.White, dpiScale);
        dc.DrawText(ampFt, new Point(plate.Right - ampFt.Width - 6, plate.Top + (plate.Height - ampFt.Height) / 2.0));

        // 5. Cụm cần gạt khối lớn bên trái + Ô chỉ thị trạng thái (ON / OFF / TRIP)
        Rect leverBay = new(faceRect.Left + 8, plate.Bottom + 3.5, 86, 46.0);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#0D121B", "#1B2331"), CreatePen("#475569", 1.0), leverBay, 4.0, 4.0);

        // Cửa sổ cờ chỉ thị trạng thái ngay trên đỉnh hốc cần gạt
        Rect statusFlag = new(leverBay.Left + 4, leverBay.Top + 3.5, leverBay.Width - 8, 11.0);
        IBrush flagFill = isTripped
            ? CreateVerticalGradient("#FBBF24", "#EA580C")
            : (isOn ? CreateVerticalGradient("#EF4444", "#B91C1C") : CreateVerticalGradient("#22C55E", "#15803D"));
        dc.DrawRoundedRectangle(flagFill, CreatePen("#1E293B", 0.7), statusFlag, 2.0, 2.0);
        dc.DrawLine(CreatePen("#55FFFFFF", 0.8), new Point(statusFlag.Left + 1.5, statusFlag.Top + 1.0), new Point(statusFlag.Right - 1.5, statusFlag.Top + 1.0));

        string flagTxt = isTripped ? "TRIP!" : (isOn ? "I • ON" : "O • OFF");
        var flagFt = FormatText(flagTxt, 7.4, BoldTypeface, isTripped ? CreateSolid("#1C1917") : Brushes.White, dpiScale);
        dc.DrawText(flagFt, new Point(statusFlag.X + (statusFlag.Width - flagFt.Width) / 2.0, statusFlag.Y + (statusFlag.Height - flagFt.Height) / 2.0 - 0.2));

        // Rãnh trượt cần gạt MCCB lớn
        Rect trackRect = new(leverBay.Left + 6, statusFlag.Bottom + 3.0, leverBay.Width - 12, leverBay.Bottom - statusFlag.Bottom - 6.5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#070A10", "#1E293B"), CreatePen("#334155", 0.8), trackRect, 3.0, 3.0);

        // Ký hiệu I / O in mờ trong rãnh
        var mI = FormatText("I", 6.5, BoldTypeface, CreateSolid("#475569"), dpiScale);
        var mO = FormatText("O", 6.5, BoldTypeface, CreateSolid("#475569"), dpiScale);
        dc.DrawText(mI, new Point(trackRect.Left + 4, trackRect.Top + 1.0));
        dc.DrawText(mO, new Point(trackRect.Left + 4, trackRect.Bottom - mO.Height - 0.5));

        double gripH = 11.2;
        double gripY = isOn
            ? trackRect.Top + 2.0
            : (isTripped ? trackRect.Top + (trackRect.Height - gripH) / 2.0 : trackRect.Bottom - gripH - 2.0);

        // Cuống cần gạt bản lớn 3D
        double neckW = 26.0;
        double neckX = trackRect.X + (trackRect.Width - neckW) / 2.0;
        double neckTop = isOn ? gripY + gripH - 2 : (isTripped ? trackRect.Top + 6 : trackRect.Top + 5);
        double neckBot = isOn ? trackRect.Bottom - 4 : (isTripped ? trackRect.Bottom - 6 : gripY + 2);
        if (neckBot - neckTop > 2)
        {
            dc.DrawRoundedRectangle(
                isTripped ? CreateVerticalGradient("#9A3412", "#431407") : CreateVerticalGradient("#334155", "#0F172A"),
                CreatePen("#475569", 0.7),
                new Rect(neckX, neckTop, neckW, neckBot - neckTop), 2.5, 2.5);
        }

        // Bóng đổ 3D của cần gạt
        double shOff = isOn ? 2.8 : (isTripped ? 2.0 : -2.2);
        dc.DrawRoundedRectangle(CreateSolid("#88000000"), null, new Rect(trackRect.Left + 5, gripY + shOff, trackRect.Width - 10, gripH), 3.5, 3.5);

        // Tay nắm cần gạt khối nổi 3D
        Rect gripRect = new(trackRect.Left + 4, gripY, trackRect.Width - 8, gripH);
        IBrush gripFill = isTripped
            ? CreateVerticalGradient("#F97316", "#C2410C")
            : (isOn ? CreateVerticalGradient("#475569", "#0F172A") : CreateVerticalGradient("#64748B", "#1E293B"));
        IPen gripPen = isTripped ? CreatePen("#FEF08A", 1.1) : CreatePen("#94A3B8", 1.0);
        dc.DrawRoundedRectangle(gripFill, gripPen, gripRect, 3.5, 3.5);
        dc.DrawLine(CreatePen("#88FFFFFF", 1.0), new Point(gripRect.Left + 3, gripRect.Top + 1.5), new Point(gripRect.Right - 3, gripRect.Top + 1.5));
        dc.DrawLine(CreatePen("#44000000", 0.9), new Point(gripRect.Left + 6, gripRect.Top + 5.6), new Point(gripRect.Right - 6, gripRect.Top + 5.6));

        string gripAccent = isTripped ? "#FEF08A" : (isOn ? "#EF4444" : "#22C55E");
        dc.DrawRoundedRectangle(CreateSolid(gripAccent), null, new Rect(gripRect.X + gripRect.Width * 0.30, gripRect.Bottom - 2.6, gripRect.Width * 0.40, 1.7), 0.8, 0.8);

        // 6. Cụm bên phải: Vít chỉnh dòng cắt Ir & Nút nhấn cơ khí TEST (Push-to-Trip)
        double rightColX = leverBay.Right + 5.0;
        double rightColW = faceRect.Right - 8.0 - rightColX;

        // Vít xoay chỉnh ngưỡng bảo vệ Ir (chi tiết thực tế đặc trưng của MCCB)
        Point dialCenter = new(rightColX + rightColW / 2.0, leverBay.Top + 9.5);
        dc.DrawEllipse(CreateSolid("#0F172A"), CreatePen("#475569", 0.9), dialCenter, 7.2, 7.2);
        dc.DrawEllipse(CreateVerticalGradient("#CBD5E1", "#64748B"), CreatePen("#1E293B", 0.7), dialCenter, 4.6, 4.6);
        dc.DrawLine(CreatePen("#0F172A", 1.2), new Point(dialCenter.X - 3.0, dialCenter.Y - 1.5), new Point(dialCenter.X + 3.0, dialCenter.Y + 1.5));
        var irFt = FormatText("Ir", 6.2, BoldTypeface, CreateSolid("#94A3B8"), dpiScale);
        dc.DrawText(irFt, new Point(dialCenter.X - irFt.Width / 2.0, dialCenter.Y + 7.5));

        // Nút nhấn cơ khí TEST màu đỏ viền vàng (ComponentHitZone riêng "MCCB_TEST_TRIP")
        Rect testBezel = new(rightColX, leverBay.Bottom - 23.0, rightColW, 23.0);
        dc.DrawRoundedRectangle(CreateSolid("#090D14"), CreatePen("#FACC15", 1.15), testBezel, 4.0, 4.0);

        Rect testBtn = new(testBezel.X + 2.2, testBezel.Y + 2.2, testBezel.Width - 4.4, testBezel.Height - 4.4);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#EF4444", "#B91C1C"), CreatePen("#FCA5A5", 0.85), testBtn, 3.0, 3.0);
        dc.DrawLine(CreatePen("#77FFFFFF", 0.9), new Point(testBtn.Left + 2, testBtn.Top + 1.2), new Point(testBtn.Right - 2, testBtn.Top + 1.2));

        var testFt = FormatText("TEST", 7.3, BoldTypeface, CreateSolid("#FEF08A"), dpiScale);
        dc.DrawText(testFt, new Point(testBtn.X + (testBtn.Width - testFt.Width) / 2.0, testBtn.Y + (testBtn.Height - testFt.Height) / 2.0 - 0.2));

        // 7. Giữ nguyên viền Selected / Hovered / Burned nổi bật
        if (mccb.IsBurnedOut)
            dc.DrawRoundedRectangle(null, BurnedBorderPen, body, 8, 8);
        else if (isSelected)
            dc.DrawRoundedRectangle(null, SelectedBorderPen, body, 8, 8);
        else if (isHovered)
            dc.DrawRoundedRectangle(null, HoveredBorderPen, body, 8, 8);

        // Đăng ký 2 vùng tương tác độc lập: Nút TEST nhảy Trip tức thì & Cần gạt đóng/cắt MCCB
        hitZones.Add(new ComponentHitZone(mccb, leverBay, "MCB_TOGGLE", AllowedInDesignMode: false));
        hitZones.Add(new ComponentHitZone(mccb, testBezel, "MCCB_TEST_TRIP", AllowedInDesignMode: false));
    }

    /// <summary>
    /// Vẽ đầu ốc lục giác kim loại (Hex Bolt) trên thanh đồng cái MCCB bằng StreamGeometry đóng băng.
    /// </summary>
    private static void DrawHexBoltHead(DrawingContext dc, Point center, double radius)
    {
        // Long-đen thép (Washer) bên dưới ốc lục giác
        dc.DrawEllipse(CreateSolid("#475569"), CreatePen("#1E293B", 0.7), center, radius + 1.4, radius + 1.4);

        var hex = new StreamGeometry();
        using (var ctx = hex.Open())
        {
            for (int i = 0; i < 6; i++)
            {
                double angle = (i * 60.0 - 30.0) * Math.PI / 180.0;
                Point pt = new(center.X + Math.Cos(angle) * radius, center.Y + Math.Sin(angle) * radius);
                if (i == 0) ctx.BeginFigure(pt, true);
                else ctx.LineTo(pt);
            }
            ctx.EndFigure(true);
        }

        dc.DrawGeometry(CreateVerticalGradient("#F8FAFC", "#64748B"), CreatePen("#1E293B", 0.9), hex);
        // Lỗ lục giác chìm tâm ốc (Allen socket)
        dc.DrawEllipse(CreateSolid("#334155"), CreatePen("#CBD5E1", 0.6), center, radius * 0.42, radius * 0.42);
    }
}
