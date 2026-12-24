using WiringSim.Avalonia.Helpers;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using WiringSim.Models;
using WiringSim.Models.Components.Loads;
using WiringSim.Models.Enums;
using WiringSim.Avalonia.Services;
using WiringSim.Core.Services;

namespace WiringSim.Avalonia.Controls;

/// <summary>
/// Phần vẽ vector sát thực tế cho nhóm Tải tiêu thụ:
/// - Đèn báo pha (viền kim loại tròn, thấu kính có vân khía đồng tâm Fresnel, quầng sáng RadialGradientBrush).
/// - Bóng đèn chiếu sáng (đui xoáy kim loại có ren E27, bầu thủy tinh bán trong suốt thấy dây tóc phát sáng).
/// - Động cơ 1P, 3P 3 đầu dây &amp; 6 đầu dây (vỏ nhôm đúc có cánh tản nhiệt, hộp cực đấu dây nổi, trục/cánh quạt quay 60 FPS).
/// - Bàn trượt tuyến tính (khung ray nhôm công nghiệp, trục vít me có ren động, bàn trượt kim loại &amp; 2 công tắc hành trình LS1/LS2).
/// Giữ nguyên 100% Width/Height và tọa độ chân Terminal.
/// </summary>
public static partial class ComponentRenderer
{
    private static void DrawPilotLight(
        DrawingContext dc,
        PilotLightComponent pilot,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale)
    {
        Rect shell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#252D3B", "#121720"), CreatePen(theme.IsDark ? "#4B586E" : "#334155", 1.25), shell, 7, 7);

        Point center = new(body.X + body.Width / 2.0, body.Y + 39.0);
        bool lit = pilot.IsLit && !pilot.IsBurnedOut;

        (string offHex, string onHex, string glowHex, string coreHex) = pilot.LightColor switch
        {
            PilotLightColor.Red => ("#451A1A", "#EF4444", "#DDEF4444", "#FEE2E2"),
            PilotLightColor.Yellow => ("#423513", "#FACC15", "#DDFACC15", "#FEF9C3"),
            PilotLightColor.Blue => ("#1E3A8A", "#3B82F6", "#DD3B82F6", "#DBEAFE"),
            PilotLightColor.White => ("#334155", "#F8FAFC", "#DDE2E8F0", "#FFFFFF"),
            _ => ("#133C26", "#22C55E", "#DD22C55E", "#DCFCE7")
        };

        // Quầng hào quang phát sáng rộng khi bật đèn
        if (lit)
            dc.DrawEllipse(CreateRadialGlow(glowHex, "#00000000"), null, center, 42, 42);

        // Viền bezel kim loại tròn mạ chrome sáng bóng
        dc.DrawEllipse(CreateSolid("#66000000"), null, new Point(center.X, center.Y + 2.0), 24.5, 24.5);
        dc.DrawEllipse(CreateVerticalGradient("#E2E8F0", "#475569"), CreatePen("#1E293B", 1.2), center, 24.0, 24.0);
        dc.DrawEllipse(CreateSolid("#0F172A"), CreatePen("#94A3B8", 0.8), center, 20.0, 20.0);

        // Thấu kính vòm nhựa có vân khía đồng tâm Fresnel
        IBrush lensFill = lit
            ? CreateRadialGlow(coreHex, onHex)
            : CreateVerticalGradient(offHex, "#0B111B");
        dc.DrawEllipse(lensFill, CreatePen(lit ? "#FFFFFF" : "#64748B", lit ? 1.4 : 0.9), center, 18.2, 18.2);

        IPen fresnelPen = CreatePen(lit ? "#55FFFFFF" : "#22FFFFFF", 0.85);
        dc.DrawEllipse(null, fresnelPen, center, 13.5, 13.5);
        dc.DrawEllipse(null, fresnelPen, center, 8.8, 8.8);
        dc.DrawEllipse(null, fresnelPen, center, 4.2, 4.2);

        // Vệt phản chiếu sáng trên thấu kính
        dc.DrawEllipse(CreateSolid(lit ? "#AAFFFFFF" : "#33FFFFFF"), null, new Point(center.X - 5.0, center.Y - 6.0), 5.5, 3.2);

        var (_, _, vSpec) = ElectricalAnalysisHelper.GetRatingSpec(pilot.VoltageRating);
        var st = FormatText(vSpec, 7.8, BoldTypeface, CreateSolid("#CBD5E1"), dpiScale);
        dc.DrawText(st, new Point(center.X - st.Width / 2.0, body.Bottom - 26.5));

        // Dải chân X1 / X2 ở đáy
        Rect botStrip = new(shell.Left + 3, body.Bottom - 16.5, shell.Width - 6, 14.0);
        dc.DrawRoundedRectangle(CreateSolid("#090D14"), CreatePen("#334155", 0.7), botStrip, 3, 3);
        DrawPinLabel(dc, pilot.X + pilot.X1.RelX, botStrip.Top + 1.5, "X1", "#38BDF8", dpiScale);
        DrawPinLabel(dc, pilot.X + pilot.X2.RelX, botStrip.Top + 1.5, "X2", "#94A3B8", dpiScale);

        DrawSupplyMismatchPill(dc, body, pilot.SupplyStatus, dpiScale);
        DrawSelectionOverlay(dc, pilot, body, isSelected, isHovered);
    }

