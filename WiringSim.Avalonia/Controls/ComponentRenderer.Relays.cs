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
/// Phần vẽ vector sát thực tế cho Rơ-le trung gian (Omron MY2N 8 chân / MY4N 14 chân):
/// - Đế nhựa đen (DIN Socket) với hàng hốc ốc vít kim loại 4 cạnh căn đúng tọa độ chân Terminal.
/// - Thân rơ-le ở giữa có hiệu ứng vỏ nhựa trong suốt + vệt phản chiếu kính, nhìn xuyên thấy cuộn dây đồng cam/nâu,
///   lõi sắt từ và lưỡi tiếp điểm chuyển mạch NC/NO bên trong.
/// - Đèn LED phát sáng bằng RadialGradientBrush và thể hiện rõ trạng thái hút khi cuộn dây có điện.
/// </summary>
public static partial class ComponentRenderer
{
    private static void DrawIntermediateRelay(
        DrawingContext dc,
        IntermediateRelayComponent my,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale)
    {
        bool active = my.IsCoilEnergized && !my.IsBurnedOut;
        bool is4P = my.PoleConfig == IntermediateRelayPoles.FourPDT_14Pin;
        var (coilKind, _, ratingLbl) = ElectricalAnalysisHelper.GetRatingSpec(my.CoilRating);
        string modelTag = is4P ? "MY4N" : "MY2N";

        // 1. ĐẾ NHỰA ĐEN CÔNG NGHIỆP (Black DIN Socket — PYF08A / PYF14A)
        Rect socketRect = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        IBrush socketFill = my.IsBurnedOut
            ? BurnedBodyBrush
            : CreateVerticalGradient("#252C38", "#0F141D");
        IPen socketBorder = CreatePen(theme.IsDark ? "#4B586E" : "#334155", 1.3);
        dc.DrawRoundedRectangle(socketFill, socketBorder, socketRect, 7, 7);

        // Hai dải cầu đấu ốc vít âm trên & dưới của đế rơ-le
        const double bankH = 24.0;
        Rect topBank = new(socketRect.X + 1.8, socketRect.Y + 1.5, socketRect.Width - 3.6, bankH);
        Rect botBank = new(socketRect.X + 1.8, socketRect.Bottom - 1.5 - bankH, socketRect.Width - 3.6, bankH);
        dc.DrawRoundedRectangle(CreateSolid("#0B0F17"), null, topBank, 5, 5);
        dc.DrawRoundedRectangle(CreateSolid("#0B0F17"), null, botBank, 5, 5);

        // Vẽ cầu đấu ốc vít kim loại 4 cạnh & vách cách điện căn chính xác từng Terminal
        double screwR = is4P ? 3.2 : 4.0;
        double wellR = is4P ? 4.2 : 5.1;
        double clampW = is4P ? 12.8 : 16.0;
        double clampH = is4P ? 9.6 : 11.2;

        foreach (var term in my.Terminals)
        {
            double tx = my.X + term.RelX;
            bool isTop = term.Side == TerminalSide.Top;
            double cy = isTop ? (topBank.Top + 8.6) : (botBank.Bottom - 8.6);

            // Tấm kẹp đồng/thép mạ kẽm
            Rect clamp = new(tx - clampW / 2.0, cy - clampH / 2.0, clampW, clampH);
            dc.DrawRoundedRectangle(CreateVerticalGradient("#7A889B", "#475569"), CreatePen("#1E293B", 0.75), clamp, 2.0, 2.0);
            DrawMetallicScrewHead(dc, new Point(tx, cy), screwR, wellR, darkHousing: true);

            // Nhãn số chân chuẩn đế Omron (1..14 / A1, A2)
            (string pinTxt, string pinHex) = GetRelayPinLabel(term, my);
            var pinFt = FormatText(pinTxt, is4P ? 6.2 : 6.8, BoldTypeface, CreateSolid(pinHex), dpiScale);
            double pinY = isTop ? (topBank.Bottom - pinFt.Height - 0.5) : (botBank.Top + 0.5);
            dc.DrawText(pinFt, new Point(tx - pinFt.Width / 2.0, pinY));
        }

        // Lẫy móc thép giữ rơ-le ở hai mép trái/phải đế đen
        double clipY1 = topBank.Bottom + 10;
        double clipY2 = botBank.Top - 10;
        IPen clipPen = CreatePen("#94A3B8", 1.8);
        dc.DrawLine(clipPen, new Point(socketRect.Left + 3.2, clipY1), new Point(socketRect.Left + 3.2, clipY2));
        dc.DrawLine(clipPen, new Point(socketRect.Right - 3.2, clipY1), new Point(socketRect.Right - 3.2, clipY2));
        dc.DrawEllipse(CreateSolid("#CBD5E1"), null, new Point(socketRect.Left + 3.2, (clipY1 + clipY2) / 2.0), 2.0, 4.5);
        dc.DrawEllipse(CreateSolid("#CBD5E1"), null, new Point(socketRect.Right - 3.2, (clipY1 + clipY2) / 2.0), 2.0, 4.5);

        // 2. THÂN RƠ-LE TRONG SUỐT Ở GIỮA (Clear Polycarbonate Housing)
        Rect caseRect = new(socketRect.X + 7.5, topBank.Bottom + 2.0, socketRect.Width - 15.0, botBank.Top - topBank.Bottom - 4.0);

        // Nền buồng kín bên trong (hơi tối trong suốt để nổi bật cuộn đồng & lá tiếp điểm)
        dc.DrawRoundedRectangle(CreateSolid("#55000000"), null, new Rect(caseRect.X, caseRect.Y + 1.8, caseRect.Width, caseRect.Height), 5, 5);
        IBrush interiorBg = active
            ? CreateVerticalGradient("#1C2A3B", "#111927")
            : CreateVerticalGradient("#17202D", "#0E141E");
        dc.DrawRoundedRectangle(interiorBg, CreatePen(active ? "#7DD3FC" : "#64748B", 1.15), caseRect, 5, 5);

        // Quầng sáng hắt nhẹ bên trong vỏ trong suốt khi đèn LED bật
        string ledHex = coilKind == CurrentKind.DC ? "#22C55E" : "#F97316";
        Point ledCenter = new(caseRect.Right - 14.0, caseRect.Top + 12.0);
        if (active)
        {
            dc.DrawEllipse(CreateRadialGlow("#44" + ledHex[1..], "#00" + ledHex[1..]), null, ledCenter, 34, 24);
        }

        // 3. CUỘN DÂY ĐỒNG (Màu cam/nâu) & LÕI SẮT TỪ BÊN TRONG (nằm bên phải, phía trên A1-A2)
        double coilAreaW = is4P ? 54.0 : 48.0;
        Rect coilArea = new(caseRect.Right - coilAreaW - 4.0, caseRect.Top + 21.0, coilAreaW, caseRect.Height - 26.0);

        // Khung lõi sắt từ hình chữ L / U bằng thép kỹ thuật (Laminated Steel Yoke)
        Rect yokeTop = new(coilArea.X + 4, coilArea.Y + 1, coilArea.Width - 8, 5.5);
        Rect yokeBot = new(coilArea.X + 6, coilArea.Bottom - 6.5, coilArea.Width - 12, 5.5);
        dc.DrawRoundedRectangle(CreateHorizontalGradient("#64748B", "#CBD5E1"), CreatePen("#334155", 0.7), yokeTop, 1.5, 1.5);
        dc.DrawRoundedRectangle(CreateHorizontalGradient("#64748B", "#CBD5E1"), CreatePen("#334155", 0.7), yokeBot, 1.5, 1.5);

        // Nắp hút cơ khí (Armature Plate) trên đỉnh lõi từ — nghiêng xuống hút sát khi có điện!
        double armDrop = active ? 2.2 : 0.0;
        dc.DrawLine(
            CreatePen(active ? "#FDE047" : "#CBD5E1", 2.2),
            new Point(coilArea.Left + 2, yokeTop.Top - 1.5 + armDrop),
            new Point(coilArea.Right - 4, yokeTop.Top - 1.5 + (active ? 2.2 : -1.5)));

        // Khuôn nhựa trắng (Bobbin Flanges) kẹp hai đầu cuộn dây đồng
        Rect topFlange = new(coilArea.X + 7, yokeTop.Bottom + 0.5, coilArea.Width - 14, 3.0);
        Rect botFlange = new(coilArea.X + 7, yokeBot.Top - 3.5, coilArea.Width - 14, 3.0);
        dc.DrawRoundedRectangle(CreateSolid("#E2E8F0"), CreatePen("#64748B", 0.5), topFlange, 1, 1);
        dc.DrawRoundedRectangle(CreateSolid("#E2E8F0"), CreatePen("#64748B", 0.5), botFlange, 1, 1);

        // Cuộn dây đồng màu cam/nâu có ánh kim 3D & các vòng dây đồng mảnh
        Rect copperCore = new(coilArea.X + 9.5, topFlange.Bottom, coilArea.Width - 19.0, botFlange.Top - topFlange.Bottom);
        if (active)
        {
            dc.DrawEllipse(CreateRadialGlow("#44F97316", "#00F97316"), null,
                new Point(copperCore.X + copperCore.Width / 2.0, copperCore.Y + copperCore.Height / 2.0),
                copperCore.Width * 0.9, copperCore.Height * 0.8);
        }

        IBrush copperFill = active
            ? CreateHorizontalGradient("#9A3412", "#FB923C")
            : CreateHorizontalGradient("#7C2D12", "#D97706");
        dc.DrawRoundedRectangle(copperFill, CreatePen("#431407", 0.8), copperCore, 1.5, 1.5);

        // Vệt sáng trụ đồng dọc thân cuộn dây + các sọc vòng dây đồng quấn ngang
        dc.DrawRectangle(CreateSolid("#33FEF3C7"), null, new Rect(copperCore.X + copperCore.Width * 0.55, copperCore.Y + 0.8, copperCore.Width * 0.18, copperCore.Height - 1.6));
        IPen wireGroove = CreatePen("#66431407", 0.75);
        for (double wy = copperCore.Top + 3.0; wy < copperCore.Bottom - 2.0; wy += 3.2)
        {
            dc.DrawLine(wireGroove, new Point(copperCore.Left + 0.8, wy), new Point(copperCore.Right - 0.8, wy));
        }

        // Nhãn điện áp định mức in trên cuộn dây (24VDC / 220VAC)
        var ratingFt = FormatText(ratingLbl, 6.2, BoldTypeface, Brushes.White, dpiScale);
        Rect ratingBand = new(copperCore.X - 1.0, copperCore.Y + (copperCore.Height - 10.5) / 2.0, copperCore.Width + 2.0, 10.5);
        dc.DrawRoundedRectangle(CreateSolid("#CC0F172A"), CreatePen("#44FDBA74", 0.6), ratingBand, 1.8, 1.8);
        dc.DrawText(ratingFt, new Point(ratingBand.X + (ratingBand.Width - ratingFt.Width) / 2.0, ratingBand.Y + (ratingBand.Height - ratingFt.Height) / 2.0));

        // 4. LƯỠI TIẾP ĐIỂM CHUYỂN MẠCH NC / NO BÊN TRONG BUỒNG TRONG SUỐT
        double contactChamberRight = coilArea.Left - 4.0;
        Rect contactChamber = new(caseRect.Left + 4.0, caseRect.Top + 17.5, contactChamberRight - caseRect.Left - 4.0, caseRect.Height - 22.0);
        dc.DrawRoundedRectangle(CreateSolid("#550B111B"), CreatePen("#334155", 0.7), contactChamber, 3.0, 3.0);

        // Thanh đẩy cơ khí (Actuator Comb) nối từ lõi sắt từ sang đẩy đồng loạt các lá đồng tiếp điểm
        double combY = contactChamber.Top + contactChamber.Height * 0.45;
        double combShiftX = active ? 3.5 : -2.5;
        dc.DrawLine(
            CreatePen(active ? "#38BDF8" : "#64748B", 1.5),
            new Point(contactChamber.Left + 5 + combShiftX, combY),
            new Point(coilArea.Left + 4, combY));

        int poleCount = my.Poles.Count;
        double slotW = contactChamber.Width / Math.Max(1, poleCount);
        for (int i = 0; i < poleCount; i++)
        {
            double slotLeft = contactChamber.Left + i * slotW;
            double cx = slotLeft + slotW / 2.0;

            // Vách cách điện mờ giữa các bộ tiếp điểm
            if (i > 0)
            {
                dc.DrawLine(CreatePen("#4464748B", 0.8), new Point(slotLeft, contactChamber.Top + 2), new Point(slotLeft, contactChamber.Bottom - 2));
            }

            double spread = is4P ? 9.5 : 12.5;
            Point pNc = new(cx - spread * 0.55, contactChamber.Top + 8.5);
            Point pNo = new(cx + spread * 0.55, contactChamber.Top + 8.5);
            Point pCom = new(cx, contactChamber.Bottom - 7.0);

            // Chốt tĩnh NC (trái) & NO (phải)
            dc.DrawLine(CreatePen("#475569", 1.1), new Point(pNc.X, contactChamber.Top + 1), pNc);
            dc.DrawLine(CreatePen("#475569", 1.1), new Point(pNo.X, contactChamber.Top + 1), pNo);
            dc.DrawLine(CreatePen("#475569", 1.2), pCom, new Point(pCom.X, contactChamber.Bottom - 1));

            // Lá đồng đàn hồi chuyển mạch (Armature Leaf Spring) đóng về NO khi hút / đóng về NC khi nhả
            Point activeTip = active ? pNo : pNc;
            string leafHex = active ? "#4ADE80" : "#FB923C";
            if (active)
                dc.DrawLine(CreatePen("#554ADE80", 4.4), pCom, activeTip);

            dc.DrawLine(CreatePen(leafHex, 2.1), pCom, activeTip);

            // Điểm tiếp xúc bạc (Silver Contact Points)
            dc.DrawEllipse(CreateSolid(!active ? "#FB923C" : "#64748B"), CreatePen("#0F172A", 0.6), pNc, 2.4, 2.4);
            dc.DrawEllipse(CreateSolid(active ? "#4ADE80" : "#64748B"), CreatePen("#0F172A", 0.6), pNo, 2.4, 2.4);
            dc.DrawEllipse(CreateSolid("#FBBF24"), CreatePen("#0F172A", 0.7), pCom, 2.5, 2.5);
        }

        // 5. ĐÈN LED BÁO HÚT & CHỮ IN MẶT KÍNH (MY2N / MY4N • HÚT / NHẢ)
        var titleFt = FormatText(modelTag, 8.2, BoldTypeface, CreateSolid("#E2E8F0"), dpiScale);
        dc.DrawText(titleFt, new Point(caseRect.Left + 7.0, caseRect.Top + 3.2));

        string stateTxt = active ? LocalizationManager.Get("Str.Vis.Pulled") : LocalizationManager.Get("Str.Vis.Released");
        var stateFt = FormatText(stateTxt, 7.0, BoldTypeface, CreateSolid(active ? "#86EFAC" : "#94A3B8"), dpiScale);
        Rect statePill = new(caseRect.Left + 7.0 + titleFt.Width + 5.0, caseRect.Top + 3.6, stateFt.Width + 8.0, 11.2);
        dc.DrawRoundedRectangle(
            CreateSolid(active ? "#CC14532D" : "#AA1E293B"),
            CreatePen(active ? "#4ADE80" : "#475569", 0.8),
            statePill, 2.5, 2.5);
        dc.DrawText(stateFt, new Point(statePill.X + 4.0, statePill.Y + (statePill.Height - stateFt.Height) / 2.0 - 0.2));

        // Đèn LED báo trạng thái có quầng phát sáng mạnh khi cuộn hút có điện
        if (active)
        {
            dc.DrawEllipse(CreateRadialGlow("#CC" + ledHex[1..], "#00" + ledHex[1..]), null, ledCenter, 13.0, 13.0);
            dc.DrawEllipse(CreateSolid(ledHex), CreatePen("#FFFFFF", 1.1), ledCenter, 4.6, 4.6);
            dc.DrawEllipse(CreateSolid("#BBFFFFFF"), null, new Point(ledCenter.X - 1.2, ledCenter.Y - 1.2), 1.6, 1.6);
        }
        else
        {
            dc.DrawEllipse(CreateSolid("#1E293B"), CreatePen("#64748B", 0.9), ledCenter, 4.0, 4.0);
        }

        // 6. LỚP PHỦ VỎ NHỰA TRONG SUỐT & VỆT BÓNG PHẢN CHIẾU CHÉO (Clear Polycarbonate Sheen)
        dc.DrawRoundedRectangle(CreateVerticalGradient("#26FFFFFF", "#05FFFFFF"), CreatePen("#77CBD5E1", 0.9), caseRect, 5, 5);

        // Vệt phản chiếu ánh sáng chéo trên mặt vỏ kính trong suốt (StreamGeometry frozen)
        var glare = new StreamGeometry();
        using (var ctx = glare.Open())
        {
            ctx.BeginFigure(new Point(caseRect.Left + 10, caseRect.Top + 1), true);
            ctx.LineTo(new Point(caseRect.Left + 34, caseRect.Top + 1));
            ctx.LineTo(new Point(caseRect.Left + 14, caseRect.Bottom - 1));
            ctx.LineTo(new Point(caseRect.Left + 3, caseRect.Bottom - 1));
            ctx.EndFigure(true);
        }
        dc.DrawGeometry(CreateSolid("#1DFFFFFF"), null, glare);

        // Vệt sáng cạnh trên vỏ nhựa trong suốt
        dc.DrawLine(CreatePen("#66FFFFFF", 1.0), new Point(caseRect.Left + 6, caseRect.Top + 1.2), new Point(caseRect.Right - 6, caseRect.Top + 1.2));

        // Cảnh báo sai điện áp / quá áp
        DrawSupplyMismatchPill(dc, body, my.SupplyStatus, dpiScale);

        // Giữ nguyên viền Selected / Hovered / Burned
        if (my.IsBurnedOut)
            dc.DrawRoundedRectangle(null, BurnedBorderPen, body, 8, 8);
        else if (isSelected)
            dc.DrawRoundedRectangle(null, SelectedBorderPen, body, 8, 8);
        else if (isHovered)
            dc.DrawRoundedRectangle(null, HoveredBorderPen, body, 8, 8);
    }

