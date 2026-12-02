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
/// Phần vẽ vector sát thực tế cho nhóm Khí cụ đóng cắt &amp; Điều khiển:
/// - Cầu chì RT18 (DIN-rail nắp gài mở ống chì + LED đỏ báo đứt).
/// - Cầu dao đóng cắt 1P/3P &amp; Đảo chiều 1-0-2 (đế cách điện tối màu, lưỡi dao đồng sáng bóng, tay gạt đỏ 3D).
/// - Công tắc 1 chiều, 2 chiều, Công tắc xoay 3 vị trí 1-0-2.
/// - Nút nhấn LA38 (Xanh/Đỏ), Nút nhấn có đèn 6 chân, Nút dừng khẩn cấp E-Stop (thân nấm đỏ + mũi tên xoay nhả + nền vàng).
/// - Công tắc hành trình ME-8104 (thân nhôm đúc + cần gạt kim loại có con lăn xoay).
/// Giữ nguyên 100% Width/Height, tọa độ chân Terminal và toàn bộ ComponentHitZone.
/// </summary>
public static partial class ComponentRenderer
{
    private static void DrawFuse(
        DrawingContext dc,
        FuseComponent fuse,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale)
    {
        double cx = body.X + body.Width / 2.0;

        // 1. Vỏ nhựa công nghiệp màu trắng xám gắn thanh DIN chuẩn RT18-32X
        Rect shell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        IBrush shellFill = fuse.IsBurnedOut
            ? BurnedBodyBrush
            : CreateVerticalGradient("#F4F7FA", "#D3DCE6");
        dc.DrawRoundedRectangle(shellFill, CreatePen(theme.IsDark ? "#94A3B8" : "#475569", 1.25), shell, 6.5, 6.5);

        // Hốc bắt vít trên & dưới (căn đúng RelX = 30)
        const double bayH = 16.5;
        Rect topBay = new(shell.Left + 1.5, shell.Top + 1.2, shell.Width - 3.0, bayH);
        Rect botBay = new(shell.Left + 1.5, shell.Bottom - 1.2 - bayH, shell.Width - 3.0, bayH);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#BCC8D6", "#D6DFE9"), null, topBay, 5, 5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#D6DFE9", "#B4C0CF"), null, botBay, 5, 5);

        DrawMetallicScrewHead(dc, new Point(cx, topBay.Top + topBay.Height / 2.0), screwRadius: 4.0, wellRadius: 5.2, darkHousing: false);
        DrawMetallicScrewHead(dc, new Point(cx, botBay.Top + botBay.Height / 2.0), screwRadius: 4.0, wellRadius: 5.2, darkHousing: false);

        // 2. Nắp gài mở ống chì RT18 nổi khối 3D ở giữa
        Rect carrier = new(shell.Left + 5.5, topBay.Bottom + 2.5, shell.Width - 11.0, botBay.Top - topBay.Bottom - 5.0);
        dc.DrawRoundedRectangle(CreateSolid("#44000000"), null, new Rect(carrier.X + 1.0, carrier.Y + 1.5, carrier.Width, carrier.Height), 4, 4);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#FFFFFF", "#DCE4EE"), CreatePen("#64748B", 1.05), carrier, 4, 4);

        // Khe gài tay kéo mở nắp phía trên & mã RT18
        Rect pullNotch = new(carrier.Left + 6, carrier.Top + 3.0, carrier.Width - 12, 4.0);
        dc.DrawRoundedRectangle(CreateSolid("#94A3B8"), CreatePen("#475569", 0.6), pullNotch, 1.5, 1.5);

        var modelFt = FormatText("RT18", 6.6, BoldTypeface, CreateSolid("#334155"), dpiScale);
        dc.DrawText(modelFt, new Point(cx - modelFt.Width / 2.0, pullNotch.Bottom + 1.5));

        // 3. Cửa sổ quan sát ống chì bên trong + Đèn LED đỏ báo đứt cầu chì
        Rect tubeWin = new(carrier.Left + 8.5, pullNotch.Bottom + 11.5, carrier.Width - 17.0, 29.0);
        dc.DrawRoundedRectangle(CreateSolid("#0F172A"), CreatePen("#475569", 0.9), tubeWin, 3.0, 3.0);

        // Đầu chụp kim loại của ống chì 10x38
        dc.DrawRectangle(CreateHorizontalGradient("#94A3B8", "#E2E8F0"), null, new Rect(tubeWin.Left + 2.5, tubeWin.Top + 1.5, tubeWin.Width - 5.0, 5.5));
        dc.DrawRectangle(CreateHorizontalGradient("#94A3B8", "#E2E8F0"), null, new Rect(tubeWin.Left + 2.5, tubeWin.Bottom - 7.0, tubeWin.Width - 5.0, 5.5));

        Rect glassZone = new(tubeWin.Left + 3.5, tubeWin.Top + 7.0, tubeWin.Width - 7.0, tubeWin.Height - 14.0);
        dc.DrawRectangle(CreateSolid(fuse.IsBlown ? "#44EF4444" : "#33F8FAFC"), null, glassZone);
        if (!fuse.IsBlown)
        {
            dc.DrawLine(CreatePen("#FACC15", 1.8), new Point(cx, glassZone.Top), new Point(cx, glassZone.Bottom));
        }
        else
        {
            double midY = glassZone.Y + glassZone.Height / 2.0;
            dc.DrawEllipse(CreateRadialGlow("#CCEF4444", "#00EF4444"), null, new Point(cx, midY), 7, 7);
            dc.DrawLine(CreatePen("#94A3B8", 1.5), new Point(cx, glassZone.Top), new Point(cx - 2.5, midY - 2.8));
            dc.DrawLine(CreatePen("#94A3B8", 1.5), new Point(cx + 2.5, midY + 2.8), new Point(cx, glassZone.Bottom));
        }

        // Đèn LED đỏ báo đứt cầu chì & nhãn dòng định mức dưới nắp gài
        Point blownLed = new(carrier.Left + 8.5, carrier.Bottom - 8.5);
        if (fuse.IsBlown)
        {
            dc.DrawEllipse(CreateRadialGlow("#DDEEF4444".Replace("EEF", "EF"), "#00EF4444"), null, blownLed, 9.5, 9.5);
            dc.DrawEllipse(CreateSolid("#EF4444"), CreatePen("#FEE2E2", 0.9), blownLed, 3.6, 3.6);
        }
        else
        {
            dc.DrawEllipse(CreateSolid("#334155"), CreatePen("#64748B", 0.7), blownLed, 3.0, 3.0);
        }

        string badgeStr = fuse.IsBlown ? "BLOWN" : $"{fuse.RatedAmps}A";
        var ampFt = FormatText(badgeStr, fuse.IsBlown ? 6.2 : 7.8, BoldTypeface, CreateSolid(fuse.IsBlown ? "#DC2626" : "#0F172A"), dpiScale);
        dc.DrawText(ampFt, new Point(carrier.Right - ampFt.Width - 4.0, carrier.Bottom - ampFt.Height - 3.5));

        DrawSelectionOverlay(dc, fuse, body, isSelected, isHovered);
    }