    private static void DrawResidentialLamp(
        DrawingContext dc,
        ResidentialLampComponent lamp,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale)
    {
        Rect card = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        IBrush cardFill = lamp.IsBurnedOut
            ? BurnedBodyBrush
            : (theme.IsDark ? CreateVerticalGradient("#1C2433", "#111722") : CreateVerticalGradient("#F1F5F9", "#DCE4EE"));
        dc.DrawRoundedRectangle(cardFill, CreatePen(theme.IsDark ? "#475569" : "#64748B", 1.2), card, 7, 7);

        Point bulbCenter = new(body.X + body.Width / 2.0, body.Y + 32.0);
        bool lit = lamp.IsLit && !lamp.IsBurnedOut;

        (string coreHex, string edgeHex, string rayHex) = lamp.LampColor switch
        {
            PilotLightColor.Green => ("#DCFCE7", "#22C55E", "#4ADE80"),
            PilotLightColor.Red => ("#FEE2E2", "#EF4444", "#F87171"),
            PilotLightColor.White => ("#FFFFFF", "#E2E8F0", "#94A3B8"),
            _ => ("#FFFBEB", "#FACC15", "#F59E0B")
        };

        // Quầng hào quang + 8 tia sáng khi bóng đèn bật
        if (lit)
        {
            dc.DrawEllipse(CreateRadialGlow("#CC" + edgeHex[1..], "#00" + edgeHex[1..]), null, bulbCenter, 46, 46);
            IPen rayPen = CreatePen(rayHex, 1.8);
            for (int i = 0; i < 8; i++)
            {
                double rad = i * Math.PI / 4.0;
                Point r1 = new(bulbCenter.X + Math.Cos(rad) * 23, bulbCenter.Y + Math.Sin(rad) * 23);
                Point r2 = new(bulbCenter.X + Math.Cos(rad) * 30, bulbCenter.Y + Math.Sin(rad) * 30);
                dc.DrawLine(rayPen, r1, r2);
            }
        }

        // 1. Đui xoáy kim loại E27 có vân ren xoay ngang
        Rect screwBase = new(bulbCenter.X - 9.5, bulbCenter.Y + 17.5, 19.0, 14.5);
        dc.DrawRoundedRectangle(CreateHorizontalGradient("#64748B", "#E2E8F0"), CreatePen("#334155", 0.9), screwBase, 2.5, 2.5);
        IPen threadPen = CreatePen("#475569", 0.95);
        for (double ty = screwBase.Top + 3.2; ty < screwBase.Bottom - 2.0; ty += 3.2)
        {
            dc.DrawLine(threadPen, new Point(screwBase.Left + 0.8, ty), new Point(screwBase.Right - 0.8, ty + 1.0));
        }
        // Chấu tiếp xúc đen cách điện dưới đáy đui xoáy
        dc.DrawRoundedRectangle(CreateSolid("#0F172A"), null, new Rect(bulbCenter.X - 5.5, screwBase.Bottom - 1.0, 11.0, 3.8), 1.5, 1.5);

        // 2. Bầu thủy tinh bán trong suốt + cổ bóng đèn
        Rect glassNeck = new(bulbCenter.X - 10.5, bulbCenter.Y + 11.0, 21.0, 8.0);
        dc.DrawRectangle(lit ? CreateSolid("#44FEF08A") : CreateSolid("#28CBD5E1"), null, glassNeck);

        IBrush glassFill = lit
            ? CreateRadialGlow(coreHex, "#CC" + edgeHex[1..])
            : CreateRadialGlow("#44F8FAFC", "#3364748B");
        dc.DrawEllipse(glassFill, CreatePen(lit ? rayHex : "#94A3B8", lit ? 1.8 : 1.3), bulbCenter, 19.5, 19.5);

        // 3. Dây tóc vonfram & trụ thủy tinh bên trong bầu đèn
        dc.DrawLine(CreatePen("#94A3B8", 1.1), new Point(bulbCenter.X - 4.5, bulbCenter.Y + 16), new Point(bulbCenter.X - 5.5, bulbCenter.Y + 1));
        dc.DrawLine(CreatePen("#94A3B8", 1.1), new Point(bulbCenter.X + 4.5, bulbCenter.Y + 16), new Point(bulbCenter.X + 5.5, bulbCenter.Y + 1));

        if (lit)
            dc.DrawEllipse(CreateRadialGlow("#FFFFFF", "#00F59E0B"), null, new Point(bulbCenter.X, bulbCenter.Y - 1), 11, 11);

        IPen filPen = CreatePen(lit ? "#FFFFFF" : "#64748B", lit ? 1.8 : 1.3);
        dc.DrawLine(filPen, new Point(bulbCenter.X - 5.5, bulbCenter.Y + 1), new Point(bulbCenter.X - 3.0, bulbCenter.Y - 4));
        dc.DrawLine(filPen, new Point(bulbCenter.X - 3.0, bulbCenter.Y - 4), new Point(bulbCenter.X, bulbCenter.Y + 1));
        dc.DrawLine(filPen, new Point(bulbCenter.X, bulbCenter.Y + 1), new Point(bulbCenter.X + 3.0, bulbCenter.Y - 4));
        dc.DrawLine(filPen, new Point(bulbCenter.X + 3.0, bulbCenter.Y - 4), new Point(bulbCenter.X + 5.5, bulbCenter.Y + 1));

        // Vệt phản chiếu cong trên bầu thủy tinh
        dc.DrawEllipse(CreateSolid("#55FFFFFF"), null, new Point(bulbCenter.X - 8.5, bulbCenter.Y - 8.0), 4.0, 6.5);

        var (_, _, vSpec) = ElectricalAnalysisHelper.GetRatingSpec(lamp.VoltageRating);
        var vFt = FormatText(vSpec, 7.6, BoldTypeface, CreateSolid(theme.IsDark ? "#CBD5E1" : "#334155"), dpiScale);
        dc.DrawText(vFt, new Point(bulbCenter.X - vFt.Width / 2.0, body.Bottom - 16.0));

        DrawSupplyMismatchPill(dc, body, lamp.SupplyStatus, dpiScale);
        DrawSelectionOverlay(dc, lamp, body, isSelected, isHovered);
    }