    private static (string Text, string Hex) GetRelayPinLabel(Terminal term, IntermediateRelayComponent my)
    {
        if (term == my.CoilA1) return ("A1", "#F87171");
        if (term == my.CoilA2) return ("A2", "#CBD5E1");
        if (my.Poles.Any(p => p.Nc == term)) return ($"{term.Id}NC", "#FB923C");
        if (my.Poles.Any(p => p.No == term)) return ($"{term.Id}NO", "#4ADE80");
        if (my.Poles.Any(p => p.Com == term)) return ($"C{term.Id}", "#7DD3FC");
        return (term.Id, "#CBD5E1");
    }

    /// <summary>
    /// Rơ-le nhiệt công nghiệp (Schneider LRD / LS MT):
    /// - Vỏ nhựa đen/xám 2 tầng, 3 phần tử nhiệt lưỡng kim L1-L2-L3, núm xoay chỉnh dòng chia vạch,
    ///   nút TEST (đỏ) &amp; RESET (xanh) nổi khối 3D và cầu đấu 95-96 / 97-98 sắc nét.
    /// </summary>
    private static void DrawThermalRelay(
        DrawingContext dc,
        ThermalOverloadRelayComponent rn,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        var (_, _, rangeLbl) = rn.GetRangeSpec();

        // 1. Khối vỏ nhựa công nghiệp đen/xám đậm kiểu LRD / MT
        Rect shell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#2A3240", "#131820"), CreatePen(theme.IsDark ? "#526075" : "#334155", 1.3), shell, 7, 7);

        // Thanh đầu nối trên & dưới (ốc vít kim loại cho L1-L3, T1-T3, 95-96, 97-98)
        Rect topDeck = new(shell.Left + 2, shell.Top + 1.5, shell.Width - 4, 18);
        Rect botDeck = new(shell.Left + 2, shell.Bottom - 19.5, shell.Width - 4, 18);
        dc.DrawRoundedRectangle(CreateSolid("#0D121B"), null, topDeck, 4.5, 4.5);
        dc.DrawRoundedRectangle(CreateSolid("#0D121B"), null, botDeck, 4.5, 4.5);

        foreach (var term in rn.Terminals)
        {
            double tx = rn.X + term.RelX;
            bool isTop = term.Side == TerminalSide.Top;
            double sy = isTop ? (topDeck.Top + 7.5) : (botDeck.Bottom - 7.5);
            DrawMetallicScrewHead(dc, new Point(tx, sy), screwRadius: 3.5, wellRadius: 4.5, darkHousing: true);
        }

        // Vách ngăn giữa khối động lực (trái: 0..120) và khối tiếp điểm phụ 95-96/97-98 (phải: 120..200)
        double splitX = body.X + 120.0;
        dc.DrawLine(CreatePen("#0B0F17", 2.0), new Point(splitX, shell.Top + 2), new Point(splitX, shell.Bottom - 2));
        dc.DrawLine(CreatePen("#475569", 0.9), new Point(splitX + 1.4, shell.Top + 2), new Point(splitX + 1.4, shell.Bottom - 2));

        // 2. Nửa trên bên trái: 3 thanh nhiệt lưỡng kim (L1, L2, L3) & Núm xoay chỉnh dòng chia vạch
        Rect heaterPanel = new(shell.Left + 6, topDeck.Bottom + 3, splitX - shell.Left - 11, 38);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#1A2230", "#0F1520"), CreatePen("#475569", 0.9), heaterPanel, 4, 4);

        (Terminal Top, string Hex)[] heaters =
        [
            (rn.L1In, "#EF4444"),
            (rn.L2In, "#FACC15"),
            (rn.L3In, "#3B82F6")
        ];
        foreach (var (top, hex) in heaters)
        {
            double x = rn.X + top.RelX;
            dc.DrawLine(CreatePen(hex, 1.8), new Point(x, heaterPanel.Top + 2), new Point(x, heaterPanel.Top + 9));
            dc.DrawLine(CreatePen(hex, 1.8), new Point(x, heaterPanel.Top + 9), new Point(x - 4.5, heaterPanel.Top + 14));
            dc.DrawLine(CreatePen(hex, 1.8), new Point(x - 4.5, heaterPanel.Top + 14), new Point(x + 4.5, heaterPanel.Top + 22));
            dc.DrawLine(CreatePen(hex, 1.8), new Point(x + 4.5, heaterPanel.Top + 22), new Point(x, heaterPanel.Top + 27));
            dc.DrawLine(CreatePen(hex, 1.8), new Point(x, heaterPanel.Top + 27), new Point(x, heaterPanel.Bottom - 2));
        }

        // Núm xoay chỉnh dòng điện bảo vệ chia vạch đặt nổi góc phải khối nhiệt
        Point dialPt = new(heaterPanel.Right - 14.5, heaterPanel.Top + heaterPanel.Height / 2.0);
        dc.DrawEllipse(CreateSolid("#090D14"), CreatePen("#64748B", 0.9), dialPt, 12.0, 12.0);
        for (int k = 0; k < 5; k++)
        {
            double rad = (-130 + k * 65) * Math.PI / 180.0;
            dc.DrawLine(CreatePen("#94A3B8", 0.9),
                new Point(dialPt.X + Math.Cos(rad) * 8.0, dialPt.Y + Math.Sin(rad) * 8.0),
                new Point(dialPt.X + Math.Cos(rad) * 11.0, dialPt.Y + Math.Sin(rad) * 11.0));
        }
        dc.DrawEllipse(CreateVerticalGradient("#F8FAFC", "#CBD5E1"), CreatePen("#334155", 0.8), dialPt, 7.2, 7.2);
        dc.DrawLine(CreatePen("#DC2626", 1.6), dialPt, new Point(dialPt.X + 4.5, dialPt.Y - 4.5));

        // 3. Nửa dưới bên trái: Bảng trạng thái nhiệt + Nút TEST (đỏ) & RESET (xanh) nổi khối 3D
        Rect ctrlBox = new(body.X + 8, body.Bottom - 50, 108, 42);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#18202D", "#0E141E"), CreatePen(rn.IsTripped ? "#EF4444" : "#475569", 1.15), ctrlBox, 4.5, 4.5);

        string modeTag = rn.AutoReset ? "AUTO" : "MAN";
        string info = rn.IsTripped
            ? LocalizationManager.Get("Str.Vis.OverloadTrip")
            : $"{rangeLbl} [{modeTag}] {rn.MeasuredCurrentAmps:0.0}A";
        var infoFt = FormatText(info, 7.3, BoldTypeface, CreateSolid(rn.IsTripped ? "#FCA5A5" : "#E2E8F0"), dpiScale, cacheable: false);
        dc.DrawText(infoFt, new Point(ctrlBox.X + 5, ctrlBox.Y + 2.5));

        // Thanh tích lũy nhiệt
        Rect barBg = new(ctrlBox.X + 5, ctrlBox.Y + 15.5, ctrlBox.Width - 10, 4.2);
        dc.DrawRoundedRectangle(CreateSolid("#070A10"), null, barBg, 2, 2);
        if (rn.ThermalLoadRatio > 0.01)
        {
            string barCol = rn.IsTripped ? "#EF4444" : "#F59E0B";
            dc.DrawRoundedRectangle(CreateSolid(barCol), null,
                new Rect(barBg.X, barBg.Y, barBg.Width * Math.Clamp(rn.ThermalLoadRatio, 0, 1), barBg.Height), 2, 2);
        }

        // Nút TEST (đỏ nổi khối) & Nút RESET (xanh dương nổi khối) — GIỮ NGUYÊN Rect HitZones!
        Rect btnTest = new(ctrlBox.X + 5, ctrlBox.Bottom - 17, 46, 14);
        Rect btnReset = new(ctrlBox.Right - 51, ctrlBox.Bottom - 17, 46, 14);

        dc.DrawRoundedRectangle(CreateSolid("#66000000"), null, new Rect(btnTest.X, btnTest.Y + 1.2, btnTest.Width, btnTest.Height), 3, 3);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#EF4444", "#B91C1C"), CreatePen("#FCA5A5", 0.85), btnTest, 3, 3);
        var tFt = FormatText("TEST", 7.4, BoldTypeface, Brushes.White, dpiScale);
        dc.DrawText(tFt, new Point(btnTest.X + (btnTest.Width - tFt.Width) / 2.0, btnTest.Y + (btnTest.Height - tFt.Height) / 2.0 - 0.3));

        dc.DrawRoundedRectangle(CreateSolid("#66000000"), null, new Rect(btnReset.X, btnReset.Y + 1.2, btnReset.Width, btnReset.Height), 3, 3);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#3B82F6", "#1D4ED8"), CreatePen("#93C5FD", 0.85), btnReset, 3, 3);
        var rFt = FormatText("RESET", 7.4, BoldTypeface, Brushes.White, dpiScale);
        dc.DrawText(rFt, new Point(btnReset.X + (btnReset.Width - rFt.Width) / 2.0, btnReset.Y + (btnReset.Height - rFt.Height) / 2.0 - 0.3));

        // 4. Bên phải: Buồng tiếp điểm phụ 95-96 (NC) & 97-98 (NO) sắc nét
        Rect auxBox = new(splitX + 5, topDeck.Bottom + 3, shell.Right - splitX - 9, botDeck.Top - topDeck.Bottom - 6);
        dc.DrawRoundedRectangle(CreateSolid("#0E141F"), CreatePen("#475569", 0.9), auxBox, 4, 4);
        DrawAuxPairColumn(dc, rn.X + rn.Nc95.RelX, auxBox, !rn.IsTripped, "95-96", "#FB923C", dpiScale);
        DrawAuxPairColumn(dc, rn.X + rn.No97.RelX, auxBox, rn.IsTripped, "97-98", "#34D399", dpiScale);

        DrawSelectionOverlay(dc, rn, body, isSelected, isHovered);

        hitZones.Add(new ComponentHitZone(rn, btnTest, "THERMAL_TEST_TRIP", AllowedInDesignMode: true));
        hitZones.Add(new ComponentHitZone(rn, btnReset, "THERMAL_RESET", AllowedInDesignMode: true));
    }

