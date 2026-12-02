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
/// Phần vẽ vector sát thực tế cho Contactor công nghiệp (dòng Schneider LC1D / LS MC):
/// - Thân vỏ 2 tầng (tầng ngoài xám đậm/đen, tầng trong nổi có rãnh ngăn hồ quang giữa các pha L1-L2-L3 / T1-T2-T3).
/// - Cầu đấu ốc vít kim loại 4 cạnh cho động lực, tiếp điểm phụ (NO/NC) và cuộn hút A1-A2.
/// - Nút chỉ thị cơ khí ở chính giữa thân (thụt vào &amp; đổi màu nổi bật khi hút) kết hợp hiệu ứng đóng/mở tiếp điểm.
/// </summary>
public static partial class ComponentRenderer
{
    private static void DrawContactor(
        DrawingContext dc,
        ContactorComponent km,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale)
    {
        bool pulledIn = km.IsCoilEnergized && !km.IsBurnedOut;

        double coilCenterX = km.X + km.CoilA1.RelX;
        double coilDividerX = coilCenterX - 20.0;

        // 1. TẦNG 1 — Thân vỏ ngoài màu xám đậm / đen đặc trưng dòng LC1D / MC
        Rect outerShell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        IBrush outerFill = km.IsBurnedOut
            ? BurnedBodyBrush
            : CreateVerticalGradient("#2A313E", "#131820");
        IPen outerPen = CreatePen(theme.IsDark ? "#4B586E" : "#334155", 1.3);
        dc.DrawRoundedRectangle(outerFill, outerPen, outerShell, 7, 7);

        // Vùng cầu đấu trên & dưới âm sâu (Top & Bottom Screw-Clamp Decks)
        const double deckH = 25.0;
        Rect topDeck = new(outerShell.X + 1.5, outerShell.Y + 1.5, outerShell.Width - 3.0, deckH);
        Rect botDeck = new(outerShell.X + 1.5, outerShell.Bottom - 1.5 - deckH, outerShell.Width - 3.0, deckH);
        dc.DrawRoundedRectangle(CreateSolid("#0E131B"), null, topDeck, 5.5, 5.5);
        dc.DrawRoundedRectangle(CreateSolid("#0E131B"), null, botDeck, 5.5, 5.5);

        // Rãnh ngăn hồ quang (Arc-Chute Phase Barriers) giữa các pha L1-L2-L3, khối phụ & cuộn hút
        var barrierXs = new List<double> { body.X + 40, body.X + 80, body.X + 120 };
        if (km.AuxConfig == ContactorAuxConfig.Both1NO1NC)
            barrierXs.Add(body.X + 160);
        barrierXs.Add(coilDividerX);

        foreach (double bx in barrierXs)
        {
            bool isPowerWall = bx <= body.X + 120.5;
            double wallW = isPowerWall ? 3.2 : 2.2;
            IBrush wallBrush = CreateHorizontalGradient("#4B5563", "#1F2937");
            dc.DrawRectangle(wallBrush, CreatePen("#090D14", 0.6), new Rect(bx - wallW / 2.0, topDeck.Top, wallW, topDeck.Height + 2));
            dc.DrawRectangle(wallBrush, CreatePen("#090D14", 0.6), new Rect(bx - wallW / 2.0, botDeck.Top - 2, wallW, botDeck.Height + 2));
        }

        // 2. Cầu đấu ốc vít kim loại 4 cạnh cho toàn bộ chân trên & dưới (Động lực, Phụ NO/NC, Cuộn hút A1-A2)
        foreach (var term in km.Terminals)
        {
            double tx = km.X + term.RelX;
            bool isTop = term.Side == TerminalSide.Top;
            double screwY = isTop ? (topDeck.Top + 8.8) : (botDeck.Bottom - 8.8);

            // Tấm kẹp dây kim loại mạ kẽm (Saddle Clamp)
            Rect clampPlate = new(tx - 8.2, screwY - 5.6, 16.4, 11.2);
            dc.DrawRoundedRectangle(CreateVerticalGradient("#7A889B", "#475569"), CreatePen("#1E293B", 0.8), clampPlate, 2.2, 2.2);

            DrawMetallicScrewHead(dc, new Point(tx, screwY), screwRadius: 4.1, wellRadius: 5.2, darkHousing: true);

            // Nhãn chân chuẩn công nghiệp (1/L1..6/T3, 13 NO, 21 NC, A1, A2)
            (string pinTag, string tagHex) = GetContactorTerminalBadge(term.Id);
            var tagFt = FormatText(pinTag, 6.9, BoldTypeface, CreateSolid(tagHex), dpiScale);
            double tagY = isTop ? (topDeck.Bottom - tagFt.Height - 0.8) : (botDeck.Top + 0.8);
            dc.DrawText(tagFt, new Point(tx - tagFt.Width / 2.0, tagY));
        }

        // 3. TẦNG 2 — Khối vỏ nổi ở giữa đặc trưng LC1D / MC (Raised Inner Housing)
        Rect tier2Rect = new(outerShell.X + 4.0, topDeck.Bottom + 1.5, outerShell.Width - 8.0, botDeck.Top - topDeck.Bottom - 3.0);

        // Bóng đổ của tầng 2 xuống tầng 1
        dc.DrawRoundedRectangle(CreateSolid("#66000000"), null, new Rect(tier2Rect.X, tier2Rect.Y + 2.0, tier2Rect.Width, tier2Rect.Height), 4.5, 4.5);

        IBrush tier2Fill = km.IsBurnedOut
            ? BurnedBodyBrush
            : CreateVerticalGradient("#3A4354", "#1F2633");
        dc.DrawRoundedRectangle(tier2Fill, CreatePen("#526075", 1.05), tier2Rect, 4.5, 4.5);

        // Vát sáng mép trên & bóng tối mép dưới tầng 2 để tạo cảm giác khối hộp nổi rõ rệt
        dc.DrawLine(CreatePen("#70829B", 1.0), new Point(tier2Rect.Left + 4, tier2Rect.Top + 0.9), new Point(tier2Rect.Right - 4, tier2Rect.Top + 0.9));
        dc.DrawLine(CreatePen("#0B0F17", 1.1), new Point(tier2Rect.Left + 4, tier2Rect.Bottom - 0.9), new Point(tier2Rect.Right - 4, tier2Rect.Bottom - 0.9));

        // Các khe thoát khí / rãnh ngăn hồ quang chạy vào thân tầng 2 giữa 3 pha động lực
        for (int p = 1; p <= 2; p++)
        {
            double xRib = body.X + p * 40.0;
            dc.DrawLine(CreatePen("#111827", 1.5), new Point(xRib, tier2Rect.Top + 1), new Point(xRib, tier2Rect.Top + 9));
            dc.DrawLine(CreatePen("#111827", 1.5), new Point(xRib, tier2Rect.Bottom - 9), new Point(xRib, tier2Rect.Bottom - 1));
        }

        // Vách ngăn giữa khối tiếp điểm chính/phụ và khối cuộn hút A1-A2 trên tầng 2
        double mainRight = coilDividerX - 2.5;
        dc.DrawLine(CreatePen("#111827", 1.6), new Point(coilDividerX, tier2Rect.Top + 2), new Point(coilDividerX, tier2Rect.Bottom - 2));
        dc.DrawLine(CreatePen("#526075", 0.8), new Point(coilDividerX + 1.2, tier2Rect.Top + 2), new Point(coilDividerX + 1.2, tier2Rect.Bottom - 2));

        // 4. Dải cửa sổ đóng/mở tiếp điểm trực quan ở nửa trên tầng 2 (L1, L2, L3, NO, NC)
        var contactCols = new List<(Terminal Top, bool Closed, string ColorHex)>
        {
            (km.L1In, pulledIn, "#EF4444"),
            (km.L2In, pulledIn, "#FACC15"),
            (km.L3In, pulledIn, "#3B82F6")
        };
        if (km.No13 is not null)
            contactCols.Add((km.No13, pulledIn, "#10B981"));
        if (km.Nc21 is not null)
            contactCols.Add((km.Nc21, !pulledIn, "#F97316"));

        Rect contactWindow = new(tier2Rect.Left + 4.5, tier2Rect.Top + 4.5, mainRight - tier2Rect.Left - 6.5, 29.0);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#0F1520", "#18202F"), CreatePen("#475569", 0.9), contactWindow, 3.5, 3.5);

        // Thanh liên động cơ khí nét đứt nối từ cuộn hút sang các lưỡi tiếp điểm
        double linkY = contactWindow.Top + contactWindow.Height / 2.0 + (pulledIn ? 1.5 : -1.5);
        IPen linkPen = CreateDashedPen(pulledIn ? "#A855F7" : "#475569", 1.15, isDot: false);
        dc.DrawLine(linkPen, new Point(km.X + km.L1In.RelX, linkY), new Point(coilDividerX + 2.0, linkY));

        foreach (var (topTerm, closed, hex) in contactCols)
        {
            double x = km.X + topTerm.RelX;
            Point pUpper = new(x, contactWindow.Top + 5.5);
            Point pLower = new(x, contactWindow.Bottom - 5.5);

            // Chốt dẫn lên/xuống từ cầu đấu vào buồng tiếp điểm
            dc.DrawLine(CreatePen("#475569", 1.3), new Point(x, contactWindow.Top), pUpper);
            dc.DrawLine(CreatePen("#475569", 1.3), pLower, new Point(x, contactWindow.Bottom));

            // Lưỡi tiếp điểm động (đóng chặt sáng màu khi dẫn / mở nghiêng rõ rệt khi hở)
            if (closed)
            {
                dc.DrawLine(CreatePen("#55" + hex[1..], 5.0), pUpper, pLower);
                dc.DrawLine(CreatePen(hex, 2.3), pUpper, pLower);
            }
            else
            {
                Point pOpenTip = new(x + 7.5, pLower.Y - 3.0);
                dc.DrawLine(CreatePen("#64748B", 1.8), pUpper, pOpenTip);
            }

            dc.DrawEllipse(CreateSolid(closed ? hex : "#94A3B8"), CreatePen("#0F172A", 0.7), pUpper, 2.3, 2.3);
            dc.DrawEllipse(CreateSolid(closed ? hex : "#64748B"), CreatePen("#0F172A", 0.7), pLower, 2.3, 2.3);
        }

        // 5. NÚT CHỈ THỊ CƠ KHÍ Ở CHÍNH GIỮA THÂN (Armature Travel Plunger — LC1D / MC)
        double mainLeft = tier2Rect.Left + 4.5;
        double mainWidth = mainRight - mainLeft - 2.0;
        double plungerCenterX = mainLeft + mainWidth / 2.0;
        double lowerZoneTop = contactWindow.Bottom + 4.5;
        double lowerZoneH = tier2Rect.Bottom - lowerZoneTop - 4.5;

        // Nhãn dòng LC1D bên trái nút chỉ thị cơ khí
        var modelFt = FormatText("LC1D", 7.8, BoldTypeface, CreateSolid("#CBD5E1"), dpiScale);
        dc.DrawText(modelFt, new Point(mainLeft + 3.0, lowerZoneTop + 2.5));
        var subFt = FormatText("MC", 6.8, MonoTypeface, CreateSolid("#64748B"), dpiScale);
        dc.DrawText(subFt, new Point(mainLeft + 3.0, lowerZoneTop + 13.0));

        // Khe gân tản nhiệt trang trí bên phải đối xứng
        double ventRightX = mainRight - 6.0;
        for (int v = 0; v < 3; v++)
        {
            double vy = lowerZoneTop + 5.0 + v * 6.5;
            dc.DrawLine(CreatePen("#111827", 1.8), new Point(ventRightX - 16, vy), new Point(ventRightX, vy));
            dc.DrawLine(CreatePen("#4B5563", 0.7), new Point(ventRightX - 16, vy + 1.2), new Point(ventRightX, vy + 1.2));
        }

        // Khung hốc chứa nút chỉ thị cơ khí đặt đúng trung tâm thân
        double wellW = 68.0;
        double wellH = Math.Min(28.0, lowerZoneH);
        Rect plungerWell = new(plungerCenterX - wellW / 2.0, lowerZoneTop + (lowerZoneH - wellH) / 2.0, wellW, wellH);

        // Đường truyền động nhỏ nối khối nút cơ khí lên cửa sổ tiếp điểm
        dc.DrawLine(CreatePen(pulledIn ? "#4ADE80" : "#475569", 1.4),
            new Point(plungerCenterX, contactWindow.Bottom),
            new Point(plungerCenterX, plungerWell.Top));

        // Vẽ hốc âm bao quanh nút cơ khí
        dc.DrawRoundedRectangle(CreateSolid("#080C12"), CreatePen(pulledIn ? "#4ADE80" : "#526075", pulledIn ? 1.25 : 1.0), plungerWell, 4.0, 4.0);

        if (pulledIn)
        {
            // TRẠNG THÁI ĐANG HÚT: Nút thụt sâu vào trong hốc, có bóng đổ phía trên & đổi màu xanh lá nổi bật
            dc.DrawEllipse(CreateRadialGlow("#5522C55E", "#0022C55E"), null,
                new Point(plungerWell.X + plungerWell.Width / 2.0, plungerWell.Y + plungerWell.Height / 2.0), 34, 18);

            Rect sunkenBtn = new(plungerWell.X + 3.5, plungerWell.Y + 3.8, plungerWell.Width - 7.0, plungerWell.Height - 6.6);
            dc.DrawRoundedRectangle(CreateVerticalGradient("#15803D", "#22C55E"), CreatePen("#86EFAC", 1.0), sunkenBtn, 2.8, 2.8);

            // Bóng đổ phía trong mép trên tạo hiệu ứng thụt lún (inset depth)
            dc.DrawLine(CreatePen("#88000000", 2.0), new Point(sunkenBtn.Left + 2, sunkenBtn.Top + 1.0), new Point(sunkenBtn.Right - 2, sunkenBtn.Top + 1.0));

            // Ký hiệu I • ON nổi bật trên nút đang thụt
            var btnFt = FormatText("I • ON", 8.2, BoldTypeface, Brushes.White, dpiScale);
            dc.DrawText(btnFt, new Point(sunkenBtn.X + (sunkenBtn.Width - btnFt.Width) / 2.0, sunkenBtn.Y + (sunkenBtn.Height - btnFt.Height) / 2.0 + 0.3));
        }
        else
        {
            // TRẠNG THÁI NHẢ: Nút nhô cao lên trên mặt hốc có đổ bóng 3D bên dưới
            Rect popShadow = new(plungerWell.X + 2.5, plungerWell.Y + 3.5, plungerWell.Width - 5.0, plungerWell.Height - 4.0);
            dc.DrawRoundedRectangle(CreateSolid("#99000000"), null, popShadow, 3.0, 3.0);

            Rect raisedBtn = new(plungerWell.X + 2.0, plungerWell.Y + 1.2, plungerWell.Width - 4.0, plungerWell.Height - 5.0);
            dc.DrawRoundedRectangle(CreateVerticalGradient("#64748B", "#334155"), CreatePen("#94A3B8", 1.0), raisedBtn, 3.0, 3.0);

            // Gờ sáng mép trên & cạnh dưới dày tạo khối nút nổi
            dc.DrawLine(CreatePen("#99FFFFFF", 1.0), new Point(raisedBtn.Left + 2.5, raisedBtn.Top + 1.1), new Point(raisedBtn.Right - 2.5, raisedBtn.Top + 1.1));
            dc.DrawLine(CreatePen("#1E293B", 1.6), new Point(raisedBtn.Left + 2.0, raisedBtn.Bottom + 0.6), new Point(raisedBtn.Right - 2.0, raisedBtn.Bottom + 0.6));

            var btnFt = FormatText("0 • OFF", 8.0, BoldTypeface, CreateSolid("#E2E8F0"), dpiScale);
            dc.DrawText(btnFt, new Point(raisedBtn.X + (raisedBtn.Width - btnFt.Width) / 2.0, raisedBtn.Y + (raisedBtn.Height - btnFt.Height) / 2.0 - 0.3));
        }

        // 6. Khối cuộn hút A1-A2 bên phải tầng 2 (LED trạng thái, điện áp định mức & chữ Hút/Nhả)
        Rect coilBox = new(coilDividerX + 3.0, tier2Rect.Top + 4.5, tier2Rect.Right - coilDividerX - 6.0, tier2Rect.Height - 9.0);
        IBrush coilFill = pulledIn
            ? CreateVerticalGradient("#4C1D95", "#271052")
            : CreateVerticalGradient("#18202E", "#111622");
        IPen coilPen = pulledIn ? CreatePen("#C084FC", 1.5) : CreatePen("#475569", 1.0);
        dc.DrawRoundedRectangle(coilFill, coilPen, coilBox, 3.5, 3.5);

        // Đèn LED báo trạng thái hút cuộn dây
        Point ledPos = new(coilBox.X + coilBox.Width / 2.0, coilBox.Y + 12.0);
        if (pulledIn)
        {
            dc.DrawEllipse(CreateRadialGlow("#BB22C55E", "#0022C55E"), null, ledPos, 11.5, 11.5);
            dc.DrawEllipse(CreateSolid("#4ADE80"), CreatePen("#DCFCE7", 1.1), ledPos, 4.6, 4.6);
        }
        else
        {
            dc.DrawEllipse(CreateSolid("#1E293B"), CreatePen("#64748B", 0.9), ledPos, 4.2, 4.2);
        }

        // Biểu tượng cuộn dây nhỏ
        Rect coilGlyph = new(coilBox.X + 7.5, coilBox.Y + 21.5, coilBox.Width - 15.0, 9.5);
        dc.DrawRectangle(null, CreatePen(pulledIn ? "#E9D5FF" : "#64748B", 0.95), coilGlyph);
        dc.DrawLine(CreatePen(pulledIn ? "#E9D5FF" : "#64748B", 0.95),
            new Point(coilGlyph.Left + 2, coilGlyph.Bottom - 1.5),
            new Point(coilGlyph.Right - 2, coilGlyph.Top + 1.5));

        // Điện áp định mức cuộn hút (220VAC, 24VDC...)
        var (_, _, coilSpec) = ElectricalAnalysisHelper.GetRatingSpec(km.CoilRating);
        var specFt = FormatText(coilSpec, 6.4, BoldTypeface, CreateSolid(pulledIn ? "#E9D5FF" : "#94A3B8"), dpiScale);
        dc.DrawText(specFt, new Point(coilBox.X + (coilBox.Width - specFt.Width) / 2.0, coilBox.Y + 34.5));

        // Nhãn trạng thái bản địa hóa (Hút / Nhả)
        string pullTxt = pulledIn ? LocalizationManager.Get("Str.Vis.Pulled") : LocalizationManager.Get("Str.Vis.Released");
        var pullFt = FormatText(pullTxt, 7.6, BoldTypeface, CreateSolid(pulledIn ? "#86EFAC" : "#94A3B8"), dpiScale);
        dc.DrawText(pullFt, new Point(coilBox.X + (coilBox.Width - pullFt.Width) / 2.0, coilBox.Bottom - pullFt.Height - 4.0));

        // Cảnh báo sai điện áp / sai loại dòng nếu có
        DrawSupplyMismatchPill(dc, body, km.SupplyStatus, dpiScale);

        // Giữ nguyên viền Selected / Hovered / Burned nổi lên trên vỏ
        if (km.IsBurnedOut)
            dc.DrawRoundedRectangle(null, BurnedBorderPen, body, 8, 8);
        else if (isSelected)
            dc.DrawRoundedRectangle(null, SelectedBorderPen, body, 8, 8);
        else if (isHovered)
            dc.DrawRoundedRectangle(null, HoveredBorderPen, body, 8, 8);
    }

    private static (string Label, string ColorHex) GetContactorTerminalBadge(string termId) => termId switch
    {
        "1" => ("1/L1", "#F87171"),
        "3" => ("3/L2", "#FACC15"),
        "5" => ("5/L3", "#60A5FA"),
        "2" => ("2/T1", "#F87171"),
        "4" => ("4/T2", "#FACC15"),
        "6" => ("6/T3", "#60A5FA"),
        "13" => ("13NO", "#34D399"),
        "14" => ("14NO", "#34D399"),
        "21" => ("21NC", "#FB923C"),
        "22" => ("22NC", "#FB923C"),
        "A1" => ("A1", "#E879F9"),
        "A2" => ("A2", "#C4B5FD"),
        _ => (termId, "#CBD5E1")
    };
}