    private static void DrawMotor1Phase(
        DrawingContext dc,
        Motor1PhaseComponent motor,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale)
    {
        Rect shell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        IBrush bg = theme.IsDark ? CreateVerticalGradient("#1A2230", "#101622") : CreateVerticalGradient("#F1F5F9", "#DCE4EE");
        dc.DrawRoundedRectangle(bg, CreatePen(theme.IsDark ? "#475569" : "#64748B", 1.25), shell, 7, 7);

        // Hộp cực đấu dây nhôm đúc nổi ở đỉnh động cơ
        Rect termBox = new(body.X + 12, body.Top + 2.5, body.Width - 24, 18.0);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#475569", "#1E293B"), CreatePen("#94A3B8", 0.9), termBox, 3.5, 3.5);
        foreach (var t in motor.Terminals)
        {
            string col = t.Name == "L" ? "#F87171" : (t.Name == "N" ? "#60A5FA" : "#4ADE80");
            DrawPinLabel(dc, motor.X + t.RelX, termBox.Top + 3.0, t.Name, col, dpiScale);
        }

        Point center = new(body.X + body.Width / 2.0, body.Y + 72.0);
        DrawMotorStatorAndRotor(dc, center, 39.0, motor.RotorAngle, motor.IsRunning, 1, false, "M 1~ 220V", theme, dpiScale);

        DrawSelectionOverlay(dc, motor, body, isSelected, isHovered);
    }

