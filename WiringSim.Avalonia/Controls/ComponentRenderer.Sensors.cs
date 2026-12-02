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
/// Phần vẽ vector sát thực tế cho 4 loại Cảm biến công nghiệp (IndustrialSensorComponent):
/// - Cảm biến từ (Inductive): Thân trụ kim loại ánh bạc có vân ren, 2 đai ốc lục giác, đầu cảm ứng màu cam, LED ở đuôi.
/// - Cảm biến điện dung (Capacitive): Thân trụ kim loại ánh bạc có vân ren, 2 đai ốc lục giác, đầu cảm ứng màu xanh dương/trắng, LED ở đuôi.
/// - Cảm biến quang (Photoelectric): Vỏ nhựa vuông công nghiệp màu đen/vàng, 2 thấu kính tròn thu/phát &amp; LED nguồn/tín hiệu.
/// - Cảm biến siêu âm (Ultrasonic): Thân công nghiệp có mặt phát sóng đĩa tròn kim loại, sóng âm &amp; LED báo trạng thái.
/// Giữ nguyên 100% Width/Height, tọa độ chân Terminal (BN, BU, BK, WH) và ComponentHitZone ("SENSOR_TOGGLE" / "SENSOR_HOLD").
/// </summary>
public static partial class ComponentRenderer
{
    private static void DrawIndustrialSensor(
        DrawingContext dc,
        IndustrialSensorComponent sens,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        bool is2W = sens.IsTwoWireMode;
        bool is2WAc = sens.WiringMode == SensorWiringMode.TwoWire_AC;
        bool pwrOn = is2W ? (sens.IsPowered && !sens.IsReversePolarity && !sens.IsBurnedOut) : sens.IsPowered;
        bool outOn = is2W ? (sens.IsConductingNow && !sens.IsReversePolarity && !sens.IsBurnedOut) : (sens.IsPowered && sens.IsOut1Closed);
        bool detected = sens.IsTargetDetected && !sens.IsBurnedOut;

        // 1. Nền thẻ bo gọn thích ứng Sáng/Tối để phần thân cảm biến nổi khối rõ nét trên cả Dark & Light Mode
        Rect card = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        IBrush cardFill = sens.IsBurnedOut
            ? BurnedBodyBrush
            : (theme.IsDark
                ? CreateVerticalGradient("#1A2231", "#101622")
                : CreateVerticalGradient("#F8FAFC", "#E2E8F0"));
        IPen cardPen = CreatePen(
            sens.IsReversePolarity ? "#EF4444" : (theme.IsDark ? "#3B4A63" : "#64748B"),
            sens.IsReversePolarity ? 1.5 : 1.2);
        dc.DrawRoundedRectangle(cardFill, cardPen, card, 7, 7);

        // Vùng vẽ hình khối thực tế của cảm biến (y = 4..88) và thanh chân dây chuẩn màu ở đáy (y = 89..112)
        double cx = body.X + body.Width / 2.0;
        Rect graphicZone = new(body.X + 4, body.Y + 4, body.Width - 8, 84);

        switch (sens.SensorKind)
        {
            case SensorKind.Inductive:
                DrawCylindricalThreadedSensor(dc, graphicZone, cx, isCapacitive: false, detected, pwrOn, outOn, theme, dpiScale);
                break;

            case SensorKind.Capacitive:
                DrawCylindricalThreadedSensor(dc, graphicZone, cx, isCapacitive: true, detected, pwrOn, outOn, theme, dpiScale);
                break;

            case SensorKind.Photoelectric:
                DrawPhotoelectricSensor(dc, graphicZone, cx, detected, pwrOn, outOn, theme, dpiScale);
                break;

            case SensorKind.Ultrasonic:
                DrawUltrasonicSensor(dc, graphicZone, cx, detected, pwrOn, outOn, theme, dpiScale);
                break;
        }

        // Nhãn thông số gọn gàng ở góc trái/phải vùng đồ họa (chế độ dây & trạng thái phát hiện)
        string modeTag = is2W
            ? (is2WAc ? "2W AC" : "2W DC")
            : sens.OutputConfig switch
            {
                SensorOutputConfig.NC_3Wire => $"{sens.Polarity} NC",
                SensorOutputConfig.FourWire_NO_NC => $"{sens.Polarity} 4W",
                _ => $"{sens.Polarity} NO"
            };
        var modeFt = FormatText(modeTag, 6.6, BoldTypeface, CreateSolid(theme.IsDark ? "#94A3B8" : "#334155"), dpiScale);
        dc.DrawText(modeFt, new Point(card.Left + 5.5, card.Top + 4.5));

        if (sens.IsReversePolarity)
        {
            var revFt = FormatText(LocalizationManager.Get("Str.Vis.RevPolarity"), 6.6, BoldTypeface, CreateSolid("#EF4444"), dpiScale);
            dc.DrawText(revFt, new Point(card.Right - revFt.Width - 5.5, card.Top + 4.5));
        }
        else if (detected)
        {
            var detFt = FormatText("DET", 6.6, BoldTypeface, CreateSolid("#F59E0B"), dpiScale);
            Rect detPill = new(card.Right - detFt.Width - 10, card.Top + 3.5, detFt.Width + 6, 10.5);
            dc.DrawRoundedRectangle(CreateSolid("#CC78350F"), CreatePen("#FBBF24", 0.7), detPill, 2.2, 2.2);
            dc.DrawText(detFt, new Point(detPill.X + 3, detPill.Y + 0.5));
        }

        // 2. Dải đáy chia dây màu chuẩn quốc tế (BN / BU / BK / WH) khớp 100% tọa độ chân Terminal
        Rect footer = new(card.Left + 2.5, body.Bottom - 23.0, card.Width - 5.0, 20.5);
        dc.DrawRoundedRectangle(CreateSolid(theme.IsDark ? "#0D131F" : "#1E293B"), CreatePen("#334155", 0.8), footer, 4.5, 4.5);

        // Vẽ ống bọc dây cáp nối từ đuôi cảm biến xuống dải chân đấu nối
        dc.DrawLine(CreatePen("#475569", 3.4), new Point(cx, graphicZone.Bottom - 2), new Point(cx, footer.Top + 1));

        if (is2W)
        {
            DrawSensorPinTag(dc, sens.X + sens.BnPlus.RelX, footer.Top + 3.0, is2WAc ? "BN" : "BN+", "#D97706", dpiScale);
            DrawSensorPinTag(dc, sens.X + sens.BuMinus.RelX, footer.Top + 3.0, is2WAc ? "BU" : "BU-", "#3B82F6", dpiScale);
        }
        else
        {
            DrawSensorPinTag(dc, sens.X + sens.BnPlus.RelX, footer.Top + 3.0, "BN+", "#B45309", dpiScale);
            DrawSensorPinTag(dc, sens.X + sens.BuMinus.RelX, footer.Top + 3.0, "BU-", "#3B82F6", dpiScale);
            if (sens.BkOut1 is not null)
                DrawSensorPinTag(dc, sens.X + sens.BkOut1.RelX, footer.Top + 3.0, "BK", "#CBD5E1", dpiScale);
            if (sens.WhOut2 is not null)
                DrawSensorPinTag(dc, sens.X + sens.WhOut2.RelX, footer.Top + 3.0, "WH", "#F8FAFC", dpiScale);
        }

        // Giữ nguyên viền Selected / Hovered / Burned
        if (sens.IsBurnedOut)
            dc.DrawRoundedRectangle(null, BurnedBorderPen, body, 8, 8);
        else if (isSelected)
            dc.DrawRoundedRectangle(null, SelectedBorderPen, body, 8, 8);
        else if (isHovered)
            dc.DrawRoundedRectangle(null, HoveredBorderPen, body, 8, 8);

        // Giữ nguyên vùng bấm đầu cảm biến (ComponentHitZone)
        Rect headZone = new(body.X + 8, body.Y + 6, body.Width - 16, 32);
        string act = sens.TriggerMode == PushButtonActionMode.Latching ? "SENSOR_TOGGLE" : "SENSOR_HOLD";
        hitZones.Add(new ComponentHitZone(sens, headZone, act, AllowedInDesignMode: false));
    }

