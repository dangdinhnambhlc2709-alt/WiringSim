using WiringSim.Avalonia.Helpers;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Components.Loads;
using WiringSim.Models.Enums;
using WiringSim.Avalonia.Services;
using WiringSim.Core.Services;

namespace WiringSim.Avalonia.Controls;

/// <summary>
/// Phần vẽ vector sát thực tế cho nhóm Thiết bị đo lường gắn tủ:
/// - Đồng hồ đo Volt &amp; Ampe (khung vuông đen gắn tủ, kính phản chiếu; Digital LED 7 đoạn sắc nét / Analog chia vạch chi tiết &amp; kim mảnh).
/// - Biến dòng đo lường CT (khối nhựa đúc đen, lỗ xuyên cáp tròn/vuông ở tâm kèm thanh đồng sơ cấp, cầu đấu S1-S2).
/// - Chuyển mạch đo lường KDE 4–7 vị trí (mặt vuông đen có vạch chỉ thị &amp; tay vặn nhựa 3D).
/// Giữ nguyên 100% Width/Height, tọa độ chân Terminal và ComponentHitZone ("CAM_PREV", "CAM_NEXT").
/// </summary>
public static partial class ComponentRenderer
{
    private static void DrawPanelMeter(
        DrawingContext dc,
        ElectricalComponent comp,
        Rect body,
        string unitSymbol,
        CurrentKind measureKind,
        string rangeLabel,
        MeterDisplayStyle style,
        double value,
        double maxScaleValue,
        bool isOverload,
        double needleRatio,
        string accentHex,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale)
    {
        // 1. Khung vuông đen gắn mặt tủ công nghiệp (DIN 72x72 / 96x96 Panel Meter Bezel)
        Rect bezel = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#252C38", "#0E131B"), CreatePen(theme.IsDark ? "#526075" : "#334155", 1.35), bezel, 6.5, 6.5);
        dc.DrawLine(CreatePen("#44FFFFFF", 0.9), new Point(bezel.Left + 5, bezel.Top + 1.0), new Point(bezel.Right - 5, bezel.Top + 1.0));

        // 4 chốt vít góc khung tủ nhỏ
        foreach (var pt in new[]
        {
            new Point(bezel.Left + 4.5, bezel.Top + 4.5),
            new Point(bezel.Right - 4.5, bezel.Top + 4.5),
            new Point(bezel.Left + 4.5, bezel.Bottom - 20.5),
            new Point(bezel.Right - 4.5, bezel.Bottom - 20.5)
        })
            dc.DrawEllipse(CreateSolid("#475569"), null, pt, 1.5, 1.5);

        // Khung mặt đồng hồ bên trong
        Rect face = new(body.X + 7, body.Y + 7, body.Width - 14, body.Height - 28);

        if (style == MeterDisplayStyle.Digital)
        {
            // CHẾ ĐỘ DIGITAL: Mặt kính đen bóng + màn hình LED 7 đoạn sắc nét có nền ghost "888.8"
            dc.DrawRoundedRectangle(CreateVerticalGradient("#0D131F", "#05080F"), CreatePen("#475569", 1.2), face, 4.5, 4.5);

            string modeBadge = $"{unitSymbol}{(measureKind == CurrentKind.AC ? "~" : "DC")} {rangeLabel}";
            var hdr = FormatText(modeBadge, 7.6, BoldTypeface, CreateSolid("#94A3B8"), dpiScale);
            dc.DrawText(hdr, new Point(face.X + (face.Width - hdr.Width) / 2.0, face.Y + 5.0));

            Rect ledScreen = new(face.X + 5.5, face.Y + 21.0, face.Width - 11.0, 38.0);
            dc.DrawRoundedRectangle(CreateSolid("#04060B"), CreatePen("#1E293B", 1.1), ledScreen, 3.5, 3.5);

            // Bóng mờ đoạn LED 7 đoạn (ghost 888.8)
            var ghostFt = FormatText("888.8", 16.0, MonoTypeface, CreateSolid("#18EF4444"), dpiScale);
            dc.DrawText(ghostFt, new Point(ledScreen.X + (ledScreen.Width - ghostFt.Width) / 2.0, ledScreen.Y + 8.0));

            string valStr = isOverload
                ? "OL"
                : (value >= 100.0 ? $"{value:0.#}{unitSymbol}" : $"{value:0.0}{unitSymbol}");
            string digitColor = isOverload ? "#EF4444" : (unitSymbol == "V" ? "#38BDF8" : "#F43F5E");

            // Quầng phát sáng nhẹ cho màn LED số
            if (value > 0.05 || isOverload)
            {
                (string glowInner, string glowOuter) = isOverload
                    ? ("#33EF4444", "#00EF4444")
                    : (unitSymbol == "V" ? ("#3338BDF8", "#0038BDF8") : ("#33F43F5E", "#00F43F5E"));
                dc.DrawEllipse(CreateRadialGlow(glowInner, glowOuter), null,
                    new Point(ledScreen.X + ledScreen.Width / 2.0, ledScreen.Y + ledScreen.Height / 2.0), 34, 16);
            }

            var valFt = FormatText(valStr, 15.2, MonoTypeface, CreateSolid(digitColor), dpiScale, cacheable: false);
            dc.DrawText(valFt, new Point(ledScreen.X + (ledScreen.Width - valFt.Width) / 2.0, ledScreen.Y + (ledScreen.Height - valFt.Height) / 2.0));

            // Ký hiệu LED & đơn vị phía dưới
            var subMode = FormatText(measureKind == CurrentKind.AC ? "TRUE RMS" : "DC METER", 6.2, BoldTypeface, CreateSolid("#64748B"), dpiScale);
            dc.DrawText(subMode, new Point(face.X + (face.Width - subMode.Width) / 2.0, face.Bottom - 12.5));
        }
        else
        {
            // CHẾ ĐỘ ANALOG: Mặt số trắng/ngà chuẩn công nghiệp có thang chia vạch chi tiết & kim mảnh
            dc.DrawRoundedRectangle(CreateVerticalGradient("#FFFFFF", "#E2E8F0"), CreatePen("#475569", 1.2), face, 4.5, 4.5);

            // Ký hiệu V~ / A~ to rõ ở góc trái trên
            var unitFt = FormatText($"{unitSymbol}{(measureKind == CurrentKind.AC ? "~" : "DC")}", 9.5, BoldTypeface, CreateSolid("#0F172A"), dpiScale);
            dc.DrawText(unitFt, new Point(face.X + 5, face.Y + 3));
            var rngFt = FormatText(rangeLabel, 6.4, BoldTypeface, CreateSolid("#475569"), dpiScale);
            dc.DrawText(rngFt, new Point(face.Right - rngFt.Width - 4, face.Y + 4.5));

            Point pivot = new(face.X + face.Width / 2.0, face.Bottom - 11.0);
            double arcR = 34.0;

            // Vòng cung thước đo nền
            DrawMeterScaleArc(dc, pivot, arcR - 2.0, -52, 34, "#334155", 1.0);
            DrawMeterScaleArc(dc, pivot, arcR - 2.0, 34, 52, "#DC2626", 1.5);

            // 13 vạch chia (major + minor) từ -52° đến +52° kèm số mốc 0 / giữa / max
            for (int tick = 0; tick <= 12; tick++)
            {
                double deg = -52.0 + (104.0 * tick / 12.0);
                double rad = (deg - 90.0) * Math.PI / 180.0;
                bool major = tick % 3 == 0;
                double rIn = major ? (arcR - 6.5) : (arcR - 3.8);
                Point pIn = new(pivot.X + Math.Cos(rad) * rIn, pivot.Y + Math.Sin(rad) * rIn);
                Point pOut = new(pivot.X + Math.Cos(rad) * arcR, pivot.Y + Math.Sin(rad) * arcR);
                dc.DrawLine(CreatePen(tick >= 10 ? "#DC2626" : "#0F172A", major ? 1.25 : 0.75), pIn, pOut);

                if (tick is 0 or 6 or 12)
                {
                    string numStr = tick == 0 ? "0" : (tick == 6 ? $"{maxScaleValue / 2.0:0}" : $"{maxScaleValue:0}");
                    var nFt = FormatText(numStr, 5.8, BoldTypeface, CreateSolid(tick == 12 ? "#DC2626" : "#334155"), dpiScale);
                    Point np = new(pivot.X + Math.Cos(rad) * (arcR - 11.5), pivot.Y + Math.Sin(rad) * (arcR - 11.5));
                    dc.DrawText(nFt, new Point(np.X - nFt.Width / 2.0, np.Y - nFt.Height / 2.0));
                }
            }

            // Kim chỉ mảnh màu đỏ với đối trọng & chốt tâm kim loại
            double needleDeg = -52.0 + Math.Clamp(needleRatio, 0.0, 1.05) * 104.0;
            double nRad = (needleDeg - 90.0) * Math.PI / 180.0;
            Point tip = new(pivot.X + Math.Cos(nRad) * (arcR - 1.5), pivot.Y + Math.Sin(nRad) * (arcR - 1.5));
            Point tail = new(pivot.X - Math.Cos(nRad) * 5.0, pivot.Y - Math.Sin(nRad) * 5.0);
            dc.DrawLine(CreatePen("#DC2626", 1.45), tail, tip);

            // Nửa vòng chụp trục kim đen ở đáy mặt số
            dc.DrawEllipse(CreateVerticalGradient("#334155", "#0F172A"), CreatePen("#64748B", 0.8), pivot, 5.5, 5.5);
            dc.DrawEllipse(CreateSolid("#CBD5E1"), null, pivot, 1.8, 1.8);

            // Số đọc phụ góc dưới phải dễ đối chiếu
            string subRead = isOverload ? "OL!" : $"{value:0.#}{unitSymbol}";
            var subFt = FormatText(subRead, 7.2, MonoTypeface, CreateSolid(isOverload ? "#DC2626" : "#0F172A"), dpiScale, cacheable: false);
            dc.DrawText(subFt, new Point(face.Right - subFt.Width - 4, face.Bottom - 11.5));
        }

        // Hiệu ứng vệt kính phản chiếu chéo nhẹ lên toàn bộ mặt đồng hồ
        var glassGlare = new StreamGeometry();
        using (var ctx = glassGlare.Open())
        {
            ctx.BeginFigure(new Point(face.Left + 8, face.Top + 1), true);
            ctx.LineTo(new Point(face.Left + 28, face.Top + 1));
            ctx.LineTo(new Point(face.Left + 10, face.Bottom - 1));
            ctx.LineTo(new Point(face.Left + 2, face.Bottom - 1));
            ctx.EndFigure(true);
        }
        dc.DrawGeometry(CreateSolid(style == MeterDisplayStyle.Digital ? "#18FFFFFF" : "#24FFFFFF"), null, glassGlare);

        // Cầu đấu chân đồng hồ: tự động phân biệt chân ở đỉnh (I1 của Ammeter) và chân ở đáy (V1/V2 hoặc I2)
        bool hasTopPin = comp.Terminals.Any(t => t.Side == TerminalSide.Top);
        if (hasTopPin)
        {
            foreach (var t in comp.Terminals.Where(x => x.Side == TerminalSide.Top))
            {
                Rect topTag = new(comp.X + t.RelX - 9, bezel.Top + 1.5, 18, 10.5);
                dc.DrawRoundedRectangle(CreateSolid("#DD090D14"), CreatePen("#475569", 0.7), topTag, 2.5, 2.5);
                DrawPinLabel(dc, comp.X + t.RelX, topTag.Top + 0.5, t.Id, unitSymbol == "V" ? "#38BDF8" : "#F472B6", dpiScale);
            }
        }

        Rect botStrip = new(bezel.Left + 3, body.Bottom - 18.5, bezel.Width - 6, 16.0);
        dc.DrawRoundedRectangle(CreateSolid("#090D14"), CreatePen("#334155", 0.7), botStrip, 3.5, 3.5);
        foreach (var t in comp.Terminals.Where(x => x.Side == TerminalSide.Bottom))
        {
            DrawPinLabel(dc, comp.X + t.RelX, botStrip.Top + 2.0, t.Id, unitSymbol == "V" ? "#38BDF8" : "#F472B6", dpiScale);
        }

        DrawSelectionOverlay(dc, comp, body, isSelected, isHovered);
    }