    private static void DrawMotor3Phase(
        DrawingContext dc,
        Motor3PhaseBaseComponent motor,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale)
    {
        bool is3Pin = motor is Motor3Phase3PinComponent;
        Rect shell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        IBrush bg = theme.IsDark ? CreateVerticalGradient("#1A2230", "#101622") : CreateVerticalGradient("#F1F5F9", "#DCE4EE");
        dc.DrawRoundedRectangle(bg, CreatePen(theme.IsDark ? "#475569" : "#64748B", 1.25), shell, 7, 7);

        // Hộp cực đấu dây nhôm đúc nổi ở đầu trên (và đầu dưới cho bản 6 đầu dây)
        Rect topBox = new(body.X + 10, body.Top + 2.5, body.Width - 20, 17.5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#475569", "#1E293B"), CreatePen("#94A3B8", 0.9), topBox, 3.5, 3.5);

        if (!is3Pin)
        {
            Rect botBox = new(body.X + 10, body.Bottom - 20.0, body.Width - 20, 17.5);
            dc.DrawRoundedRectangle(CreateVerticalGradient("#475569", "#1E293B"), CreatePen("#94A3B8", 0.9), botBox, 3.5, 3.5);
        }

        Point center = new(body.X + body.Width / 2.0, is3Pin ? body.Y + body.Height / 2.0 + 9.0 : body.Y + body.Height / 2.0);
        bool spinning = Math.Abs(motor.CurrentAngularVelocity) > 2.0 && !motor.IsPhaseLost;

        string idleTag = motor switch
        {
            Motor3Phase3PinComponent m3p => m3p.InternalConnection == Motor3PinConnection.Delta_220V ? "Δ 220V" : "Y 380V",
            Motor3Phase6PinComponent m6p => m6p.WindingType == Motor6PinWindingType.Dahlander2Speed ? "2-SPD" : "Y-Δ 6P",
            _ => "3P"
        };

        string specBadge = spinning
            ? $"{motor.ConnectionModeLabel} • {motor.OperatingCurrentAmps:0.#}A"
            : $"{idleTag} • {motor.RatedPowerKw:0.#}kW";

        DrawMotorStatorAndRotor(dc, center, is3Pin ? 41.0 : 42.0, motor.RotorAngle, spinning, motor.RotationDirection, motor.IsPhaseLost, specBadge, theme, dpiScale);

        foreach (var t in motor.Terminals)
        {
            double ty = t.Side == TerminalSide.Top ? body.Top + 5.0 : body.Bottom - 16.5;
            string col = t.Name switch
            {
                "U1" or "U2" => "#F87171",
                "V1" or "V2" => "#FACC15",
                "W1" or "W2" => "#60A5FA",
                "PE" => "#4ADE80",
                _ => "#CBD5E1"
            };
            DrawPinLabel(dc, motor.X + t.RelX, ty, t.Name, col, dpiScale);
        }

        DrawSelectionOverlay(dc, motor, body, isSelected, isHovered);
    }

    /// <summary>
    /// Vẽ vỏ nhôm đúc có các đường gân cánh tản nhiệt, chân đế gắn bệ máy &amp; cánh quạt/trục quay 60 FPS theo RotorAngle.
    /// </summary>
    private static void DrawMotorStatorAndRotor(
        DrawingContext dc,
        Point center,
        double radius,
        double rotorAngleDeg,
        bool isSpinning,
        int direction,
        bool isPhaseLost,
        string badgeText,
        CanvasThemeColors theme,
        double dpiScale)
    {
        // 1. Chân đế bệ máy nhôm đúc bên dưới
        dc.DrawRoundedRectangle(CreateVerticalGradient("#64748B", "#334155"), CreatePen("#1E293B", 0.9),
            new Rect(center.X - radius + 4, center.Y + radius - 6, 14, 10), 2, 2);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#64748B", "#334155"), CreatePen("#1E293B", 0.9),
            new Rect(center.X + radius - 18, center.Y + radius - 6, 14, 10), 2, 2);

        // 2. Các đường gân cánh tản nhiệt nhôm đúc hai bên vỏ Stator (7 gân đối xứng)
        for (int f = -3; f <= 3; f++)
        {
            double fy = center.Y + f * (radius * 0.24);
            double finSpan = radius + 8.5 - Math.Abs(f) * 1.4;
            dc.DrawLine(CreatePen("#475569", 3.2), new Point(center.X - finSpan, fy), new Point(center.X + finSpan, fy));
            dc.DrawLine(CreatePen("#CBD5E1", 1.0), new Point(center.X - finSpan + 1, fy - 0.8), new Point(center.X + finSpan - 1, fy - 0.8));
        }

        // 3. Thân vỏ Stator hình tròn nhôm đúc (có ánh xanh công nghiệp)
        dc.DrawEllipse(CreateSolid("#55000000"), null, new Point(center.X, center.Y + 2.5), radius + 1.5, radius + 1.5);
        IBrush statorShell = isPhaseLost
            ? CreateVerticalGradient("#7F1D1D", "#450A0A")
            : CreateVerticalGradient("#64748B", "#334155");
        IPen outerPen = isPhaseLost
            ? CreatePen("#EF4444", 2.4)
            : (isSpinning ? CreatePen("#22D3EE", 2.1) : CreatePen("#94A3B8", 1.6));
        dc.DrawEllipse(statorShell, outerPen, center, radius, radius);

        // Vòng buồng quạt gió sâu bên trong (lưới bảo vệ cánh quạt)
        double fanR = radius - 5.2;
        dc.DrawEllipse(CreateRadialGlow("#1E293B", "#090E17"), CreatePen("#475569", 1.0), center, fanR, fanR);

        // 4. Cụm cánh quạt / Rô-to quay mượt 60 FPS theo góc RotorAngle
        using (dc.PushRotate(rotorAngleDeg, center.X, center.Y))
        {
            IBrush bladeBrush = isSpinning
                ? CreateHorizontalGradient("#0284C7", "#38BDF8")
                : CreateHorizontalGradient("#475569", "#94A3B8");
            IPen bladePen = CreatePen(isSpinning ? "#E0F2FE" : "#CBD5E1", 0.85);

            for (int b = 0; b < 6; b++)
            {
                using (dc.PushRotate(b * 60.0, center.X, center.Y))
                {
                    Rect blade = new(center.X - 3.8, center.Y - fanR + 3.5, 7.6, fanR - 7.0);
                    dc.DrawRoundedRectangle(bladeBrush, bladePen, blade, 3.0, 3.0);
                }
            }
            // Chấm đánh dấu vàng trên cánh quạt giúp mắt dễ thấy rõ chiều quay thuận/ngược
            dc.DrawEllipse(CreateSolid("#FACC15"), CreatePen("#854D0E", 0.7), new Point(center.X, center.Y - fanR + 9.0), 3.2, 3.2);
        }

        // 5. Trục thép gia công chính tâm có rãnh then (Machined Steel Shaft + Keyway)
        dc.DrawEllipse(CreateVerticalGradient("#E2E8F0", "#64748B"), CreatePen("#1E293B", 1.3), center, 9.2, 9.2);
        dc.DrawEllipse(CreateVerticalGradient("#94A3B8", "#334155"), CreatePen("#CBD5E1", 0.7), center, 5.2, 5.2);
        dc.DrawRectangle(CreateSolid("#0F172A"), null, new Rect(center.X - 1.5, center.Y - 6.0, 3.0, 2.8));

        // 6. Nhãn trạng thái / Báo mất pha
        if (isPhaseLost)
        {
            string plText = LocalizationManager.Get("Str.Vis.PhaseLoss");
            var errTxt = FormatText(plText, 8.8, BoldTypeface, Brushes.White, dpiScale);
            Rect errBox = new(center.X - errTxt.Width / 2.0 - 7, center.Y - 11, errTxt.Width + 14, 22);
            dc.DrawRoundedRectangle(CreateSolid("#EEB91C1C"), CreatePen("#FCA5A5", 1.4), errBox, 4.5, 4.5);
            dc.DrawText(errTxt, new Point(center.X - errTxt.Width / 2.0, errBox.Y + 3.5));
        }
        else
        {
            string dirLabel = isSpinning ? (direction >= 0 ? $"CW {badgeText}" : $"CCW {badgeText}") : badgeText;
            string pillColor = isSpinning ? (direction >= 0 ? "#EE065F46" : "#EE9A3412") : "#EE0F172A";
            string textHex = isSpinning ? (direction >= 0 ? "#6EE7B7" : "#FDBA74") : "#E2E8F0";

            var dirFt = FormatText(dirLabel, 7.6, BoldTypeface, CreateSolid(textHex), dpiScale);
            Rect pill = new(center.X - dirFt.Width / 2.0 - 5, center.Y + radius - 14.5, dirFt.Width + 10, 15.0);
            dc.DrawRoundedRectangle(CreateSolid(pillColor), CreatePen(isSpinning ? textHex : "#475569", 0.8), pill, 3.5, 3.5);
            dc.DrawText(dirFt, new Point(pill.X + 5, pill.Y + 1.5));
        }
    }