    /// <summary>
    /// Vẽ Cảm biến từ (Inductive — đầu cam) &amp; Cảm biến điện dung (Capacitive — đầu xanh dương/trắng):
    /// Dáng thân trụ kim loại M18 ánh bạc có vân ren, 2 đai ốc lục giác siết thân và đèn LED báo tác động ở đuôi.
    /// </summary>
    private static void DrawCylindricalThreadedSensor(
        DrawingContext dc,
        Rect zone,
        double cx,
        bool isCapacitive,
        bool detected,
        bool pwrOn,
        bool outOn,
        CanvasThemeColors theme,
        double dpiScale)
    {
        const double barrelW = 28.0;
        double capTop = zone.Top + 8.5;
        double capH = 12.5;
        double barrelTop = capTop + capH - 1.0;
        double barrelH = 48.0;
        double tailTop = barrelTop + barrelH - 1.0;
        double tailH = 14.0;

        // Vòng sóng trường phát hiện vật quanh đầu cảm ứng khi tác động
        if (detected)
        {
            string waveHex = isCapacitive ? "#38BDF8" : "#FB923C";
            dc.DrawEllipse(CreateRadialGlow("#66" + waveHex[1..], "#00" + waveHex[1..]), null, new Point(cx, capTop + 4), 26, 13);
            DrawSensorArcWave(dc, new Point(cx, capTop + 6), 17, waveHex, 1.3);
            DrawSensorArcWave(dc, new Point(cx, capTop + 6), 22, waveHex, 0.9);
        }

        // 1. Đầu cảm ứng nhựa (Cam cho Cảm biến từ / Xanh dương + viền trắng cho Cảm biến điện dung)
        Rect capRect = new(cx - barrelW / 2.0 + 1.0, capTop, barrelW - 2.0, capH);
        IBrush capFill = isCapacitive
            ? CreateHorizontalGradient("#0369A1", "#38BDF8")
            : CreateHorizontalGradient("#C2410C", "#FB923C");
        IPen capPen = CreatePen(isCapacitive ? "#0284C7" : "#9A3412", 0.9);
        dc.DrawRoundedRectangle(capFill, capPen, capRect, 4.5, 4.5);

        // Chỏm trắng/sáng phân biệt rõ đầu điện dung (Capacitive) & vệt phản sáng đầu từ (Inductive)
        if (isCapacitive)
        {
            dc.DrawRoundedRectangle(CreateSolid("#E0F2FE"), CreatePen("#7DD3FC", 0.6), new Rect(capRect.X + 2.5, capRect.Y + 1.2, capRect.Width - 5.0, 4.0), 2, 2);
        }
        else
        {
            dc.DrawLine(CreatePen("#88FEF3C7", 1.4), new Point(capRect.X + 4, capRect.Y + 2.2), new Point(capRect.Right - 4, capRect.Y + 2.2));
        }

        // 2. Thân trụ kim loại ánh bạc có vân ren M18
        Rect barrelRect = new(cx - barrelW / 2.0, barrelTop, barrelW, barrelH);
        dc.DrawRectangle(CreateHorizontalGradient("#64748B", "#E2E8F0"), CreatePen("#334155", 0.95), barrelRect);
        // Dải bóng sáng kim loại phản chiếu dọc thân trụ (metallic specular band)
        dc.DrawRectangle(CreateHorizontalGradient("#AAFFFFFF", "#11FFFFFF"), null, new Rect(barrelRect.X + barrelW * 0.42, barrelRect.Y + 0.5, barrelW * 0.30, barrelH - 1.0));
        dc.DrawRectangle(CreateSolid("#441E293B"), null, new Rect(barrelRect.Right - 4.5, barrelRect.Y + 0.5, 4.0, barrelH - 1.0));

        // Vân ren ngang sắc nét dọc thân kim loại
        IPen threadDark = CreatePen("#475569", 0.9);
        IPen threadLight = CreatePen("#99FFFFFF", 0.65);
        for (double ty = barrelRect.Top + 3.0; ty < barrelRect.Bottom - 2.0; ty += 3.2)
        {
            dc.DrawLine(threadDark, new Point(barrelRect.Left + 0.5, ty), new Point(barrelRect.Right - 0.5, ty + 0.9));
            dc.DrawLine(threadLight, new Point(barrelRect.Left + 0.5, ty + 1.1), new Point(barrelRect.Right - 0.5, ty + 2.0));
        }

        // 3. Hai đai ốc lục giác kim loại siết thân (2 Hex Locknuts)
        DrawHexLocknut(dc, cx, barrelTop + 13.0, nutWidth: 42.0, nutHeight: 9.0);
        DrawHexLocknut(dc, cx, barrelTop + 35.0, nutWidth: 42.0, nutHeight: 9.0);

        // 4. Đuôi cảm biến & Đèn LED báo nguồn / tác động ở đuôi
        Rect tailRect = new(cx - barrelW / 2.0 + 1.0, tailTop, barrelW - 2.0, tailH);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#334155", "#0F172A"), CreatePen("#475569", 0.9), tailRect, 3.5, 3.5);

        // Cửa sổ LED vòng ở đuôi cảm biến (sáng cam rực khi tác động, xanh lá khi cấp nguồn)
        Point pwrLed = new(cx - 5.5, tailRect.Y + tailRect.Height / 2.0);
        Point outLed = new(cx + 5.0, tailRect.Y + tailRect.Height / 2.0);

        dc.DrawEllipse(CreateSolid(pwrOn ? "#22C55E" : "#1E293B"), CreatePen("#64748B", 0.6), pwrLed, 2.8, 2.8);
        if (outOn)
        {
            dc.DrawEllipse(CreateRadialGlow("#CCF97316", "#00F97316"), null, outLed, 10.5, 10.5);
            dc.DrawEllipse(CreateSolid("#F97316"), CreatePen("#FEF08A", 0.9), outLed, 3.7, 3.7);
        }
        else
        {
            dc.DrawEllipse(CreateSolid("#1E293B"), CreatePen("#64748B", 0.6), outLed, 3.0, 3.0);
        }

        // Nhãn loại cảm biến gọn bên phải
        var typeFt = FormatText(isCapacitive ? "CAP" : "IND", 6.8, BoldTypeface, CreateSolid(isCapacitive ? "#0284C7" : "#EA580C"), dpiScale);
        dc.DrawText(typeFt, new Point(zone.Right - typeFt.Width - 2.5, zone.Bottom - typeFt.Height - 1.5));
    }