    private static void DrawKnifeSwitch(
        DrawingContext dc,
        KnifeSwitchComponent knife,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        // Đế sứ / nhựa trắng ngà đặc trưng của cầu dao nắp vòm công nghiệp & dân dụng (60A - 600V)
        Rect baseShell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        IBrush baseFill = knife.IsBurnedOut
            ? BurnedBodyBrush
            : CreateVerticalGradient("#FAF8F2", "#DFD9CC");
        dc.DrawRoundedRectangle(CreateSolid("#33000000"), null, new Rect(baseShell.X + 1.2, baseShell.Y + 1.8, baseShell.Width, baseShell.Height), 6.5, 6.5);
        dc.DrawRoundedRectangle(baseFill, CreatePen(theme.IsDark ? "#94A3B8" : "#64748B", 1.25), baseShell, 6.5, 6.5);

        if (knife.SwitchKind == KnifeSwitchKind.Changeover3P_1_0_2)
        {
            DrawKnifeSwitchChangeover(dc, knife, body, baseShell, dpiScale, isSelected, isHovered, hitZones);
            return;
        }

        // Cầu dao đóng cắt 1P (đúng 2 cực / 2 khe lưỡi dao) hoặc 3P (3 cực / 3 khe lưỡi dao)
        int poleCount = knife.TopInputs.Count; // 2 cho SinglePhase2Pole, 3 cho ThreePhase3Pole
        bool closed = knife.Position == 1;

        // Dải cầu đấu ốc vít trên & dưới (lộ chân đấu đồng + đầu ốc kim loại đúng tọa độ Terminal)
        Rect topStrip = new(baseShell.Left + 3, baseShell.Top + 2.5, baseShell.Width - 6, 18);
        Rect botStrip = new(baseShell.Left + 3, baseShell.Bottom - 20.5, baseShell.Width - 6, 18);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#E7E2D6", "#D6CFC0"), CreatePen("#B8B0A0", 0.7), topStrip, 4, 4);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#D6CFC0", "#E7E2D6"), CreatePen("#B8B0A0", 0.7), botStrip, 4, 4);

        for (int i = 0; i < poleCount; i++)
        {
            double x = knife.X + knife.TopInputs[i].RelX;
            dc.DrawRectangle(CreateHorizontalGradient("#B45309", "#F59E0B"), null, new Rect(x - 3.6, baseShell.Top + 1.5, 7.2, 18.5));
            dc.DrawRectangle(CreateHorizontalGradient("#B45309", "#F59E0B"), null, new Rect(x - 3.6, baseShell.Bottom - 20.0, 7.2, 18.5));
            DrawMetallicScrewHead(dc, new Point(x, baseShell.Top + 11.0), screwRadius: 3.4, wellRadius: 4.5, darkHousing: false);
            DrawMetallicScrewHead(dc, new Point(x, baseShell.Bottom - 11.0), screwRadius: 3.4, wellRadius: 4.5, darkHousing: false);
        }

        // Nắp vòm nhựa/sứ trắng ngà nổi khối 3D che giữa thân cầu dao
        Rect dome = new(baseShell.Left + 4.5, topStrip.Bottom + 2.5, baseShell.Width - 9.0, botStrip.Top - topStrip.Bottom - 5.0);
        dc.DrawRoundedRectangle(CreateSolid("#2A000000"), null, new Rect(dome.X + 1.0, dome.Y + 1.8, dome.Width, dome.Height), 7.5, 7.5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#FFFFFF", "#E6E0D3"), CreatePen("#9E9689", 1.1), dome, 7.5, 7.5);
        // Đường highlight vòm sáng mềm dọc 2 cạnh
        dc.DrawRoundedRectangle(null, CreatePen("#AAFFFFFF", 1.1), new Rect(dome.X + 1.5, dome.Y + 1.5, dome.Width - 3.0, dome.Height - 3.0), 6.5, 6.5);

        // Nhãn trạng thái gọn trên mép đỉnh nắp vòm (không đè ốc vít)
        string stateTxt = closed ? "ON" : "OFF";
        Rect statePill = new(body.X + body.Width / 2.0 - 15, dome.Top + 3.0, 30, 11.5);
        dc.DrawRoundedRectangle(CreateSolid(closed ? "#DCFCE7" : "#F1F5F9"), CreatePen(closed ? "#16A34A" : "#94A3B8", 0.8), statePill, 3.5, 3.5);
        var stFt = FormatText(stateTxt, 7.2, BoldTypeface, CreateSolid(closed ? "#15803D" : "#475569"), dpiScale);
        dc.DrawText(stFt, new Point(statePill.X + (statePill.Width - stFt.Width) / 2.0, statePill.Y + (statePill.Height - stFt.Height) / 2.0 - 0.3));

        // Vẽ đúng 2 khe (1P) hoặc 3 khe (3P) để lộ lưỡi dao đồng vàng bên trong nắp vòm
        double slotTop = dome.Top + 17.5;
        double slotBot = dome.Bottom - 6.0;
        double slotH = slotBot - slotTop;
        for (int i = 0; i < poleCount; i++)
        {
            double x = knife.X + knife.TopInputs[i].RelX;
            Rect slot = new(x - 5.5, slotTop, 11.0, slotH);
            dc.DrawRoundedRectangle(CreateVerticalGradient("#1C1917", "#292524"), CreatePen("#78716C", 0.9), slot, 2.8, 2.8);

            // Ngàm kẹp đồng trên & chốt bản lề đồng dưới trong khe
            dc.DrawRectangle(CreateHorizontalGradient("#B45309", "#FBBF24"), null, new Rect(x - 4.0, slotTop + 1.5, 8.0, 6.5));
            dc.DrawEllipse(CreateVerticalGradient("#FDE68A", "#B45309"), CreatePen("#78350F", 0.7), new Point(x, slotBot - 5.5), 3.3, 3.3);

            // Lưỡi dao đồng vàng dịch chuyển lên (ON - ngập ngàm trên) hoặc rút xuống dưới (OFF - tách hở rõ)
            double bladeTop = closed ? slotTop + 3.5 : slotTop + 26.0;
            double bladeH = Math.Max(14.0, slotBot - 5.5 - bladeTop);
            Rect blade = new(x - 2.6, bladeTop, 5.2, bladeH);
            dc.DrawRoundedRectangle(CreateHorizontalGradient("#B45309", "#F59E0B"), CreatePen("#78350F", 0.65), blade, 1.2, 1.2);
            dc.DrawLine(CreatePen("#FEF3C7", 1.15), new Point(x - 0.6, blade.Top + 1.5), new Point(x - 0.6, blade.Bottom - 1.5));
        }

        // Tay gạt nhựa trắng ngà có gờ cầm nổi 3D (in rõ 60A - 600V)
        double handleY = closed ? dome.Top + 20.0 : dome.Bottom - 30.0;
        DrawIvoryKnifeHandle(dc, new Rect(dome.Left + 3.5, handleY, dome.Width - 7.0, 22.0), "60A - 600V", dpiScale);

        DrawSelectionOverlay(dc, knife, body, isSelected, isHovered);
        hitZones.Add(new ComponentHitZone(knife, new Rect(body.X + 4, body.Y + 18, body.Width - 8, body.Height - 36), "KNIFE_TOGGLE", AllowedInDesignMode: false));
    }

    private static void DrawKnifeSwitchChangeover(
        DrawingContext dc,
        KnifeSwitchComponent knife,
        Rect body,
        Rect baseShell,
        double dpiScale,
        bool isSelected,
        bool isHovered,
        List<ComponentHitZone> hitZones)
    {
        // Khu vực cầu đấu 3 pha trên (1A,1B,1C) & dưới (2A,2B,2C) ở phần thân chính bên trái
        double mainLeft = baseShell.Left + 3.5;
        double mainWidth = 117.0; // bao trọn RelX = 20, 60, 100

        Rect topStrip = new(mainLeft, baseShell.Top + 2.5, mainWidth, 16.5);
        Rect botStrip = new(mainLeft, baseShell.Bottom - 19.0, mainWidth, 16.5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#E7E2D6", "#D6CFC0"), CreatePen("#B8B0A0", 0.7), topStrip, 3.5, 3.5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#D6CFC0", "#E7E2D6"), CreatePen("#B8B0A0", 0.7), botStrip, 3.5, 3.5);

        for (int i = 0; i < 3; i++)
        {
            double x = knife.X + knife.TopInputs[i].RelX;
            dc.DrawRectangle(CreateHorizontalGradient("#B45309", "#F59E0B"), null, new Rect(x - 3.3, baseShell.Top + 1.5, 6.6, 17.0));
            dc.DrawRectangle(CreateHorizontalGradient("#B45309", "#F59E0B"), null, new Rect(x - 3.3, baseShell.Bottom - 18.5, 6.6, 17.0));
            DrawMetallicScrewHead(dc, new Point(x, baseShell.Top + 10.2), screwRadius: 3.1, wellRadius: 4.1, darkHousing: false);
            DrawMetallicScrewHead(dc, new Point(x, baseShell.Bottom - 10.2), screwRadius: 3.1, wellRadius: 4.1, darkHousing: false);
        }

        // Khối cầu đấu chân chung A / B / C gọn gàng dọc cạnh phải (KHÔNG vẽ đường chéo rối mắt)
        Rect sideRail = new(mainLeft + mainWidth + 3.0, baseShell.Top + 8.0, baseShell.Right - (mainLeft + mainWidth + 6.0), baseShell.Height - 16.0);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#EAE5D9", "#D8D1C2"), CreatePen("#A8A29E", 0.85), sideRail, 4, 4);
        string[] commonNames = ["A", "B", "C"];
        for (int i = 0; i < 3; i++)
        {
            double ry = knife.Y + knife.CommonOutputs[i].RelY;
            dc.DrawRectangle(CreateVerticalGradient("#F59E0B", "#B45309"), null, new Rect(sideRail.Right - 9.0, ry - 3.5, 11.0, 7.0));
            DrawMetallicScrewHead(dc, new Point(sideRail.Right - 7.5, ry), screwRadius: 3.0, wellRadius: 4.0, darkHousing: false);
            var cFt = FormatText(commonNames[i], 7.4, BoldTypeface, CreateSolid("#334155"), dpiScale);
            dc.DrawText(cFt, new Point(sideRail.Left + 3.0, ry - cFt.Height / 2.0));
        }

        // Nắp vòm trắng ngà chính giữa (3 khe lộ lưỡi dao đồng vàng đảo chiều 1 - 0 - 2)
        Rect dome = new(mainLeft + 1.0, topStrip.Bottom + 2.0, mainWidth - 2.0, botStrip.Top - topStrip.Bottom - 4.0);
        dc.DrawRoundedRectangle(CreateSolid("#28000000"), null, new Rect(dome.X + 1.0, dome.Y + 1.6, dome.Width, dome.Height), 7, 7);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#FFFFFF", "#E6E0D3"), CreatePen("#9E9689", 1.1), dome, 7, 7);
        dc.DrawRoundedRectangle(null, CreatePen("#AAFFFFFF", 1.0), new Rect(dome.X + 1.5, dome.Y + 1.5, dome.Width - 3.0, dome.Height - 3.0), 6, 6);

        // Vẽ 3 khe dọc & 3 lưỡi dao đồng bên trong
        double slotTop = dome.Top + 13.0;
        double slotBot = dome.Bottom - 13.0;
        double midY = (slotTop + slotBot) / 2.0;

        for (int i = 0; i < 3; i++)
        {
            double x = knife.X + knife.TopInputs[i].RelX;
            Rect slot = new(x - 5.2, slotTop, 10.4, slotBot - slotTop);
            dc.DrawRoundedRectangle(CreateVerticalGradient("#1C1917", "#292524"), CreatePen("#78716C", 0.85), slot, 2.5, 2.5);

            // Ngàm kẹp đồng trên (nhánh 1), trục giữa, ngàm kẹp đồng dưới (nhánh 2)
            dc.DrawRectangle(CreateHorizontalGradient("#B45309", "#FBBF24"), null, new Rect(x - 3.8, slotTop + 1.2, 7.6, 5.5));
            dc.DrawRectangle(CreateHorizontalGradient("#B45309", "#FBBF24"), null, new Rect(x - 3.8, slotBot - 6.7, 7.6, 5.5));
            dc.DrawEllipse(CreateVerticalGradient("#FDE68A", "#B45309"), CreatePen("#78350F", 0.7), new Point(x, midY), 3.0, 3.0);

            // Lưỡi dao đồng sáng theo 3 nấc: 1 (gạt lên ăn khớp trên), 0 (đứng giữa ngắt cả 2), 2 (gạt xuống ăn khớp dưới)
            Rect blade = knife.Position switch
            {
                1 => new Rect(x - 2.4, slotTop + 2.5, 4.8, midY - slotTop - 2.5),
                2 => new Rect(x - 2.4, midY, 4.8, slotBot - midY - 2.5),
                _ => new Rect(x - 2.2, midY - 7.5, 4.4, 15.0)
            };
            dc.DrawRoundedRectangle(CreateHorizontalGradient("#B45309", "#F59E0B"), CreatePen("#78350F", 0.6), blade, 1.0, 1.0);
            dc.DrawLine(CreatePen("#FEF3C7", 1.0), new Point(x - 0.5, blade.Top + 1.2), new Point(x - 0.5, blade.Bottom - 1.2));
        }

        // Chỉ thị 3 nấc rõ ràng: "1" ở mép trên, "0 - NGẮT" ở giữa khi Position==0, "2" ở mép dưới
        var ft1 = FormatText("1", 7.4, BoldTypeface, CreateSolid(knife.Position == 1 ? "#15803D" : "#78716C"), dpiScale);
        dc.DrawText(ft1, new Point(dome.X + (dome.Width - ft1.Width) / 2.0, dome.Top + 1.5));

        var ft2 = FormatText("2", 7.4, BoldTypeface, CreateSolid(knife.Position == 2 ? "#0369A1" : "#78716C"), dpiScale);
        dc.DrawText(ft2, new Point(dome.X + (dome.Width - ft2.Width) / 2.0, dome.Bottom - ft2.Height - 1.2));

        // Tay gạt nắp vòm màu trắng dịch chuyển rõ 3 nấc: Lên (1) / Giữa (0 - NGẮT) / Xuống (2)
        double handleH = 21.0;
        double handleY = knife.Position switch
        {
            1 => dome.Top + 14.0,
            2 => dome.Bottom - 14.0 - handleH,
            _ => midY - handleH / 2.0
        };
        string handleCaption = knife.Position switch
        {
            1 => "1 • 60A-600V",
            2 => "2 • 60A-600V",
            _ => "0 • NGẮT"
        };
        DrawIvoryKnifeHandle(dc, new Rect(dome.Left + 3.0, handleY, dome.Width - 6.0, handleH), handleCaption, dpiScale, isNeutralOff: knife.Position == 0);

        DrawSelectionOverlay(dc, knife, body, isSelected, isHovered);

        hitZones.Add(new ComponentHitZone(knife, new Rect(body.X + 4, body.Top + 14, mainWidth + 4, 38), "KNIFE_POS_1", AllowedInDesignMode: false));
        hitZones.Add(new ComponentHitZone(knife, new Rect(body.X + 4, body.Y + body.Height / 2.0 - 16, mainWidth + 4, 32), "KNIFE_POS_0", AllowedInDesignMode: false));
        hitZones.Add(new ComponentHitZone(knife, new Rect(body.X + 4, body.Bottom - 52, mainWidth + 4, 38), "KNIFE_POS_2", AllowedInDesignMode: false));
    }

    private static void DrawIvoryKnifeHandle(DrawingContext dc, Rect rect, string label, double dpiScale, bool isNeutralOff = false)
    {
        // Bóng đổ nổi khối của tay gạt nhựa trắng trên nắp vòm
        dc.DrawRoundedRectangle(CreateSolid("#55000000"), null, new Rect(rect.X, rect.Y + 2.6, rect.Width, rect.Height), 5.0, 5.0);
        // Thân tay gạt nhựa trắng ngà 3D có gờ cầm
        dc.DrawRoundedRectangle(
            CreateVerticalGradient("#FFFFFF", "#D8D2C5"),
            CreatePen(isNeutralOff ? "#D97706" : "#78716C", isNeutralOff ? 1.15 : 0.95),
            rect, 5.0, 5.0);
        // Gờ cầm nổi dọc cạnh trên & dưới tay gạt
        dc.DrawLine(CreatePen("#FFFFFF", 1.2), new Point(rect.Left + 5, rect.Top + 2.2), new Point(rect.Right - 5, rect.Top + 2.2));
        dc.DrawLine(CreatePen("#B5AEA0", 1.1), new Point(rect.Left + 5, rect.Bottom - 2.6), new Point(rect.Right - 5, rect.Bottom - 2.6));

        var ft = FormatText(label, 7.2, BoldTypeface, CreateSolid(isNeutralOff ? "#B45309" : "#334155"), dpiScale);
        dc.DrawText(ft, new Point(rect.X + (rect.Width - ft.Width) / 2.0, rect.Y + (rect.Height - ft.Height) / 2.0 - 0.3));
    }

    private static void DrawSwitch(
        DrawingContext dc,
        SwitchComponent sw,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        Rect shell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);

        if (sw.SwitchKind is SwitchKind.OneWay_1_2 or SwitchKind.TwoWay_Staircase or SwitchKind.Intermediate_4Way)
        {
            DrawResidentialRockerSwitch(dc, sw, body, shell, theme, isSelected, isHovered, dpiScale, hitZones);
            return;
        }

        // Công tắc xoay 3 vị trí công nghiệp (1-0-2 / Man-Off-Auto) — mặt đen nhám + viền chrome + tay vặn 3D đổ bóng
        dc.DrawRoundedRectangle(CreateVerticalGradient("#29313E", "#121720"), CreatePen(theme.IsDark ? "#526075" : "#334155", 1.3), shell, 7, 7);

        Point center = new(body.X + body.Width / 2.0, body.Y + body.Height / 2.0 + 5);

        var ft1 = FormatText("1(MAN)", 7.8, BoldTypeface, CreateSolid(sw.Position == 1 ? "#4ADE80" : "#94A3B8"), dpiScale);
        var ft0 = FormatText("0", 8.6, BoldTypeface, CreateSolid(sw.Position == 0 ? "#FBBF24" : "#94A3B8"), dpiScale);
        var ft2 = FormatText("2(AUTO)", 7.8, BoldTypeface, CreateSolid(sw.Position == 2 ? "#38BDF8" : "#94A3B8"), dpiScale);

        dc.DrawText(ft1, new Point(body.X + 6, body.Y + 8));
        dc.DrawText(ft0, new Point(center.X - ft0.Width / 2.0, body.Y + 4));
        dc.DrawText(ft2, new Point(body.Right - ft2.Width - 6, body.Y + 8));

        // Viền bezel kim loại tròn nổi 3D
        dc.DrawEllipse(CreateVerticalGradient("#CBD5E1", "#475569"), CreatePen("#1E293B", 1.2), center, 24.5, 24.5);
        dc.DrawEllipse(CreateVerticalGradient("#1E293B", "#090D14"), CreatePen("#64748B", 0.9), center, 20.5, 20.5);

        double angle = sw.Position switch { 1 => -42.0, 2 => +42.0, _ => 0.0 };
        using (dc.PushRotate(angle, center.X, center.Y))
        {
            // Bóng đổ tay vặn
            dc.DrawRoundedRectangle(CreateSolid("#88000000"), null, new Rect(center.X - 4.0, center.Y - 17.5, 10.5, 38), 3.5, 3.5);
            // Tay vặn nhựa công nghiệp 3D
            Rect selectorBar = new(center.X - 5.0, center.Y - 19.5, 10.0, 39.0);
            dc.DrawRoundedRectangle(CreateHorizontalGradient("#475569", "#1E293B"), CreatePen("#94A3B8", 1.0), selectorBar, 3.5, 3.5);
            // Vạch chỉ thị màu sáng ở mũi tay vặn
            string noseHex = sw.Position switch { 1 => "#4ADE80", 2 => "#38BDF8", _ => "#FBBF24" };
            dc.DrawRoundedRectangle(CreateSolid(noseHex), null, new Rect(center.X - 2.0, center.Y - 17.5, 4.0, 14.0), 1.5, 1.5);
        }

        DrawSelectionOverlay(dc, sw, body, isSelected, isHovered);

        hitZones.Add(new ComponentHitZone(sw, new Rect(body.X + 4, body.Y + 8, 36, body.Height - 16), "SW_ROT_1", AllowedInDesignMode: false));
        hitZones.Add(new ComponentHitZone(sw, new Rect(center.X - 16, body.Y + 8, 32, body.Height - 16), "SW_ROT_0", AllowedInDesignMode: false));
        hitZones.Add(new ComponentHitZone(sw, new Rect(body.Right - 40, body.Y + 8, 36, body.Height - 16), "SW_ROT_2", AllowedInDesignMode: false));
    }

    private static void DrawResidentialRockerSwitch(
        DrawingContext dc,
        SwitchComponent sw,
        Rect body,
        Rect shell,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        // 1. Mặt nạ nhựa trắng hạt công tắc dân dụng (Panasonic / Sino style) có đổ bóng viền tinh tế
        dc.DrawRoundedRectangle(CreateSolid("#28000000"), null, new Rect(shell.X + 1.0, shell.Y + 1.6, shell.Width, shell.Height), 7.5, 7.5);
        dc.DrawRoundedRectangle(
            CreateVerticalGradient("#FFFFFF", "#E4E9F0"),
            CreatePen(theme.IsDark ? "#94A3B8" : "#64748B", 1.2),
            shell, 7.5, 7.5);

        // Khung hốc lọt lòng giữ phím bập bênh ở trung tâm (chừa dải nhãn chân gọn ở mép trên/dưới, tránh chấm Terminal)
        double topMargin = sw.SwitchKind == SwitchKind.OneWay_1_2 ? 12.0 : 17.5;
        double botMargin = 17.0;
        double sideMargin = sw.SwitchKind == SwitchKind.OneWay_1_2 ? 11.0 : 15.0;
        Rect cavity = new(shell.Left + sideMargin, shell.Top + topMargin, shell.Width - sideMargin * 2.0, shell.Height - topMargin - botMargin);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#94A3B8", "#CBD5E1"), CreatePen("#64748B", 0.85), cavity, 5.0, 5.0);

        // Xác định hướng nghiêng bập bênh:
        // - tiltedDown == true: cạnh trên ấn lõm vào, cạnh dưới nhô ra có bóng đổ mạnh phía dưới
        // - tiltedDown == false: cạnh trên nhô ra có bóng đổ phía trên, cạnh dưới ấn lõm vào
        bool tiltedDown = sw.SwitchKind switch
        {
            SwitchKind.OneWay_1_2 => sw.Position == 1,        // ON = bấm xuống dưới
            SwitchKind.TwoWay_Staircase => sw.Position == 2,  // L2 = nghiêng xuống L2, L1 = nghiêng lên L1
            SwitchKind.Intermediate_4Way => sw.Position == 1, // Chéo (1-4/2-3) = nghiêng xuống, Song song (1-3/2-4) = nghiêng lên
            _ => false
        };

        // 2. Phím nhấn bập bênh (Rocker Paddle) 3D màu trắng đổ bóng nghiêng lên / xuống rõ rệt
        Rect rocker = new(cavity.X + 2.2, cavity.Y + 2.2, cavity.Width - 4.4, cavity.Height - 4.4);
        double midY = rocker.Y + rocker.Height / 2.0;

        if (tiltedDown)
        {
            // Bóng đổ dày dưới cạnh dưới (cạnh dưới nhô cao)
            dc.DrawRoundedRectangle(CreateSolid("#660F172A"), null, new Rect(rocker.X + 0.5, rocker.Y + 3.2, rocker.Width - 1.0, rocker.Height - 0.5), 4.0, 4.0);
            // Bề mặt phím nghiêng: trên tối nhẹ (lõm vào), dưới trắng sáng (nhô ra)
            dc.DrawRoundedRectangle(CreateVerticalGradient("#CBD5E1", "#FFFFFF"), CreatePen("#94A3B8", 0.9), rocker, 4.0, 4.0);
            // Dải bóng lõm sát mép trên
            dc.DrawRoundedRectangle(CreateVerticalGradient("#440F172A", "#000F172A"), null, new Rect(rocker.X + 0.6, rocker.Y + 0.6, rocker.Width - 1.2, 10.0), 3.2, 3.2);
            // Đường vát sáng dọc mép dưới nổi bật
            dc.DrawLine(CreatePen("#FFFFFF", 1.8), new Point(rocker.Left + 4, rocker.Bottom - 2.0), new Point(rocker.Right - 4, rocker.Bottom - 2.0));
        }
        else
        {
            // Bóng đổ phía trên cạnh trên (cạnh trên nhô cao)
            dc.DrawRoundedRectangle(CreateSolid("#550F172A"), null, new Rect(rocker.X + 0.5, rocker.Y - 1.6, rocker.Width - 1.0, rocker.Height), 4.0, 4.0);
            // Bề mặt phím nghiêng: trên trắng sáng (nhô ra), dưới xám dịu (lõm vào)
            dc.DrawRoundedRectangle(CreateVerticalGradient("#FFFFFF", "#CBD5E1"), CreatePen("#94A3B8", 0.9), rocker, 4.0, 4.0);
            // Dải bóng lõm sát mép dưới
            dc.DrawRoundedRectangle(CreateVerticalGradient("#000F172A", "#440F172A"), null, new Rect(rocker.X + 0.6, rocker.Bottom - 10.6, rocker.Width - 1.2, 10.0), 3.2, 3.2);
            // Đường vát sáng dọc mép trên nổi bật
            dc.DrawLine(CreatePen("#FFFFFF", 1.8), new Point(rocker.Left + 4, rocker.Top + 2.0), new Point(rocker.Right - 4, rocker.Top + 2.0));
        }

        // Rãnh bản lề bập bênh tinh tế chạy ngang giữa phím
        dc.DrawLine(CreatePen("#3364748B", 0.8), new Point(rocker.Left + 4, midY), new Point(rocker.Right - 4, midY));

        // 3. Chi tiết ký hiệu in nổi gọn gàng trên phím & nhãn chân đấu nối
        double cx = body.X + body.Width / 2.0;

        if (sw.SwitchKind == SwitchKind.OneWay_1_2)
        {
            bool on = sw.Position == 1;
            // Khe vạch huỳnh quang / chỉ thị nhỏ kiểu công tắc Panasonic
            Rect bar = new(cx - 10.0, on ? rocker.Bottom - 7.5 : rocker.Top + 4.3, 20.0, 3.0);
            dc.DrawRoundedRectangle(CreateSolid(on ? "#0EA5E9" : "#94A3B8"), null, bar, 1.5, 1.5);

            var topSym = FormatText("O", 7.8, BoldTypeface, CreateSolid(on ? "#94A3B8" : "#334155"), dpiScale);
            var botSym = FormatText("I", 8.2, BoldTypeface, CreateSolid(on ? "#0284C7" : "#94A3B8"), dpiScale);
            dc.DrawText(topSym, new Point(cx - topSym.Width / 2.0, rocker.Top + 13.5));
            dc.DrawText(botSym, new Point(cx - botSym.Width / 2.0, rocker.Bottom - 23.0));

            // Nhãn chân 1 / 2 gọn sát 2 lỗ đấu phía dưới
            DrawCompactTerminalTag(dc, sw.X + sw.ComOrInTerminal!.RelX, shell.Bottom - 14.5, "1", "#334155", dpiScale);
            DrawCompactTerminalTag(dc, sw.X + sw.Out1Terminal!.RelX, shell.Bottom - 14.5, "2", "#334155", dpiScale);
        }
        else if (sw.SwitchKind == SwitchKind.TwoWay_Staircase)
        {
            bool to2 = sw.Position == 2;
            // Thanh chỉ thị nhánh đang đóng trên phím bập bênh
            Rect bar = new(cx - 12.0, to2 ? rocker.Bottom - 7.0 : rocker.Top + 4.0, 24.0, 3.0);
            dc.DrawRoundedRectangle(CreateSolid(to2 ? "#0284C7" : "#0D9488"), null, bar, 1.5, 1.5);

            var l1Ft = FormatText("L1", 7.8, BoldTypeface, CreateSolid(to2 ? "#94A3B8" : "#0F766E"), dpiScale);
            var l2Ft = FormatText("L2", 7.8, BoldTypeface, CreateSolid(to2 ? "#0369A1" : "#94A3B8"), dpiScale);
            dc.DrawText(l1Ft, new Point(cx - l1Ft.Width / 2.0, rocker.Top + 11.5));
            dc.DrawText(l2Ft, new Point(cx - l2Ft.Width / 2.0, rocker.Bottom - 21.5));

            // Nhãn chân COM (trên) & L1 / L2 (dưới) tách hoàn toàn khỏi chấm Terminal
            DrawCompactTerminalTag(dc, sw.X + sw.ComOrInTerminal!.RelX, shell.Top + 4.5, "COM", "#334155", dpiScale);
            DrawCompactTerminalTag(dc, sw.X + sw.Out1Terminal!.RelX, shell.Bottom - 14.5, "L1", to2 ? "#64748B" : "#0F766E", dpiScale);
            DrawCompactTerminalTag(dc, sw.X + sw.Out2Terminal!.RelX, shell.Bottom - 14.5, "L2", to2 ? "#0369A1" : "#64748B", dpiScale);
        }
        else
        {
            // Công tắc trung gian 4 chân (SWITCH_4WAY): bình thường song song (1-3 & 2-4), đảo chéo (1-4 & 2-3)
            bool crossed = sw.Position == 1;
            Rect bar = new(cx - 12.0, crossed ? rocker.Bottom - 7.0 : rocker.Top + 4.0, 24.0, 3.0);
            dc.DrawRoundedRectangle(CreateSolid(crossed ? "#0284C7" : "#0D9488"), null, bar, 1.5, 1.5);

            // Biểu tượng in chìm nhỏ gọn trên phím: 2 nét song song (||) hoặc chéo (X)
            double ix1 = cx - 9.0, ix2 = cx + 9.0;
            double iy1 = midY - 7.5, iy2 = midY + 7.5;
            IPen iconPen = CreatePen(crossed ? "#0369A1" : "#0F766E", 2.0);
            if (crossed)
            {
                dc.DrawLine(iconPen, new Point(ix1, iy1), new Point(ix2, iy2));
                dc.DrawLine(iconPen, new Point(ix2, iy1), new Point(ix1, iy2));
            }
            else
            {
                dc.DrawLine(iconPen, new Point(ix1, iy1), new Point(ix1, iy2));
                dc.DrawLine(iconPen, new Point(ix2, iy1), new Point(ix2, iy2));
            }
            dc.DrawEllipse(CreateSolid(crossed ? "#0369A1" : "#0F766E"), null, new Point(ix1, iy1), 2.1, 2.1);
            dc.DrawEllipse(CreateSolid(crossed ? "#0369A1" : "#0F766E"), null, new Point(ix2, iy1), 2.1, 2.1);
            dc.DrawEllipse(CreateSolid(crossed ? "#0369A1" : "#0F766E"), null, new Point(ix1, iy2), 2.1, 2.1);
            dc.DrawEllipse(CreateSolid(crossed ? "#0369A1" : "#0F766E"), null, new Point(ix2, iy2), 2.1, 2.1);

            // Nhãn 4 chân rõ ràng: 1, 2 ở mép trên và 3, 4 ở mép dưới (tách hoàn toàn khỏi chấm Terminal)
            DrawCompactTerminalTag(dc, sw.X + sw.ComOrInTerminal!.RelX, shell.Top + 4.5, "1", "#334155", dpiScale);
            DrawCompactTerminalTag(dc, sw.X + sw.Out1Terminal!.RelX, shell.Top + 4.5, "2", "#334155", dpiScale);
            DrawCompactTerminalTag(dc, sw.X + sw.Out2Terminal!.RelX, shell.Bottom - 14.5, "3", "#334155", dpiScale);
            DrawCompactTerminalTag(dc, sw.X + sw.Out3Terminal!.RelX, shell.Bottom - 14.5, "4", "#334155", dpiScale);
        }

        DrawSelectionOverlay(dc, sw, body, isSelected, isHovered);
        hitZones.Add(new ComponentHitZone(sw, cavity, "SW_STEP", AllowedInDesignMode: false));
    }

    private static void DrawCompactTerminalTag(DrawingContext dc, double centerX, double topY, string text, string hex, double dpiScale)
    {
        var ft = FormatText(text, 7.6, BoldTypeface, CreateSolid(hex), dpiScale);
        dc.DrawText(ft, new Point(centerX - ft.Width / 2.0, topY));
    }

    private static void DrawPushButton(
        DrawingContext dc,
        PushButtonComponent pb,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        // Đế công tắc nút nhấn công nghiệp LA38 tối màu
        Rect shell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#28303E", "#131822"), CreatePen(theme.IsDark ? "#4B586E" : "#334155", 1.25), shell, 7, 7);

        Point center = new(body.X + body.Width / 2.0, body.Y + body.Height / 2.0);

        // Viền bezel kim loại ánh bạc nổi khối 3D
        dc.DrawEllipse(CreateSolid("#66000000"), null, new Point(center.X, center.Y + 2.0), 25.5, 25.5);
        dc.DrawEllipse(CreateVerticalGradient("#E2E8F0", "#475569"), CreatePen("#1E293B", 1.2), center, 25.0, 25.0);
        dc.DrawEllipse(CreateVerticalGradient("#0F172A", "#334155"), CreatePen("#94A3B8", 0.8), center, 20.5, 20.5);

        double pressOffset = pb.IsPressed ? 2.2 : 0.0;
        double capRadius = pb.IsPressed ? 16.0 : 17.8;

        (string topHex, string botHex, string pressTopHex, string ringHex) = pb.ButtonColor switch
        {
            PilotLightColor.Red => ("#F87171", "#B91C1C", "#991B1B", "#FCA5A5"),
            PilotLightColor.Yellow => ("#FDE047", "#CA8A04", "#A16207", "#FEF08A"),
            PilotLightColor.Blue => ("#60A5FA", "#1D4ED8", "#1E3A8A", "#93C5FD"),
            _ => ("#4ADE80", "#15803D", "#14532D", "#86EFAC")
        };

        if (!pb.IsPressed)
            dc.DrawEllipse(CreateSolid("#77000000"), null, new Point(center.X, center.Y + 3.0), capRadius, capRadius);

        Point capCenter = new(center.X, center.Y + pressOffset);
        IBrush capBrush = pb.IsPressed
            ? CreateVerticalGradient(pressTopHex, botHex)
            : CreateVerticalGradient(topHex, botHex);
        dc.DrawEllipse(capBrush, CreatePen(ringHex, pb.IsPressed ? 1.0 : 1.4), capCenter, capRadius, capRadius);

        // Vệt phản chiếu sáng trên mặt nút vòm
        dc.DrawEllipse(CreateSolid(pb.IsPressed ? "#22FFFFFF" : "#55FFFFFF"), null, new Point(capCenter.X - 4.5, capCenter.Y - 6.0), 6.5, 3.6);

        string cfgLabel = pb.ContactConfig switch
        {
            PushButtonContactConfig.Only1NC => "NC",
            PushButtonContactConfig.Dual1NO1NC => "LA38",
            _ => "NO"
        };
        var ft = FormatText(cfgLabel, 8.4, BoldTypeface, Brushes.White, dpiScale);
        dc.DrawText(ft, new Point(capCenter.X - ft.Width / 2.0, capCenter.Y - ft.Height / 2.0));

        // Nhãn chân chuẩn LA38: 11-12 (NC) và 23-24 (NO)
        if (pb.NcIn1 is not null && pb.NcOut2 is not null)
        {
            DrawPinLabel(dc, pb.X + pb.NcIn1.RelX, body.Top + 2, "11", "#FB923C", dpiScale);
            DrawPinLabel(dc, pb.X + pb.NcOut2.RelX, body.Bottom - 12, "12", "#FB923C", dpiScale);
        }
        if (pb.NoIn3 is not null && pb.NoOut4 is not null)
        {
            DrawPinLabel(dc, pb.X + pb.NoIn3.RelX, body.Top + 2, "23", "#4ADE80", dpiScale);
            DrawPinLabel(dc, pb.X + pb.NoOut4.RelX, body.Bottom - 12, "24", "#4ADE80", dpiScale);
        }

        if (pb.ActionMode == PushButtonActionMode.Latching)
        {
            var latchFt = FormatText(LocalizationManager.Get("Str.Vis.Latch"), 7.0, BoldTypeface, CreateSolid("#FBBF24"), dpiScale);
            dc.DrawText(latchFt, new Point(center.X - latchFt.Width / 2.0, body.Top + 2));
        }

        DrawSelectionOverlay(dc, pb, body, isSelected, isHovered);

        Rect hitRect = new(center.X - 24, center.Y - 24, 48, 48);
        string action = pb.ActionMode == PushButtonActionMode.Latching ? "PUSHBUTTON_LATCH" : "PUSHBUTTON_HOLD";
        hitZones.Add(new ComponentHitZone(pb, hitRect, action, AllowedInDesignMode: false));
    }

    private static void DrawIlluminatedPushButton(
        DrawingContext dc,
        IlluminatedPushButtonComponent ipb,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        Rect shell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#28303E", "#131822"), CreatePen(theme.IsDark ? "#4B586E" : "#334155", 1.25), shell, 7, 7);

        Point center = new(body.X + body.Width / 2.0, body.Y + body.Height / 2.0);
        bool lit = ipb.IsLit && !ipb.IsBurnedOut;

        (string dimHex, string litHex, string glowHex, string coreHex) = ipb.ButtonColor switch
        {
            PilotLightColor.Red => ("#7F1D1D", "#EF4444", "#CCEF4444", "#FEE2E2"),
            PilotLightColor.Yellow => ("#713F12", "#FACC15", "#CCFACC15", "#FEF9C3"),
            PilotLightColor.Blue => ("#1E3A8A", "#3B82F6", "#CC3B82F6", "#DBEAFE"),
            PilotLightColor.White => ("#475569", "#F8FAFC", "#CCF8FAFC", "#FFFFFF"),
            _ => ("#14532D", "#22C55E", "#CC22C55E", "#DCFCE7")
        };

        if (lit)
            dc.DrawEllipse(CreateRadialGlow(glowHex, "#00000000"), null, center, 44, 44);

        // Viền bezel kim loại nổi khối 3D
        dc.DrawEllipse(CreateVerticalGradient("#E2E8F0", "#475569"), CreatePen("#1E293B", 1.2), center, 26.0, 26.0);
        dc.DrawEllipse(CreateSolid("#0F172A"), CreatePen("#94A3B8", 0.8), center, 21.5, 21.5);

        double offset = ipb.IsPressed ? 2.2 : 0.0;
        double capR = ipb.IsPressed ? 17.2 : 19.0;
        Point capCenter = new(center.X, center.Y + offset);

        IBrush capFill = lit ? CreateRadialGlow(coreHex, litHex) : CreateVerticalGradient(dimHex, "#0F172A");
        dc.DrawEllipse(capFill, CreatePen(lit ? "#FFFFFF" : "#64748B", lit ? 1.6 : 1.1), capCenter, capR, capR);

        // Vân khía đồng tâm trên thấu kính LED
        dc.DrawEllipse(null, CreatePen(lit ? "#55FFFFFF" : "#22FFFFFF", 0.9), capCenter, capR * 0.72, capR * 0.72);
        dc.DrawEllipse(CreateSolid(lit ? "#88FFFFFF" : "#33FFFFFF"), null, new Point(capCenter.X - 5, capCenter.Y - 6), 5.5, 3.2);

        var (_, _, vSpec) = ElectricalAnalysisHelper.GetRatingSpec(ipb.VoltageRating);
        var vFt = FormatText(vSpec, 7.4, BoldTypeface, CreateSolid(lit ? "#0F172A" : "#E2E8F0"), dpiScale);
        dc.DrawText(vFt, new Point(capCenter.X - vFt.Width / 2.0, capCenter.Y - vFt.Height / 2.0));

        // Nhãn 6 chân: 11-12 (NC), 23-24 (NO), X1-X2 (Đèn)
        DrawPinLabel(dc, ipb.X + ipb.Nc11.RelX, body.Top + 2, "11", "#FB923C", dpiScale);
        DrawPinLabel(dc, ipb.X + ipb.No23.RelX, body.Top + 2, "23", "#4ADE80", dpiScale);
        DrawPinLabel(dc, ipb.X + ipb.LampX1.RelX, body.Top + 2, "X1", "#38BDF8", dpiScale);

        DrawPinLabel(dc, ipb.X + ipb.Nc12.RelX, body.Bottom - 12, "12", "#FB923C", dpiScale);
        DrawPinLabel(dc, ipb.X + ipb.No24.RelX, body.Bottom - 12, "24", "#4ADE80", dpiScale);
        DrawPinLabel(dc, ipb.X + ipb.LampX2.RelX, body.Bottom - 12, "X2", "#38BDF8", dpiScale);

        if (ipb.ActionMode == PushButtonActionMode.Latching)
        {
            var lFt = FormatText(LocalizationManager.Get("Str.Vis.Latch"), 7.0, BoldTypeface, CreateSolid("#F59E0B"), dpiScale);
            dc.DrawText(lFt, new Point(body.X + 5, body.Y + 15));
        }

        DrawSupplyMismatchPill(dc, body, ipb.SupplyStatus, dpiScale);
        DrawSelectionOverlay(dc, ipb, body, isSelected, isHovered);

        Rect hitRect = new(center.X - 25, center.Y - 25, 50, 50);
        string act = ipb.ActionMode == PushButtonActionMode.Latching ? "ILLUM_PB_LATCH" : "ILLUM_PB_HOLD";
        hitZones.Add(new ComponentHitZone(ipb, hitRect, act, AllowedInDesignMode: false));
    }

    private static void DrawEmergencyStop(
        DrawingContext dc,
        EmergencyStopComponent es,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        // Đế công tắc tối màu bọc dưới tấm biển cảnh báo vàng
        Rect shell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#29313E", "#121720"), CreatePen(theme.IsDark ? "#526075" : "#334155", 1.25), shell, 7, 7);

        // Vòng/tấm nền vàng cảnh báo công nghiệp nổi bật (HitZone ESTOP_TOGGLE giữ nguyên)
        Rect yellowBase = new(body.X + 4, body.Y + 12, body.Width - 8, body.Height - 24);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#FDE047", "#CA8A04"), CreatePen("#854D0E", 1.5), yellowBase, 7, 7);

        Point center = new(body.X + body.Width / 2.0, body.Y + body.Height / 2.0);
        // Vòng nhãn tròn cảnh báo vàng đậm có viền đen
        dc.DrawEllipse(CreateSolid("#FACC15"), CreatePen("#1C1917", 1.1), center, 32.0, 32.0);

        double capR = es.IsEngaged ? 21.5 : 25.0;

        // Cổ trục màu vàng/đen lộ ra khi chưa nhấn & bóng đổ sâu
        if (!es.IsEngaged)
            dc.DrawEllipse(CreateSolid("#77000000"), null, new Point(center.X, center.Y + 3.8), capR + 1, capR + 1);

        // Thân nấm đỏ 3D
        dc.DrawEllipse(CreateSolid("#7F1D1D"), CreatePen("#FEF08A", 1.5), center, capR + 2.5, capR + 2.5);
        dc.DrawEllipse(
            CreateRadialGlow(es.IsEngaged ? "#DC2626" : "#F87171", es.IsEngaged ? "#7F1D1D" : "#B91C1C"),
            CreatePen("#FCA5A5", 1.4),
            center, capR, capR);

        // Vệt bóng vòm nấm phía trên
        dc.DrawEllipse(CreateSolid(es.IsEngaged ? "#22FFFFFF" : "#44FFFFFF"), null, new Point(center.X - 5, center.Y - 9), 9.0, 4.5);

        // 2 mũi tên trắng xoay nhả (Twist-to-Release Arrows) vẽ cong bằng StreamGeometry trên thân nấm đỏ
        DrawTwistArrowArc(dc, center, capR - 5.5, -135, -55);
        DrawTwistArrowArc(dc, center, capR - 5.5, 45, 125);

        string capTxt = es.IsEngaged ? "LOCK" : "STOP";
        var ft = FormatText(capTxt, 8.2, BoldTypeface, Brushes.White, dpiScale);
        dc.DrawText(ft, new Point(center.X - ft.Width / 2.0, center.Y - ft.Height / 2.0));

        // Nhãn chân chuẩn
        DrawPinLabel(dc, es.X + es.Nc11.RelX, body.Top + 1, "11", "#FB923C", dpiScale);
        DrawPinLabel(dc, es.X + es.Nc12.RelX, body.Bottom - 12, "12", "#FB923C", dpiScale);
        if (es.SecondTop is not null && es.SecondBot is not null)
        {
            string col = es.ContactConfig == EmergencyStopContactConfig.Dual2NC ? "#FB923C" : "#4ADE80";
            DrawPinLabel(dc, es.X + es.SecondTop.RelX, body.Top + 1, es.SecondTop.Id, col, dpiScale);
            DrawPinLabel(dc, es.X + es.SecondBot.RelX, body.Bottom - 12, es.SecondBot.Id, col, dpiScale);
        }

        DrawSelectionOverlay(dc, es, body, isSelected, isHovered);
        hitZones.Add(new ComponentHitZone(es, yellowBase, "ESTOP_TOGGLE", AllowedInDesignMode: false));
    }

    private static void DrawTwistArrowArc(DrawingContext dc, Point center, double r, double startDeg, double endDeg)
    {
        double a1 = startDeg * Math.PI / 180.0;
        double a2 = endDeg * Math.PI / 180.0;
        Point p1 = new(center.X + Math.Cos(a1) * r, center.Y + Math.Sin(a1) * r);
        Point p2 = new(center.X + Math.Cos(a2) * r, center.Y + Math.Sin(a2) * r);

        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(p1, false);
            ctx.ArcTo(p2, new Size(r, r), 0, false, SweepDirection.Clockwise);
            ctx.EndFigure(false);
        }
        dc.DrawGeometry(null, CreatePen("#F8FAFC", 1.4), geom);

        // Mũi tên nhỏ tại điểm cuối p2
        double tangRad = a2 + Math.PI / 2.0;
        Point h1 = new(p2.X - Math.Cos(tangRad - 0.55) * 4.0, p2.Y - Math.Sin(tangRad - 0.55) * 4.0);
        Point h2 = new(p2.X - Math.Cos(tangRad + 0.55) * 4.0, p2.Y - Math.Sin(tangRad + 0.55) * 4.0);
        dc.DrawLine(CreatePen("#F8FAFC", 1.3), p2, h1);
        dc.DrawLine(CreatePen("#F8FAFC", 1.3), p2, h2);
    }