    /// <summary>
    /// Bàn trượt động cơ tuyến tính &amp; 2 công tắc hành trình LS1 / LS2:
    /// - Động cơ 3 pha vỏ nhôm có gân tản nhiệt, khớp nối trục đàn hồi, khung ray nhôm công nghiệp,
    ///   trục vít me có ren xoắn động, bàn trượt kim loại 3D &amp; 2 công tắc hành trình con lăn LS1/LS2.
    /// </summary>
    private static void DrawMotorLinearTrack(
        DrawingContext dc,
        MotorLinearTrackComponent track,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale)
    {
        Rect shell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        IBrush bg = theme.IsDark ? CreateVerticalGradient("#1A2230", "#101622") : CreateVerticalGradient("#F1F5F9", "#DCE4EE");
        dc.DrawRoundedRectangle(bg, CreatePen(theme.IsDark ? "#475569" : "#64748B", 1.25), shell, 7, 7);

        // 1. Cụm Động cơ 3 pha bên trái kéo trục vít me
        Point motorCenter = new(body.X + 58, body.Y + body.Height / 2.0 - 1);
        bool spinning = Math.Abs(track.CurrentAngularVelocity) > 2.0 && !track.IsPhaseLost;
        string mBadge = spinning
            ? $"{track.ConnectionModeLabel} • {track.OperatingCurrentAmps:0.#}A"
            : $"{track.RatedPowerKw:0.#}kW • {track.CarriagePosition * 100.0:0}%";
        DrawMotorStatorAndRotor(dc, motorCenter, 35.0, track.RotorAngle, spinning, track.RotationDirection, track.IsPhaseLost, mBadge, theme, dpiScale);

        // 2. Khung ray nhôm công nghiệp định hình & trục vít me (x: 108..350)
        Rect trackFrame = new(body.X + 108, body.Y + 24, body.Width - 118, body.Height - 50);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#94A3B8", "#64748B"), CreatePen("#334155", 1.2), trackFrame, 5, 5);
        Rect trackRecess = new(trackFrame.Left + 5, trackFrame.Top + 5, trackFrame.Width - 10, trackFrame.Height - 10);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#111827", "#1E293B"), CreatePen("#334155", 0.9), trackRecess, 3.5, 3.5);

        double railY = trackRecess.Y + trackRecess.Height / 2.0 + 4.0;
        double railLeft = trackRecess.Left + 14;
        double railRight = trackRecess.Right - 14;

        // Khớp nối trục đàn hồi (Flexible Jaw Coupling) giữa động cơ và trục vít me
        Rect coupling = new(body.X + 95, railY - 6.5, 16, 13);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#E2E8F0", "#64748B"), CreatePen("#1E293B", 0.9), coupling, 2, 2);
        dc.DrawRectangle(CreateSolid("#EF4444"), null, new Rect(coupling.X + 6.5, coupling.Y + 0.8, 3.0, coupling.Height - 1.6));

        // Gối đỡ vòng bi hai đầu trục vít me
        dc.DrawRoundedRectangle(CreateVerticalGradient("#CBD5E1", "#64748B"), CreatePen("#334155", 0.8), new Rect(railLeft - 6, railY - 12, 8, 24), 2, 2);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#CBD5E1", "#64748B"), CreatePen("#334155", 0.8), new Rect(railRight - 2, railY - 12, 8, 24), 2, 2);

        // Hai thanh trượt dẫn hướng thép tôi bóng trên/dưới
        dc.DrawRectangle(CreateVerticalGradient("#F8FAFC", "#64748B"), CreatePen("#334155", 0.6), new Rect(railLeft, railY - 21, railRight - railLeft, 3.8));
        dc.DrawRectangle(CreateVerticalGradient("#F8FAFC", "#64748B"), CreatePen("#334155", 0.6), new Rect(railLeft, railY + 17.2, railRight - railLeft, 3.8));

        // Trục vít me thép có vân ren xoắn di chuyển mượt theo LeadscrewPhase
        dc.DrawRoundedRectangle(CreateVerticalGradient("#E2E8F0", "#64748B"), CreatePen("#334155", 0.85),
            new Rect(railLeft, railY - 4.8, railRight - railLeft, 9.6), 2, 2);
        IPen threadPen = CreatePen("#1E293B", 1.15);
        for (double tx = railLeft + (track.LeadscrewPhase % 8.0); tx < railRight - 2; tx += 8.0)
        {
            dc.DrawLine(threadPen, new Point(tx, railY - 4.2), new Point(tx + 3.2, railY + 4.2));
        }

        // 3. Hai công tắc hành trình mini LS1 (trái) & LS2 (phải)
        DrawMiniTrackLimitSwitch(dc, new Point(railLeft + 6, trackRecess.Top + 16), "LS1", track.IsLs1Actuated, isRightSide: false, dpiScale);
        DrawMiniTrackLimitSwitch(dc, new Point(railRight - 6, trackRecess.Top + 16), "LS2", track.IsLs2Actuated, isRightSide: true, dpiScale);

        // 4. Bàn trượt kim loại gia công 3D di chuyển mượt theo CarriagePosition (0.0 -> 1.0)
        double travelMinX = railLeft + 26;
        double travelMaxX = railRight - 26;
        double cx = travelMinX + Math.Clamp(track.CarriagePosition, 0.0, 1.0) * (travelMaxX - travelMinX);

        Rect carriage = new(cx - 21, railY - 23, 42, 46);
        dc.DrawRoundedRectangle(CreateSolid("#66000000"), null, new Rect(carriage.X + 1.5, carriage.Y + 2.0, carriage.Width, carriage.Height), 4.5, 4.5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#CBD5E1", "#64748B"), CreatePen("#1E293B", 1.1), carriage, 4.5, 4.5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#0284C7", "#0369A1"), CreatePen("#7DD3FC", 0.8), new Rect(carriage.X + 4, carriage.Y + 6, carriage.Width - 8, carriage.Height - 12), 3, 3);

        // 4 ốc lục giác trên 4 góc bàn trượt
        foreach (var bpt in new[]
        {
            new Point(carriage.Left + 4, carriage.Top + 4),
            new Point(carriage.Right - 4, carriage.Top + 4),
            new Point(carriage.Left + 4, carriage.Bottom - 4),
            new Point(carriage.Right - 4, carriage.Bottom - 4)
        })
            dc.DrawEllipse(CreateSolid("#334155"), null, bpt, 1.6, 1.6);

        // Vấu cam gạt hành trình màu vàng phía trên bàn trượt
        dc.DrawRoundedRectangle(CreateVerticalGradient("#FDE047", "#CA8A04"), CreatePen("#854D0E", 0.9), new Rect(cx - 14, carriage.Top - 6.5, 28, 7), 2, 2);

        var posFt = FormatText($"{track.CarriagePosition * 100.0:0}%", 8.4, MonoTypeface, Brushes.White, dpiScale, cacheable: false);
        dc.DrawText(posFt, new Point(cx - posFt.Width / 2.0, railY - posFt.Height / 2.0));

        // 5. Dải nhãn 12 chân đấu nối có nền tối tương phản tốt trên cả Dark & Light Mode
        Rect topPinStrip = new(body.X + 8, body.Top + 2.5, 148, 16.0);
        dc.DrawRoundedRectangle(CreateSolid("#1E293B"), CreatePen("#475569", 0.8), topPinStrip, 3.0, 3.0);
        Rect botPinStrip = new(body.X + 8, body.Bottom - 18.5, body.Width - 16, 16.0);
        dc.DrawRoundedRectangle(CreateSolid("#1E293B"), CreatePen("#475569", 0.8), botPinStrip, 3.0, 3.0);

        foreach (var t in track.Terminals)
        {
            double ty = t.Side == TerminalSide.Top ? topPinStrip.Top + 2.5 : botPinStrip.Top + 2.5;
            string hex = t.Name switch
            {
                "U1" => "#F87171",
                "V1" => "#FACC15",
                "W1" => "#60A5FA",
                "PE" => "#4ADE80",
                _ when t.Id.EndsWith("_1") || t.Id.EndsWith("_2") => "#FB923C",
                _ => "#4ADE80"
            };
            DrawPinLabel(dc, track.X + t.RelX, ty, t.Name, hex, dpiScale);
        }

        DrawSelectionOverlay(dc, track, body, isSelected, isHovered);
    }

    private static void DrawMiniTrackLimitSwitch(DrawingContext dc, Point pos, string label, bool actuated, bool isRightSide, double dpiScale)
    {
        Rect box = new(pos.X - 11, pos.Y - 10, 22, 17);
        dc.DrawRoundedRectangle(CreateVerticalGradient(actuated ? "#16A34A" : "#334155", actuated ? "#14532D" : "#1E293B"),
            CreatePen(actuated ? "#86EFAC" : "#F97316", 1.15), box, 3, 3);
        var ft = FormatText(label, 6.8, BoldTypeface, Brushes.White, dpiScale);
        dc.DrawText(ft, new Point(box.X + (box.Width - ft.Width) / 2.0, box.Y + (box.Height - ft.Height) / 2.0));

        Point pivot = new(pos.X, box.Bottom);
        double dx = isRightSide ? -10 : 10;
        double dy = actuated ? 4 : 11;
        dc.DrawLine(CreatePen("#E2E8F0", 1.9), pivot, new Point(pivot.X + dx, pivot.Y + dy));
        dc.DrawEllipse(CreateSolid(actuated ? "#4ADE80" : "#F97316"), CreatePen("#0F172A", 0.7), new Point(pivot.X + dx, pivot.Y + dy), 3.4, 3.4);
    }
}