    /// <summary>
    /// Rơ-le thời gian Omron H3CR-A:
    /// - Mặt vuông xám đặc trưng, mặt chia vạch thời gian bán nguyệt, đèn LED PW (xanh) &amp; OUT (cam) phát sáng,
    ///   màn hình số đếm thời gian &amp; nút chỉnh -1s/+1s gọn gàng.
    /// </summary>
    private static void DrawTimerH3Cr(
        DrawingContext dc,
        TimerOnDelayComponent timer,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        string modeTitle = timer.OperatingMode switch
        {
            TimerOperatingMode.OffDelay => "OFF-DLY",
            TimerOperatingMode.StarDelta => "Y→Δ",
            _ => "ON-DLY"
        };
        var (_, _, coilLbl) = ElectricalAnalysisHelper.GetRatingSpec(timer.CoilRating);

        // 1. Vỏ mặt vuông xám sáng/xám công nghiệp đặc trưng của Omron H3CR
        Rect shell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#CBD5E1", "#94A3B8"), CreatePen(theme.IsDark ? "#94A3B8" : "#475569", 1.3), shell, 6.5, 6.5);

        // Khung mặt nạ màu xám đậm chìm bên trong
        Rect face = new(shell.Left + 4.5, shell.Top + 4.5, shell.Width - 9.0, shell.Height - 9.0);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#2C3443", "#1A212E"), CreatePen("#475569", 1.0), face, 4.5, 4.5);

        // 2. Dải tiêu đề H3CR + 2 đèn LED PW (Xanh) & OUT (Cam)
        dc.DrawText(FormatText($"H3CR • {modeTitle}", 7.6, BoldTypeface, CreateSolid("#E2E8F0"), dpiScale), new Point(face.Left + 6, face.Top + 4.0));
        dc.DrawText(FormatText(coilLbl, 6.4, MonoTypeface, CreateSolid("#94A3B8"), dpiScale), new Point(face.Left + 6, face.Top + 14.0));

        Point pwrLed = new(face.Right - 42, face.Top + 11.0);
        Point outLed = new(face.Right - 10, face.Top + 11.0);
        bool pwrOn = timer.IsCoilEnergized && !timer.IsBurnedOut;
        bool outOn = timer.IsTimedOut && !timer.IsBurnedOut;

        if (pwrOn) dc.DrawEllipse(CreateRadialGlow("#AA22C55E", "#0022C55E"), null, pwrLed, 8.0, 8.0);
        dc.DrawEllipse(CreateSolid(pwrOn ? "#22C55E" : "#334155"), CreatePen(pwrOn ? "#DCFCE7" : "#64748B", 0.7), pwrLed, 3.0, 3.0);
        dc.DrawText(FormatText("PW", 5.8, BoldTypeface, CreateSolid("#94A3B8"), dpiScale), new Point(pwrLed.X + 4.5, pwrLed.Y - 3.8));

        if (outOn) dc.DrawEllipse(CreateRadialGlow("#AAF97316", "#00F97316"), null, outLed, 8.0, 8.0);
        dc.DrawEllipse(CreateSolid(outOn ? "#F97316" : "#334155"), CreatePen(outOn ? "#FEF08A" : "#64748B", 0.7), outLed, 3.0, 3.0);
        var outLbl = FormatText("OUT", 5.8, BoldTypeface, CreateSolid("#FDBA74"), dpiScale);
        dc.DrawText(outLbl, new Point(outLed.X - outLbl.Width - 4.5, outLed.Y - 3.8));

        // 3. Màn hình đếm thời gian & thước vạch chia độ trực quan (y = 26..63)
        Rect lcd = new(body.X + 10, body.Y + 26.5, body.Width - 20, 36.5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#070C15", "#111827"), CreatePen(pwrOn || timer.IsCountingActive ? "#38BDF8" : "#475569", 1.2), lcd, 4, 4);

        // Dải vạch chia độ chuẩn thang đo dọc mép trên màn hình
        for (int t = 0; t <= 10; t++)
        {
            double tx = lcd.Left + 8 + (lcd.Width - 16) * (t / 10.0);
            double th = t % 5 == 0 ? 4.5 : 2.5;
            dc.DrawLine(CreatePen("#475569", 0.8), new Point(tx, lcd.Top + 2), new Point(tx, lcd.Top + 2 + th));
        }

        double displaySec = (timer.IsCoilEnergized || timer.IsCountingActive) ? timer.RemainingSeconds : timer.DelaySeconds;
        string secStr = $"{displaySec:0.0} s";
        IBrush digitBrush = timer.IsTimedOut
            ? CreateSolid("#4ADE80")
            : (timer.IsCountingActive ? CreateSolid("#FDE047") : CreateSolid("#38BDF8"));
        var digitTxt = FormatText(secStr, 13.5, MonoTypeface, digitBrush, dpiScale, cacheable: false);
        dc.DrawText(digitTxt, new Point(lcd.X + (lcd.Width - digitTxt.Width) / 2.0, lcd.Y + 7.0));

        // Thanh tiến trình thời gian thực
        Rect progBg = new(lcd.X + 6, lcd.Bottom - 8, lcd.Width - 12, 4.2);
        dc.DrawRoundedRectangle(CreateSolid("#0F172A"), null, progBg, 2, 2);
        if ((timer.IsCountingActive || timer.IsTimedOut) && timer.DelaySeconds > 0.01)
        {
            double ratio = Math.Clamp(1.0 - (timer.RemainingSeconds / timer.DelaySeconds), 0.0, 1.0);
            dc.DrawRoundedRectangle(CreateSolid(timer.IsTimedOut ? "#22C55E" : "#F59E0B"), null,
                new Rect(progBg.X, progBg.Y, progBg.Width * ratio, progBg.Height), 2, 2);
        }

        // 4. Nút chỉnh -1s / +1s (GIỮ NGUYÊN Rect HitZones!) & nhãn thời gian đặt
        Rect btnMinus = new(body.X + 10, body.Y + 69, 26, 22);
        Rect btnPlus = new(body.Right - 36, body.Y + 69, 26, 22);
        DrawBeveledMicroButton(dc, btnMinus, "-1s", dpiScale);
        DrawBeveledMicroButton(dc, btnPlus, "+1s", dpiScale);

        var setLbl = FormatText($"{LocalizationManager.Get("Str.Vis.SetPrefix")} {timer.DelaySeconds:0.#}s", 8.2, BoldTypeface, CreateSolid("#E2E8F0"), dpiScale);
        dc.DrawText(setLbl, new Point(body.X + (body.Width - setLbl.Width) / 2.0, body.Y + 74));

        // 5. Dải trạng thái tiếp điểm ở đáy
        string clsd = LocalizationManager.Get("Str.Vis.Closed");
        string opn = LocalizationManager.Get("Str.Vis.Open");
        string statusLine = timer.OperatingMode == TimerOperatingMode.StarDelta
            ? $"Y:{(timer.IsStarActive ? clsd : opn)}   Δ:{(timer.IsDeltaActive ? clsd : opn)}"
            : $"NC:{(!timer.IsTimedOutputActive ? clsd : opn)}   NO:{(timer.IsTimedOutputActive ? clsd : opn)}";
        var stFt = FormatText(statusLine, 7.6, BoldTypeface, CreateSolid("#CBD5E1"), dpiScale);
        Rect stPill = new(face.Left + 8, face.Bottom - 16.5, face.Width - 16, 13.5);
        dc.DrawRoundedRectangle(CreateSolid("#0D131F"), CreatePen("#334155", 0.7), stPill, 2.5, 2.5);
        dc.DrawText(stFt, new Point(stPill.X + (stPill.Width - stFt.Width) / 2.0, stPill.Y + 1.5));

        DrawSupplyMismatchPill(dc, body, timer.SupplyStatus, dpiScale);
        DrawSelectionOverlay(dc, timer, body, isSelected, isHovered);

        hitZones.Add(new ComponentHitZone(timer, btnMinus, "TIMER_MINUS", AllowedInDesignMode: true));
        hitZones.Add(new ComponentHitZone(timer, btnPlus, "TIMER_PLUS", AllowedInDesignMode: true));
    }

    /// <summary>
    /// Rơ-le thời gian xoay cơ CKC AH3-3 (8 chân):
    /// - Đế 8 chân đen có ốc vít kim loại, mặt vuông màu kem-xám công nghiệp, LED ON/UP phát sáng,
    ///   mặt đồng hồ chia vạch chi tiết &amp; núm vặn cơ 3D có khía bám tay xoay theo góc cài đặt.
    /// </summary>
    private static void DrawRotaryTimerAh3(
        DrawingContext dc,
        RotaryTimerAh3Component ah3,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        // 1. Đế đen 8 chân bên dưới với ốc vít kim loại
        Rect baseSocket = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#252C38", "#0F141D"), CreatePen(theme.IsDark ? "#526075" : "#334155", 1.25), baseSocket, 7, 7);

        // Vỏ vuông màu kem-xám công nghiệp đặc trưng của CKC AH3-3
        Rect shell = new(body.X + 7, body.Y + 14, body.Width - 14, body.Height - 28);
        dc.DrawRoundedRectangle(CreateSolid("#66000000"), null, new Rect(shell.X, shell.Y + 1.8, shell.Width, shell.Height), 6, 6);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#E7E1D1", "#BFB69E"), CreatePen("#78716C", 1.3), shell, 6, 6);
        dc.DrawLine(CreatePen("#88FFFFFF", 1.0), new Point(shell.Left + 5, shell.Top + 1.0), new Point(shell.Right - 5, shell.Top + 1.0));

        // 2. Hai đèn LED trạng thái: ON (Xanh lá) và UP (Đỏ)
        Point onLed = new(shell.Left + 13, shell.Top + 11.5);
        Point upLed = new(shell.Right - 13, shell.Top + 11.5);

        if (ah3.IsCoilEnergized && !ah3.IsBurnedOut)
        {
            dc.DrawEllipse(CreateRadialGlow("#BB22C55E", "#0022C55E"), null, onLed, 9.5, 9.5);
            dc.DrawEllipse(CreateSolid("#22C55E"), CreatePen("#DCFCE7", 0.9), onLed, 4.0, 4.0);
        }
        else
        {
            dc.DrawEllipse(CreateSolid("#334155"), CreatePen("#64748B", 0.8), onLed, 3.6, 3.6);
        }

        if (ah3.IsTimeUp && !ah3.IsBurnedOut)
        {
            dc.DrawEllipse(CreateRadialGlow("#BBEF4444", "#00EF4444"), null, upLed, 9.5, 9.5);
            dc.DrawEllipse(CreateSolid("#EF4444"), CreatePen("#FEE2E2", 0.9), upLed, 4.0, 4.0);
        }
        else
        {
            dc.DrawEllipse(CreateSolid("#334155"), CreatePen("#64748B", 0.8), upLed, 3.6, 3.6);
        }

        dc.DrawText(FormatText("ON", 6.8, BoldTypeface, CreateSolid("#1E293B"), dpiScale), new Point(onLed.X + 5.5, onLed.Y - 4.2));
        var upFt = FormatText("UP", 6.8, BoldTypeface, CreateSolid("#991B1B"), dpiScale);
        dc.DrawText(upFt, new Point(upLed.X - upFt.Width - 5.5, upLed.Y - 4.2));

        var hdrFt = FormatText($"AH3-3 • {ah3.RangeShortLabel}", 7.6, BoldTypeface, CreateSolid("#1E293B"), dpiScale);
        dc.DrawText(hdrFt, new Point(shell.X + (shell.Width - hdrFt.Width) / 2.0, shell.Top + 4.5));

        // 3. Mặt đồng hồ chia vạch chi tiết có viền kính
        Point dialCenter = new(shell.X + shell.Width / 2.0, shell.Y + shell.Height / 2.0 + 3.5);
        double dialR = 40.0;
        dc.DrawEllipse(CreateVerticalGradient("#94A3B8", "#475569"), CreatePen("#334155", 1.2), dialCenter, dialR + 2.0, dialR + 2.0);
        dc.DrawEllipse(CreateVerticalGradient("#FFFFFF", "#E2E8F0"), CreatePen("#475569", 1.2), dialCenter, dialR, dialR);

        // Cung tiến trình đếm thời gian thực khi cuộn 2-7 đang có điện
        if (ah3.IsCoilEnergized && ah3.DelaySeconds > 0.05)
        {
            double progressRatio = Math.Clamp(ah3.ElapsedSeconds / ah3.DelaySeconds, 0.0, 1.0);
            double maxSweep = ah3.GetDialAngleDegrees() - (-135.0);
            int segs = Math.Max(2, (int)(progressRatio * 24));
            if (progressRatio > 0.01 && maxSweep > 1.0)
            {
                var arcGeom = new StreamGeometry();
                using (var ctx = arcGeom.Open())
                {
                    double a0 = (-135.0 - 90.0) * Math.PI / 180.0;
                    ctx.BeginFigure(new Point(dialCenter.X + Math.Cos(a0) * 33, dialCenter.Y + Math.Sin(a0) * 33), false);
                    for (int k = 1; k <= segs; k++)
                    {
                        double deg = -135.0 + maxSweep * progressRatio * (k / (double)segs);
                        double rad = (deg - 90.0) * Math.PI / 180.0;
                        ctx.LineTo(new Point(dialCenter.X + Math.Cos(rad) * 33, dialCenter.Y + Math.Sin(rad) * 33));
                    }
                    ctx.EndFigure(false);
                }
                dc.DrawGeometry(null, CreatePen(ah3.IsTimeUp ? "#EF4444" : "#0284C7", 4.0), arcGeom);
            }
        }

        // 21 vạch chia độ (major + minor) từ -135° đến +135° kèm mốc số
        double maxScale = ah3.TimeRange == Ah3TimeRange.Range_10m ? 10.0 : ah3.MaxRangeSeconds;
        for (int t = 0; t <= 20; t++)
        {
            double deg = -135.0 + t * 13.5;
            double rad = (deg - 90.0) * Math.PI / 180.0;
            bool major = t % 4 == 0;
            bool mid = t % 2 == 0;
            double rIn = major ? 28.5 : (mid ? 31.5 : 34.0);
            Point pIn = new(dialCenter.X + Math.Cos(rad) * rIn, dialCenter.Y + Math.Sin(rad) * rIn);
            Point pOut = new(dialCenter.X + Math.Cos(rad) * 37.5, dialCenter.Y + Math.Sin(rad) * 37.5);
            dc.DrawLine(CreatePen("#1E293B", major ? 1.5 : 0.85), pIn, pOut);

            if (t is 0 or 10 or 20)
            {
                string num = $"{(maxScale * t / 20.0):0}";
                var nFt = FormatText(num, 7.0, BoldTypeface, CreateSolid("#0F172A"), dpiScale);
                Point np = new(dialCenter.X + Math.Cos(rad) * 21.5, dialCenter.Y + Math.Sin(rad) * 21.5);
                dc.DrawText(nFt, new Point(np.X - nFt.Width / 2.0, np.Y - nFt.Height / 2.0));
            }
        }

        // 4. Núm vặn cơ 3D có khía bám tay (Knurled 3D Mechanical Knob) & kim chỉ thị đỏ
        dc.DrawEllipse(CreateSolid("#44000000"), null, new Point(dialCenter.X + 1.2, dialCenter.Y + 2.0), 17.0, 17.0);
        dc.DrawEllipse(CreateVerticalGradient("#F8FAFC", "#94A3B8"), CreatePen("#475569", 1.2), dialCenter, 16.5, 16.5);

        // 12 khía bám tay hướng tâm quanh viền núm vặn xoay theo góc thực tế
        using (dc.PushRotate(ah3.GetDialAngleDegrees(), dialCenter.X, dialCenter.Y))
        {
            IPen knurlPen = CreatePen("#64748B", 1.0);
            for (int k = 0; k < 12; k++)
            {
                double rad = k * 30.0 * Math.PI / 180.0;
                dc.DrawLine(knurlPen,
                    new Point(dialCenter.X + Math.Cos(rad) * 12.2, dialCenter.Y + Math.Sin(rad) * 12.2),
                    new Point(dialCenter.X + Math.Cos(rad) * 16.0, dialCenter.Y + Math.Sin(rad) * 16.0));
            }

            // Sống gờ cầm tay nổi 3D xuyên tâm + kim chỉ thị màu đỏ sắc nét
            dc.DrawRoundedRectangle(CreateHorizontalGradient("#CBD5E1", "#64748B"), CreatePen("#334155", 0.8),
                new Rect(dialCenter.X - 3.2, dialCenter.Y - 14.5, 6.4, 29.0), 2.5, 2.5);
            dc.DrawLine(CreatePen("#DC2626", 2.6), new Point(dialCenter.X, dialCenter.Y - 6), new Point(dialCenter.X, dialCenter.Y - 35));
            dc.DrawEllipse(CreateSolid("#DC2626"), CreatePen("#FEE2E2", 0.6), new Point(dialCenter.X, dialCenter.Y - 12), 2.4, 2.4);
        }

        dc.DrawEllipse(CreateVerticalGradient("#475569", "#1E293B"), CreatePen("#94A3B8", 0.7), dialCenter, 4.0, 4.0);

        // Ô số giây đặt / đếm thực tế
        string timeText = ah3.IsCoilEnergized
            ? $"{ah3.FormatDuration(ah3.ElapsedSeconds)} / {ah3.FormatDuration(ah3.DelaySeconds)}"
            : ah3.FormatDuration(ah3.DelaySeconds);
        var valFt = FormatText(timeText, 7.6, MonoTypeface, Brushes.White, dpiScale, cacheable: false);
        Rect valPill = new(dialCenter.X - valFt.Width / 2.0 - 5, shell.Bottom - 15.5, valFt.Width + 10, 13.5);
        dc.DrawRoundedRectangle(CreateSolid("#0F172A"), CreatePen("#475569", 0.8), valPill, 3, 3);
        dc.DrawText(valFt, new Point(valPill.X + 5, valPill.Y + 1.0));

        // Nhãn 8 chân đế tròn trên & dưới
        foreach (var t in ah3.Terminals)
        {
            double ty = t.Side == TerminalSide.Top ? body.Top + 2 : body.Bottom - 12;
            string hex = t.Id is "2" or "7" ? "#F87171" : (t.Id is "1" or "8" ? "#38BDF8" : "#FBBF24");
            DrawPinLabel(dc, ah3.X + t.RelX, ty, t.Id, hex, dpiScale);
        }

        DrawSupplyMismatchPill(dc, body, ah3.SupplyStatus, dpiScale);
        DrawSelectionOverlay(dc, ah3, body, isSelected, isHovered);

        Rect dialHit = new(dialCenter.X - dialR, dialCenter.Y - dialR, dialR * 2, dialR * 2);
        hitZones.Add(new ComponentHitZone(ah3, dialHit, "AH3_DIAL", AllowedInDesignMode: true));
    }
}
