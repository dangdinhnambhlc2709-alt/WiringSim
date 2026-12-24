using System.Globalization;
using System.Windows;
using System.Windows.Media;
using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Components.Loads;
using WiringSim.Models.Components.Sources;
using WiringSim.Models.Enums;
using WiringSim.UI.Helpers;
using WiringSim.UI.Services;
using ThemeTokenCatalog = WiringSim.Core.Services.ThemeTokenCatalog;

namespace WiringSim.UI.Controls;

public readonly record struct ComponentHitZone(
    ElectricalComponent Component,
    Rect CanvasBounds,
    string ActionId,
    bool AllowedInDesignMode);

/// <summary>
/// Bộ dựng hình khối Vector WPF độ nét cao (partial class tách gọn theo 9 nhóm thiết bị):
/// - ComponentRenderer.Sources.cs (Nguồn DC/AC 1P/3P)
/// - ComponentRenderer.Breakers.cs (MCB 1P/3P, MCCB 3P)
/// - ComponentRenderer.Switches.cs (Cầu chì RT18, Cầu dao, Công tắc, Nút nhấn LA38/LED, E-Stop, Hành trình ME-8104)
/// - ComponentRenderer.Contactor.cs (Contactor LC1D/MC)
/// - ComponentRenderer.Relays.cs (Rơ-le trung gian MY2N/MY4N, Rơ-le nhiệt LRD, Timer H3CR, Timer xoay AH3-3)
/// - ComponentRenderer.Sensors.cs (4 Cảm biến công nghiệp, SMC D-A93, KSD301, Phao nước)
/// - ComponentRenderer.Meters.cs (Voltmeter, Ammeter, Biến dòng CT, Chuyển mạch KDE)
/// - ComponentRenderer.Loads.cs (Đèn báo pha, Bóng đèn E27, Động cơ 1P/3P/6P, Bàn trượt tuyến tính)
/// - ComponentRenderer.Automation.cs (Biến tần VFD, PLC công nghiệp 14DI/10DQ/2AI)
/// </summary>
public static partial class ComponentRenderer
{
    private readonly struct PenKey(string hex, double thickness) : IEquatable<PenKey>
    {
        public readonly string Hex = hex;
        public readonly double Thickness = thickness;
        public bool Equals(PenKey other) =>
            Thickness.Equals(other.Thickness) && StringComparer.OrdinalIgnoreCase.Equals(Hex, other.Hex);
        public override bool Equals(object? obj) => obj is PenKey other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(Hex), Thickness);
    }

    private readonly struct DashPenCacheKey(string hex, double thickness, bool isDot) : IEquatable<DashPenCacheKey>
    {
        public readonly string Hex = hex;
        public readonly double Thickness = thickness;
        public readonly bool IsDot = isDot;
        public bool Equals(DashPenCacheKey other) =>
            IsDot == other.IsDot && Thickness.Equals(other.Thickness) && StringComparer.OrdinalIgnoreCase.Equals(Hex, other.Hex);
        public override bool Equals(object? obj) => obj is DashPenCacheKey other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(Hex), Thickness, IsDot);
    }

    private readonly struct HexPairKey(string first, string second) : IEquatable<HexPairKey>
    {
        public readonly string First = first;
        public readonly string Second = second;
        public bool Equals(HexPairKey other) =>
            StringComparer.OrdinalIgnoreCase.Equals(First, other.First) &&
            StringComparer.OrdinalIgnoreCase.Equals(Second, other.Second);
        public override bool Equals(object? obj) => obj is HexPairKey other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(
            StringComparer.OrdinalIgnoreCase.GetHashCode(First),
            StringComparer.OrdinalIgnoreCase.GetHashCode(Second));
    }

    private readonly struct FormattedTextKey(
        string text,
        int fontSizeKey,
        Typeface typeface,
        bool hasArgb,
        uint argb,
        Brush? fallbackBrush,
        int dpiScaleKey) : IEquatable<FormattedTextKey>
    {
        public readonly string Text = text;
        public readonly int FontSizeKey = fontSizeKey;
        public readonly Typeface Typeface = typeface;
        public readonly bool HasArgb = hasArgb;
        public readonly uint Argb = argb;
        public readonly Brush? FallbackBrush = fallbackBrush;
        public readonly int DpiScaleKey = dpiScaleKey;

        public bool Equals(FormattedTextKey other) =>
            FontSizeKey == other.FontSizeKey &&
            DpiScaleKey == other.DpiScaleKey &&
            HasArgb == other.HasArgb &&
            Argb == other.Argb &&
            ReferenceEquals(FallbackBrush, other.FallbackBrush) &&
            StringComparer.Ordinal.Equals(Text, other.Text) &&
            Typeface.Equals(other.Typeface);

        public override bool Equals(object? obj) => obj is FormattedTextKey other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(
            StringComparer.Ordinal.GetHashCode(Text),
            FontSizeKey,
            Typeface.GetHashCode(),
            HasArgb ? (int)Argb : (FallbackBrush?.GetHashCode() ?? 0),
            DpiScaleKey);
    }

    private readonly struct ComponentTransformKey(int angle, bool flipH, bool flipV, int cx10, int cy10) : IEquatable<ComponentTransformKey>
    {
        public readonly int Angle = angle;
        public readonly bool FlipH = flipH;
        public readonly bool FlipV = flipV;
        public readonly int Cx10 = cx10;
        public readonly int Cy10 = cy10;

        public bool Equals(ComponentTransformKey other) =>
            Angle == other.Angle && FlipH == other.FlipH && FlipV == other.FlipV && Cx10 == other.Cx10 && Cy10 == other.Cy10;
        public override bool Equals(object? obj) => obj is ComponentTransformKey other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(Angle, FlipH, FlipV, Cx10, Cy10);
    }

    private readonly struct PartRotationKey(int halfDeg, int cx10, int cy10) : IEquatable<PartRotationKey>
    {
        public readonly int HalfDeg = halfDeg;
        public readonly int Cx10 = cx10;
        public readonly int Cy10 = cy10;

        public bool Equals(PartRotationKey other) =>
            HalfDeg == other.HalfDeg && Cx10 == other.Cx10 && Cy10 == other.Cy10;
        public override bool Equals(object? obj) => obj is PartRotationKey other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(HalfDeg, Cx10, Cy10);
    }

    private struct FormattedTextClockSlot
    {
        public FormattedTextKey Key;
        public FormattedText Value;
        public bool Referenced;
        public bool Occupied;
    }

    private struct ComponentTransformClockSlot
    {
        public ComponentTransformKey Key;
        public MatrixTransform Value;
        public bool Referenced;
        public bool Occupied;
    }

    private struct PartRotationClockSlot
    {
        public PartRotationKey Key;
        public MatrixTransform Value;
        public bool Referenced;
        public bool Occupied;
    }

    private const int MaxFormattedTextCacheEntries = 1024;
    private const int MaxTransformCacheEntries = 512;
    private const int MaxPartRotationCacheEntries = 4096;

    private static readonly Dictionary<string, SolidColorBrush> SolidBrushCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<PenKey, Pen> PenCache = new();
    private static readonly Dictionary<DashPenCacheKey, Pen> DashedPenCache = new();
    private static readonly Dictionary<string, Pen> AuxGlowPenCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<HexPairKey, string> AlphaHexCache = new();
    private static readonly Dictionary<HexPairKey, LinearGradientBrush> VerticalGradCache = new();
    private static readonly Dictionary<HexPairKey, LinearGradientBrush> HorizontalGradCache = new();
    private static readonly Dictionary<HexPairKey, RadialGradientBrush> RadialGlowCache = new();
    private static readonly Dictionary<FormattedTextKey, int> FormattedTextCache = new(MaxFormattedTextCacheEntries);
    private static readonly FormattedTextClockSlot[] FormattedTextClock = new FormattedTextClockSlot[MaxFormattedTextCacheEntries];
    private static int _formattedTextClockHand;
    private static readonly Dictionary<ComponentTransformKey, int> ComponentTransformCache = new(64);
    private static readonly ComponentTransformClockSlot[] ComponentTransformClock = new ComponentTransformClockSlot[MaxTransformCacheEntries];
    private static int _componentTransformClockHand;
    private static readonly Dictionary<PartRotationKey, int> PartRotationCache = new(256);
    private static readonly PartRotationClockSlot[] PartRotationClock = new PartRotationClockSlot[MaxPartRotationCacheEntries];
    private static int _partRotationClockHand;
    private static readonly List<ComponentHitZone> ScratchTransformHitZones = new(8);

    private static readonly DashStyle CachedDotDashStyle = CreateFrozenDashStyle([1.2, 2.4]);
    private static readonly DashStyle CachedStandardDashStyle = CreateFrozenDashStyle([4.0, 2.5]);

    private static DashStyle CreateFrozenDashStyle(double[] dashes)
    {
        var ds = new DashStyle(dashes, 0.0);
        ds.Freeze();
        return ds;
    }

    private static readonly Typeface UiTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface BoldTypeface = new(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Typeface MonoTypeface = new(new FontFamily("Consolas"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    private static readonly Brush BurnedBodyBrush = CreateVerticalGradient("#3B181E", "#1F0D12");
    private static Pen SelectedBorderPen => CreatePen(ThemeTokenCatalog.GetChromeTokens(ThemeManager.CanvasColors.IsDark)["AccentBlueBrush"], 2.4);
    private static Pen HoveredBorderPen => CreatePen(ThemeTokenCatalog.GetChromeTokens(ThemeManager.CanvasColors.IsDark)["AccentCyanBrush"], 1.9);
    private static Pen BurnedBorderPen => CreatePen(ThemeTokenCatalog.GetChromeTokens(ThemeManager.CanvasColors.IsDark)["DangerRedBrush"], 2.5);

    private static string WithAlpha(string hex, string alphaHex)
    {
        var key = new HexPairKey(hex, alphaHex);
        if (AlphaHexCache.TryGetValue(key, out var cached))
            return cached;

        string clean = hex.TrimStart('#');
        string result = clean.Length == 6
            ? $"#{alphaHex}{clean}"
            : (clean.Length == 8 ? $"#{alphaHex}{clean[2..]}" : hex);
        AlphaHexCache[key] = result;
        return result;
    }

    private static Pen GetBorderStatePen(bool isDark, bool isBurnedOut, bool isSelected, bool isHovered, string defaultBorderHex)
    {
        var tokens = ThemeTokenCatalog.GetChromeTokens(isDark);
        if (isBurnedOut) return CreatePen(tokens["DangerRedBrush"], 2.5);
        if (isSelected) return CreatePen(tokens["AccentBlueBrush"], 2.4);
        if (isHovered) return CreatePen(tokens["AccentCyanBrush"], 1.9);
        return CreatePen(defaultBorderHex, 1.5);
    }

    private static readonly Dictionary<string, Action<DrawingContext, ElectricalComponent, double, List<ComponentHitZone>>> CustomRenderers = new(StringComparer.OrdinalIgnoreCase);

    static ComponentRenderer()
    {
        ThemeManager.ThemeChanged += ClearFormattedTextCache;
        LocalizationManager.LanguageChanged += ClearFormattedTextCache;
    }

    public static void ClearFormattedTextCache()
    {
        FormattedTextCache.Clear();
        Array.Clear(FormattedTextClock, 0, FormattedTextClock.Length);
        _formattedTextClockHand = 0;
    }

    public static void RegisterCustomRenderer(
        string typeKey,
        Action<DrawingContext, ElectricalComponent, double, List<ComponentHitZone>> renderer)
    {
        CustomRenderers[typeKey] = renderer;
    }

    public static void DrawComponent(
        DrawingContext dc,
        ElectricalComponent comp,
        bool isSelected,
        bool isHovered,
        Terminal? hoveredTerminal,
        Terminal? activeWireStartTerminal,
        bool isSimulating,
        double dpiScale,
        List<ComponentHitZone> hitZones)
    {
        var theme = ThemeManager.CanvasColors;

        // Nút rẽ nhánh dây dẫn (Wire T-Junction): chỉ vẽ chấm tròn đặc cùng màu dây
        if (comp is WireJunctionComponent junc)
        {
            DrawWireJunctionDot(dc, junc, isSelected, isHovered, hoveredTerminal, activeWireStartTerminal, isSimulating, theme);
            return;
        }

        double padTop = 0, padBot = 0, padLeft = 0, padRight = 0;
        var terminals = comp.Terminals;
        for (int i = 0; i < terminals.Count; i++)
        {
            switch (terminals[i].Side)
            {
                case TerminalSide.Top: padTop = 6; break;
                case TerminalSide.Bottom: padBot = 6; break;
                case TerminalSide.Left: padLeft = 6; break;
                case TerminalSide.Right: padRight = 6; break;
            }
        }
        Rect bodyRect = new(comp.X + padLeft, comp.Y + padTop, comp.Width - padLeft - padRight, comp.Height - padTop - padBot);

        bool hasTransform = comp.RotationAngle != 0 || comp.IsFlippedHorizontal || comp.IsFlippedVertical;
        List<ComponentHitZone> targetHitZones;
        if (hasTransform)
        {
            ScratchTransformHitZones.Clear();
            targetHitZones = ScratchTransformHitZones;
        }
        else
        {
            targetHitZones = hitZones;
        }

        if (hasTransform)
        {
            double cx = comp.X + comp.Width / 2.0;
            double cy = comp.Y + comp.Height / 2.0;
            dc.PushTransform(GetOrCreateComponentTransform(comp.RotationAngle, comp.IsFlippedHorizontal, comp.IsFlippedVertical, cx, cy));
        }

        bool skipGenericCard = comp is LimitSwitchComponent or MicroSwitchComponent;
        if (!skipGenericCard)
        {
            Rect shadowRect = new(bodyRect.X + 2, bodyRect.Y + 3, bodyRect.Width, bodyRect.Height);
            dc.DrawRoundedRectangle(CreateSolid(theme.IsDark ? "#55000000" : "#221C1917"), null, shadowRect, 8, 8);

            Brush bodyFill = comp.IsBurnedOut
                ? BurnedBodyBrush
                : CreateVerticalGradient(theme.BodyTopHex, theme.BodyBottomHex);

            Pen borderPen = GetBorderStatePen(theme.IsDark, comp.IsBurnedOut, isSelected, isHovered, theme.BorderDefaultHex);

            dc.DrawRoundedRectangle(bodyFill, borderPen, bodyRect, 8, 8);
        }

        switch (comp)
        {
            case DcSourceComponent dcSrc:
                DrawDcSource(dc, dcSrc, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case Ac1PhaseSourceComponent ac1:
                DrawAc1PhaseSource(dc, ac1, bodyRect, theme, isSimulating, isSelected, isHovered, dpiScale);
                break;
            case Ac3PhaseSourceComponent ac3:
                DrawAc3PhaseSource(dc, ac3, bodyRect, theme, isSimulating, isSelected, isHovered, dpiScale);
                break;
            case Mcb1PhaseComponent mcb1:
                DrawMcb(dc, mcb1, mcb1.IsOn, mcb1.IsTripped, poles: 2, isThreePhase: false, mcb1.CurveType, mcb1.RatedAmps, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case Mcb3PhaseComponent mcb3:
                DrawMcb(dc, mcb3, mcb3.IsOn, mcb3.IsTripped, poles: 3, isThreePhase: true, mcb3.CurveType, mcb3.RatedAmps, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case MccbComponent mccb:
                DrawMccb(dc, mccb, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case SwitchComponent sw:
                DrawSwitch(dc, sw, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case PushButtonComponent pb:
                DrawPushButton(dc, pb, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case IlluminatedPushButtonComponent ipb:
                DrawIlluminatedPushButton(dc, ipb, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case EmergencyStopComponent estop:
                DrawEmergencyStop(dc, estop, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case FuseComponent fuse:
                DrawFuse(dc, fuse, bodyRect, theme, isSelected, isHovered, dpiScale);
                break;
            case KnifeSwitchComponent knife:
                DrawKnifeSwitch(dc, knife, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case CamSwitchComponent cam:
                DrawCamSwitch(dc, cam, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case LimitSwitchComponent ls:
                DrawLimitSwitch(dc, ls, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case MicroSwitchComponent ms:
                DrawMicroSwitch(dc, ms, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case VfdComponent vfd:
                DrawVfd(dc, vfd, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case PlcControllerComponent plc:
                DrawPlcController(dc, plc, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case ContactorComponent km:
                DrawContactor(dc, km, bodyRect, theme, isSelected, isHovered, dpiScale);
                break;
            case IntermediateRelayComponent my:
                DrawIntermediateRelay(dc, my, bodyRect, theme, isSelected, isHovered, dpiScale);
                break;
            case ThermalOverloadRelayComponent rn:
                DrawThermalRelay(dc, rn, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case TimerOnDelayComponent timer:
                DrawTimerH3Cr(dc, timer, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case RotaryTimerAh3Component ah3:
                DrawRotaryTimerAh3(dc, ah3, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case IndustrialSensorComponent sensor:
                DrawIndustrialSensor(dc, sensor, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case CylinderReedSwitchComponent reed:
                DrawCylinderReedSwitch(dc, reed, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case ThermalSwitchComponent thermSw:
                DrawThermalSwitch(dc, thermSw, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case FloatSwitchComponent floatSw:
                DrawFloatSwitch(dc, floatSw, bodyRect, theme, isSelected, isHovered, dpiScale, targetHitZones);
                break;
            case VoltmeterComponent vm:
                DrawPanelMeter(dc, vm, bodyRect, "V", vm.MeasureKind, vm.GetRangeSpec().Label, vm.DisplayStyle,
                    vm.MeasuredVoltage, vm.GetRangeSpec().MaxVolts, vm.IsOverRange, vm.NeedleRatio, "#38BDF8", theme, isSelected, isHovered, dpiScale);
                break;
            case AmmeterComponent am:
                DrawPanelMeter(dc, am, bodyRect, "A", am.MeasureKind, am.GetRangeSpec().Label, am.DisplayStyle,
                    am.DisplayedAmps, am.GetRangeSpec().MaxDisplayAmps, am.IsOverRange, am.NeedleRatio, "#F472B6", theme, isSelected, isHovered, dpiScale);
                break;
            case CurrentTransformerComponent ct:
                DrawCurrentTransformer(dc, ct, bodyRect, theme, isSelected, isHovered, dpiScale);
                break;
            case PilotLightComponent pilot:
                DrawPilotLight(dc, pilot, bodyRect, theme, isSelected, isHovered, dpiScale);
                break;
            case ResidentialLampComponent lamp:
                DrawResidentialLamp(dc, lamp, bodyRect, theme, isSelected, isHovered, dpiScale);
                break;
            case Motor1PhaseComponent m1:
                DrawMotor1Phase(dc, m1, bodyRect, theme, isSelected, isHovered, dpiScale);
                break;
            case MotorLinearTrackComponent track:
                DrawMotorLinearTrack(dc, track, bodyRect, theme, isSelected, isHovered, dpiScale);
                break;
            case Motor3PhaseBaseComponent m3:
                DrawMotor3Phase(dc, m3, bodyRect, theme, isSelected, isHovered, dpiScale);
                break;
            default:
                if (CustomRenderers.TryGetValue(comp.TypeKey, out var custom))
                    custom(dc, comp, dpiScale, targetHitZones);
                else
                    DrawGenericModularBlock(dc, comp, bodyRect, theme, dpiScale);
                break;
        }

        if (hasTransform)
        {
            dc.Pop();
            for (int i = 0; i < targetHitZones.Count; i++)
            {
                var z = targetHitZones[i];
                hitZones.Add(z with { CanvasBounds = comp.TransformCanvasRectBySelf(z.CanvasBounds.FromWpf()).ToWpf() });
            }
            ScratchTransformHitZones.Clear();
        }

        // Nhãn tên thiết bị & cảnh báo cháy luôn vẽ ngoài phép xoay/lật để chữ đứng thẳng, dễ đọc
        Rect visualBounds = comp.GetVisualBounds().ToWpf();
        DrawComponentNameTag(dc, comp, visualBounds, theme, dpiScale);

        if (comp.IsBurnedOut)
        {
            string burnKey = comp switch
            {
                ITwoWireSensorDevice { IsTwoWireActiveMode: true, IsDamaged: true } => "Str.Vis.Damaged",
                PilotLightComponent or ResidentialLampComponent or IlluminatedPushButtonComponent => "Str.Vis.BurnedLamp",
                IndustrialSensorComponent => "Str.Vis.BurnedSensor",
                _ => "Str.Vis.BurnedCoil"
            };
            DrawBurnoutBadge(dc, visualBounds, LocalizationManager.Get(burnKey), dpiScale);
        }

        foreach (var term in comp.Terminals)
        {
            DrawTerminal(dc, term, term == hoveredTerminal, term == activeWireStartTerminal, isSimulating, theme);
        }
    }

    // =========================================================================
    // CÁC HÀM PHỤ TRỢ DÙNG CHUNG CHO TOÀN BỘ PARTIAL RENDERERS
    // =========================================================================

    private static void DrawSelectionOverlay(DrawingContext dc, ElectricalComponent comp, Rect body, bool isSelected, bool isHovered)
    {
        if (!comp.IsBurnedOut && !isSelected && !isHovered) return;
        var theme = ThemeManager.CanvasColors;
        Pen pen = GetBorderStatePen(theme.IsDark, comp.IsBurnedOut, isSelected, isHovered, theme.BorderDefaultHex);
        dc.DrawRoundedRectangle(null, pen, body, 8, 8);
    }

    private static void DrawBurnoutBadge(DrawingContext dc, Rect body, string text, double dpiScale)
    {
        var ft = FormatText(text, 9.2, BoldTypeface, Brushes.White, dpiScale);
        double w = Math.Min(body.Width - 6, ft.Width + 12);
        Rect badge = new(body.X + (body.Width - w) / 2.0, body.Y + (body.Height - 20) / 2.0, w, 20);
        dc.DrawRoundedRectangle(CreateSolid("#F0B91C1C"), CreatePen("#FEF08A", 1.5), badge, 4, 4);
        dc.DrawText(ft, new Point(body.X + (body.Width - ft.Width) / 2.0, badge.Y + 2.5));
    }

    private static void DrawSupplyMismatchPill(DrawingContext dc, Rect body, RatedSupplyStatus status, double dpiScale)
    {
        if (status is not (RatedSupplyStatus.WrongCurrentKind or RatedSupplyStatus.Undervoltage))
            return;

        string msg = status == RatedSupplyStatus.WrongCurrentKind
            ? LocalizationManager.Get("Str.Vis.WrongKind")
            : LocalizationManager.Get("Str.Vis.LowVolt");
        var ft = FormatText(msg, 8.2, BoldTypeface, CreateSolid("#FDE047"), dpiScale);
        Rect pill = new(body.Right - ft.Width - 12, body.Top + 4, ft.Width + 8, 15);
        dc.DrawRoundedRectangle(CreateSolid("#DD78350F"), CreatePen("#F59E0B", 1.0), pill, 3, 3);
        dc.DrawText(ft, new Point(pill.X + 4, pill.Y + 1));
    }

    private static void DrawComponentNameTag(DrawingContext dc, ElectricalComponent comp, Rect visualBounds, CanvasThemeColors theme, double dpiScale)
    {
        var ft = FormatText(comp.DisplayName, 10.5, BoldTypeface, CreateSolid(theme.NameTagTextHex), dpiScale);

        bool topHasTerminals = false;
        bool leftHasTerminals = false;
        var terms = comp.Terminals;
        for (int i = 0; i < terms.Count; i++)
        {
            var side = terms[i].EffectiveSide;
            if (side == TerminalSide.Top) topHasTerminals = true;
            else if (side == TerminalSide.Left) leftHasTerminals = true;
        }

        if (!topHasTerminals)
        {
            double labelX = visualBounds.X + (visualBounds.Width - ft.Width) / 2.0;
            double labelY = visualBounds.Top - 21;
            Rect tagBg = new(labelX - 5, labelY - 1, ft.Width + 10, 18);
            dc.DrawRoundedRectangle(CreateSolid(theme.NameTagBgHex), CreatePen(theme.BorderDefaultHex, 0.9), tagBg, 4, 4);
            dc.DrawText(ft, new Point(labelX, labelY + 1));
        }
        else if (!leftHasTerminals)
        {
            Rect tagBg = new(visualBounds.X - ft.Width - 14, visualBounds.Y + (visualBounds.Height - 19) / 2.0, ft.Width + 10, 19);
            dc.DrawRoundedRectangle(CreateSolid(theme.NameTagBgHex), CreatePen(theme.BorderDefaultHex, 1.0), tagBg, 4, 4);
            dc.DrawText(ft, new Point(tagBg.X + 5, tagBg.Y + 2));
        }
        else
        {
            Rect tagBg = new(visualBounds.X + (visualBounds.Width - ft.Width - 10) / 2.0, visualBounds.Bottom + 5, ft.Width + 10, 19);
            dc.DrawRoundedRectangle(CreateSolid(theme.NameTagBgHex), CreatePen(theme.BorderDefaultHex, 1.0), tagBg, 4, 4);
            dc.DrawText(ft, new Point(tagBg.X + 5, tagBg.Y + 2));
        }
    }

    private static void DrawWireJunctionDot(
        DrawingContext dc,
        WireJunctionComponent junc,
        bool isSelected,
        bool isHovered,
        Terminal? hoveredTerminal,
        Terminal? activeWireStartTerminal,
        bool isSimulating,
        CanvasThemeColors theme)
    {
        Point p = new(junc.NodeTerminal.CanvasX, junc.NodeTerminal.CanvasY);
        var (baseHex, brightHex, glowHex) = WiringCanvasControl.GetWirePaletteColors(junc.DotColorPreset, theme.IsDark);

        bool isHot = isSimulating && junc.NodeTerminal.IsEnergized;
        bool isActive = isHovered || hoveredTerminal == junc.NodeTerminal || activeWireStartTerminal == junc.NodeTerminal;
        string accentBlueHex = ThemeTokenCatalog.GetChromeTokens(theme.IsDark)["AccentBlueBrush"];

        if (isHot)
            dc.DrawEllipse(CreateRadialGlow(glowHex, "#00000000"), null, p, 12, 12);
        else if (isSelected || isActive)
            dc.DrawEllipse(CreateRadialGlow(WithAlpha(accentBlueHex, "88"), WithAlpha(accentBlueHex, "00")), null, p, 12, 12);

        double radius = isActive || isSelected ? 6.4 : 5.4;
        string fillHex = isHot ? brightHex : (theme.IsDark ? brightHex : theme.NameTagTextHex);
        Pen? ringPen = isSelected || isActive
            ? CreatePen(accentBlueHex, 1.8)
            : CreatePen(theme.CanvasBgHex, 1.2);

        dc.DrawEllipse(CreateSolid(fillHex), ringPen, p, radius, radius);
    }

    private static Pen GetOrCreateAuxGlowPen(string colorHex)
    {
        if (AuxGlowPenCache.TryGetValue(colorHex, out var cached))
            return cached;

        string glowHex = colorHex.Length == 7 && colorHex[0] == '#'
            ? string.Concat("#55", colorHex.AsSpan(1))
            : colorHex;
        var pen = CreatePen(glowHex, 4.5);
        AuxGlowPenCache[colorHex] = pen;
        return pen;
    }

    private static void DrawAuxPairColumn(DrawingContext dc, double x, Rect body, bool closed, string title, string colorHex, double dpiScale)
    {
        dc.DrawLine(CreatePen("#64748B", 1.3), new Point(x, body.Top + 3), new Point(x, body.Top + 26));
        dc.DrawLine(CreatePen("#64748B", 1.3), new Point(x, body.Bottom - 22), new Point(x, body.Bottom - 3));

        Point pTop = new(x, body.Top + 26);
        Point pBot = new(x, body.Bottom - 22);
        Point pTip = closed ? pBot : new Point(x + 8, pBot.Y - 4);

        if (closed)
            dc.DrawLine(GetOrCreateAuxGlowPen(colorHex), pTop, pTip);
        dc.DrawLine(CreatePen(closed ? colorHex : "#64748B", 2.2), pTop, pTip);
        dc.DrawEllipse(CreateSolid(closed ? colorHex : "#94A3B8"), null, pTop, 2.2, 2.2);
        dc.DrawEllipse(CreateSolid(closed ? colorHex : "#64748B"), null, pBot, 2.2, 2.2);

        var ft = FormatText(title, 7.2, BoldTypeface, CreateSolid(colorHex), dpiScale);
        dc.DrawText(ft, new Point(x - ft.Width / 2.0, body.Top + 7));
    }

    private static void DrawPinLabel(DrawingContext dc, double cx, double y, string text, string hex, double dpiScale)
    {
        var ft = FormatText(text, 7.4, BoldTypeface, CreateSolid(hex), dpiScale);
        dc.DrawText(ft, new Point(cx - ft.Width / 2.0, y));
    }

    private static void DrawSensorPinTag(DrawingContext dc, double cx, double y, string label, string hex, double dpiScale)
    {
        var ft = FormatText(label, 8.2, BoldTypeface, CreateSolid(hex), dpiScale);
        dc.DrawText(ft, new Point(cx - ft.Width / 2.0, y));
    }

    private static void DrawGenericModularBlock(DrawingContext dc, ElectricalComponent comp, Rect body, CanvasThemeColors theme, double dpiScale)
    {
        string accentBlueHex = ThemeTokenCatalog.GetChromeTokens(theme.IsDark)["AccentBlueBrush"];
        var title = FormatText(comp.TypeKey, 11, BoldTypeface, CreateSolid(accentBlueHex), dpiScale);
        dc.DrawText(title, new Point(body.X + (body.Width - title.Width) / 2, body.Y + body.Height / 2 - 8));
        foreach (var t in comp.Terminals)
        {
            double ty = t.Side == TerminalSide.Top ? body.Top + 4 : body.Bottom - 16;
            var ft = FormatText(t.Name, 8.5, BoldTypeface, CreateSolid(theme.SubTextHex), dpiScale);
            dc.DrawText(ft, new Point(comp.X + t.RelX - ft.Width / 2, ty));
        }
    }

    private static void DrawTerminal(DrawingContext dc, Terminal term, bool isHovered, bool isWireStart, bool isSimulating, CanvasThemeColors theme)
    {
        Point pos = new(term.CanvasX, term.CanvasY);
        var tokens = ThemeTokenCatalog.GetChromeTokens(theme.IsDark);
        string cyanHex = tokens["AccentCyanBrush"];
        string blueHex = tokens["AccentBlueBrush"];

        if (isWireStart)
            dc.DrawEllipse(CreateRadialGlow(WithAlpha(cyanHex, "AA"), WithAlpha(cyanHex, "00")), null, pos, 14, 14);
        else if (isHovered)
            dc.DrawEllipse(CreateRadialGlow(WithAlpha(blueHex, "88"), WithAlpha(blueHex, "00")), null, pos, 12, 12);
        else if (isSimulating && term.IsEnergized)
            dc.DrawEllipse(CreateRadialGlow("#66FACC15", "#00FACC15"), null, pos, 10, 10);

        string fillHex = isWireStart
            ? cyanHex
            : (isHovered ? blueHex : (isSimulating && term.IsEnergized ? "#FBBF24" : (theme.IsDark ? "#D6CFC5" : "#9F968B")));

        string ringHex = isWireStart || isHovered ? blueHex : theme.InsetPanelHex;
        double radius = isHovered || isWireStart ? 6.5 : 5.3;

        dc.DrawEllipse(CreateSolid(fillHex), CreatePen(ringHex, 1.5), pos, radius, radius);
        dc.DrawLine(CreatePen(theme.InsetPanelHex, 1.1), new Point(pos.X - 2.5, pos.Y - 2.5), new Point(pos.X + 2.5, pos.Y + 2.5));
    }

    private static void DrawMiniStepButton(DrawingContext dc, Rect rect, string text, double dpiScale)
    {
        dc.DrawRoundedRectangle(CreateSolid("#1E293B"), CreatePen("#475569", 1.0), rect, 4, 4);
        var ft = FormatText(text, 9.0, BoldTypeface, CreateSolid("#E2E8F0"), dpiScale);
        dc.DrawText(ft, new Point(rect.X + (rect.Width - ft.Width) / 2, rect.Y + (rect.Height - ft.Height) / 2));
    }

    private static MatrixTransform GetOrCreateComponentTransform(int angle, bool flipH, bool flipV, double cx, double cy)
    {
        int cx10 = (int)Math.Round(cx * 10.0);
        int cy10 = (int)Math.Round(cy * 10.0);
        var key = new ComponentTransformKey(angle, flipH, flipV, cx10, cy10);
        if (ComponentTransformCache.TryGetValue(key, out int hitSlot))
        {
            ComponentTransformClock[hitSlot].Referenced = true;
            return ComponentTransformClock[hitSlot].Value;
        }

        var m = Matrix.Identity;
        if (flipH || flipV)
            m.ScaleAt(flipH ? -1.0 : 1.0, flipV ? -1.0 : 1.0, cx, cy);
        if (angle != 0)
            m.RotateAt(angle, cx, cy);

        var mt = new MatrixTransform(m);
        mt.Freeze();

        int slot = AcquireComponentTransformClockSlot();
        ref var entry = ref ComponentTransformClock[slot];
        if (entry.Occupied)
            ComponentTransformCache.Remove(entry.Key);
        entry.Key = key;
        entry.Value = mt;
        entry.Referenced = true;
        entry.Occupied = true;
        ComponentTransformCache[key] = slot;
        return mt;
    }

    private static Transform GetCachedRotateTransform(double angleDegrees, double centerX, double centerY)
    {
        double norm = angleDegrees % 360.0;
        if (norm < 0.0) norm += 360.0;
        int halfDeg = (int)Math.Round(norm * 2.0) % 720;
        if (halfDeg == 0)
            return MatrixTransform.Identity;

        int cx10 = (int)Math.Round(centerX * 10.0);
        int cy10 = (int)Math.Round(centerY * 10.0);
        var key = new PartRotationKey(halfDeg, cx10, cy10);
        if (PartRotationCache.TryGetValue(key, out int hitSlot))
        {
            PartRotationClock[hitSlot].Referenced = true;
            return PartRotationClock[hitSlot].Value;
        }

        var m = Matrix.Identity;
        m.RotateAt(halfDeg * 0.5, centerX, centerY);
        var mt = new MatrixTransform(m);
        mt.Freeze();

        int slot = AcquirePartRotationClockSlot();
        ref var entry = ref PartRotationClock[slot];
        if (entry.Occupied)
            PartRotationCache.Remove(entry.Key);
        entry.Key = key;
        entry.Value = mt;
        entry.Referenced = true;
        entry.Occupied = true;
        PartRotationCache[key] = slot;
        return mt;
    }

    private static int AcquireFormattedTextClockSlot()
    {
        int n = FormattedTextClock.Length;
        for (int step = 0; step < n * 2; step++)
        {
            int idx = _formattedTextClockHand;
            _formattedTextClockHand = (idx + 1) % n;

            ref var slot = ref FormattedTextClock[idx];
            if (!slot.Occupied || !slot.Referenced)
                return idx;

            slot.Referenced = false;
        }

        int fallback = _formattedTextClockHand;
        _formattedTextClockHand = (fallback + 1) % n;
        return fallback;
    }

    private static int AcquireComponentTransformClockSlot()
    {
        int n = ComponentTransformClock.Length;
        for (int step = 0; step < n * 2; step++)
        {
            int idx = _componentTransformClockHand;
            _componentTransformClockHand = (idx + 1) % n;

            ref var slot = ref ComponentTransformClock[idx];
            if (!slot.Occupied || !slot.Referenced)
                return idx;

            slot.Referenced = false;
        }

        int fallback = _componentTransformClockHand;
        _componentTransformClockHand = (fallback + 1) % n;
        return fallback;
    }

    private static int AcquirePartRotationClockSlot()
    {
        int n = PartRotationClock.Length;
        for (int step = 0; step < n * 2; step++)
        {
            int idx = _partRotationClockHand;
            _partRotationClockHand = (idx + 1) % n;

            ref var slot = ref PartRotationClock[idx];
            if (!slot.Occupied || !slot.Referenced)
                return idx;

            slot.Referenced = false;
        }

        int fallback = _partRotationClockHand;
        _partRotationClockHand = (fallback + 1) % n;
        return fallback;
    }

    public static FormattedText FormatText(string text, double fontSize, Typeface typeface, Brush brush, double dpiScale) =>
        FormatText(text, fontSize, typeface, brush, dpiScale, cacheable: true);

    public static FormattedText FormatText(string text, double fontSize, Typeface typeface, Brush brush, double dpiScale, bool cacheable)
    {
        text ??= string.Empty;
        if (!cacheable)
        {
            return new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, fontSize, brush, dpiScale);
        }

        int fontSizeKey = (int)Math.Round(fontSize * 100.0);
        int dpiScaleKey = (int)Math.Round(dpiScale * 1000.0);

        bool hasArgb = false;
        uint argb = 0;
        Brush? fallbackBrush = null;
        if (brush is SolidColorBrush scb)
        {
            Color c = scb.Color;
            hasArgb = true;
            argb = ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;
        }
        else
        {
            fallbackBrush = brush;
        }

        var key = new FormattedTextKey(text, fontSizeKey, typeface, hasArgb, argb, fallbackBrush, dpiScaleKey);
        if (FormattedTextCache.TryGetValue(key, out int hitSlot))
        {
            FormattedTextClock[hitSlot].Referenced = true;
            return FormattedTextClock[hitSlot].Value;
        }

        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, fontSize, brush, dpiScale);
        int slot = AcquireFormattedTextClockSlot();
        ref var entry = ref FormattedTextClock[slot];
        if (entry.Occupied)
            FormattedTextCache.Remove(entry.Key);
        entry.Key = key;
        entry.Value = ft;
        entry.Referenced = true;
        entry.Occupied = true;
        FormattedTextCache[key] = slot;
        return ft;
    }

    public static SolidColorBrush CreateSolid(string hex)
    {
        if (SolidBrushCache.TryGetValue(hex, out var cached))
            return cached;
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!);
        b.Freeze();
        SolidBrushCache[hex] = b;
        return b;
    }

    public static Pen CreatePen(string hex, double thickness)
    {
        var key = new PenKey(hex, thickness);
        if (PenCache.TryGetValue(key, out var cached))
            return cached;
        var p = new Pen(CreateSolid(hex), thickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        p.Freeze();
        PenCache[key] = p;
        return p;
    }

    internal static Pen CreateDashedPen(string hex, double thickness, bool isDot = false)
    {
        var key = new DashPenCacheKey(hex, thickness, isDot);
        if (DashedPenCache.TryGetValue(key, out var cached))
            return cached;
        var p = new Pen(CreateSolid(hex), thickness)
        {
            DashStyle = isDot ? CachedDotDashStyle : CachedStandardDashStyle,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            DashCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        p.Freeze();
        DashedPenCache[key] = p;
        return p;
    }

    private static LinearGradientBrush CreateVerticalGradient(string topHex, string bottomHex)
    {
        var key = new HexPairKey(topHex, bottomHex);
        if (VerticalGradCache.TryGetValue(key, out var cached))
            return cached;
        var g = new LinearGradientBrush(
            (Color)ColorConverter.ConvertFromString(topHex)!,
            (Color)ColorConverter.ConvertFromString(bottomHex)!,
            90.0);
        g.Freeze();
        VerticalGradCache[key] = g;
        return g;
    }

    private static LinearGradientBrush CreateHorizontalGradient(string leftHex, string rightHex)
    {
        var key = new HexPairKey(leftHex, rightHex);
        if (HorizontalGradCache.TryGetValue(key, out var cached))
            return cached;
        var g = new LinearGradientBrush(
            (Color)ColorConverter.ConvertFromString(leftHex)!,
            (Color)ColorConverter.ConvertFromString(rightHex)!,
            0.0);
        g.Freeze();
        HorizontalGradCache[key] = g;
        return g;
    }

    /// <summary>
    /// Vẽ chi tiết hốc bắt vít &amp; đầu ốc vít kim loại 4 cạnh (Phillips) có tạo khối 3D và ánh kim sắc nét.
    /// </summary>
    private static void DrawMetallicScrewHead(DrawingContext dc, Point center, double screwRadius, double wellRadius, bool darkHousing)
    {
        dc.DrawEllipse(
            CreateSolid(darkHousing ? "#090D14" : "#1E293B"),
            CreatePen(darkHousing ? "#475569" : "#94A3B8", 0.9),
            center, wellRadius, wellRadius);

        dc.DrawEllipse(
            CreateVerticalGradient("#F8FAFC", "#64748B"),
            CreatePen("#334155", 0.85),
            center, screwRadius, screwRadius);

        dc.DrawEllipse(
            null,
            CreatePen("#66FFFFFF", 0.65),
            new Point(center.X - 0.3, center.Y - 0.3),
            Math.Max(1.0, screwRadius - 1.1),
            Math.Max(1.0, screwRadius - 1.1));

        double arm = screwRadius * 0.62;
        Pen slotShadow = CreatePen("#1E293B", Math.Clamp(screwRadius * 0.28, 1.0, 1.6));
        Pen slotCatch = CreatePen("#99F1F5F9", 0.65);

        dc.DrawLine(slotCatch, new Point(center.X - arm + 0.4, center.Y + 0.65), new Point(center.X + arm + 0.4, center.Y + 0.65));
        dc.DrawLine(slotCatch, new Point(center.X + 0.65, center.Y - arm + 0.4), new Point(center.X + 0.65, center.Y + arm + 0.4));

        dc.DrawLine(slotShadow, new Point(center.X - arm, center.Y), new Point(center.X + arm, center.Y));
        dc.DrawLine(slotShadow, new Point(center.X, center.Y - arm), new Point(center.X, center.Y + arm));

        dc.DrawEllipse(CreateSolid("#0F172A"), null, center, Math.Max(0.7, screwRadius * 0.2), Math.Max(0.7, screwRadius * 0.2));
    }

    public static RadialGradientBrush CreateRadialGlow(string centerHex, string edgeHex)
    {
        var key = new HexPairKey(centerHex, edgeHex);
        if (RadialGlowCache.TryGetValue(key, out var cached))
            return cached;
        var g = new RadialGradientBrush(
            (Color)ColorConverter.ConvertFromString(centerHex)!,
            (Color)ColorConverter.ConvertFromString(edgeHex)!);
        g.Freeze();
        RadialGlowCache[key] = g;
        return g;
    }
}