    private static void DrawLimitSwitch(
        DrawingContext dc,
        LimitSwitchComponent ls,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        double cx = ls.X + ls.Width / 2.0;

        // =========================================================================
        // TẦNG DƯỚI (~15% chiều cao: Y+115..Y+140): Đầu chụp cao su đen + 4 chân 1, 2, 3, 4
        // =========================================================================
        Rect boot = new(cx - 9.0, ls.Y + 115.0, 18.0, 11.5);
        double fanY = boot.Bottom - 0.5;
        Terminal[] bottomPins = [ls.Nc1, ls.Nc2, ls.No3, ls.No4];
        string[] pinDigits = ["1", "2", "3", "4"];

        for (int i = 0; i < bottomPins.Length; i++)
        {
            double px = ls.X + bottomPins[i].RelX;
            double startX = cx + (i - 1.5) * 3.4;
            bool isNc = i < 2;
            bool active = isNc ? !ls.IsActuated : ls.IsActuated;
            string wireHex = active
                ? (isNc ? "#EA580C" : "#16A34A")
                : (theme.IsDark ? "#64748B" : "#475569");

            var leadGeom = new StreamGeometry();
            using (var ctx = leadGeom.Open())
            {
                ctx.BeginFigure(new Point(startX, boot.Bottom - 2.0), false);
                ctx.LineTo(new Point(startX, fanY));
                ctx.LineTo(new Point(px, fanY));
                ctx.LineTo(new Point(px, ls.Y + ls.Height));
                ctx.EndFigure(false);
            }
            dc.DrawGeometry(null, CreatePen(wireHex, 2.0), leadGeom);
        }

        // Đầu chụp cao su luồn dây màu đen có 3 gân nổi
        dc.DrawRoundedRectangle(CreateSolid("#44000000"), null, new Rect(boot.X + 1.0, boot.Y + 1.4, boot.Width, boot.Height), 2.8, 2.8);
        dc.DrawRoundedRectangle(CreateHorizontalGradient("#374151", "#111827"), CreatePen("#4B5563", 0.9), boot, 2.8, 2.8);
        dc.DrawLine(CreatePen("#6B7280", 0.85), new Point(boot.Left + 2.0, boot.Top + 3.4), new Point(boot.Right - 2.0, boot.Top + 3.4));
        dc.DrawLine(CreatePen("#6B7280", 0.85), new Point(boot.Left + 2.4, boot.Top + 6.4), new Point(boot.Right - 2.4, boot.Top + 6.4));
        dc.DrawLine(CreatePen("#6B7280", 0.85), new Point(boot.Left + 2.8, boot.Top + 9.2), new Point(boot.Right - 2.8, boot.Top + 9.2));

        // Nhãn gọn 4 chân 1, 2 (NC) và 3, 4 (NO) đặt trên viên nhãn mini sạch sẽ tránh dây gạch ngang chữ
        for (int i = 0; i < bottomPins.Length; i++)
        {
            double px = ls.X + bottomPins[i].RelX;
            bool isNc = i < 2;
            bool active = isNc ? !ls.IsActuated : ls.IsActuated;
            Rect pill = new(px - 5.5, ls.Y + 126.2, 11.0, 9.6);
            string pillBg = theme.IsDark ? "#0F172A" : "#F8FAFC";
            string pillBorder = active
                ? (isNc ? "#EA580C" : "#16A34A")
                : (theme.IsDark ? "#475569" : "#94A3B8");
            string digitHex = active
                ? (isNc ? (theme.IsDark ? "#FB923C" : "#C2410C") : (theme.IsDark ? "#4ADE80" : "#15803D"))
                : (theme.IsDark ? "#CBD5E1" : "#334155");

            dc.DrawRoundedRectangle(CreateSolid(pillBg), CreatePen(pillBorder, 0.85), pill, 2.2, 2.2);
            var pFt = FormatText(pinDigits[i], 6.8, BoldTypeface, CreateSolid(digitHex), dpiScale);
            dc.DrawText(pFt, new Point(px - pFt.Width / 2.0, pill.Y + (pill.Height - pFt.Height) / 2.0 - 0.2));
        }

        // =========================================================================
        // TẦNG GIỮA (~45% chiều cao: Y+55..Y+116): Đế kim loại đen + vỏ xanh dương + 2 ốc + tem ME-8104
        // =========================================================================
        Rect blackBase = new(cx - 31.0, ls.Y + 55.0, 62.0, 61.5);
        dc.DrawRoundedRectangle(CreateSolid("#55000000"), null, new Rect(blackBase.X + 1.5, blackBase.Y + 2.2, blackBase.Width, blackBase.Height), 5.0, 5.0);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#2D333B", "#0F1217"), CreatePen(theme.IsDark ? "#64748B" : "#1E293B", 1.2), blackBase, 5.0, 5.0);

        // Thân vỏ nhựa xanh dương công nghiệp nổi trên đế kim loại đen
        Rect blueBody = new(cx - 27.0, ls.Y + 57.5, 54.0, 56.5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#3B82F6", "#1D4ED8"), CreatePen("#60A5FA", 1.15), blueBody, 4.2, 4.2);
        dc.DrawLine(CreatePen("#55FFFFFF", 1.0), new Point(blueBody.Left + 4, blueBody.Top + 1.5), new Point(blueBody.Right - 4, blueBody.Top + 1.5));

        // 2 con ốc bắt nắp kim loại sáng bóng ở 2 góc chéo giống ME-8104 thật
        DrawMetallicScrewHead(dc, new Point(blueBody.Right - 5.5, blueBody.Top + 5.5), screwRadius: 2.5, wellRadius: 3.3, darkHousing: false);
        DrawMetallicScrewHead(dc, new Point(blueBody.Left + 5.5, blueBody.Bottom - 5.5), screwRadius: 2.5, wellRadius: 3.3, darkHousing: false);

        // Tem đen viền bạc đặc trưng của ME-8104
        Rect plateOuter = new(blueBody.Left + 5.0, blueBody.Top + 9.2, blueBody.Width - 10.0, blueBody.Height - 18.4);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#FFFFFF", "#CBD5E1"), CreatePen("#1E293B", 0.8), plateOuter, 3.0, 3.0);
        Rect plateInner = new(plateOuter.X + 1.8, plateOuter.Y + 1.8, plateOuter.Width - 3.6, plateOuter.Height - 3.6);
        dc.DrawRoundedRectangle(CreateSolid("#0F172A"), null, plateInner, 1.8, 1.8);

        var modelFt = FormatText("ME-8104", 7.4, BoldTypeface, CreateSolid("#F8FAFC"), dpiScale);
        dc.DrawText(modelFt, new Point(cx - modelFt.Width / 2.0, plateInner.Top + 1.8));
        dc.DrawLine(CreatePen("#64748B", 0.6), new Point(plateInner.Left + 3.0, plateInner.Top + 12.2), new Point(plateInner.Right - 3.0, plateInner.Top + 12.2));

        bool noClosed = ls.IsActuated;
        bool ncClosed = !ls.IsActuated;

        double row1Y = plateInner.Top + 14.0;
        double row2Y = plateInner.Top + 23.8;

        dc.DrawEllipse(CreateSolid(noClosed ? "#22C55E" : "#475569"), CreatePen("#F8FAFC", 0.5), new Point(plateInner.Left + 6.0, row1Y + 4.4), 2.2, 2.2);
        var noFt = FormatText("NO 3-4", 6.6, BoldTypeface, CreateSolid(noClosed ? "#4ADE80" : "#CBD5E1"), dpiScale);
        dc.DrawText(noFt, new Point(plateInner.Left + 10.5, row1Y));

        dc.DrawEllipse(CreateSolid(ncClosed ? "#F97316" : "#475569"), CreatePen("#F8FAFC", 0.5), new Point(plateInner.Left + 6.0, row2Y + 4.4), 2.2, 2.2);
        var ncFt = FormatText("NC 1-2", 6.6, BoldTypeface, CreateSolid(ncClosed ? "#FB923C" : "#CBD5E1"), dpiScale);
        dc.DrawText(ncFt, new Point(plateInner.Left + 10.5, row2Y));

        // =========================================================================
        // TẦNG TRÊN (~40% chiều cao: Y+0..Y+55, hoàn toàn thoáng): Đầu xoay đen + cần gạt kim loại dài + con lăn đen
        // =========================================================================
        Rect turret = new(cx - 16.5, ls.Y + 34.0, 33.0, 22.0);
        dc.DrawRoundedRectangle(CreateSolid("#44000000"), null, new Rect(turret.X + 1.2, turret.Y + 1.5, turret.Width, turret.Height), 3.5, 3.5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#374151", "#111827"), CreatePen(theme.IsDark ? "#64748B" : "#1E293B", 1.05), turret, 3.5, 3.5);
        dc.DrawLine(CreatePen("#44FFFFFF", 0.9), new Point(turret.Left + 3.0, turret.Top + 1.4), new Point(turret.Right - 3.0, turret.Top + 1.4));

        // Cần gạt kim loại dài có rãnh chỉnh giữa + bánh xe con lăn cao su đen to rõ
        // Góc gạt khác biệt rõ rệt giữa Chờ (-100° đứng cao) và Tác động (-20° gạt mạnh sang phải)
        Point pivot = new(cx, ls.Y + 44.5);
        double armAngle = ls.IsActuated ? -20.0 : -100.0;

        using (dc.PushRotate(armAngle, pivot.X, pivot.Y))
        {
            // Bóng đổ cần gạt
            dc.DrawRoundedRectangle(CreateSolid("#55000000"), null, new Rect(pivot.X - 4.5, pivot.Y - 2.5, 40.5, 9.0), 3.0, 3.0);
            // Thân cần gạt thép không gỉ ánh bạc có cổ kẹp & rãnh chỉnh chiều dài
            dc.DrawRoundedRectangle(CreateVerticalGradient("#FFFFFF", "#94A3B8"), CreatePen("#334155", 1.0), new Rect(pivot.X - 5.0, pivot.Y - 4.4, 39.5, 8.8), 3.2, 3.2);
            // Rãnh chỉnh chạy dọc giữa thân cần gạt
            dc.DrawRoundedRectangle(CreateSolid("#334155"), CreatePen("#CBD5E1", 0.5), new Rect(pivot.X + 7.5, pivot.Y - 1.3, 16.5, 2.6), 1.2, 1.2);
            // Đinh tán bạc nhỏ gần khớp kẹp
            dc.DrawEllipse(CreateSolid("#E2E8F0"), CreatePen("#475569", 0.6), new Point(pivot.X + 4.8, pivot.Y), 1.4, 1.4);

            // Bánh xe con lăn cao su đen to rõ + rãnh viền & trục bạc đạn thép sáng
            Point rollerPos = new(pivot.X + 33.5, pivot.Y);
            if (ls.IsActuated)
                dc.DrawEllipse(CreateRadialGlow("#6622C55E", "#0022C55E"), null, rollerPos, 12.5, 12.5);
            dc.DrawEllipse(CreateSolid("#111827"), CreatePen(ls.IsActuated ? "#4ADE80" : "#4B5563", ls.IsActuated ? 2.1 : 1.5), rollerPos, 8.8, 8.8);
            dc.DrawEllipse(null, CreatePen("#6B7280", 0.9), rollerPos, 6.4, 6.4);
            dc.DrawEllipse(CreateVerticalGradient("#F8FAFC", "#64748B"), CreatePen("#1E293B", 0.9), rollerPos, 3.6, 3.6);
        }

        // Ốc lục giác trục xoay trung tâm sáng bạc
        DrawMetallicScrewHead(dc, pivot, screwRadius: 4.4, wellRadius: 5.8, darkHousing: true);

        DrawSelectionOverlay(dc, ls, body, isSelected, isHovered);

        // Vùng bấm bao trọn toàn bộ cần gạt phía trên và thân công tắc (chừa dải 14px chân dây dưới)
        string action = ls.ActionMode == PushButtonActionMode.Latching ? "LIMIT_TOGGLE" : "LIMIT_HOLD";
        hitZones.Add(new ComponentHitZone(ls, new Rect(ls.X, ls.Y, ls.Width, ls.Height - 14.0), action, AllowedInDesignMode: false));
    }

    private static void DrawMicroSwitch(
        DrawingContext dc,
        MicroSwitchComponent ms,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        // 1. 3 chân cắm lá đồng phẳng phía dưới khớp đúng RelX = 20 (C), 60 (NO), 100 (NC)
        Rect casing = new(body.X + 8.0, body.Y + 22.0, body.Width - 16.0, 38.0);
        Terminal[] pins = [ms.PinCom, ms.PinNo, ms.PinNc];
        string[] labels = ["C", "NO", "NC"];

        for (int i = 0; i < pins.Length; i++)
        {
            double px = ms.X + pins[i].RelX;
            Rect spade = new(px - 3.8, casing.Bottom - 1.5, 7.6, body.Bottom - casing.Bottom + 5.0);
            dc.DrawRoundedRectangle(CreateHorizontalGradient("#B45309", "#FBBF24"), CreatePen("#78350F", 0.8), spade, 1.2, 1.2);
            dc.DrawLine(CreatePen("#FEF3C7", 1.1), new Point(px - 1.2, spade.Top + 1.5), new Point(px - 1.2, spade.Bottom - 2.5));
            // Lỗ xỏ dây hàn nhỏ trên lá đồng
            dc.DrawEllipse(CreateSolid("#1E293B"), null, new Point(px, spade.Bottom - 6.5), 1.4, 1.4);

            bool pinActive = i == 0 || (i == 1 && ms.IsActuated) || (i == 2 && !ms.IsActuated);
            string lblHex = pinActive
                ? (i == 1 ? "#16A34A" : (i == 2 ? "#EA580C" : (theme.IsDark ? "#F8FAFC" : "#0F172A")))
                : (theme.IsDark ? "#94A3B8" : "#64748B");
            var pFt = FormatText(labels[i], 7.6, BoldTypeface, CreateSolid(lblHex), dpiScale);
            dc.DrawText(pFt, new Point(px + 5.5, casing.Bottom + 3.0));
        }

        // 2. Chốt nhấn nhỏ màu đỏ nhô từ đỉnh thân nhựa đen (bị đè thụt xuống khi tác động)
        double plungerX = body.X + 52.0;
        double plungerTop = ms.IsActuated ? casing.Top - 2.5 : casing.Top - 6.5;
        dc.DrawRoundedRectangle(CreateVerticalGradient("#EF4444", "#991B1B"), CreatePen("#7F1D1D", 0.7), new Rect(plungerX - 4.0, plungerTop, 8.0, casing.Top - plungerTop + 1.5), 1.6, 1.6);

        // 3. Cần lá thép mỏng gắn bánh xe con lăn đen nhỏ phía trên (xoay ép xuống khi tác động)
        Point hinge = new(casing.Left + 8.0, casing.Top - 1.0);
        double leverAngle = ms.IsActuated ? -2.0 : -14.5;
        using (dc.PushRotate(leverAngle, hinge.X, hinge.Y))
        {
            // Lá thép không gỉ mỏng sáng bóng
            dc.DrawRoundedRectangle(CreateVerticalGradient("#F8FAFC", "#94A3B8"), CreatePen("#334155", 0.85), new Rect(hinge.X, hinge.Y - 3.0, 84.0, 3.2), 1.2, 1.2);
            // Bánh xe con lăn nhỏ màu đen gắn đầu lá thép
            Point miniRoller = new(hinge.X + 83.0, hinge.Y - 4.2);
            dc.DrawEllipse(CreateSolid("#111827"), CreatePen(ms.IsActuated ? "#4ADE80" : "#4B5563", 1.4), miniRoller, 5.4, 5.4);
            dc.DrawEllipse(CreateVerticalGradient("#F1F5F9", "#64748B"), CreatePen("#1E293B", 0.7), miniRoller, 2.1, 2.1);
        }
        // Chốt bản lề đầu lá thép
        dc.DrawEllipse(CreateSolid("#CBD5E1"), CreatePen("#334155", 0.7), hinge, 2.2, 2.2);

        // 4. Thân nhựa đen nhám nhỏ gọn kiểu SS-5GL / V-156-1C25 có viền đáy màu đỏ sẫm
        dc.DrawRoundedRectangle(CreateSolid("#55000000"), null, new Rect(casing.X + 1.2, casing.Y + 1.8, casing.Width, casing.Height), 3.5, 3.5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#2B3038", "#12151A"), CreatePen(theme.IsDark ? "#64748B" : "#1E293B", 1.15), casing, 3.5, 3.5);
        // Viền nắp đáy màu đỏ sẫm đặc trưng
        Rect redRim = new(casing.Left + 0.8, casing.Bottom - 5.0, casing.Width - 1.6, 4.2);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#B91C1C", "#7F1D1D"), null, redRim, 2.0, 2.0);
        // Đường highlight cạnh trên thân nhựa
        dc.DrawLine(CreatePen("#44FFFFFF", 0.9), new Point(casing.Left + 3, casing.Top + 1.2), new Point(casing.Right - 3, casing.Top + 1.2));

        // 2 lỗ bắt vít xuyên thân công tắc
        Point holeL = new(casing.Left + 15.0, casing.Top + 21.0);
        Point holeR = new(casing.Right - 15.0, casing.Top + 21.0);
        dc.DrawEllipse(CreateSolid(theme.IsDark ? "#0F172A" : "#E2E8F0"), CreatePen("#64748B", 1.1), holeL, 4.0, 4.0);
        dc.DrawEllipse(CreateSolid(theme.IsDark ? "#0F172A" : "#E2E8F0"), CreatePen("#64748B", 1.1), holeR, 4.0, 4.0);

        // Chữ in sắc nét "5A 250VAC" và chỉ thị tiếp điểm đang đóng (C-NC / C-NO)
        var specFt = FormatText("5A 250VAC", 7.8, BoldTypeface, CreateSolid("#F1F5F9"), dpiScale);
        dc.DrawText(specFt, new Point(body.X + (body.Width - specFt.Width) / 2.0, casing.Top + 4.5));

        string stateStr = ms.IsActuated ? "C-NO" : "C-NC";
        IBrush stBrush = CreateSolid(ms.IsActuated ? "#4ADE80" : "#FB923C");
        var stFt = FormatText(stateStr, 7.2, BoldTypeface, stBrush, dpiScale);
        double totalW = stFt.Width + 7.0;
        double startX = body.X + (body.Width - totalW) / 2.0;
        dc.DrawEllipse(stBrush, null, new Point(startX + 2.2, casing.Top + 17.5 + stFt.Height / 2.0), 2.1, 2.1);
        dc.DrawText(stFt, new Point(startX + 7.0, casing.Top + 17.5));

        DrawSelectionOverlay(dc, ms, body, isSelected, isHovered);

        string action = ms.ActionMode == PushButtonActionMode.Latching ? "MICRO_SW_TOGGLE" : "MICRO_SW_HOLD";
        hitZones.Add(new ComponentHitZone(ms, new Rect(body.X, body.Y, body.Width, body.Height), action, AllowedInDesignMode: false));
    }
}
