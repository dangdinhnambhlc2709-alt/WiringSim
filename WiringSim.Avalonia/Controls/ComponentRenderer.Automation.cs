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
/// Phần vẽ vector sát thực tế cho nhóm Tự động hóa &amp; Điều khiển lập trình:
/// - Biến tần công nghiệp (VFD / Inverter): Vỏ xám đậm/đen có khe tản nhiệt, màn hình LED 7 đoạn màu đỏ,
///   cụm phím Keypad nổi (RUN, STOP, FWD/REV, mũi tên) &amp; 17 chân cầu đấu chia cụm rõ ràng.
/// - PLC công nghiệp (kiểu S7-1200): Vỏ xám sáng/đậm, nắp che cầu đấu trên &amp; dưới có ốc vít,
///   3 đèn LED hệ thống (RUN/STOP, ERROR, MAINT), hàng LED chỉ thị từng kênh DI (I0.0–I1.5) &amp; DQ (Q0.0–Q1.1)
///   và khe cắm PROFINET RJ45.
/// Giữ nguyên 100% Width/Height, tọa độ chân Terminal và ComponentHitZone ("VFD_KEYPAD", "PLC_OPEN_LADDER").
/// </summary>
public static partial class ComponentRenderer
{
    private static void DrawVfd(
        DrawingContext dc,
        VfdComponent vfd,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        // 1. Vỏ nhựa công nghiệp xám đậm / đen đặc trưng Biến tần (Delta / Schneider ATV / Mitsubishi FR)
        Rect shell = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        IBrush shellFill = vfd.IsBurnedOut
            ? BurnedBodyBrush
            : CreateVerticalGradient("#2C3442", "#131822");
        dc.DrawRoundedRectangle(shellFill, CreatePen(theme.IsDark ? "#526075" : "#334155", 1.35), shell, 7, 7);

        // Dải cầu đấu chia cụm trên (Động lực R,S,T,PE | Rơ-le FA,FB,FC) & dưới (Ra U,V,W | Điều khiển FWD..COM)
        Rect topDeck = new(shell.Left + 2.5, shell.Top + 1.5, shell.Width - 5.0, 17.5);
        Rect botDeck = new(shell.Left + 2.5, shell.Bottom - 19.0, shell.Width - 5.0, 17.5);
        dc.DrawRoundedRectangle(CreateSolid("#0B0F17"), CreatePen("#334155", 0.75), topDeck, 4, 4);
        dc.DrawRoundedRectangle(CreateSolid("#0B0F17"), CreatePen("#334155", 0.75), botDeck, 4, 4);

        // Vách ngăn chia cụm động lực và cụm điều khiển/rơ-le
        double topSplitX = vfd.X + (vfd.Pe_In.RelX + vfd.Fa_No.RelX) / 2.0;
        double botSplitX = vfd.X + (vfd.W_Out.RelX + vfd.Fwd.RelX) / 2.0;
        dc.DrawLine(CreatePen("#475569", 1.4), new Point(topSplitX, topDeck.Top + 1), new Point(topSplitX, topDeck.Bottom - 1));
        dc.DrawLine(CreatePen("#475569", 1.4), new Point(botSplitX, botDeck.Top + 1), new Point(botSplitX, botDeck.Bottom - 1));

        // Nhãn hàng chân trên: R, S, T, PE | FA, FB, FC
        (Terminal T, string Hex)[] topPins =
        [
            (vfd.R_In, "#F87171"), (vfd.S_In, "#FACC15"), (vfd.T_In, "#60A5FA"), (vfd.Pe_In, "#4ADE80"),
            (vfd.Fa_No, "#C084FC"), (vfd.Fb_Nc, "#C084FC"), (vfd.Fc_Com, "#E879F9")
        ];
        foreach (var (t, hex) in topPins)
        {
            DrawPinLabel(dc, vfd.X + t.RelX, topDeck.Top + 3.5, t.Name, hex, dpiScale);
        }

        // Nhãn hàng chân dưới: U, V, W | FWD, REV, DI1, DI2, COM
        (Terminal T, string Hex)[] botPins =
        [
            (vfd.U_Out, "#F87171"), (vfd.V_Out, "#FACC15"), (vfd.W_Out, "#60A5FA"),
            (vfd.Fwd, "#38BDF8"), (vfd.Rev, "#FB923C"), (vfd.Di1, "#2DD4BF"), (vfd.Di2, "#2DD4BF"), (vfd.Com, "#94A3B8")
        ];
        foreach (var (t, hex) in botPins)
        {
            DrawPinLabel(dc, vfd.X + t.RelX, botDeck.Top + 3.5, t.Name, hex, dpiScale);
        }

        // Cụm chân Analog bên phải: 10V, AI1, GND
        Rect analogDeck = new(body.Right - 27.5, body.Y + 42, 25.0, 76);
        dc.DrawRoundedRectangle(CreateSolid("#0B0F17"), CreatePen("#334155", 0.75), analogDeck, 3.5, 3.5);
        foreach (var t in new[] { vfd.Pot10V, vfd.PotAi1, vfd.PotGnd })
        {
            var ft = FormatText(t.Name, 6.8, BoldTypeface, CreateSolid("#FBBF24"), dpiScale);
            dc.DrawText(ft, new Point(body.Right - ft.Width - 4.0, vfd.Y + t.RelY - ft.Height / 2.0));
        }

        // Khe tản nhiệt dọc ở hai vai bên cạnh mặt trước biến tần
        IPen ventPen = CreatePen("#0D121B", 1.8);
        for (double vy = body.Y + 26; vy < body.Bottom - 26; vy += 5.5)
        {
            dc.DrawLine(ventPen, new Point(shell.Left + 3.5, vy), new Point(shell.Left + 8.5, vy));
        }

        // 2. Mặt trước biến tần nổi khối (VFD Operator Panel)
        Rect panel = new(body.X + 12, body.Y + 22, body.Width - 42, body.Height - 44);
        dc.DrawRoundedRectangle(CreateSolid("#55000000"), null, new Rect(panel.X, panel.Y + 1.8, panel.Width, panel.Height), 5.5, 5.5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#1E2532", "#0E131C"), CreatePen(vfd.IsRunning ? "#22D3EE" : "#475569", 1.35), panel, 5.5, 5.5);

        // Thanh màu thương hiệu công nghiệp ở đỉnh panel
        dc.DrawRoundedRectangle(CreateHorizontalGradient("#0284C7", "#38BDF8"), null, new Rect(panel.Left + 6, panel.Top + 3, panel.Width - 12, 2.5), 1.2, 1.2);

        // Header: VFD • P01 / P02 & Pill RUN/STOP
        var brandFt = FormatText($"VFD  P01:{vfd.P01_RunSource}  P02:{vfd.P02_FreqSource}", 7.3, BoldTypeface, CreateSolid("#CBD5E1"), dpiScale);
        dc.DrawText(brandFt, new Point(panel.X + 7, panel.Y + 8.0));

        string stHex = !vfd.IsPowered ? "#475569" : (vfd.IsRunning ? "#16A34A" : "#B91C1C");
        string stText = !vfd.IsPowered
            ? LocalizationManager.Get("Str.Vis.VfdNoPower")
            : (vfd.IsRunning ? (vfd.CurrentSignedFreqHz < 0 ? "RUN REV" : "RUN FWD") : "STOP");
        var stFt = FormatText(stText, 7.2, BoldTypeface, Brushes.White, dpiScale);
        Rect stPill = new(panel.Right - stFt.Width - 13, panel.Y + 7.2, stFt.Width + 9, 13.0);
        dc.DrawRoundedRectangle(CreateSolid(stHex), null, stPill, 2.5, 2.5);
        dc.DrawText(stFt, new Point(stPill.X + 4.5, stPill.Y + 1.0));

        // 3. Màn hình LED 7 đoạn màu ĐỎ sắc nét hiển thị tần số
        Rect ledBox = new(panel.X + 7, panel.Y + 23.0, panel.Width - 14, 38.0);
        dc.DrawRoundedRectangle(CreateSolid("#05070C"), CreatePen("#334155", 1.1), ledBox, 4, 4);

        // Ghost 7-segment background "88.8 Hz"
        var ghostFt = FormatText("88.8 Hz", 18.0, MonoTypeface, CreateSolid("#18EF4444"), dpiScale);
        dc.DrawText(ghostFt, new Point(ledBox.X + (ledBox.Width - ghostFt.Width) / 2.0, ledBox.Y + 2.0));

        if (vfd.IsPowered)
        {
            dc.DrawEllipse(CreateRadialGlow("#38EF4444", "#00EF4444"), null,
                new Point(ledBox.X + ledBox.Width / 2.0, ledBox.Y + 14.0), 58, 16);
        }

        string freqText = vfd.IsPowered ? $"{vfd.CurrentOutputFreqHz:00.0} Hz" : "--.- Hz";
        string freqHex = !vfd.IsPowered ? "#475569" : (vfd.IsRunning ? "#FF3B30" : "#F87171");
        var freqFt = FormatText(freqText, 18.0, MonoTypeface, CreateSolid(freqHex), dpiScale);
        dc.DrawText(freqFt, new Point(ledBox.X + (ledBox.Width - freqFt.Width) / 2.0, ledBox.Y + 2.0));

        var subInfo = FormatText($"SET {vfd.ComputeTargetFrequencyHz():0.0}Hz • {vfd.OutputCurrentAmps:0.0}A", 7.1, MonoTypeface, CreateSolid("#94A3B8"), dpiScale);
        dc.DrawText(subInfo, new Point(ledBox.X + (ledBox.Width - subInfo.Width) / 2.0, ledBox.Bottom - 11.5));

        // 4. Hàng phím Keypad nổi khối 3D (RUN xanh, STOP đỏ, FWD/REV, ▲, ▼)
        double keyY = ledBox.Bottom + 5.0;
        double keyH = 17.5;
        double keyStartX = panel.X + 7.0;
        double keyW = (panel.Width - 14.0 - 12.0) / 4.0;
        DrawVfdKeyCap(dc, new Rect(keyStartX, keyY, keyW, keyH), "RUN", "#16A34A", "#15803D", "#86EFAC", dpiScale);
        DrawVfdKeyCap(dc, new Rect(keyStartX + (keyW + 4.0) * 1, keyY, keyW, keyH), "STOP", "#DC2626", "#991B1B", "#FCA5A5", dpiScale);
        DrawVfdKeyCap(dc, new Rect(keyStartX + (keyW + 4.0) * 2, keyY, keyW, keyH), "F/R", "#D97706", "#92400E", "#FDE68A", dpiScale);
        DrawVfdKeyCap(dc, new Rect(keyStartX + (keyW + 4.0) * 3, keyY, keyW, keyH), "+/-", "#334155", "#1E293B", "#94A3B8", dpiScale);

        // 5. Nút bấm mở hộp thoại Lập trình / Keypad (GIỮ NGUYÊN HitZone "VFD_KEYPAD"!)
        Rect keypadBtn = new(panel.X + 7, panel.Bottom - 26.0, panel.Width - 14, 21.0);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#0284C7", "#075985"), CreatePen("#38BDF8", 1.15), keypadBtn, 4, 4);
        var btnFt = FormatText(LocalizationManager.Get("Str.Vis.VfdKeypadBtn"), 8.4, BoldTypeface, Brushes.White, dpiScale);
        dc.DrawText(btnFt, new Point(keypadBtn.X + (keypadBtn.Width - btnFt.Width) / 2.0, keypadBtn.Y + (keypadBtn.Height - btnFt.Height) / 2.0));

        DrawSelectionOverlay(dc, vfd, body, isSelected, isHovered);
        hitZones.Add(new ComponentHitZone(vfd, keypadBtn, "VFD_KEYPAD", AllowedInDesignMode: true));
    }

    private static void DrawVfdKeyCap(DrawingContext dc, Rect r, string label, string topHex, string botHex, string rimHex, double dpiScale)
    {
        dc.DrawRoundedRectangle(CreateSolid("#66000000"), null, new Rect(r.X, r.Y + 1.2, r.Width, r.Height), 3, 3);
        dc.DrawRoundedRectangle(CreateVerticalGradient(topHex, botHex), CreatePen(rimHex, 0.8), r, 3, 3);
        dc.DrawLine(CreatePen("#55FFFFFF", 0.7), new Point(r.Left + 2, r.Top + 1.0), new Point(r.Right - 2, r.Top + 1.0));
        var ft = FormatText(label, 6.8, BoldTypeface, Brushes.White, dpiScale);
        dc.DrawText(ft, new Point(r.X + (r.Width - ft.Width) / 2.0, r.Y + (r.Height - ft.Height) / 2.0 - 0.2));
    }

    /// <summary>
    /// Bộ điều khiển lập trình PLC công nghiệp (kiểu Siemens S7-1200 — 14 DI / 10 DQ / 2 AI):
    /// - Thân vỏ hai tông xám sáng / xám đậm công nghiệp có khe tản nhiệt, nắp che cầu đấu trên &amp; dưới,
    ///   3 đèn LED trạng thái hệ thống (RUN/STOP, ERROR, MAINT) và hàng đèn LED chỉ thị sáng rõ cho từng chân DI &amp; DQ.
    /// </summary>
    private static void DrawPlcController(
        DrawingContext dc,
        PlcControllerComponent plc,
        Rect body,
        CanvasThemeColors theme,
        bool isSelected,
        bool isHovered,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        // 1. Vỏ nhựa công nghiệp xám sáng kiểu S7-1200 với viền khối 3D
        Rect outerCase = new(body.X + 0.8, body.Y + 0.8, body.Width - 1.6, body.Height - 1.6);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#D8E0EA", "#9AA7B8"), CreatePen(theme.IsDark ? "#94A3B8" : "#475569", 1.35), outerCase, 6.5, 6.5);
        dc.DrawLine(CreatePen("#99FFFFFF", 1.0), new Point(outerCase.Left + 5, outerCase.Top + 1.0), new Point(outerCase.Right - 5, outerCase.Top + 1.0));

        // 2. Nắp che cầu đấu trên & dưới màu xám than có vạch khe bản lề & nhãn kênh
        Rect topCover = new(body.X + 6, body.Y + 4, body.Width - 12, 28);
        Rect botCover = new(body.X + 6, body.Bottom - 32, body.Width - 12, 28);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#252F3F", "#151C28"), CreatePen("#475569", 1.0), topCover, 3.5, 3.5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#252F3F", "#151C28"), CreatePen("#475569", 1.0), botCover, 3.5, 3.5);

        // Vạch gân bản lề nắp che cầu đấu
        dc.DrawLine(CreatePen("#64748B", 0.7), new Point(topCover.Left + 4, topCover.Top + 13.5), new Point(topCover.Right - 4, topCover.Top + 13.5));
        dc.DrawLine(CreatePen("#64748B", 0.7), new Point(botCover.Left + 4, botCover.Bottom - 13.5), new Point(botCover.Right - 4, botCover.Bottom - 13.5));

        // Nhãn chân hàng trên (L+, M, PE, 1M, I0.0..I1.5, AI0, AI1)
        foreach (var t in plc.Terminals.Where(x => x.Side == TerminalSide.Top))
        {
            string lbl = t.Name switch
            {
                "I0.0" => "0.0", "I0.1" => "0.1", "I0.2" => "0.2", "I0.3" => "0.3",
                "I0.4" => "0.4", "I0.5" => "0.5", "I0.6" => "0.6", "I0.7" => "0.7",
                "I1.0" => "1.0", "I1.1" => "1.1", "I1.2" => "1.2", "I1.3" => "1.3",
                "I1.4" => "1.4", "I1.5" => "1.5",
                _ => t.Name
            };
            string col = t.Name switch
            {
                "L+" => "#F87171",
                "M" => "#94A3B8",
                "PE" => "#4ADE80",
                "1M" => "#FBBF24",
                "AI0" or "AI1" => "#C084FC",
                _ => "#E2E8F0"
            };
            var ft = FormatText(lbl, 6.4, BoldTypeface, CreateSolid(col), dpiScale);
            dc.DrawText(ft, new Point(plc.X + t.RelX - ft.Width / 2.0, topCover.Top + 2.0));
        }

        // Hàng đèn LED chỉ thị trạng thái 14 kênh DI (I0.0–I1.5)
        for (int i = 0; i < plc.DiTerminals.Length; i++)
        {
            var term = plc.DiTerminals[i];
            Point lp = new(plc.X + term.RelX, topCover.Bottom - 7.0);
            bool on = plc.IsPowered && plc.Runtime.Di[i];
            if (on)
                dc.DrawEllipse(CreateRadialGlow("#CC22C55E", "#0022C55E"), null, lp, 7.5, 7.5);
            dc.DrawEllipse(CreateSolid(on ? "#22C55E" : "#1E293B"), CreatePen(on ? "#DCFCE7" : "#475569", 0.75), lp, 3.1, 3.1);
        }

        // Nhãn nhóm DI / AI bên mép nắp trên
        dc.DrawText(FormatText("DI a/b", 6.2, BoldTypeface, CreateSolid("#64748B"), dpiScale), new Point(topCover.Left + 10, topCover.Bottom - 11.0));

        // Nhãn chân hàng dưới (L+, M, Q0.0..Q1.1) & Hàng đèn LED chỉ thị 10 kênh DQ
        foreach (var t in plc.Terminals.Where(x => x.Side == TerminalSide.Bottom))
        {
            string lbl = t.Name switch
            {
                "Q0.0" => "0.0", "Q0.1" => "0.1", "Q0.2" => "0.2", "Q0.3" => "0.3",
                "Q0.4" => "0.4", "Q0.5" => "0.5", "Q0.6" => "0.6", "Q0.7" => "0.7",
                "Q1.0" => "1.0", "Q1.1" => "1.1",
                _ => t.Name
            };
            string col = t.Name == "L+" ? "#F87171" : (t.Name == "M" ? "#94A3B8" : "#7DD3FC");
            var ft = FormatText(lbl, 6.5, BoldTypeface, CreateSolid(col), dpiScale);
            dc.DrawText(ft, new Point(plc.X + t.RelX - ft.Width / 2.0, botCover.Bottom - 11.0));
        }

        bool canOutputDq = plc.CpuState == PlcCpuState.Run ||
                           (plc.CpuState == PlcCpuState.Stop && plc.LoadedProgram.StopOutputMode == PlcStopOutputMode.FreezeLastValue);
        for (int i = 0; i < plc.DqTerminals.Length; i++)
        {
            var term = plc.DqTerminals[i];
            Point lp = new(plc.X + term.RelX, botCover.Top + 7.0);
            bool on = plc.IsPowered && canOutputDq && !plc.IsDownloading && !plc.HasOutputShortFault && plc.Runtime.Dq[i];
            if (on)
                dc.DrawEllipse(CreateRadialGlow("#CC22C55E", "#0022C55E"), null, lp, 7.5, 7.5);
            dc.DrawEllipse(CreateSolid(on ? "#22C55E" : "#1E293B"), CreatePen(on ? "#DCFCE7" : "#475569", 0.75), lp, 3.1, 3.1);
        }

        dc.DrawText(FormatText("DQ a/b", 6.2, BoldTypeface, CreateSolid("#64748B"), dpiScale), new Point(botCover.Right - 44, botCover.Top + 3.0));

        // 3. Mặt CPU trung tâm màu xám đậm nổi khối (S7-1200 style dark central faceplate)
        Rect midFace = new(body.X + 8, topCover.Bottom + 4.5, body.Width - 16, botCover.Top - topCover.Bottom - 9.0);
        dc.DrawRoundedRectangle(CreateSolid("#44000000"), null, new Rect(midFace.X, midFace.Y + 1.5, midFace.Width, midFace.Height), 4.5, 4.5);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#232C3B", "#121824"), CreatePen("#475569", 1.1), midFace, 4.5, 4.5);

        // Dải nhận diện màu xanh ngọc công nghiệp PLC
        dc.DrawRoundedRectangle(CreateHorizontalGradient("#009999", "#0D9488"), null, new Rect(midFace.X + 8, midFace.Y + 6.5, midFace.Width - 16, 4.0), 2, 2);

        // 4. Khu vực 3 đèn LED hệ thống: RUN/STOP, ERROR, MAINT (bên trái mặt giữa)
        Rect statusBox = new(midFace.X + 10, midFace.Y + 16.5, 96, midFace.Height - 23.0);
        dc.DrawRoundedRectangle(CreateSolid("#0B1120"), CreatePen("#334155", 1.0), statusBox, 4, 4);

        bool blinkHigh = ((int)Math.Floor(plc.LedBlinkPhase)) % 2 == 0;

        string runHex;
        bool runLit = plc.IsPowered || plc.IsDownloading;
        if (!runLit) runHex = "#334155";
        else if (plc.IsDownloading) runHex = blinkHigh ? "#22C55E" : "#F59E0B";
        else if (plc.CpuState == PlcCpuState.Run && !plc.HasOutputShortFault) runHex = "#22C55E";
        else runHex = "#F59E0B";

        bool errActive = plc.HasOutputShortFault || plc.HasCompileError || plc.CpuState == PlcCpuState.Error;
        bool errLit = errActive && blinkHigh;
        string errHex = errLit ? "#EF4444" : "#334155";

        bool maintLit = (plc.IsDownloading && !blinkHigh) || (plc.IsPowered && plc.Runtime.HasActiveForces);
        string maintHex = maintLit ? "#F59E0B" : "#334155";

        double ledSpacing = (statusBox.Height - 16.0) / 2.0;
        DrawPlcStatusLedRow(dc, new Point(statusBox.X + 14, statusBox.Y + 14.0), runHex, runLit, "RUN/STOP", dpiScale);
        DrawPlcStatusLedRow(dc, new Point(statusBox.X + 14, statusBox.Y + 14.0 + ledSpacing * 0.85), errHex, errLit, "ERROR", dpiScale);
        DrawPlcStatusLedRow(dc, new Point(statusBox.X + 14, statusBox.Y + 14.0 + ledSpacing * 1.70), maintHex, maintLit, "MAINT", dpiScale);

        // 5. Thông số CPU trung tâm & Nút mở trình soạn thảo Ladder (GIỮ NGUYÊN HitZone "PLC_OPEN_LADDER"!)
        double centerX = statusBox.Right + 14;
        dc.DrawText(FormatText("PLC", 11.5, BoldTypeface, CreateSolid("#2DD4BF"), dpiScale), new Point(centerX, midFace.Y + 15.0));
        dc.DrawText(FormatText("CPU 14DI / 10DQ / 2AI (DC/DC/DC)", 8.2, BoldTypeface, CreateSolid("#E2E8F0"), dpiScale), new Point(centerX, midFace.Y + 31.5));

        string pwrInfo = plc.IsPowered
            ? $"24VDC OK  •  DI: {plc.Runtime.Di.Count(x => x)}/14  •  DQ: {plc.Runtime.Dq.Count(x => x)}/10"
            : "24VDC OFF  •  14 DI / 10 DQ / 2 AI";
        dc.DrawText(FormatText(pwrInfo, 7.8, MonoTypeface, CreateSolid(plc.IsPowered ? "#4ADE80" : "#94A3B8"), dpiScale), new Point(centerX, midFace.Y + 46.5));

        Rect ladderBtn = new(centerX, midFace.Bottom - 30.0, 204, 23.0);
        dc.DrawRoundedRectangle(CreateVerticalGradient("#009999", "#0F766E"), CreatePen("#5EEAD4", 1.15), ladderBtn, 4, 4);
        var btnFt = FormatText(LocalizationManager.Get("Str.Vis.PlcOpenLadder"), 8.6, BoldTypeface, Brushes.White, dpiScale);
        dc.DrawText(btnFt, new Point(ladderBtn.X + (ladderBtn.Width - btnFt.Width) / 2.0, ladderBtn.Y + (ladderBtn.Height - btnFt.Height) / 2.0));

        // 6. Khe cắm PROFINET / LAN RJ45 có 8 chân đồng vàng & 2 đèn LINK/ACT bên phải
        Rect rjBox = new(midFace.Right - 48, midFace.Y + 16.5, 38, midFace.Height - 23.0);
        dc.DrawRoundedRectangle(CreateSolid("#0B1120"), CreatePen("#475569", 1.0), rjBox, 4, 4);
        dc.DrawText(FormatText("PROFINET", 5.6, BoldTypeface, CreateSolid("#94A3B8"), dpiScale), new Point(rjBox.X + 3.5, rjBox.Y + 4.0));

        Rect rjJack = new(rjBox.X + 8, rjBox.Y + 16, 22, 19);
        dc.DrawRoundedRectangle(CreateSolid("#1E293B"), CreatePen("#94A3B8", 0.9), rjJack, 2, 2);
        // 8 chân tiếp xúc đồng vàng bên trong giắc RJ45
        IPen goldPin = CreatePen("#FACC15", 0.85);
        for (int g = 0; g < 6; g++)
        {
            double gx = rjJack.Left + 4.5 + g * 2.6;
            dc.DrawLine(goldPin, new Point(gx, rjJack.Top + 2.5), new Point(gx, rjJack.Top + 7.5));
        }

        // LED LINK (xanh) & ACT (vàng)
        dc.DrawEllipse(CreateSolid(plc.IsPowered ? "#22C55E" : "#334155"), null, new Point(rjBox.X + 12, rjBox.Bottom - 9.0), 2.6, 2.6);
        dc.DrawEllipse(CreateSolid(plc.IsDownloading ? "#F59E0B" : "#334155"), null, new Point(rjBox.Right - 12, rjBox.Bottom - 9.0), 2.6, 2.6);

        DrawSelectionOverlay(dc, plc, body, isSelected, isHovered);
        hitZones.Add(new ComponentHitZone(plc, ladderBtn, "PLC_OPEN_LADDER", AllowedInDesignMode: true));
    }

    private static void DrawPlcStatusLedRow(DrawingContext dc, Point ledCenter, string hex, bool lit, string label, double dpiScale)
    {
        if (lit && hex != "#334155")
            dc.DrawEllipse(CreateRadialGlow("#BB" + hex[1..], "#00" + hex[1..]), null, ledCenter, 9.5, 9.5);
        dc.DrawEllipse(CreateSolid(hex), CreatePen(lit ? "#F8FAFC" : "#475569", 0.9), ledCenter, 4.1, 4.1);
        var ft = FormatText(label, 7.4, BoldTypeface, CreateSolid("#CBD5E1"), dpiScale);
        dc.DrawText(ft, new Point(ledCenter.X + 8.5, ledCenter.Y - ft.Height / 2.0));
    }
}