    private static void DrawMeterScaleArc(DrawingContext dc, Point center, double r, double startDeg, double endDeg, string hex, double thickness)
    {
        double a1 = (startDeg - 90.0) * Math.PI / 180.0;
        double a2 = (endDeg - 90.0) * Math.PI / 180.0;
        Point p1 = new(center.X + Math.Cos(a1) * r, center.Y + Math.Sin(a1) * r);
        Point p2 = new(center.X + Math.Cos(a2) * r, center.Y + Math.Sin(a2) * r);

        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(p1, false);
            ctx.ArcTo(p2, new Size(r, r), 0, false, SweepDirection.Clockwise);
            ctx.EndFigure(false);
        }
        dc.DrawGeometry(null, CreatePen(hex, thickness), geom);
    }

    /// <summary>
    /// Biến dòng đo lường CT (/5A):
    /// - Khối nhựa đúc đen công nghiệp có lỗ xuyên cáp ở tâm cùng thanh đồng sơ cấp P1-P2, nhãn tỷ số &amp; cầu đấu ốc vít S1-S2.
    /// </summary>
    private static void DrawCurrentTransformer(
        DrawingContext dc,
        CurrentTransformerComponent ct,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale)
    {
        var (_, ratioLbl) = ct.GetRatioSpec();

        // 1. Khối nhựa đúc đen công nghiệp đặc trưng CT kiểu MSQ / RCT
        Rect shell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#252C38", "#0F141D"), CreatePen(theme.IsDark ? "#526075" : "#334155", 1.3), shell, 6.5, 6.5);

        // 2. Cửa sổ lõi xuyến / lỗ xuyên cáp bên trái căn đúng trục P1-P2
        double px = ct.X + ct.P1.RelX;
        double midY = body.Y + body.Height / 2.0 - 4.0;

        // Khối gờ đúc bao quanh lỗ xuyên cáp
        Rect coreBlock = new(px - 17, midY - 29, 34, 58);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#333D4E", "#1A202C"), CreatePen("#64748B", 1.1), coreBlock, 6, 6);

        // Lỗ xuyên cáp hình tròn/vuông khoét thủng ở tâm (nhìn thấy nền tối & gờ trong)
        Rect windowHole = new(px - 10, midY - 14, 20, 28);
        dc.DrawRoundedRectangle(CreateSolid("#05080F"), CreatePen("#A855F7", 1.5), windowHole, 6, 6);

        // Thanh đồng sơ cấp P1 -> P2 xuyên thẳng qua tâm lỗ CT
        dc.DrawRectangle(CreateHorizontalGradient("#B45309", "#F59E0B"), CreatePen("#78350F", 0.7), new Rect(px - 3.2, body.Top + 1.5, 6.4, body.Height - 3.0));
        dc.DrawLine(CreatePen("#66FEF3C7", 1.0), new Point(px - 1.0, body.Top + 2), new Point(px - 1.0, body.Bottom - 2));

        // Nhãn P1 / P2
        DrawPinLabel(dc, px + 11, body.Top + 3, "P1", "#FDBA74", dpiScale);
        DrawPinLabel(dc, px + 11, body.Bottom - 13, "P2", "#FDBA74", dpiScale);

        // 3. Tem nhãn tỷ số biến dòng & thông số dòng đo thực tế bên phải
        Rect plate = new(body.X + 42, body.Y + 10, body.Width - 48, 58);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#161E2E", "#0C111C"), CreatePen("#475569", 1.0), plate, 4, 4);
        dc.DrawRoundedRectangle(CreateHorizontalGradient("#7C3AED", "#A855F7"), null, new Rect(plate.Left + 3, plate.Top + 3, plate.Width - 6, 2.5), 1, 1);

        dc.DrawText(FormatText($"CT {ratioLbl}", 8.8, BoldTypeface, CreateSolid("#D8B4FE"), dpiScale), new Point(plate.X + 5.5, plate.Y + 8.0));
        dc.DrawText(FormatText($"P: {ct.PrimaryCurrentAmps:0.0}A", 8.2, MonoTypeface, CreateSolid("#F8FAFC"), dpiScale, cacheable: false), new Point(plate.X + 5.5, plate.Y + 24.5));
        dc.DrawText(FormatText($"S: {ct.SecondaryCurrentAmps:0.00}A", 8.2, MonoTypeface, CreateSolid("#38BDF8"), dpiScale, cacheable: false), new Point(plate.X + 5.5, plate.Y + 40.0));

        // 4. Cầu đấu ốc vít thứ cấp S1 - S2 ở đáy phải
        Rect sDeck = new(body.X + 44, body.Bottom - 29, body.Width - 50, 26);
        dc.DrawRoundedRectangle(CreateSolid("#090D14"), CreatePen("#334155", 0.8), sDeck, 4, 4);

        double s1x = ct.X + ct.S1.RelX;
        double s2x = ct.X + ct.S2.RelX;
        DrawMetallicScrewHead(dc, new Point(s1x, sDeck.Bottom - 7.5), screwRadius: 3.4, wellRadius: 4.4, darkHousing: true);
        DrawMetallicScrewHead(dc, new Point(s2x, sDeck.Bottom - 7.5), screwRadius: 3.4, wellRadius: 4.4, darkHousing: true);
        DrawPinLabel(dc, s1x, sDeck.Top + 1.5, "S1", "#7DD3FC", dpiScale);
        DrawPinLabel(dc, s2x, sDeck.Top + 1.5, "S2", "#7DD3FC", dpiScale);

        DrawSelectionOverlay(dc, ct, body, isSelected, isHovered);
    }

    /// <summary>
    /// Chuyển mạch đo lường tủ điện KDE (4–7 vị trí):
    /// - Mặt vuông đen công nghiệp gắn tủ, đĩa khắc vạch chỉ thị vị trí sắc nét &amp; tay vặn nhựa 3D đổ bóng.
    /// </summary>
    private static void DrawCamSwitch(
        DrawingContext dc,
        CamSwitchComponent cam,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        // Đế đen chứa các tiếp điểm cam
        Rect outer = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#252C38", "#0E131B"), CreatePen(theme.IsDark ? "#526075" : "#334155", 1.3), outer, 7, 7);

        // Mặt vuông đen viền vát gắn tủ kiểu KDE (GIỮ NGUYÊN Rect plate cho HitZone CAM_PREV / CAM_NEXT!)
        Rect plate = new(body.X + 12, body.Y + 18, body.Width - 24, body.Height - 36);
        dc.DrawRoundedRectangle(CreateSolid("#66000000"), null, new Rect(plate.X, plate.Y + 2.0, plate.Width, plate.Height), 6, 6);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#1E2532", "#0D1119"), CreatePen("#64748B", 1.4), plate, 6, 6);

        // Tấm nền khắc số nhôm xước mảnh bên trong khung đen
        Rect engraved = new(plate.X + 5, plate.Y + 5, plate.Width - 10, plate.Height - 10);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#E2E8F0", "#CBD5E1"), CreatePen("#475569", 1.0), engraved, 4, 4);

        // 4 vít kim loại bắt mặt chuyển mạch ở 4 góc
        foreach (var pt in new[]
        {
            new Point(engraved.Left + 5.5, engraved.Top + 5.5),
            new Point(engraved.Right - 5.5, engraved.Top + 5.5),
            new Point(engraved.Left + 5.5, engraved.Bottom - 5.5),
            new Point(engraved.Right - 5.5, engraved.Bottom - 5.5)
        })
            dc.DrawEllipse(CreateVerticalGradient("#94A3B8", "#475569"), CreatePen("#1E293B", 0.6), pt, 2.3, 2.3);

        Point center = new(plate.X + plate.Width / 2.0, plate.Y + plate.Height / 2.0 + 4);
        string[] labels = cam.GetPositionLabels();
        int n = labels.Length;
        double startDeg = n == 7 ? -120.0 : -75.0;
        double endDeg = n == 7 ? 120.0 : 75.0;
        double stepDeg = n > 1 ? (endDeg - startDeg) / (n - 1) : 0;

        for (int i = 0; i < n; i++)
        {
            double deg = startDeg + i * stepDeg;
            double rad = (deg - 90.0) * Math.PI / 180.0;
            bool isActive = i == cam.PositionIndex;

            Point tIn = new(center.X + Math.Cos(rad) * 24.5, center.Y + Math.Sin(rad) * 24.5);
            Point tOut = new(center.X + Math.Cos(rad) * 30.5, center.Y + Math.Sin(rad) * 30.5);
            dc.DrawLine(CreatePen(isActive ? "#DC2626" : "#334155", isActive ? 2.4 : 1.2), tIn, tOut);

            Point lblPt = new(center.X + Math.Cos(rad) * 41.0, center.Y + Math.Sin(rad) * 41.0);
            var ft = FormatText(labels[i], isActive ? 8.2 : 7.3, BoldTypeface, CreateSolid(isActive ? "#B91C1C" : "#1E293B"), dpiScale);
            dc.DrawText(ft, new Point(lblPt.X - ft.Width / 2.0, lblPt.Y - ft.Height / 2.0));
        }

        // Cổ trục & Tay vặn nhựa công nghiệp 3D có đổ bóng
        double activeDeg = startDeg + Math.Clamp(cam.PositionIndex, 0, n - 1) * stepDeg;
        dc.DrawEllipse(CreateVerticalGradient("#334155", "#0F172A"), CreatePen("#64748B", 1.4), center, 20.5, 20.5);

        using (dc.PushRotate(activeDeg, center.X, center.Y))
        {
            // Bóng đổ tay vặn
            dc.DrawRoundedRectangle(CreateSolid("#77000000"), null, new Rect(center.X - 4.5, center.Y - 19.5, 11.5, 39.0), 4, 4);
            // Thân tay vặn nhựa đúc đen/xám nổi khối
            dc.DrawRoundedRectangle(CreateHorizontalGradient("#475569", "#0F172A"), CreatePen("#94A3B8", 1.0), new Rect(center.X - 5.8, center.Y - 21.5, 11.6, 39.0), 4, 4);
            // Vạch mũi tên đỏ/trắng chỉ vị trí đo đang chọn
            dc.DrawRoundedRectangle(CreateSolid("#EF4444"), null, new Rect(center.X - 2.0, center.Y - 19.5, 4.0, 14.5), 1.6, 1.6);
            dc.DrawLine(CreatePen("#66FFFFFF", 0.9), new Point(center.X - 3.5, center.Y - 18), new Point(center.X - 3.5, center.Y + 14));
        }

        // Nhãn chân vào/ra ở mép trên & dưới đế
        foreach (var t in cam.Terminals)
        {
            double ty = t.Side == TerminalSide.Top ? body.Top + 3 : body.Bottom - 12.5;
            DrawPinLabel(dc, cam.X + t.RelX, ty, t.Name, t.Side == TerminalSide.Top ? "#FBBF24" : "#38BDF8", dpiScale);
        }

        DrawSelectionOverlay(dc, cam, body, isSelected, isHovered);

        hitZones.Add(new ComponentHitZone(cam, new Rect(plate.X, plate.Y, plate.Width / 2.0, plate.Height), "CAM_PREV", AllowedInDesignMode: true));
        hitZones.Add(new ComponentHitZone(cam, new Rect(plate.X + plate.Width / 2.0, plate.Y, plate.Width / 2.0, plate.Height), "CAM_NEXT", AllowedInDesignMode: true));
    }
}