    /// <summary>
    /// Vẽ Cảm biến quang (Photoelectric — Omron E3Z / Sick style):
    /// Vỏ nhựa vuông công nghiệp màu đen/vàng đặc trưng, 2 thấu kính tròn thu/phát ở mặt trước &amp; LED nguồn/tín hiệu.
    /// </summary>
    private static void DrawPhotoelectricSensor(
        DrawingContext dc,
        Rect zone,
        double cx,
        bool detected,
        bool pwrOn,
        bool outOn,
        CanvasThemeColors theme,
        double dpiScale)
    {
        double boxW = 46.0;
        double boxH = 74.0;
        Rect housing = new(cx - boxW / 2.0, zone.Top + 8.0, boxW, boxH);

        // Tia quang đỏ phát ra phía trên / bên khi đang phát hiện vật
        if (detected)
        {
            dc.DrawEllipse(CreateRadialGlow("#77EF4444", "#00EF4444"), null, new Point(cx, housing.Top + 26), 30, 16);
        }

        // Bóng đổ vỏ khối
        dc.DrawRoundedRectangle(CreateSolid("#55000000"), null, new Rect(housing.X + 1.5, housing.Y + 2.0, housing.Width, housing.Height), 5, 5);

        // Vỏ nhựa vuông công nghiệp màu đen nhám
        dc.DrawRoundedRectangle(CreateVerticalGradient("#29313E", "#0F141D"), CreatePen("#475569", 1.15), housing, 5, 5);

        // Mặt ốp viền vàng công nghiệp đặc trưng của cảm biến quang (Black & Yellow)
        Rect yellowBand = new(housing.Left + 2.5, housing.Top + 2.5, housing.Width - 5.0, 13.5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#FACC15", "#CA8A04"), CreatePen("#854D0E", 0.7), yellowBand, 3.0, 3.0);

        // Đèn LED báo nguồn (Xanh lá) & tín hiệu (Cam) trên thanh đỉnh màu vàng
        Point pwrLed = new(yellowBand.Left + 8.5, yellowBand.Y + yellowBand.Height / 2.0);
        Point outLed = new(yellowBand.Right - 8.5, yellowBand.Y + yellowBand.Height / 2.0);
        dc.DrawEllipse(CreateSolid(pwrOn ? "#22C55E" : "#334155"), CreatePen("#0F172A", 0.7), pwrLed, 3.0, 3.0);
        if (outOn)
        {
            dc.DrawEllipse(CreateRadialGlow("#CCF97316", "#00F97316"), null, outLed, 10.5, 10.5);
            dc.DrawEllipse(CreateSolid("#F97316"), CreatePen("#FEF08A", 0.9), outLed, 3.8, 3.8);
        }
        else
        {
            dc.DrawEllipse(CreateSolid("#334155"), CreatePen("#0F172A", 0.7), outLed, 3.0, 3.0);
        }

        // Vít chỉnh độ nhạy nhỏ ở giữa thanh vàng
        dc.DrawEllipse(CreateSolid("#CBD5E1"), CreatePen("#475569", 0.6), new Point(cx, yellowBand.Y + yellowBand.Height / 2.0), 2.5, 2.5);
        dc.DrawLine(CreatePen("#1E293B", 0.8), new Point(cx - 1.6, yellowBand.Y + yellowBand.Height / 2.0), new Point(cx + 1.6, yellowBand.Y + yellowBand.Height / 2.0));

        // 2 tai bắt vít kim loại ở hai bên thân
        dc.DrawEllipse(CreateSolid("#94A3B8"), CreatePen("#1E293B", 0.8), new Point(housing.Left + 5.5, housing.Top + 22), 2.4, 2.4);
        dc.DrawEllipse(CreateSolid("#94A3B8"), CreatePen("#1E293B", 0.8), new Point(housing.Left + 5.5, housing.Bottom - 8), 2.4, 2.4);

        // Buồng kính đen chứa 2 thấu kính tròn Thu / Phát (Emitter & Receiver Optical Lenses)
        Rect lensBay = new(housing.Left + 11.0, yellowBand.Bottom + 4.0, housing.Width - 15.0, housing.Height - 24.0);
        dc.DrawRoundedRectangle(CreateSolid("#090D14"), CreatePen("#FACC15", 0.9), lensBay, 4.0, 4.0);

        Point emitCenter = new(lensBay.X + lensBay.Width / 2.0, lensBay.Top + 14.0);
        Point recvCenter = new(lensBay.X + lensBay.Width / 2.0, lensBay.Bottom - 14.0);

        // Thấu kính PHÁT (trên — phát sáng đỏ hồng ngoại khi tác động)
        dc.DrawEllipse(
            detected ? CreateRadialGlow("#EF4444", "#7F1D1D") : CreateRadialGlow("#450A0A", "#090D14"),
            CreatePen(detected ? "#FCA5A5" : "#475569", 1.1),
            emitCenter, 9.2, 9.2);
        dc.DrawEllipse(CreateSolid(detected ? "#FEE2E2" : "#55FFFFFF"), null, new Point(emitCenter.X - 3.0, emitCenter.Y - 3.0), 2.6, 1.8);

        // Thấu kính THU (dưới — kính quang học màu tối phản chiếu ánh sáng)
        dc.DrawEllipse(
            CreateRadialGlow(outOn ? "#1E3A5F" : "#1E293B", "#05080F"),
            CreatePen(outOn ? "#38BDF8" : "#475569", 1.0),
            recvCenter, 9.2, 9.2);
        dc.DrawEllipse(CreateSolid("#55FFFFFF"), null, new Point(recvCenter.X - 3.0, recvCenter.Y - 3.0), 2.6, 1.8);

        var typeFt = FormatText("PHOTO", 6.5, BoldTypeface, CreateSolid("#D97706"), dpiScale);
        dc.DrawText(typeFt, new Point(zone.Right - typeFt.Width - 2.0, zone.Bottom - typeFt.Height - 1.5));
    }

    /// <summary>
    /// Vẽ Cảm biến siêu âm (Ultrasonic):
    /// Thân công nghiệp có mặt phát sóng siêu âm dạng đĩa tròn kim loại đồng tâm, sóng âm &amp; LED báo trạng thái.
    /// </summary>
    private static void DrawUltrasonicSensor(
        DrawingContext dc,
        Rect zone,
        double cx,
        bool detected,
        bool pwrOn,
        bool outOn,
        CanvasThemeColors theme,
        double dpiScale)
    {
        // Đĩa phát sóng siêu âm bằng kim loại ở nửa trên
        Point discCenter = new(cx, zone.Top + 31.0);

        // Vòng sóng siêu âm lan tỏa khi phát hiện vật/mực nước
        if (detected)
        {
            dc.DrawEllipse(CreateRadialGlow("#55A855F7", "#00A855F7"), null, discCenter, 32, 24);
            DrawSensorArcWave(dc, new Point(cx, discCenter.Y - 4), 21, "#A855F7", 1.4);
            DrawSensorArcWave(dc, new Point(cx, discCenter.Y - 4), 26, "#38BDF8", 1.0);
        }

        // Thân khối cảm biến trụ/vuông màu xám thép công nghiệp phía dưới
        Rect bodyBox = new(cx - 23.0, zone.Top + 12.0, 46.0, 70.0);
        dc.DrawRoundedRectangle(CreateSolid("#55000000"), null, new Rect(bodyBox.X + 1.5, bodyBox.Y + 2.0, bodyBox.Width, bodyBox.Height), 6, 6);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#334155", "#111827"), CreatePen("#64748B", 1.1), bodyBox, 6, 6);

        // Vạch màu tím đặc trưng nhóm siêu âm
        dc.DrawRoundedRectangle(CreateHorizontalGradient("#7C3AED", "#A855F7"), null, new Rect(bodyBox.X + 4, bodyBox.Y + 3, bodyBox.Width - 8, 2.5), 1.2, 1.2);

        // Mặt phát sóng siêu âm dạng đĩa tròn kim loại đồng tâm (Metallic Ultrasonic Transducer Disc)
        dc.DrawEllipse(CreateVerticalGradient("#E2E8F0", "#64748B"), CreatePen("#1E293B", 1.1), discCenter, 16.5, 16.5);
        dc.DrawEllipse(CreateVerticalGradient("#94A3B8", "#CBD5E1"), CreatePen("#475569", 0.9), discCenter, 12.8, 12.8);
        dc.DrawEllipse(CreateRadialGlow("#334155", "#0F172A"), CreatePen("#64748B", 0.8), discCenter, 9.2, 9.2);

        // Lưới chấm vi âm thanh ở tâm đĩa phát
        IBrush meshDot = CreateSolid("#94A3B8");
        for (int dx = -4; dx <= 4; dx += 4)
        {
            for (int dy = -4; dy <= 4; dy += 4)
            {
                if (dx * dx + dy * dy <= 20)
                    dc.DrawEllipse(meshDot, null, new Point(discCenter.X + dx, discCenter.Y + dy), 1.0, 1.0);
            }
        }

        // Dải đèn LED nguồn & tín hiệu ở phần đuôi dưới đĩa phát
        Rect ledBar = new(bodyBox.Left + 5, bodyBox.Bottom - 20.0, bodyBox.Width - 10, 14.5);
        dc.DrawRoundedRectangle(CreateSolid("#0B1120"), CreatePen("#475569", 0.8), ledBar, 3.0, 3.0);

        Point pwrLed = new(ledBar.Left + 8.5, ledBar.Y + ledBar.Height / 2.0);
        Point outLed = new(ledBar.Right - 8.5, ledBar.Y + ledBar.Height / 2.0);

        dc.DrawEllipse(CreateSolid(pwrOn ? "#22C55E" : "#334155"), CreatePen("#64748B", 0.6), pwrLed, 3.0, 3.0);
        if (outOn)
        {
            dc.DrawEllipse(CreateRadialGlow("#CCF97316", "#00F97316"), null, outLed, 10.5, 10.5);
            dc.DrawEllipse(CreateSolid("#F97316"), CreatePen("#FEF08A", 0.9), outLed, 3.8, 3.8);
        }
        else
        {
            dc.DrawEllipse(CreateSolid("#334155"), CreatePen("#64748B", 0.6), outLed, 3.0, 3.0);
        }

        var waveIcon = FormatText(")))", 7.2, BoldTypeface, CreateSolid(detected ? "#C084FC" : "#64748B"), dpiScale);
        dc.DrawText(waveIcon, new Point(cx - waveIcon.Width / 2.0, ledBar.Y + (ledBar.Height - waveIcon.Height) / 2.0));

        var typeFt = FormatText("ULTRA", 6.5, BoldTypeface, CreateSolid("#A855F7"), dpiScale);
        dc.DrawText(typeFt, new Point(zone.Right - typeFt.Width - 2.0, zone.Bottom - typeFt.Height - 1.5));
    }

    /// <summary>
    /// Vẽ đai ốc lục giác kim loại 3 mặt (Hex Locknut) siết quanh thân cảm biến trụ ren.
    /// </summary>
    private static void DrawHexLocknut(DrawingContext dc, double cx, double cy, double nutWidth, double nutHeight)
    {
        Rect nut = new(cx - nutWidth / 2.0, cy - nutHeight / 2.0, nutWidth, nutHeight);
        // Bóng đổ mảnh phía dưới đai ốc
        dc.DrawRoundedRectangle(CreateSolid("#55000000"), null, new Rect(nut.X + 0.5, nut.Y + 1.4, nut.Width, nut.Height), 1.8, 1.8);

        // Thân đai ốc ánh bạc
        dc.DrawRoundedRectangle(CreateHorizontalGradient("#64748B", "#CBD5E1"), CreatePen("#334155", 0.85), nut, 1.8, 1.8);

        // 3 mặt lục giác sáng/trung bình/tối rõ rệt
        double sideW = nutWidth * 0.24;
        dc.DrawRectangle(CreateSolid("#441E293B"), null, new Rect(nut.Left + 0.8, nut.Top + 0.8, sideW, nut.Height - 1.6));
        dc.DrawRectangle(CreateSolid("#66FFFFFF"), null, new Rect(nut.Left + sideW + 1.0, nut.Top + 0.8, nutWidth - sideW * 2 - 2.0, nut.Height - 1.6));
        dc.DrawRectangle(CreateSolid("#331E293B"), null, new Rect(nut.Right - sideW - 0.8, nut.Top + 0.8, sideW, nut.Height - 1.6));

        // Đường cạnh gờ giữa 3 mặt lục giác
        dc.DrawLine(CreatePen("#475569", 0.85), new Point(nut.Left + sideW, nut.Top + 0.6), new Point(nut.Left + sideW, nut.Bottom - 0.6));
        dc.DrawLine(CreatePen("#475569", 0.85), new Point(nut.Right - sideW, nut.Top + 0.6), new Point(nut.Right - sideW, nut.Bottom - 0.6));
        dc.DrawLine(CreatePen("#88FFFFFF", 0.8), new Point(nut.Left + 1.5, nut.Top + 1.0), new Point(nut.Right - 1.5, nut.Top + 1.0));
    }

    /// <summary>
    /// Vẽ vòng cung sóng phát hiện ở phía trên đầu cảm biến bằng StreamGeometry.
    /// </summary>
    private static void DrawSensorArcWave(DrawingContext dc, Point center, double radius, string colorHex, double thickness)
    {
        var arc = new StreamGeometry();
        using (var ctx = arc.Open())
        {
            double startRad = -140.0 * Math.PI / 180.0;
            double endRad = -40.0 * Math.PI / 180.0;
            Point pStart = new(center.X + Math.Cos(startRad) * radius, center.Y + Math.Sin(startRad) * radius);
            Point pEnd = new(center.X + Math.Cos(endRad) * radius, center.Y + Math.Sin(endRad) * radius);
            ctx.BeginFigure(pStart, false);
            ctx.ArcTo(pEnd, new Size(radius, radius), 0, false, SweepDirection.Clockwise);
            ctx.EndFigure(false);
        }
        dc.DrawGeometry(null, CreatePen(colorHex, thickness), arc);
    }

    /// <summary>
    /// Cảm biến từ xi-lanh khí nén SMC D-A93 (2 dây BN-BU):
    /// - Rãnh xi-lanh nhôm phay xước, thanh nam châm piston trượt mượt, thân cảm biến nhỏ gọn kèm vít siết kim loại &amp; LED đỏ rực.
    /// </summary>
    private static void DrawCylinderReedSwitch(
        DrawingContext dc,
        CylinderReedSwitchComponent reed,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        Rect card = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        IBrush cardFill = reed.IsBurnedOut
            ? BurnedBodyBrush
            : (theme.IsDark ? CreateVerticalGradient("#1C2433", "#111722") : CreateVerticalGradient("#F1F5F9", "#DCE4EE"));
        dc.DrawRoundedRectangle(cardFill, CreatePen(theme.IsDark ? "#475569" : "#64748B", 1.2), card, 6.5, 6.5);

        // Rãnh xi-lanh nhôm công nghiệp có khe T-slot ở trên
        Rect rail = new(body.X + 6, body.Y + 5.5, body.Width - 12, 16.5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#CBD5E1", "#64748B"), CreatePen("#475569", 0.9), rail, 3, 3);
        dc.DrawLine(CreatePen("#334155", 1.2), new Point(rail.Left + 3, rail.Top + rail.Height / 2.0), new Point(rail.Right - 3, rail.Top + rail.Height / 2.0));

        // Thanh nam châm piston trượt mượt trên rãnh xi-lanh
        double magX = reed.IsMagnetDetected ? body.X + body.Width / 2.0 - 17 : body.X + 10;
        Rect magnet = new(magX, rail.Y + 2, 34, 12.5);
        dc.DrawRoundedRectangle(
            reed.IsMagnetDetected ? CreateHorizontalGradient("#DC2626", "#3B82F6") : CreateHorizontalGradient("#475569", "#64748B"),
            CreatePen(reed.IsMagnetDetected ? "#FCA5A5" : "#94A3B8", 0.9),
            magnet, 2.5, 2.5);
        var magFt = FormatText(reed.IsMagnetDetected ? LocalizationManager.Get("Str.Vis.ReedActive") : "MAG", 6.5, BoldTypeface, Brushes.White, dpiScale);
        dc.DrawText(magFt, new Point(magnet.X + (magnet.Width - magFt.Width) / 2.0, magnet.Y + 1.8));

        // Thân dẹt nhỏ gọn SMC D-A93 gắn rãnh xi-lanh
        Rect module = new(body.X + 8, body.Y + 25.5, body.Width - 16, 33.0);
        dc.DrawRoundedRectangle(CreateSolid("#55000000"), null, new Rect(module.X + 1, module.Y + 1.5, module.Width, module.Height), 4, 4);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#262F3F", "#111621"), CreatePen(reed.IsConductingNow ? "#EF4444" : "#475569", 1.3), module, 4, 4);

        // Vít siết cố định kim loại 4 cạnh bên trái
        DrawMetallicScrewHead(dc, new Point(module.X + 10.5, module.Y + module.Height / 2.0), screwRadius: 3.4, wellRadius: 4.5, darkHousing: true);

        // Đèn LED đỏ phát sáng mạnh khi nam châm kích
        Point ledPt = new(module.X + 25.5, module.Y + module.Height / 2.0);
        bool ledOn = !reed.IsBurnedOut && (reed.IsConductingNow || reed.IsMagnetDetected);
        if (ledOn)
        {
            dc.DrawEllipse(CreateRadialGlow("#DDEF4444", "#00EF4444"), null, ledPt, 12.0, 12.0);
            dc.DrawEllipse(CreateSolid("#EF4444"), CreatePen("#FEE2E2", 1.0), ledPt, 4.4, 4.4);
            dc.DrawEllipse(CreateSolid("#BBFFFFFF"), null, new Point(ledPt.X - 1.2, ledPt.Y - 1.2), 1.4, 1.4);
        }
        else
        {
            dc.DrawEllipse(CreateSolid("#334155"), CreatePen("#64748B", 0.8), ledPt, 3.8, 3.8);
        }

        // Nhãn mã SMC D-A93 & dải điện áp
        var modelFt = FormatText($"D-A93 • {(reed.IsNormallyClosed ? "NC" : "NO")}", 7.6, BoldTypeface, CreateSolid("#F8FAFC"), dpiScale);
        dc.DrawText(modelFt, new Point(module.X + 36, module.Y + 4.5));
        var specFt = FormatText("AC/DC 5-240V", 6.8, MonoTypeface, CreateSolid("#38BDF8"), dpiScale);
        dc.DrawText(specFt, new Point(module.X + 36, module.Y + 17.5));

        // Dải dây màu đáy BN / BU
        Rect footer = new(card.Left + 3, body.Bottom - 17.5, card.Width - 6, 15.0);
        dc.DrawRoundedRectangle(CreateSolid("#0D131F"), CreatePen("#334155", 0.7), footer, 3.5, 3.5);
        DrawSensorPinTag(dc, reed.X + reed.PinBn.RelX, footer.Top + 1.5, "BN", "#D97706", dpiScale);
        DrawSensorPinTag(dc, reed.X + reed.PinBu.RelX, footer.Top + 1.5, "BU", "#3B82F6", dpiScale);

        DrawSelectionOverlay(dc, reed, body, isSelected, isHovered);

        string act = reed.TriggerMode == PushButtonActionMode.Latching ? "REED_TOGGLE" : "REED_HOLD";
        hitZones.Add(new ComponentHitZone(reed, new Rect(body.X + 4, body.Y + 4, body.Width - 8, 58), act, AllowedInDesignMode: false));
    }

    /// <summary>
    /// Công tắc nhiệt độ lưỡng kim KSD301 (2 dây):
    /// - Thân trụ kim loại có 2 tai bắt vít thép không gỉ hai bên &amp; nắp cảm nhiệt đồng/nhôm bóng ở giữa.
    /// </summary>
    private static void DrawThermalSwitch(
        DrawingContext dc,
        ThermalSwitchComponent ts,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        Rect card = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        IBrush cardFill = ts.IsBurnedOut
            ? BurnedBodyBrush
            : (theme.IsDark ? CreateVerticalGradient("#1C2433", "#111722") : CreateVerticalGradient("#F1F5F9", "#DCE4EE"));
        dc.DrawRoundedRectangle(cardFill, CreatePen(theme.IsDark ? "#475569" : "#64748B", 1.2), card, 6.5, 6.5);

        Point center = new(body.X + body.Width / 2.0, body.Y + 37.0);

        // 2 tai bắt vít thép không gỉ kiểu KSD301 với lỗ bầu dục
        Rect flange = new(body.X + 7, center.Y - 8.5, body.Width - 14, 17);
        dc.DrawRoundedRectangle(CreateSolid("#44000000"), null, new Rect(flange.X, flange.Y + 1.5, flange.Width, flange.Height), 6, 6);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#E2E8F0", "#94A3B8"), CreatePen("#475569", 1.0), flange, 6, 6);
        dc.DrawRoundedRectangle(CreateSolid(theme.IsDark ? "#0F172A" : "#334155"), CreatePen("#64748B", 0.7), new Rect(flange.Left + 4.5, center.Y - 2.6, 5.5, 5.2), 2.2, 2.2);
        dc.DrawRoundedRectangle(CreateSolid(theme.IsDark ? "#0F172A" : "#334155"), CreatePen("#64748B", 0.7), new Rect(flange.Right - 10.0, center.Y - 2.6, 5.5, 5.2), 2.2, 2.2);

        // Vầng hào quang tỏa nhiệt đỏ cam khi Quá nhiệt
        if (ts.IsOverheated && !ts.IsBurnedOut)
        {
            dc.DrawEllipse(CreateRadialGlow("#BBF97316", "#00F97316"), null, center, 34, 34);
        }

        // Thân trụ kim loại ngoài & nắp cảm nhiệt đồng/nhôm bóng ở giữa
        dc.DrawEllipse(CreateSolid("#55000000"), null, new Point(center.X, center.Y + 2.0), 23.0, 23.0);
        dc.DrawEllipse(CreateVerticalGradient("#CBD5E1", "#64748B"), CreatePen("#334155", 1.1), center, 22.5, 22.5);

        // Nắp cảm nhiệt bằng nhôm bóng (Bình thường) chuyển sang đồng nóng đỏ cam (Quá nhiệt)
        IBrush capFill = ts.IsOverheated
            ? CreateRadialGlow("#FDBA74", "#C2410C")
            : CreateRadialGlow("#F8FAFC", "#94A3B8");
        IPen capPen = CreatePen(ts.IsOverheated ? "#FDE047" : "#475569", 1.2);
        dc.DrawEllipse(capFill, capPen, center, 17.2, 17.2);
        dc.DrawEllipse(null, CreatePen("#55FFFFFF", 0.9), center, 13.5, 13.5);

        var modelFt = FormatText("KSD301", 6.2, BoldTypeface, CreateSolid(ts.IsOverheated ? "#FEF08A" : "#1E293B"), dpiScale);
        dc.DrawText(modelFt, new Point(center.X - modelFt.Width / 2.0, center.Y - 9.0));
        var modeFt = FormatText(ts.IsNormallyClosed ? "NC" : "NO", 8.0, BoldTypeface, CreateSolid(ts.IsOverheated ? "#FFFFFF" : "#0F172A"), dpiScale);
        dc.DrawText(modeFt, new Point(center.X - modeFt.Width / 2.0, center.Y + 0.5));

        // Nhãn trạng thái Nhiệt độ (BÌNH THƯỜNG / QUÁ NHIỆT)
        string stText = ts.IsOverheated
            ? LocalizationManager.Get("Str.Vis.ThermOverheat")
            : LocalizationManager.Get("Str.Vis.ThermNormal");
        var stFt = FormatText(stText, 6.8, BoldTypeface, CreateSolid(ts.IsOverheated ? "#FEF08A" : "#CBD5E1"), dpiScale);
        Rect pill = new(body.X + 7, body.Bottom - 31.5, body.Width - 14, 13.0);
        dc.DrawRoundedRectangle(CreateSolid(ts.IsOverheated ? "#C2410C" : "#1E293B"), CreatePen(ts.IsOverheated ? "#FDBA74" : "#475569", 0.8), pill, 3, 3);
        dc.DrawText(stFt, new Point(pill.X + (pill.Width - stFt.Width) / 2.0, pill.Y + 1.2));

        // Dải chân 1 - 2 ở đáy
        Rect footer = new(card.Left + 3, body.Bottom - 16.5, card.Width - 6, 14.0);
        dc.DrawRoundedRectangle(CreateSolid("#0D131F"), CreatePen("#334155", 0.7), footer, 3, 3);
        DrawSensorPinTag(dc, ts.X + ts.Pin1.RelX, footer.Top + 1.0, "1", "#F59E0B", dpiScale);
        DrawSensorPinTag(dc, ts.X + ts.Pin2.RelX, footer.Top + 1.0, "2", "#38BDF8", dpiScale);

        DrawSelectionOverlay(dc, ts, body, isSelected, isHovered);
        hitZones.Add(new ComponentHitZone(ts, new Rect(body.X + 6, body.Y + 6, body.Width - 12, 68), "THERMAL_SW_TOGGLE", AllowedInDesignMode: false));
    }

    /// <summary>
    /// Phao báo mức nước công nghiệp 2 dây (COM - OUT):
    /// - Bể nước trong suốt có vạch chia mực nước, trái phao nhựa xanh/vàng 3D nghiêng theo mực nước Cạn / Đầy &amp; LED trạng thái.
    /// </summary>
    private static void DrawFloatSwitch(
        DrawingContext dc,
        FloatSwitchComponent fs,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        Rect card = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        IBrush cardFill = fs.IsBurnedOut
            ? BurnedBodyBrush
            : (theme.IsDark ? CreateVerticalGradient("#1B2332", "#101622") : CreateVerticalGradient("#F1F5F9", "#DCE4EE"));
        dc.DrawRoundedRectangle(cardFill, CreatePen(theme.IsDark ? "#475569" : "#64748B", 1.2), card, 6.5, 6.5);

        // Bể nước trong suốt (GIỮ NGUYÊN Rect tank làm ComponentHitZone!)
        Rect tank = new(body.X + 10, body.Y + 8, body.Width - 20, 66);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#0A1324", "#0E1A30"), CreatePen("#475569", 1.3), tank, 5, 5);

        // Mực nước xanh (Cạn 25% vs Đầy 74%) kèm gợn sóng bề mặt
        double waterRatio = fs.IsWaterFull ? 0.74 : 0.25;
        double waterH = (tank.Height - 4) * waterRatio;
        Rect waterRect = new(tank.X + 2, tank.Bottom - 2 - waterH, tank.Width - 4, waterH);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#38BDF8", "#0369A1"), null, waterRect, 3, 3);
        dc.DrawLine(CreatePen("#BAE6FD", 1.8), new Point(waterRect.Left + 2, waterRect.Top + 0.5), new Point(waterRect.Right - 2, waterRect.Top + 0.5));

        // Vạch chia mực nước bên trái bể
        for (int m = 1; m <= 3; m++)
        {
            double my = tank.Bottom - m * (tank.Height * 0.25);
            dc.DrawLine(CreatePen("#55CBD5E1", 0.9), new Point(tank.Left + 3, my), new Point(tank.Left + 8, my));
        }

        // Dây cáp & trái phao nhựa công nghiệp hai màu vàng / xanh dương nổi khối 3D
        Point anchorPt = new(tank.X + 13, tank.Y + 14);
        Point ballCenter = fs.IsWaterFull
            ? new Point(tank.Right - 24, waterRect.Top + 4)
            : new Point(tank.Right - 24, tank.Bottom - 14);

        dc.DrawLine(CreatePen("#1E293B", 3.0), anchorPt, ballCenter);
        dc.DrawLine(CreatePen("#CBD5E1", 1.3), anchorPt, ballCenter);
        dc.DrawEllipse(CreateSolid("#64748B"), CreatePen("#CBD5E1", 0.7), anchorPt, 3.2, 3.2);

        double ballAngle = fs.IsWaterFull ? -22.0 : 28.0;
        using (dc.PushRotate(ballAngle, ballCenter.X, ballCenter.Y))
        {
            Rect floatFull = new(ballCenter.X - 14, ballCenter.Y - 8.5, 28, 17);
            // Nửa trên màu vàng công nghiệp & nửa dưới màu xanh dương đậm (chuẩn phao công nghiệp Mac3 / Radar)
            dc.DrawRoundedRectangle(CreateVerticalGradient("#FDE047", "#EAB308"), CreatePen("#854D0E", 0.9), floatFull, 7, 7);
            dc.DrawRoundedRectangle(CreateVerticalGradient("#0284C7", "#1D4ED8"), null, new Rect(floatFull.X + 1.0, ballCenter.Y, floatFull.Width - 2.0, 7.5), 4, 4);
            dc.DrawLine(CreatePen("#88FFFFFF", 1.1), new Point(floatFull.Left + 4, floatFull.Top + 2.5), new Point(floatFull.Right - 4, floatFull.Top + 2.5));
        }

        // Đèn LED báo tiếp điểm đang đóng dẫn điện
        Point ledPt = new(tank.Right - 9, tank.Top + 9);
        bool closed = fs.WantsToConduct && !fs.IsBurnedOut;
        if (closed)
            dc.DrawEllipse(CreateRadialGlow("#AA22C55E", "#0022C55E"), null, ledPt, 8.5, 8.5);
        dc.DrawEllipse(CreateSolid(closed ? "#22C55E" : "#334155"), CreatePen("#E2E8F0", 0.7), ledPt, 3.4, 3.4);

        // Nhãn trạng thái Mực nước & chế độ Cấp/Thoát
        string lvlText = fs.IsWaterFull
            ? LocalizationManager.Get("Str.Vis.WaterFull")
            : LocalizationManager.Get("Str.Vis.WaterLow");
        string modeShort = fs.OperatingMode == FloatSwitchMode.WaterSupply ? "SUPPLY" : "DRAIN";
        var lvlFt = FormatText($"{lvlText} • {modeShort}", 6.8, BoldTypeface, CreateSolid(fs.IsWaterFull ? "#7DD3FC" : "#FDE047"), dpiScale);
        Rect stPill = new(body.X + 8, tank.Bottom + 4.5, body.Width - 16, 15.0);
        dc.DrawRoundedRectangle(CreateSolid("#0F172A"), CreatePen("#334155", 0.8), stPill, 3, 3);
        dc.DrawText(lvlFt, new Point(stPill.X + (stPill.Width - lvlFt.Width) / 2.0, stPill.Y + 2.0));

        // Dải chân COM / OUT đáy
        Rect footer = new(card.Left + 3, body.Bottom - 17.5, card.Width - 6, 15.0);
        dc.DrawRoundedRectangle(CreateSolid("#0D131F"), CreatePen("#334155", 0.7), footer, 3, 3);
        DrawSensorPinTag(dc, fs.X + fs.PinCom.RelX, footer.Top + 1.5, "COM", "#F59E0B", dpiScale);
        DrawSensorPinTag(dc, fs.X + fs.PinOut.RelX, footer.Top + 1.5, "OUT", "#38BDF8", dpiScale);

        DrawSelectionOverlay(dc, fs, body, isSelected, isHovered);
        hitZones.Add(new ComponentHitZone(fs, tank, "FLOAT_SW_TOGGLE", AllowedInDesignMode: false));
    }
}
