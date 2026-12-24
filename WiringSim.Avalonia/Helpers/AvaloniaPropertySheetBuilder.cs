using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using WiringSim.Avalonia.Controls;
using WiringSim.Avalonia.Services;
using WiringSim.Core.Services;
using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Components.Loads;
using WiringSim.Models.Components.Sources;
using WiringSim.Models.Enums;
using WiringSim.Simulation;

namespace WiringSim.Avalonia.Helpers;

/// <summary>
/// Các callback nối giữa bảng thuộc tính ấn-giữ trên Mobile (DevicePropertySheetOverlay)
/// với AvaloniaWiringCanvas và MainView.
/// </summary>
public sealed record PropertySheetCallbacks(
    Action PushUndo,
    Action<string, bool> CommitChange,
    Action CloseSheet,
    Action DeleteSelected,
    Action<VfdComponent>? OpenVfdKeypad = null,
    Action<PlcControllerComponent, bool>? OpenPlcLadder = null,
    Action<WireModel, Point>? StartWireBranch = null,
    Action<WireModel, Point>? AddWireWaypoint = null,
    Action<WireModel, Point>? RemoveNearestWireWaypoint = null,
    Action<WireModel>? ResetWireAutoRoute = null,
    Action<WireModel>? DeleteWire = null);

/// <summary>
/// Xây dựng nội dung Bottom-Sheet chỉnh thuộc tính &amp; thao tác nhanh khi ấn giữ trên Mobile/Avalonia:
/// - Parity 1:1 với ContextMenuBuilder.cs (thao tác chung + dây dẫn + đủ 33 nhánh / 24 nhóm thiết bị).
/// - 100% đồng bộ Theme Warm Drafting Light / Warm Dark từ ThemeTokenCatalog (WCAG 2.1 AA, 0 mã hex cấm).
/// - 100% tái sử dụng khóa i18n sẵn có qua LocalizationManager + SanitizeDisplayLabel (0 sửa JSON, 0 chuỗi isVi ?).
/// - Đổi nhãn thiết bị và Thời gian tùy chỉnh Timer/AH3 dùng TextBox inline ngay trong sheet (DEV-18).
/// </summary>
public static class AvaloniaPropertySheetBuilder
{
    private const double TouchButtonMinHeight = 42.0;

    public static Control BuildComponentSheetContent(
        ElectricalComponent comp,
        AppMode currentMode,
        PropertySheetCallbacks callbacks)
    {
        bool isDesign = currentMode == AppMode.Design;
        var palette = ResolveSheetPalette();

        var root = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 10
        };

        // 1. Tiêu đề thiết bị (dùng TypeKey thật trên ElectricalComponent, fallback tên kiểu)
        string typeLabel = !string.IsNullOrWhiteSpace(comp.TypeKey) ? comp.TypeKey : comp.GetType().Name;
        root.Children.Add(CreateTitleHeader(
            SanitizeDisplayLabel($"{comp.DisplayName}  ({typeLabel})"),
            palette));

        // 2. Sửa cháy / thay mới cảm biến (hoạt động cả Design & Simulation)
        if (comp.IsBurnedOut)
        {
            string repairKey = comp is ITwoWireSensorDevice { IsTwoWireActiveMode: true }
                ? "Str.Menu.RepairSensor"
                : "Str.Menu.RepairBurnout";

            var repairBtn = CreateActionButton(
                SanitizeDisplayLabel(LocalizationManager.Get(repairKey)),
                palette.SuccessFill,
                Brushes.White,
                palette.SuccessBorder,
                enabled: true,
                onClick: () =>
                {
                    callbacks.PushUndo();
                    if (comp is ITwoWireSensorDevice tw)
                        tw.RepairDevice();
                    else
                        comp.RepairBurnout();
                    callbacks.CloseSheet();
                    callbacks.CommitChange(
                        SanitizeDisplayLabel(LocalizationManager.Format("Str.Status.UpdatedProp", comp.DisplayName, "OK")),
                        false);
                });
            root.Children.Add(repairBtn);
        }

        // 3. Thuộc tính đặc thù thiết bị (đặt ngay dưới tiêu đề, trên Rotate/Flip & Rename giống PC WPF — INFO-L3a-4)
        int countBeforeSpecific = root.Children.Count;
        AppendDeviceSpecificControls(root, comp, isDesign, palette, callbacks);
        if (root.Children.Count > countBeforeSpecific)
            root.Children.Add(CreateDivider(palette));

        // 4. Biến đổi hình học: Xoay CW/CCW & Lật ngang/dọc (chỉ Design)
        root.Children.Add(CreateSectionLabel(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Transform")), palette));

        var transformGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 8,
            RowSpacing = 8
        };

        var btnCw = CreateSecondaryButton(
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.RotateCW")),
            palette,
            isActive: false,
            enabled: isDesign,
            onClick: () =>
            {
                callbacks.PushUndo();
                comp.RotateCW();
                callbacks.CommitChange(
                    SanitizeDisplayLabel(LocalizationManager.Format("Str.Status.UpdatedProp", comp.DisplayName, $"{comp.RotationAngle}°")),
                    true);
            });
        Grid.SetRow(btnCw, 0);
        Grid.SetColumn(btnCw, 0);

        var btnCcw = CreateSecondaryButton(
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.RotateCCW")),
            palette,
            isActive: false,
            enabled: isDesign,
            onClick: () =>
            {
                callbacks.PushUndo();
                comp.RotateCCW();
                callbacks.CommitChange(
                    SanitizeDisplayLabel(LocalizationManager.Format("Str.Status.UpdatedProp", comp.DisplayName, $"{comp.RotationAngle}°")),
                    true);
            });
        Grid.SetRow(btnCcw, 0);
        Grid.SetColumn(btnCcw, 1);

        var btnFlipH = CreateSecondaryButton(
            FormatCheckLabel(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.FlipH")), comp.IsFlippedHorizontal),
            palette,
            isActive: comp.IsFlippedHorizontal,
            enabled: isDesign,
            onClick: () =>
            {
                callbacks.PushUndo();
                comp.FlipHorizontal();
                callbacks.CommitChange(
                    SanitizeDisplayLabel(LocalizationManager.Format("Str.Status.UpdatedProp", comp.DisplayName, "FlipH")),
                    true);
            });
        Grid.SetRow(btnFlipH, 1);
        Grid.SetColumn(btnFlipH, 0);

        var btnFlipV = CreateSecondaryButton(
            FormatCheckLabel(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.FlipV")), comp.IsFlippedVertical),
            palette,
            isActive: comp.IsFlippedVertical,
            enabled: isDesign,
            onClick: () =>
            {
                callbacks.PushUndo();
                comp.FlipVertical();
                callbacks.CommitChange(
                    SanitizeDisplayLabel(LocalizationManager.Format("Str.Status.UpdatedProp", comp.DisplayName, "FlipV")),
                    true);
            });
        Grid.SetRow(btnFlipV, 1);
        Grid.SetColumn(btnFlipV, 1);

        transformGrid.Children.Add(btnCw);
        transformGrid.Children.Add(btnCcw);
        transformGrid.Children.Add(btnFlipH);
        transformGrid.Children.Add(btnFlipV);
        root.Children.Add(transformGrid);

        // 5. Đổi nhãn thiết bị inline (DEV-18 — không mở modal chồng modal; lưu oldName trước khi gán — INFO-L3a-3)
        root.Children.Add(CreateSectionLabel(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.RenameTitle")), palette));
        var renameRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 8
        };
        var renameBox = new TextBox
        {
            Text = comp.DisplayName,
            Watermark = SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.RenamePrompt", comp.DisplayName)),
            MinHeight = TouchButtonMinHeight,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = palette.InputBg,
            Foreground = palette.TextPrimary,
            BorderBrush = palette.ButtonBorder,
            IsEnabled = isDesign
        };
        Grid.SetColumn(renameBox, 0);

        var applyRenameBtn = CreateActionButton(
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Dialog.Apply")),
            palette.AccentFill,
            Brushes.White,
            palette.AccentBlue,
            enabled: isDesign,
            onClick: () =>
            {
                string nextName = (renameBox.Text ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(nextName) || string.Equals(nextName, comp.DisplayName, StringComparison.Ordinal))
                    return;

                string oldName = comp.DisplayName;
                callbacks.PushUndo();
                comp.DisplayName = nextName;
                callbacks.CloseSheet();
                callbacks.CommitChange(
                    SanitizeDisplayLabel(LocalizationManager.Format("Str.Status.UpdatedProp", oldName, nextName)),
                    false);
            });
        applyRenameBtn.Padding = new Thickness(16, 0);
        Grid.SetColumn(applyRenameBtn, 1);

        renameRow.Children.Add(renameBox);
        renameRow.Children.Add(applyRenameBtn);
        root.Children.Add(renameRow);

        // 6. Xóa thiết bị & Đóng sheet
        root.Children.Add(CreateDivider(palette));

        var footerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 8
        };
        var deleteBtn = CreateActionButton(
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.DeleteComp")),
            palette.DangerFill,
            Brushes.White,
            palette.DangerRed,
            enabled: isDesign,
            onClick: () =>
            {
                callbacks.CloseSheet();
                callbacks.DeleteSelected();
            });
        Grid.SetColumn(deleteBtn, 0);

        var closeBtn = CreateSecondaryButton(
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Dialog.Close")),
            palette,
            isActive: false,
            enabled: true,
            onClick: callbacks.CloseSheet);
        closeBtn.Padding = new Thickness(18, 0);
        Grid.SetColumn(closeBtn, 1);

        footerGrid.Children.Add(deleteBtn);
        footerGrid.Children.Add(closeBtn);
        root.Children.Add(footerGrid);

        return root;
    }

    public static Control BuildWireSheetContent(
        WireModel wire,
        Point canvasPt,
        AppMode currentMode,
        PropertySheetCallbacks callbacks)
    {
        bool isDesign = currentMode == AppMode.Design;
        var palette = ResolveSheetPalette();

        var root = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 10
        };

        // 1. Tiêu đề dây nối
        string wireTitle = SanitizeDisplayLabel(LocalizationManager.Format(
            "Str.Menu.WireHeader",
            $"{wire.TerminalA.Owner.DisplayName}:{wire.TerminalA.Name}",
            $"{wire.TerminalB.Owner.DisplayName}:{wire.TerminalB.Name}"));
        root.Children.Add(CreateTitleHeader(wireTitle, palette));

        // 2. Kéo nhánh dây T-Junction từ điểm ấn giữ (chỉ Design)
        if (callbacks.StartWireBranch is not null)
        {
            var branchBtn = CreateActionButton(
                SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.WireBranchHere")),
                palette.AccentFill,
                Brushes.White,
                palette.AccentBlue,
                enabled: isDesign,
                onClick: () =>
                {
                    callbacks.CloseSheet();
                    callbacks.StartWireBranch(wire, canvasPt);
                });
            root.Children.Add(branchBtn);
        }

        // 3. Đổi màu dây (5 màu IEC, hoạt động cả Design & Simulation)
        root.Children.Add(CreateSectionLabel(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.WireChangeColor")), palette));
        (WireColorPreset Preset, string Key)[] colors =
        [
            (WireColorPreset.Red_L1_DCPlus, "Str.Wire.FullRed"),
            (WireColorPreset.Yellow_L2, "Str.Wire.FullYellow"),
            (WireColorPreset.Blue_L3, "Str.Wire.FullBlue"),
            (WireColorPreset.Black_N_DCMinus, "Str.Wire.FullBlack"),
            (WireColorPreset.Green_PE, "Str.Wire.FullGreen")
        ];
        var colorPanel = new WrapPanel
        {
            Orientation = Orientation.Horizontal
        };
        foreach (var (preset, key) in colors)
        {
            var targetColor = preset;
            string label = SanitizeDisplayLabel(LocalizationManager.Get(key));
            bool active = wire.ColorPreset == targetColor;
            var btn = CreateSecondaryButton(
                FormatCheckLabel(label, active),
                palette,
                isActive: active,
                enabled: true,
                onClick: () =>
                {
                    callbacks.PushUndo();
                    wire.ColorPreset = targetColor;
                    if (wire.TerminalA.Owner is WireJunctionComponent jA) jA.DotColorPreset = targetColor;
                    if (wire.TerminalB.Owner is WireJunctionComponent jB) jB.DotColorPreset = targetColor;
                    callbacks.CommitChange(
                        SanitizeDisplayLabel(LocalizationManager.Format("Str.Status.UpdatedProp", wireTitle, label)),
                        false);
                });
            btn.Margin = new Thickness(0, 0, 8, 8);
            colorPanel.Children.Add(btn);
        }
        root.Children.Add(colorPanel);

        // 4. Đổi cỡ dây / độ dày nét (4 cỡ, chỉ Design)
        root.Children.Add(CreateSectionLabel(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.WireChangeGauge")), palette));
        (double Width, string Key)[] gauges =
        [
            (1.5, "Str.Menu.WireGauge15"),
            (2.0, "Str.Menu.WireGauge20"),
            (3.0, "Str.Menu.WireGauge30"),
            (4.0, "Str.Menu.WireGauge40")
        ];
        var gaugeGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 8,
            RowSpacing = 8
        };
        for (int i = 0; i < gauges.Length; i++)
        {
            double targetWidth = gauges[i].Width;
            string label = SanitizeDisplayLabel(LocalizationManager.Get(gauges[i].Key));
            bool active = Math.Abs(wire.StrokeWidth - targetWidth) < 0.2;
            var btn = CreateSecondaryButton(
                FormatCheckLabel(label, active),
                palette,
                isActive: active,
                enabled: isDesign,
                onClick: () =>
                {
                    callbacks.PushUndo();
                    wire.StrokeWidth = targetWidth;
                    callbacks.CommitChange(
                        SanitizeDisplayLabel(LocalizationManager.Format("Str.Status.UpdatedProp", wireTitle, label)),
                        false);
                });
            Grid.SetRow(btn, i / 2);
            Grid.SetColumn(btn, i % 2);
            gaugeGrid.Children.Add(btn);
        }
        root.Children.Add(gaugeGrid);

        // 5. Waypoints & đặt lại định tuyến tự động (chỉ Design)
        bool hasWaypoints = wire.Waypoints.Count > 0;
        var wpStack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Spacing = 8
        };
        wpStack.Children.Add(CreateSecondaryButton(
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.WireAddWp")),
            palette,
            isActive: false,
            enabled: isDesign && callbacks.AddWireWaypoint is not null,
            onClick: () =>
            {
                callbacks.CloseSheet();
                callbacks.AddWireWaypoint?.Invoke(wire, canvasPt);
            }));
        wpStack.Children.Add(CreateSecondaryButton(
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.WireRemoveWp")),
            palette,
            isActive: false,
            enabled: isDesign && hasWaypoints && callbacks.RemoveNearestWireWaypoint is not null,
            onClick: () =>
            {
                callbacks.CloseSheet();
                callbacks.RemoveNearestWireWaypoint?.Invoke(wire, canvasPt);
            }));
        wpStack.Children.Add(CreateSecondaryButton(
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.WireResetAuto")),
            palette,
            isActive: false,
            enabled: isDesign && hasWaypoints && callbacks.ResetWireAutoRoute is not null,
            onClick: () =>
            {
                callbacks.CloseSheet();
                callbacks.ResetWireAutoRoute?.Invoke(wire);
            }));
        root.Children.Add(wpStack);

        // 6. Xóa dây & Đóng sheet
        root.Children.Add(CreateDivider(palette));

        var footerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 8
        };
        var deleteBtn = CreateActionButton(
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.WireDelete")),
            palette.DangerFill,
            Brushes.White,
            palette.DangerRed,
            enabled: isDesign,
            onClick: () =>
            {
                callbacks.CloseSheet();
                if (callbacks.DeleteWire is not null)
                    callbacks.DeleteWire(wire);
                else
                    callbacks.DeleteSelected();
            });
        Grid.SetColumn(deleteBtn, 0);

        var closeBtn = CreateSecondaryButton(
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Dialog.Close")),
            palette,
            isActive: false,
            enabled: true,
            onClick: callbacks.CloseSheet);
        closeBtn.Padding = new Thickness(18, 0);
        Grid.SetColumn(closeBtn, 1);

        footerGrid.Children.Add(deleteBtn);
        footerGrid.Children.Add(closeBtn);
        root.Children.Add(footerGrid);

        return root;
    }

    // =========================================================================
    // ĐẦY ĐỦ 33 NHÁNH / 24 NHÓM THIẾT BỊ (PARITY 1:1 CONTEXTMENUBUILDER.CS)
    // =========================================================================

    private static void AppendDeviceSpecificControls(
        StackPanel root,
        ElectricalComponent comp,
        bool isDesign,
        SheetPalette palette,
        PropertySheetCallbacks callbacks)
    {
        switch (comp)
        {
            case DcSourceComponent dcSrc:
                BuildDcSourceControls(root, dcSrc, palette, callbacks);
                break;
            case Ac1PhaseSourceComponent ac1:
                BuildAc1PhaseControls(root, ac1, palette, callbacks);
                break;
            case Ac3PhaseSourceComponent ac3:
                BuildAc3PhaseControls(root, ac3, palette, callbacks);
                break;
            case MccbComponent mccb:
                BuildMccbControls(root, mccb, palette, callbacks);
                break;
            case ICircuitBreaker mcb:
                BuildMcbControls(root, comp, mcb, palette, callbacks);
                break;
            case PushButtonComponent pb:
                BuildPushButtonControls(root, pb, isDesign, palette, callbacks);
                break;
            case IlluminatedPushButtonComponent ipb:
                BuildIlluminatedPushButtonControls(root, ipb, palette, callbacks);
                break;
            case EmergencyStopComponent estop:
                BuildEmergencyStopControls(root, estop, isDesign, palette, callbacks);
                break;
            case FuseComponent fuse:
                BuildFuseControls(root, fuse, palette, callbacks);
                break;
            case KnifeSwitchComponent knife:
                BuildKnifeSwitchControls(root, knife, isDesign, palette, callbacks);
                break;
            case CamSwitchComponent cam:
                BuildCamSwitchControls(root, cam, isDesign, palette, callbacks);
                break;
            case SwitchComponent sw:
                BuildSwitchControls(root, sw, isDesign, palette, callbacks);
                break;
            case LimitSwitchComponent ls:
                BuildLimitSwitchControls(root, ls, palette, callbacks);
                break;
            case MicroSwitchComponent ms:
                BuildMicroSwitchControls(root, ms, palette, callbacks);
                break;
            case VfdComponent vfd:
                root.Children.Add(CreateActionButton(
                    SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.VfdOpenKeypad")),
                    palette.AccentFill,
                    Brushes.White,
                    palette.AccentBlue,
                    enabled: callbacks.OpenVfdKeypad is not null,
                    onClick: () => callbacks.OpenVfdKeypad?.Invoke(vfd)));
                break;
            case PlcControllerComponent plc:
                BuildPlcControls(root, plc, palette, callbacks);
                break;
            case ContactorComponent km:
                BuildContactorControls(root, km, isDesign, palette, callbacks);
                break;
            case IntermediateRelayComponent my:
                BuildIntermediateRelayControls(root, my, isDesign, palette, callbacks);
                break;
            case ThermalOverloadRelayComponent rn:
                BuildThermalRelayControls(root, rn, palette, callbacks);
                break;
            case TimerOnDelayComponent timer:
                BuildTimerControls(root, timer, isDesign, palette, callbacks);
                break;
            case RotaryTimerAh3Component ah3:
                BuildRotaryTimerAh3Controls(root, ah3, palette, callbacks);
                break;
            case IndustrialSensorComponent sensor:
                BuildSensorControls(root, sensor, isDesign, palette, callbacks);
                break;
            case CylinderReedSwitchComponent reed:
                BuildReedSwitchControls(root, reed, palette, callbacks);
                break;
            case ThermalSwitchComponent thermSw:
                BuildThermalSwitchControls(root, thermSw, palette, callbacks);
                break;
            case FloatSwitchComponent floatSw:
                BuildFloatSwitchControls(root, floatSw, palette, callbacks);
                break;
            case VoltmeterComponent vm:
                BuildVoltmeterControls(root, vm, palette, callbacks);
                break;
            case AmmeterComponent am:
                BuildAmmeterControls(root, am, palette, callbacks);
                break;
            case CurrentTransformerComponent ct:
                BuildCtControls(root, ct, palette, callbacks);
                break;
            case PilotLightComponent pilot:
                BuildPilotLightControls(root, pilot, palette, callbacks);
                break;
            case ResidentialLampComponent lamp:
                BuildResidentialLampControls(root, lamp, palette, callbacks);
                break;
            case MotorLinearTrackComponent track:
                BuildMotorLinearTrackControls(root, track, palette, callbacks);
                break;
            case Motor3Phase3PinComponent m3p:
                BuildMotor3PinControls(root, m3p, palette, callbacks);
                break;
            case Motor3Phase6PinComponent m6p:
                BuildMotor6PinControls(root, m6p, palette, callbacks);
                break;
        }
    }

    private static void BuildDcSourceControls(StackPanel root, DcSourceComponent dc, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.OutputVoltage", $"{dc.OutputVoltage.ToString("0", CultureInfo.InvariantCulture)}VDC")),
            DcSourceComponent.SupportedVoltages.Select(v =>
            {
                double target = v;
                string lbl = $"{target.ToString("0", CultureInfo.InvariantCulture)}V DC";
                return new OptionItem(lbl, Math.Abs(dc.OutputVoltage - target) < 0.5, () =>
                {
                    callbacks.PushUndo();
                    dc.SetVoltage(target);
                    CommitProp(callbacks, dc.DisplayName, $"{target.ToString("0", CultureInfo.InvariantCulture)}VDC");
                });
            }),
            palette,
            enabled: true);
    }

    private static void BuildAc1PhaseControls(StackPanel root, Ac1PhaseSourceComponent ac1, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.OutputVoltage", $"{ac1.OutputVoltage.ToString("0", CultureInfo.InvariantCulture)}VAC")),
            new[] { 24.0, 110.0, 220.0, 380.0 }.Select(v =>
            {
                double target = v;
                string lbl = $"{target.ToString("0", CultureInfo.InvariantCulture)}V AC";
                return new OptionItem(lbl, Math.Abs(ac1.OutputVoltage - target) < 0.5, () =>
                {
                    callbacks.PushUndo();
                    ac1.OutputVoltage = target;
                    CommitProp(callbacks, ac1.DisplayName, $"{target.ToString("0", CultureInfo.InvariantCulture)}VAC");
                });
            }),
            palette,
            enabled: true);

        root.Children.Add(CreateSecondaryButton(
            FormatCheckLabel(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.LostL")), ac1.IsPhaseL1Lost),
            palette,
            isActive: ac1.IsPhaseL1Lost,
            enabled: true,
            onClick: () =>
            {
                callbacks.PushUndo();
                ac1.IsPhaseL1Lost = !ac1.IsPhaseL1Lost;
                CommitProp(callbacks, ac1.DisplayName, ac1.IsPhaseL1Lost ? "L OFF" : "L ON");
            }));
    }

    private static void BuildAc3PhaseControls(StackPanel root, Ac3PhaseSourceComponent ac3, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.OutputVoltage", $"{ac3.LineVoltage.ToString("0", CultureInfo.InvariantCulture)}VAC")),
            new[] { 220.0, 380.0 }.Select(v =>
            {
                double target = v;
                string lbl = $"{target.ToString("0", CultureInfo.InvariantCulture)}V AC (3P)";
                return new OptionItem(lbl, Math.Abs(ac3.LineVoltage - target) < 1.0, () =>
                {
                    callbacks.PushUndo();
                    ac3.LineVoltage = target;
                    CommitProp(callbacks, ac3.DisplayName, $"{target.ToString("0", CultureInfo.InvariantCulture)}VAC");
                });
            }),
            palette,
            enabled: true);

        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.SimPhaseLoss")),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.LostL1")), ac3.IsL1Lost, () =>
                {
                    callbacks.PushUndo();
                    ac3.IsL1Lost = !ac3.IsL1Lost;
                    CommitProp(callbacks, ac3.DisplayName, $"L1={(ac3.IsL1Lost ? "LOST" : "OK")}");
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.LostL2")), ac3.IsL2Lost, () =>
                {
                    callbacks.PushUndo();
                    ac3.IsL2Lost = !ac3.IsL2Lost;
                    CommitProp(callbacks, ac3.DisplayName, $"L2={(ac3.IsL2Lost ? "LOST" : "OK")}");
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.LostL3")), ac3.IsL3Lost, () =>
                {
                    callbacks.PushUndo();
                    ac3.IsL3Lost = !ac3.IsL3Lost;
                    CommitProp(callbacks, ac3.DisplayName, $"L3={(ac3.IsL3Lost ? "LOST" : "OK")}");
                })
            ],
            palette,
            enabled: true);
    }

    private static void BuildMccbControls(StackPanel root, MccbComponent mccb, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.RatedAmps", mccb.RatedAmps)),
            MccbComponent.SupportedRatings.Select(a =>
            {
                int target = a;
                return new OptionItem($"{target}A", mccb.RatedAmps == target, () =>
                {
                    callbacks.PushUndo();
                    mccb.RatedAmps = target;
                    CommitProp(callbacks, mccb.DisplayName, $"MCCB {target}A");
                });
            }),
            palette,
            enabled: true);

        root.Children.Add(CreateActionButton(
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.MccbTestTrip")),
            palette.WarningFill,
            Brushes.White,
            palette.WarningBorder,
            enabled: true,
            onClick: () =>
            {
                callbacks.PushUndo();
                mccb.TestTrip();
                CommitProp(callbacks, mccb.DisplayName, "TRIP (TEST)");
            }));
    }

    private static void BuildMcbControls(StackPanel root, ElectricalComponent comp, ICircuitBreaker mcb, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.RatedAmps", mcb.RatedAmps)),
            Mcb1PhaseComponent.SupportedRatings.Select(a =>
            {
                int target = a;
                return new OptionItem($"{target}A", mcb.RatedAmps == target, () =>
                {
                    callbacks.PushUndo();
                    mcb.RatedAmps = target;
                    CommitProp(callbacks, comp.DisplayName, $"{mcb.CurveType}{target}");
                });
            }),
            palette,
            enabled: true);

        (McbCurveType Curve, string Key)[] curves =
        [
            (McbCurveType.B, "Str.Menu.CurveB"),
            (McbCurveType.C, "Str.Menu.CurveC"),
            (McbCurveType.D, "Str.Menu.CurveD")
        ];
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.CurveType", mcb.CurveType)),
            curves.Select(item => new OptionItem(
                SanitizeDisplayLabel(LocalizationManager.Get(item.Key)),
                mcb.CurveType == item.Curve,
                () =>
                {
                    callbacks.PushUndo();
                    mcb.CurveType = item.Curve;
                    CommitProp(callbacks, comp.DisplayName, $"{item.Curve}{mcb.RatedAmps}");
                })),
            palette,
            enabled: true);
    }

    private static void BuildPushButtonControls(StackPanel root, PushButtonComponent pb, bool isDesign, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.ActionMode")),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Momentary")), pb.ActionMode == PushButtonActionMode.Momentary, () =>
                {
                    callbacks.PushUndo();
                    pb.ActionMode = PushButtonActionMode.Momentary;
                    pb.IsPressed = false;
                    CommitProp(callbacks, pb.DisplayName, "Momentary");
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Latching")), pb.ActionMode == PushButtonActionMode.Latching, () =>
                {
                    callbacks.PushUndo();
                    pb.ActionMode = PushButtonActionMode.Latching;
                    CommitProp(callbacks, pb.DisplayName, "Latching");
                })
            ],
            palette,
            enabled: true);

        (PushButtonContactConfig Cfg, string Key)[] cfgs =
        [
            (PushButtonContactConfig.Dual1NO1NC, "Str.Menu.Dual1NO1NC_LA38"),
            (PushButtonContactConfig.Only1NO, "Str.Menu.Only1NO_LA38"),
            (PushButtonContactConfig.Only1NC, "Str.Menu.Only1NC_LA38")
        ];
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.ContactCfg")),
            cfgs.Select(item => new OptionItem(
                SanitizeDisplayLabel(LocalizationManager.Get(item.Key)),
                pb.ContactConfig == item.Cfg,
                () =>
                {
                    callbacks.PushUndo();
                    pb.SetContactConfig(item.Cfg);
                    CommitProp(callbacks, pb.DisplayName, item.Cfg.ToString(), rebuildRoutes: true);
                })),
            palette,
            enabled: isDesign);

        (PilotLightColor Col, string Key)[] cols =
        [
            (PilotLightColor.Green, "Str.Color.Green"),
            (PilotLightColor.Red, "Str.Color.Red"),
            (PilotLightColor.Yellow, "Str.Color.Yellow"),
            (PilotLightColor.Blue, "Str.Color.Blue")
        ];
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Color")),
            cols.Select(item =>
            {
                string colLabel = SanitizeDisplayLabel(LocalizationManager.Get(item.Key));
                return new OptionItem(colLabel, pb.ButtonColor == item.Col, () =>
                {
                    callbacks.PushUndo();
                    pb.ButtonColor = item.Col;
                    CommitProp(callbacks, pb.DisplayName, colLabel);
                });
            }),
            palette,
            enabled: true);
    }

    private static void BuildIlluminatedPushButtonControls(StackPanel root, IlluminatedPushButtonComponent ipb, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddCoilRatingSection(
            root,
            ipb.VoltageRating,
            [CoilVoltageRating.DC_12V, CoilVoltageRating.DC_24V, CoilVoltageRating.AC_220V],
            palette,
            target =>
            {
                callbacks.PushUndo();
                ipb.VoltageRating = target;
                ipb.RepairBurnout();
                var (_, _, lbl) = ElectricalAnalysisHelper.GetRatingSpec(target);
                CommitProp(callbacks, ipb.DisplayName, lbl);
            });

        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.ActionMode")),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Momentary")), ipb.ActionMode == PushButtonActionMode.Momentary, () =>
                {
                    callbacks.PushUndo();
                    ipb.ActionMode = PushButtonActionMode.Momentary;
                    ipb.IsPressed = false;
                    CommitProp(callbacks, ipb.DisplayName, "Momentary");
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Latching")), ipb.ActionMode == PushButtonActionMode.Latching, () =>
                {
                    callbacks.PushUndo();
                    ipb.ActionMode = PushButtonActionMode.Latching;
                    CommitProp(callbacks, ipb.DisplayName, "Latching");
                })
            ],
            palette,
            enabled: true);

        (PilotLightColor Col, string Key)[] cols =
        [
            (PilotLightColor.Green, "Str.Color.Green"),
            (PilotLightColor.Red, "Str.Color.Red"),
            (PilotLightColor.Yellow, "Str.Color.Yellow"),
            (PilotLightColor.Blue, "Str.Color.Blue"),
            (PilotLightColor.White, "Str.Color.White")
        ];
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Color")),
            cols.Select(item =>
            {
                string colLabel = SanitizeDisplayLabel(LocalizationManager.Get(item.Key));
                return new OptionItem(colLabel, ipb.ButtonColor == item.Col, () =>
                {
                    callbacks.PushUndo();
                    ipb.ButtonColor = item.Col;
                    CommitProp(callbacks, ipb.DisplayName, colLabel);
                });
            }),
            palette,
            enabled: true);
    }

    private static void BuildEmergencyStopControls(StackPanel root, EmergencyStopComponent es, bool isDesign, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        (EmergencyStopContactConfig Cfg, string Key)[] cfgs =
        [
            (EmergencyStopContactConfig.Dual1NC1NO, "Str.Menu.EStopDual1NC1NO"),
            (EmergencyStopContactConfig.Only1NC, "Str.Menu.EStopOnly1NC"),
            (EmergencyStopContactConfig.Dual2NC, "Str.Menu.EStopDual2NC")
        ];
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.ContactCfg")),
            cfgs.Select(item => new OptionItem(
                SanitizeDisplayLabel(LocalizationManager.Get(item.Key)),
                es.ContactConfig == item.Cfg,
                () =>
                {
                    callbacks.PushUndo();
                    es.SetContactConfig(item.Cfg);
                    CommitProp(callbacks, es.DisplayName, item.Cfg.ToString(), rebuildRoutes: true);
                })),
            palette,
            enabled: isDesign);
    }

    private static void BuildFuseControls(StackPanel root, FuseComponent fuse, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        if (fuse.IsBlown)
        {
            root.Children.Add(CreateActionButton(
                SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.FuseReset")),
                palette.SuccessFill,
                Brushes.White,
                palette.SuccessBorder,
                enabled: true,
                onClick: () =>
                {
                    callbacks.PushUndo();
                    fuse.ResetFuse();
                    CommitProp(callbacks, fuse.DisplayName, "RESET OK");
                }));
        }

        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.FuseRating", fuse.RatedAmps)),
            FuseComponent.SupportedRatings.Select(amps =>
            {
                int target = amps;
                return new OptionItem($"{target}A", fuse.RatedAmps == target, () =>
                {
                    callbacks.PushUndo();
                    fuse.RatedAmps = target;
                    fuse.ResetFuse();
                    CommitProp(callbacks, fuse.DisplayName, $"{target}A");
                });
            }),
            palette,
            enabled: true);
    }

    private static void BuildKnifeSwitchControls(StackPanel root, KnifeSwitchComponent knife, bool isDesign, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        string curLbl = knife.SwitchKind switch
        {
            KnifeSwitchKind.SinglePhase2Pole => "1P",
            KnifeSwitchKind.Changeover3P_1_0_2 => "1-0-2",
            _ => "3P"
        };
        (KnifeSwitchKind Kind, string Key)[] kinds =
        [
            (KnifeSwitchKind.SinglePhase2Pole, "Str.Menu.Knife1P"),
            (KnifeSwitchKind.ThreePhase3Pole, "Str.Menu.Knife3P"),
            (KnifeSwitchKind.Changeover3P_1_0_2, "Str.Menu.KnifeChangeover")
        ];
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.KnifeType", curLbl)),
            kinds.Select(item => new OptionItem(
                SanitizeDisplayLabel(LocalizationManager.Get(item.Key)),
                knife.SwitchKind == item.Kind,
                () =>
                {
                    callbacks.PushUndo();
                    knife.SetSwitchKind(item.Kind);
                    CommitProp(callbacks, knife.DisplayName, item.Kind.ToString(), rebuildRoutes: true);
                })),
            palette,
            enabled: isDesign);
    }

    private static void BuildCamSwitchControls(StackPanel root, CamSwitchComponent cam, bool isDesign, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        string mLbl = cam.Mode switch
        {
            CamSwitchMode.Volt4Pos => "Volt 4P",
            CamSwitchMode.Amp4Pos => "Amp 4P",
            _ => "Volt 7P"
        };
        (CamSwitchMode Mode, string Key)[] modes =
        [
            (CamSwitchMode.Volt7Pos, "Str.Menu.CamVolt7"),
            (CamSwitchMode.Volt4Pos, "Str.Menu.CamVolt4"),
            (CamSwitchMode.Amp4Pos, "Str.Menu.CamAmp4")
        ];
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.CamMode", mLbl)),
            modes.Select(item => new OptionItem(
                SanitizeDisplayLabel(LocalizationManager.Get(item.Key)),
                cam.Mode == item.Mode,
                () =>
                {
                    callbacks.PushUndo();
                    cam.SetMode(item.Mode);
                    CommitProp(callbacks, cam.DisplayName, item.Mode.ToString(), rebuildRoutes: true);
                })),
            palette,
            enabled: isDesign);
    }

    private static void BuildSwitchControls(StackPanel root, SwitchComponent sw, bool isDesign, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        (SwitchKind Kind, string Key)[] kinds =
        [
            (SwitchKind.OneWay_1_2, "Str.Menu.Sw1Way"),
            (SwitchKind.TwoWay_Staircase, "Str.Menu.Sw2Way"),
            (SwitchKind.Intermediate_4Way, "Str.Menu.Sw4Way"),
            (SwitchKind.Rotary3Pos_1_0_2, "Str.Menu.SwRotary")
        ];
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.SwitchType")),
            kinds.Select(item =>
            {
                string label = SanitizeDisplayLabel(LocalizationManager.Get(item.Key));
                return new OptionItem(label, sw.SwitchKind == item.Kind, () =>
                {
                    callbacks.PushUndo();
                    sw.SetSwitchKind(item.Kind);
                    CommitProp(callbacks, sw.DisplayName, label, rebuildRoutes: true);
                });
            }),
            palette,
            enabled: isDesign);
    }

    private static void BuildLimitSwitchControls(StackPanel root, LimitSwitchComponent ls, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.LimitMode")),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.LimitHold")), ls.ActionMode == PushButtonActionMode.Momentary, () =>
                {
                    callbacks.PushUndo();
                    ls.ActionMode = PushButtonActionMode.Momentary;
                    ls.IsActuated = false;
                    CommitProp(callbacks, ls.DisplayName, "Momentary");
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.LimitLock")), ls.ActionMode == PushButtonActionMode.Latching, () =>
                {
                    callbacks.PushUndo();
                    ls.ActionMode = PushButtonActionMode.Latching;
                    CommitProp(callbacks, ls.DisplayName, "Latching");
                })
            ],
            palette,
            enabled: true);
    }

    private static void BuildMicroSwitchControls(StackPanel root, MicroSwitchComponent ms, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.LimitMode")),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.LimitHold")), ms.ActionMode == PushButtonActionMode.Momentary, () =>
                {
                    callbacks.PushUndo();
                    ms.ActionMode = PushButtonActionMode.Momentary;
                    ms.IsActuated = false;
                    CommitProp(callbacks, ms.DisplayName, "Momentary");
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.LimitLock")), ms.ActionMode == PushButtonActionMode.Latching, () =>
                {
                    callbacks.PushUndo();
                    ms.ActionMode = PushButtonActionMode.Latching;
                    CommitProp(callbacks, ms.DisplayName, "Latching");
                })
            ],
            palette,
            enabled: true);
    }

    private static void BuildPlcControls(StackPanel root, PlcControllerComponent plc, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        var openGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            ColumnSpacing = 8
        };
        var ladderBtn = CreateActionButton(
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.PlcOpenLadder")),
            palette.AccentFill,
            Brushes.White,
            palette.AccentBlue,
            enabled: callbacks.OpenPlcLadder is not null,
            onClick: () => callbacks.OpenPlcLadder?.Invoke(plc, false));
        Grid.SetColumn(ladderBtn, 0);

        var tagBtn = CreateActionButton(
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.PlcTagTable")),
            palette.PlcFill,
            Brushes.White,
            palette.PlcTeal,
            enabled: callbacks.OpenPlcLadder is not null,
            onClick: () => callbacks.OpenPlcLadder?.Invoke(plc, true));
        Grid.SetColumn(tagBtn, 1);

        openGrid.Children.Add(ladderBtn);
        openGrid.Children.Add(tagBtn);
        root.Children.Add(openGrid);

        var cpuGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            ColumnSpacing = 8
        };
        var runBtn = CreateSecondaryButton(
            FormatCheckLabel(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.PlcRun")), plc.CpuState == PlcCpuState.Run),
            palette,
            isActive: plc.CpuState == PlcCpuState.Run,
            enabled: true,
            onClick: () =>
            {
                callbacks.PushUndo();
                plc.SetRunMode();
                CommitProp(callbacks, plc.DisplayName, "CPU RUN");
            });
        Grid.SetColumn(runBtn, 0);

        var stopBtn = CreateSecondaryButton(
            FormatCheckLabel(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.PlcStop")), plc.CpuState == PlcCpuState.Stop),
            palette,
            isActive: plc.CpuState == PlcCpuState.Stop,
            enabled: true,
            onClick: () =>
            {
                callbacks.PushUndo();
                plc.SetStopMode();
                CommitProp(callbacks, plc.DisplayName, "CPU STOP");
            });
        Grid.SetColumn(stopBtn, 1);

        cpuGrid.Children.Add(runBtn);
        cpuGrid.Children.Add(stopBtn);
        root.Children.Add(cpuGrid);

        root.Children.Add(CreateSecondaryButton(
            FormatCheckLabel(
                SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.PlcSysMem", plc.DraftProgram.SystemMemoryByte)),
                plc.DraftProgram.EnableSystemMemory),
            palette,
            isActive: plc.DraftProgram.EnableSystemMemory,
            enabled: true,
            onClick: () =>
            {
                callbacks.PushUndo();
                plc.DraftProgram.EnableSystemMemory = !plc.DraftProgram.EnableSystemMemory;
                plc.LoadedProgram.EnableSystemMemory = plc.DraftProgram.EnableSystemMemory;
                CommitProp(callbacks, plc.DisplayName, $"System Memory={(plc.DraftProgram.EnableSystemMemory ? "ON" : "OFF")}");
            }));

        root.Children.Add(CreateSecondaryButton(
            FormatCheckLabel(
                SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.PlcClkMem", plc.DraftProgram.ClockMemoryByte)),
                plc.DraftProgram.EnableClockMemory),
            palette,
            isActive: plc.DraftProgram.EnableClockMemory,
            enabled: true,
            onClick: () =>
            {
                callbacks.PushUndo();
                plc.DraftProgram.EnableClockMemory = !plc.DraftProgram.EnableClockMemory;
                plc.LoadedProgram.EnableClockMemory = plc.DraftProgram.EnableClockMemory;
                CommitProp(callbacks, plc.DisplayName, $"Clock Memory={(plc.DraftProgram.EnableClockMemory ? "ON" : "OFF")}");
            }));
    }

    private static void BuildContactorControls(StackPanel root, ContactorComponent km, bool isDesign, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddCoilRatingSection(
            root,
            km.CoilRating,
            [CoilVoltageRating.DC_24V, CoilVoltageRating.AC_24V, CoilVoltageRating.AC_110V, CoilVoltageRating.AC_220V, CoilVoltageRating.AC_380V],
            palette,
            target =>
            {
                callbacks.PushUndo();
                km.CoilRating = target;
                km.RepairBurnout();
                var (_, _, lbl) = ElectricalAnalysisHelper.GetRatingSpec(target);
                CommitProp(callbacks, km.DisplayName, lbl);
            });

        (ContactorAuxConfig Cfg, string Key)[] auxList =
        [
            (ContactorAuxConfig.Only1NO, "Str.Menu.Aux1NO"),
            (ContactorAuxConfig.Only1NC, "Str.Menu.Aux1NC"),
            (ContactorAuxConfig.Both1NO1NC, "Str.Menu.AuxBoth")
        ];
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.AuxContacts")),
            auxList.Select(item => new OptionItem(
                SanitizeDisplayLabel(LocalizationManager.Get(item.Key)),
                km.AuxConfig == item.Cfg,
                () =>
                {
                    callbacks.PushUndo();
                    km.SetAuxConfig(item.Cfg);
                    CommitProp(callbacks, km.DisplayName, item.Cfg.ToString(), rebuildRoutes: true);
                })),
            palette,
            enabled: isDesign);
    }

    private static void BuildIntermediateRelayControls(StackPanel root, IntermediateRelayComponent my, bool isDesign, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddCoilRatingSection(
            root,
            my.CoilRating,
            [CoilVoltageRating.DC_12V, CoilVoltageRating.DC_24V, CoilVoltageRating.AC_220V],
            palette,
            target =>
            {
                callbacks.PushUndo();
                my.CoilRating = target;
                my.RepairBurnout();
                var (_, _, lbl) = ElectricalAnalysisHelper.GetRatingSpec(target);
                CommitProp(callbacks, my.DisplayName, lbl);
            });

        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.RelayPoles")),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Relay8Pin")), my.PoleConfig == IntermediateRelayPoles.DPDT_8Pin, () =>
                {
                    callbacks.PushUndo();
                    my.SetPoleConfig(IntermediateRelayPoles.DPDT_8Pin);
                    CommitProp(callbacks, my.DisplayName, "MY2N 8-Pin", rebuildRoutes: true);
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Relay14Pin")), my.PoleConfig == IntermediateRelayPoles.FourPDT_14Pin, () =>
                {
                    callbacks.PushUndo();
                    my.SetPoleConfig(IntermediateRelayPoles.FourPDT_14Pin);
                    CommitProp(callbacks, my.DisplayName, "MY4N 14-Pin", rebuildRoutes: true);
                })
            ],
            palette,
            enabled: isDesign);
    }

    private static void BuildThermalRelayControls(StackPanel root, ThermalOverloadRelayComponent rn, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        var (_, _, rLbl) = rn.GetRangeSpec();
        (ThermalCurrentRange Range, string Label)[] ranges =
        [
            (ThermalCurrentRange.Range_4_6A, "4 – 6 A"),
            (ThermalCurrentRange.Range_9_13A, "9 – 13 A"),
            (ThermalCurrentRange.Range_12_18A, "12 – 18 A")
        ];
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.ThermalRange", rLbl)),
            ranges.Select(item => new OptionItem(item.Label, rn.CurrentRange == item.Range, () =>
            {
                callbacks.PushUndo();
                rn.CurrentRange = item.Range;
                CommitProp(callbacks, rn.DisplayName, item.Label);
            })),
            palette,
            enabled: true);

        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.ResetMode")),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.ManualReset")), !rn.AutoReset, () =>
                {
                    callbacks.PushUndo();
                    rn.AutoReset = false;
                    CommitProp(callbacks, rn.DisplayName, "Manual");
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.AutoReset")), rn.AutoReset, () =>
                {
                    callbacks.PushUndo();
                    rn.AutoReset = true;
                    CommitProp(callbacks, rn.DisplayName, "Auto");
                })
            ],
            palette,
            enabled: true);

        var actGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            ColumnSpacing = 8
        };
        var tripBtn = CreateActionButton(
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.TestTrip")),
            palette.WarningFill,
            Brushes.White,
            palette.WarningBorder,
            enabled: true,
            onClick: () =>
            {
                callbacks.PushUndo();
                rn.TestTrip();
                CommitProp(callbacks, rn.DisplayName, "TEST TRIP");
            });
        Grid.SetColumn(tripBtn, 0);

        var resetBtn = CreateActionButton(
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.DoReset")),
            palette.AccentFill,
            Brushes.White,
            palette.AccentBlue,
            enabled: true,
            onClick: () =>
            {
                callbacks.PushUndo();
                rn.ManualResetAction();
                CommitProp(callbacks, rn.DisplayName, "RESET");
            });
        Grid.SetColumn(resetBtn, 1);

        actGrid.Children.Add(tripBtn);
        actGrid.Children.Add(resetBtn);
        root.Children.Add(actGrid);
    }

    private static void BuildTimerControls(StackPanel root, TimerOnDelayComponent timer, bool isDesign, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        (TimerOperatingMode Mode, string Key)[] modes =
        [
            (TimerOperatingMode.OnDelay, "Str.Menu.OnDelay"),
            (TimerOperatingMode.OffDelay, "Str.Menu.OffDelay"),
            (TimerOperatingMode.StarDelta, "Str.Menu.StarDelta")
        ];
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.TimerMode")),
            modes.Select(item => new OptionItem(
                SanitizeDisplayLabel(LocalizationManager.Get(item.Key)),
                timer.OperatingMode == item.Mode,
                () =>
                {
                    callbacks.PushUndo();
                    timer.SetOperatingMode(item.Mode);
                    CommitProp(callbacks, timer.DisplayName, item.Mode.ToString(), rebuildRoutes: true);
                })),
            palette,
            enabled: isDesign);

        AddCoilRatingSection(
            root,
            timer.CoilRating,
            [CoilVoltageRating.DC_24V, CoilVoltageRating.AC_220V],
            palette,
            target =>
            {
                callbacks.PushUndo();
                timer.CoilRating = target;
                timer.RepairBurnout();
                var (_, _, lbl) = ElectricalAnalysisHelper.GetRatingSpec(target);
                CommitProp(callbacks, timer.DisplayName, lbl);
            });

        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.ContactCfg")),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Timer1C")), timer.ContactConfig == TimerContactConfig.Timed1C, () =>
                {
                    callbacks.PushUndo();
                    timer.SetContactConfig(TimerContactConfig.Timed1C);
                    CommitProp(callbacks, timer.DisplayName, "1C", rebuildRoutes: true);
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Timer8Pin")), timer.ContactConfig == TimerContactConfig.InstPlusTimed8Pin, () =>
                {
                    callbacks.PushUndo();
                    timer.SetContactConfig(TimerContactConfig.InstPlusTimed8Pin);
                    CommitProp(callbacks, timer.DisplayName, "8-Pin", rebuildRoutes: true);
                })
            ],
            palette,
            enabled: isDesign);

        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.DelayTime", timer.DelaySeconds)),
            new[] { 0.5, 2.0, 5.0, 10.0, 15.0, 30.0, 60.0 }.Select(s =>
            {
                double target = s;
                return new OptionItem(
                    SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.SecUnit", target)),
                    Math.Abs(timer.DelaySeconds - target) < 0.05,
                    () =>
                    {
                        callbacks.PushUndo();
                        timer.SetDelaySeconds(target);
                        CommitProp(callbacks, timer.DisplayName, $"{target.ToString("0.#", CultureInfo.InvariantCulture)}s");
                    });
            }),
            palette,
            enabled: true);

        // DEV-18: Nhập thời gian tùy chỉnh inline ngay trong sheet (0.5..60.0 s)
        AddInlineDelayEditor(
            root,
            title: SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.CustomDelay")),
            prompt: SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.CustomDelayPrompt")),
            initialValue: timer.DelaySeconds.ToString("0.#", CultureInfo.InvariantCulture),
            minSeconds: 0.5,
            maxSeconds: 60.0,
            palette: palette,
            onApply: clamped =>
            {
                callbacks.PushUndo();
                timer.SetDelaySeconds(clamped);
                CommitProp(callbacks, timer.DisplayName, $"{timer.DelaySeconds.ToString("0.#", CultureInfo.InvariantCulture)}s");
            });
    }

    private static void BuildRotaryTimerAh3Controls(StackPanel root, RotaryTimerAh3Component ah3, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddCoilRatingSection(
            root,
            ah3.CoilRating,
            [CoilVoltageRating.DC_12V, CoilVoltageRating.DC_24V, CoilVoltageRating.AC_110V, CoilVoltageRating.AC_220V],
            palette,
            target =>
            {
                callbacks.PushUndo();
                ah3.CoilRating = target;
                ah3.RepairBurnout();
                var (_, _, lbl) = ElectricalAnalysisHelper.GetRatingSpec(target);
                CommitProp(callbacks, ah3.DisplayName, lbl);
            });

        (Ah3TimeRange Range, string Key)[] ranges =
        [
            (Ah3TimeRange.Range_10s, "Str.Menu.Ah3Range10s"),
            (Ah3TimeRange.Range_30s, "Str.Menu.Ah3Range30s"),
            (Ah3TimeRange.Range_60s, "Str.Menu.Ah3Range60s"),
            (Ah3TimeRange.Range_10m, "Str.Menu.Ah3Range10m")
        ];
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.Ah3Range", ah3.RangeShortLabel)),
            ranges.Select(item => new OptionItem(
                SanitizeDisplayLabel(LocalizationManager.Get(item.Key)),
                ah3.TimeRange == item.Range,
                () =>
                {
                    callbacks.PushUndo();
                    ah3.SetTimeRange(item.Range);
                    CommitProp(callbacks, ah3.DisplayName, ah3.RangeShortLabel);
                })),
            palette,
            enabled: true);

        // DEV-18: Nhập thời gian tùy chỉnh inline cho AH3 (0.1..MaxRangeSeconds)
        AddInlineDelayEditor(
            root,
            title: SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.CustomDelay")),
            prompt: SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.Ah3CustomPrompt", ah3.MaxRangeSeconds)),
            initialValue: ah3.DelaySeconds.ToString("0.#", CultureInfo.InvariantCulture),
            minSeconds: 0.1,
            maxSeconds: ah3.MaxRangeSeconds,
            palette: palette,
            onApply: clamped =>
            {
                callbacks.PushUndo();
                ah3.SetDelaySeconds(clamped);
                CommitProp(callbacks, ah3.DisplayName, ah3.FormatDuration(ah3.DelaySeconds));
            });
    }

    private static void BuildSensorControls(StackPanel root, IndustrialSensorComponent sens, bool isDesign, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        string modeShort = sens.WiringMode switch
        {
            SensorWiringMode.ThreeWire_NPN => "3W NPN",
            SensorWiringMode.FourWire_NO_NC => "4W NO+NC",
            SensorWiringMode.TwoWire_AC => "2W AC",
            SensorWiringMode.TwoWire_DC => "2W DC",
            _ => "3W PNP"
        };

        var wiringOptions = new List<OptionItem>
        {
            new(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Sens3Pnp")), sens.WiringMode == SensorWiringMode.ThreeWire_PNP, () =>
            {
                callbacks.PushUndo();
                sens.SetWiringMode(SensorWiringMode.ThreeWire_PNP);
                CommitProp(callbacks, sens.DisplayName, "3W PNP", rebuildRoutes: true);
            }),
            new(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Sens3Npn")), sens.WiringMode == SensorWiringMode.ThreeWire_NPN, () =>
            {
                callbacks.PushUndo();
                sens.SetWiringMode(SensorWiringMode.ThreeWire_NPN);
                CommitProp(callbacks, sens.DisplayName, "3W NPN", rebuildRoutes: true);
            }),
            new(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Sens4NoNc")), sens.WiringMode == SensorWiringMode.FourWire_NO_NC, () =>
            {
                callbacks.PushUndo();
                sens.SetWiringMode(SensorWiringMode.FourWire_NO_NC);
                CommitProp(callbacks, sens.DisplayName, "4W NO+NC", rebuildRoutes: true);
            })
        };
        if (sens.SupportsTwoWire)
        {
            wiringOptions.Add(new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Sens2Ac")), sens.WiringMode == SensorWiringMode.TwoWire_AC, () =>
            {
                callbacks.PushUndo();
                sens.SetWiringMode(SensorWiringMode.TwoWire_AC);
                CommitProp(callbacks, sens.DisplayName, "2W AC (90-250V)", rebuildRoutes: true);
            }));
            wiringOptions.Add(new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Sens2Dc")), sens.WiringMode == SensorWiringMode.TwoWire_DC, () =>
            {
                callbacks.PushUndo();
                sens.SetWiringMode(SensorWiringMode.TwoWire_DC);
                CommitProp(callbacks, sens.DisplayName, "2W DC (10-30V)", rebuildRoutes: true);
            }));
        }

        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.SensorWiringType", modeShort)),
            wiringOptions,
            palette,
            enabled: isDesign);

        if (sens.IsTwoWireMode)
        {
            AddChoiceWrapSection(
                root,
                SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.TwoWireState", sens.TwoWireNormallyClosed ? "NC" : "NO")),
                [
                    new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.ContactNO")), !sens.TwoWireNormallyClosed, () =>
                    {
                        callbacks.PushUndo();
                        sens.TwoWireNormallyClosed = false;
                        CommitProp(callbacks, sens.DisplayName, "2W NO");
                    }),
                    new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.ContactNC")), sens.TwoWireNormallyClosed, () =>
                    {
                        callbacks.PushUndo();
                        sens.TwoWireNormallyClosed = true;
                        CommitProp(callbacks, sens.DisplayName, "2W NC");
                    })
                ],
                palette,
                enabled: true);
        }
        else
        {
            AddChoiceWrapSection(
                root,
                SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.SensorOutputType", sens.Polarity)),
                [
                    new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.SensorPNP")), sens.Polarity == SensorPolarity.PNP, () =>
                    {
                        callbacks.PushUndo();
                        sens.Polarity = SensorPolarity.PNP;
                        CommitProp(callbacks, sens.DisplayName, "PNP");
                    }),
                    new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.SensorNPN")), sens.Polarity == SensorPolarity.NPN, () =>
                    {
                        callbacks.PushUndo();
                        sens.Polarity = SensorPolarity.NPN;
                        CommitProp(callbacks, sens.DisplayName, "NPN");
                    })
                ],
                palette,
                enabled: true);

            AddChoiceWrapSection(
                root,
                SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.SensorWiring")),
                [
                    new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.SensNO")), sens.OutputConfig == SensorOutputConfig.NO_3Wire, () =>
                    {
                        callbacks.PushUndo();
                        sens.SetOutputConfig(SensorOutputConfig.NO_3Wire);
                        CommitProp(callbacks, sens.DisplayName, "NO 3W", rebuildRoutes: true);
                    }),
                    new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.SensNC")), sens.OutputConfig == SensorOutputConfig.NC_3Wire, () =>
                    {
                        callbacks.PushUndo();
                        sens.SetOutputConfig(SensorOutputConfig.NC_3Wire);
                        CommitProp(callbacks, sens.DisplayName, "NC 3W", rebuildRoutes: true);
                    }),
                    new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Sens4Wire")), sens.OutputConfig == SensorOutputConfig.FourWire_NO_NC, () =>
                    {
                        callbacks.PushUndo();
                        sens.SetOutputConfig(SensorOutputConfig.FourWire_NO_NC);
                        CommitProp(callbacks, sens.DisplayName, "NO+NC 4W", rebuildRoutes: true);
                    })
                ],
                palette,
                enabled: isDesign);
        }

        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.SensorTrigger")),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.SensHold")), sens.TriggerMode == PushButtonActionMode.Momentary, () =>
                {
                    callbacks.PushUndo();
                    sens.TriggerMode = PushButtonActionMode.Momentary;
                    sens.IsTargetDetected = false;
                    CommitProp(callbacks, sens.DisplayName, "Momentary");
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.SensToggle")), sens.TriggerMode == PushButtonActionMode.Latching, () =>
                {
                    callbacks.PushUndo();
                    sens.TriggerMode = PushButtonActionMode.Latching;
                    CommitProp(callbacks, sens.DisplayName, "Toggle");
                })
            ],
            palette,
            enabled: true);
    }

    private static void BuildReedSwitchControls(StackPanel root, CylinderReedSwitchComponent reed, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.TwoWireState", reed.IsNormallyClosed ? "NC" : "NO")),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.ContactNO")), !reed.IsNormallyClosed, () =>
                {
                    callbacks.PushUndo();
                    reed.IsNormallyClosed = false;
                    CommitProp(callbacks, reed.DisplayName, "NO");
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.ContactNC")), reed.IsNormallyClosed, () =>
                {
                    callbacks.PushUndo();
                    reed.IsNormallyClosed = true;
                    CommitProp(callbacks, reed.DisplayName, "NC");
                })
            ],
            palette,
            enabled: true);

        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.ReedTrigger")),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.ReedHold")), reed.TriggerMode == PushButtonActionMode.Momentary, () =>
                {
                    callbacks.PushUndo();
                    reed.TriggerMode = PushButtonActionMode.Momentary;
                    reed.IsMagnetDetected = false;
                    CommitProp(callbacks, reed.DisplayName, "Momentary");
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.ReedToggle")), reed.TriggerMode == PushButtonActionMode.Latching, () =>
                {
                    callbacks.PushUndo();
                    reed.TriggerMode = PushButtonActionMode.Latching;
                    CommitProp(callbacks, reed.DisplayName, "Toggle");
                })
            ],
            palette,
            enabled: true);
    }

    private static void BuildThermalSwitchControls(StackPanel root, ThermalSwitchComponent ts, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.ThermContact", ts.IsNormallyClosed ? "NC" : "NO")),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.ThermNC")), ts.IsNormallyClosed, () =>
                {
                    callbacks.PushUndo();
                    ts.IsNormallyClosed = true;
                    CommitProp(callbacks, ts.DisplayName, "NC");
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.ThermNO")), !ts.IsNormallyClosed, () =>
                {
                    callbacks.PushUndo();
                    ts.IsNormallyClosed = false;
                    CommitProp(callbacks, ts.DisplayName, "NO");
                })
            ],
            palette,
            enabled: true);
    }

    private static void BuildFloatSwitchControls(StackPanel root, FloatSwitchComponent fs, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        string modeLbl = fs.OperatingMode == FloatSwitchMode.WaterSupply ? "SUPPLY" : "DRAIN";
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.FloatMode", modeLbl)),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.FloatSupply")), fs.OperatingMode == FloatSwitchMode.WaterSupply, () =>
                {
                    callbacks.PushUndo();
                    fs.OperatingMode = FloatSwitchMode.WaterSupply;
                    CommitProp(callbacks, fs.DisplayName, "WaterSupply");
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.FloatDrain")), fs.OperatingMode == FloatSwitchMode.Drainage, () =>
                {
                    callbacks.PushUndo();
                    fs.OperatingMode = FloatSwitchMode.Drainage;
                    CommitProp(callbacks, fs.DisplayName, "Drainage");
                })
            ],
            palette,
            enabled: true);
    }

    private static void BuildVoltmeterControls(StackPanel root, VoltmeterComponent vm, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.MeterCurrent", vm.MeasureKind)),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.MeterAC")), vm.MeasureKind == CurrentKind.AC, () =>
                {
                    callbacks.PushUndo();
                    vm.MeasureKind = CurrentKind.AC;
                    CommitProp(callbacks, vm.DisplayName, "AC");
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.MeterDC")), vm.MeasureKind == CurrentKind.DC, () =>
                {
                    callbacks.PushUndo();
                    vm.MeasureKind = CurrentKind.DC;
                    CommitProp(callbacks, vm.DisplayName, "DC");
                })
            ],
            palette,
            enabled: true);

        (VoltmeterRange Range, string Label)[] ranges =
        [
            (VoltmeterRange.Range_50V, "0–50V"),
            (VoltmeterRange.Range_300V, "0–300V"),
            (VoltmeterRange.Range_500V, "0–500V")
        ];
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.MeterRange", vm.GetRangeSpec().Label)),
            ranges.Select(item => new OptionItem(item.Label, vm.Range == item.Range, () =>
            {
                callbacks.PushUndo();
                vm.Range = item.Range;
                CommitProp(callbacks, vm.DisplayName, item.Label);
            })),
            palette,
            enabled: true);

        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.MeterDisplay")),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.MeterDigital")), vm.DisplayStyle == MeterDisplayStyle.Digital, () =>
                {
                    callbacks.PushUndo();
                    vm.DisplayStyle = MeterDisplayStyle.Digital;
                    CommitProp(callbacks, vm.DisplayName, "Digital");
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.MeterAnalog")), vm.DisplayStyle == MeterDisplayStyle.Analog, () =>
                {
                    callbacks.PushUndo();
                    vm.DisplayStyle = MeterDisplayStyle.Analog;
                    CommitProp(callbacks, vm.DisplayName, "Analog");
                })
            ],
            palette,
            enabled: true);
    }

    private static void BuildAmmeterControls(StackPanel root, AmmeterComponent am, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.MeterCurrent", am.MeasureKind)),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.MeterAC")), am.MeasureKind == CurrentKind.AC, () =>
                {
                    callbacks.PushUndo();
                    am.MeasureKind = CurrentKind.AC;
                    CommitProp(callbacks, am.DisplayName, "AC");
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.MeterDC")), am.MeasureKind == CurrentKind.DC, () =>
                {
                    callbacks.PushUndo();
                    am.MeasureKind = CurrentKind.DC;
                    CommitProp(callbacks, am.DisplayName, "DC");
                })
            ],
            palette,
            enabled: true);

        (AmmeterRange Range, string Label)[] ranges =
        [
            (AmmeterRange.Direct_10A, SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.DirectAmps", "0–10A"))),
            (AmmeterRange.Direct_30A, SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.DirectAmps", "0–30A"))),
            (AmmeterRange.ViaCT_50_5, SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.ViaCt", "50/5A"))),
            (AmmeterRange.ViaCT_100_5, SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.ViaCt", "100/5A"))),
            (AmmeterRange.ViaCT_150_5, SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.ViaCt", "150/5A"))),
            (AmmeterRange.ViaCT_200_5, SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.ViaCt", "200/5A")))
        ];
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.MeterRange", am.GetRangeSpec().Label)),
            ranges.Select(item => new OptionItem(item.Label, am.Range == item.Range, () =>
            {
                callbacks.PushUndo();
                am.Range = item.Range;
                CommitProp(callbacks, am.DisplayName, item.Label);
            })),
            palette,
            enabled: true);

        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.MeterDisplay")),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.MeterDigital")), am.DisplayStyle == MeterDisplayStyle.Digital, () =>
                {
                    callbacks.PushUndo();
                    am.DisplayStyle = MeterDisplayStyle.Digital;
                    CommitProp(callbacks, am.DisplayName, "Digital");
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.MeterAnalog")), am.DisplayStyle == MeterDisplayStyle.Analog, () =>
                {
                    callbacks.PushUndo();
                    am.DisplayStyle = MeterDisplayStyle.Analog;
                    CommitProp(callbacks, am.DisplayName, "Analog");
                })
            ],
            palette,
            enabled: true);
    }

    private static void BuildCtControls(StackPanel root, CurrentTransformerComponent ct, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        (CtRatio Ratio, string Label)[] ratios =
        [
            (CtRatio.Ratio_50_5, "50 / 5A"),
            (CtRatio.Ratio_100_5, "100 / 5A"),
            (CtRatio.Ratio_150_5, "150 / 5A"),
            (CtRatio.Ratio_200_5, "200 / 5A")
        ];
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.CtRatio", ct.GetRatioSpec().Label)),
            ratios.Select(item => new OptionItem(item.Label, ct.Ratio == item.Ratio, () =>
            {
                callbacks.PushUndo();
                ct.Ratio = item.Ratio;
                CommitProp(callbacks, ct.DisplayName, item.Label);
            })),
            palette,
            enabled: true);
    }

    private static void BuildPilotLightControls(StackPanel root, PilotLightComponent pilot, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddCoilRatingSection(
            root,
            pilot.VoltageRating,
            [CoilVoltageRating.DC_12V, CoilVoltageRating.DC_24V, CoilVoltageRating.AC_220V],
            palette,
            target =>
            {
                callbacks.PushUndo();
                pilot.VoltageRating = target;
                pilot.RepairBurnout();
                var (_, _, lbl) = ElectricalAnalysisHelper.GetRatingSpec(target);
                CommitProp(callbacks, pilot.DisplayName, lbl);
            });

        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Color")),
            GetFourLampColors().Select(item =>
            {
                string colLabel = SanitizeDisplayLabel(LocalizationManager.Get(item.Key));
                return new OptionItem(colLabel, pilot.LightColor == item.Color, () =>
                {
                    callbacks.PushUndo();
                    pilot.LightColor = item.Color;
                    CommitProp(callbacks, pilot.DisplayName, colLabel);
                });
            }),
            palette,
            enabled: true);
    }

    private static void BuildResidentialLampControls(StackPanel root, ResidentialLampComponent lamp, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddCoilRatingSection(
            root,
            lamp.VoltageRating,
            [CoilVoltageRating.DC_12V, CoilVoltageRating.DC_24V, CoilVoltageRating.AC_220V],
            palette,
            target =>
            {
                callbacks.PushUndo();
                lamp.VoltageRating = target;
                lamp.RepairBurnout();
                var (_, _, lbl) = ElectricalAnalysisHelper.GetRatingSpec(target);
                CommitProp(callbacks, lamp.DisplayName, lbl);
            });

        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.Color")),
            GetFourLampColors().Select(item =>
            {
                string colLabel = SanitizeDisplayLabel(LocalizationManager.Get(item.Key));
                return new OptionItem(colLabel, lamp.LampColor == item.Color, () =>
                {
                    callbacks.PushUndo();
                    lamp.LampColor = item.Color;
                    CommitProp(callbacks, lamp.DisplayName, colLabel);
                });
            }),
            palette,
            enabled: true);
    }

    private static void BuildMotorLinearTrackControls(StackPanel root, MotorLinearTrackComponent track, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        string posLbl = track.InitialPosition switch
        {
            TrackInitialPosition.Center => "50%",
            TrackInitialPosition.RightAtLS2 => "LS2",
            _ => "LS1"
        };
        (TrackInitialPosition Pos, string Key)[] positions =
        [
            (TrackInitialPosition.LeftAtLS1, "Str.Menu.TrackPosLeft"),
            (TrackInitialPosition.Center, "Str.Menu.TrackPosCenter"),
            (TrackInitialPosition.RightAtLS2, "Str.Menu.TrackPosRight")
        ];
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.TrackInitPos", posLbl)),
            positions.Select(item => new OptionItem(
                SanitizeDisplayLabel(LocalizationManager.Get(item.Key)),
                track.InitialPosition == item.Pos,
                () =>
                {
                    callbacks.PushUndo();
                    track.InitialPosition = item.Pos;
                    track.ApplyInitialPosition();
                    CommitProp(callbacks, track.DisplayName, item.Pos.ToString());
                })),
            palette,
            enabled: true);

        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.TrackDuration", track.TravelDurationSeconds)),
            MotorLinearTrackComponent.SupportedTravelDurations.Select(s =>
            {
                double target = s;
                return new OptionItem(
                    SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.SecUnit", target)),
                    Math.Abs(track.TravelDurationSeconds - target) < 0.1,
                    () =>
                    {
                        callbacks.PushUndo();
                        track.TravelDurationSeconds = target;
                        CommitProp(callbacks, track.DisplayName, $"{target.ToString("0.#", CultureInfo.InvariantCulture)}s");
                    });
            }),
            palette,
            enabled: true);

        AddMotorPowerControls(root, track, palette, callbacks);
    }

    private static void BuildMotor3PinControls(StackPanel root, Motor3Phase3PinComponent m3, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        string connLbl = m3.InternalConnection == Motor3PinConnection.Delta_220V ? "Δ 220V" : "Y 380V";
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.Motor3PinConn", connLbl)),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.MotorStar380")), m3.InternalConnection == Motor3PinConnection.Star_380V, () =>
                {
                    callbacks.PushUndo();
                    m3.InternalConnection = Motor3PinConnection.Star_380V;
                    CommitProp(callbacks, m3.DisplayName, "Y 380V");
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.MotorDelta220")), m3.InternalConnection == Motor3PinConnection.Delta_220V, () =>
                {
                    callbacks.PushUndo();
                    m3.InternalConnection = Motor3PinConnection.Delta_220V;
                    CommitProp(callbacks, m3.DisplayName, "Δ 220V");
                })
            ],
            palette,
            enabled: true);

        AddMotorPowerControls(root, m3, palette, callbacks);
    }

    private static void BuildMotor6PinControls(StackPanel root, Motor3Phase6PinComponent m6, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        string wLbl = m6.WindingType == Motor6PinWindingType.Dahlander2Speed ? "Dahlander 2-Speed" : "Star-Delta (Y-Δ)";
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.Motor6PinWinding", wLbl)),
            [
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.MotorStarDelta")), m6.WindingType == Motor6PinWindingType.StarDelta, () =>
                {
                    callbacks.PushUndo();
                    m6.WindingType = Motor6PinWindingType.StarDelta;
                    CommitProp(callbacks, m6.DisplayName, "Star-Delta");
                }),
                new OptionItem(SanitizeDisplayLabel(LocalizationManager.Get("Str.Menu.MotorDahlander")), m6.WindingType == Motor6PinWindingType.Dahlander2Speed, () =>
                {
                    callbacks.PushUndo();
                    m6.WindingType = Motor6PinWindingType.Dahlander2Speed;
                    CommitProp(callbacks, m6.DisplayName, "Dahlander 2-Speed");
                })
            ],
            palette,
            enabled: true);

        AddMotorPowerControls(root, m6, palette, callbacks);
    }

    private static void AddMotorPowerControls(StackPanel root, Motor3PhaseBaseComponent motor, SheetPalette palette, PropertySheetCallbacks callbacks)
    {
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.MotorPower", motor.RatedPowerKw, motor.NominalCurrentAmps)),
            Motor3PhaseBaseComponent.SupportedPowersKw.Select(kw =>
            {
                double target = kw;
                double estAmps = target switch { <= 1.6 => 3.5, <= 3.2 => 6.8, <= 5.8 => 11.6, _ => 15.5 };
                string label = $"{target.ToString("0.#", CultureInfo.InvariantCulture)} kW ({estAmps.ToString("0.#", CultureInfo.InvariantCulture)} A @ 380V)";
                return new OptionItem(label, Math.Abs(motor.RatedPowerKw - target) < 0.1, () =>
                {
                    callbacks.PushUndo();
                    motor.RatedPowerKw = target;
                    CommitProp(callbacks, motor.DisplayName, $"{target.ToString("0.#", CultureInfo.InvariantCulture)}kW");
                });
            }),
            palette,
            enabled: true);
    }

    private static void AddCoilRatingSection(
        StackPanel root,
        CoilVoltageRating current,
        CoilVoltageRating[] ratings,
        SheetPalette palette,
        Action<CoilVoltageRating> onSelect)
    {
        var (_, _, curSpec) = ElectricalAnalysisHelper.GetRatingSpec(current);
        AddChoiceWrapSection(
            root,
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Menu.CoilVoltage", curSpec)),
            ratings.Select(r =>
            {
                var target = r;
                var (_, _, lbl) = ElectricalAnalysisHelper.GetRatingSpec(target);
                return new OptionItem(lbl, current == target, () => onSelect(target));
            }),
            palette,
            enabled: true);
    }

    private static void AddInlineDelayEditor(
        StackPanel root,
        string title,
        string prompt,
        string initialValue,
        double minSeconds,
        double maxSeconds,
        SheetPalette palette,
        Action<double> onApply)
    {
        root.Children.Add(CreateSectionLabel(title, palette));
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 8
        };
        var delayBox = new TextBox
        {
            Text = initialValue,
            Watermark = prompt,
            MinHeight = TouchButtonMinHeight,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = palette.InputBg,
            Foreground = palette.TextPrimary,
            BorderBrush = palette.ButtonBorder
        };
        Grid.SetColumn(delayBox, 0);

        var applyBtn = CreateActionButton(
            SanitizeDisplayLabel(LocalizationManager.Get("Str.Dialog.Apply")),
            palette.AccentFill,
            Brushes.White,
            palette.AccentBlue,
            enabled: true,
            onClick: () =>
            {
                string raw = (delayBox.Text ?? string.Empty).Trim().Replace(',', '.');
                if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double val) && double.IsFinite(val))
                {
                    double clamped = Math.Clamp(val, minSeconds, maxSeconds);
                    onApply(clamped);
                }
            });
        applyBtn.Padding = new Thickness(16, 0);
        Grid.SetColumn(applyBtn, 1);

        row.Children.Add(delayBox);
        row.Children.Add(applyBtn);
        root.Children.Add(row);
    }

    private static (PilotLightColor Color, string Key)[] GetFourLampColors() =>
    [
        (PilotLightColor.Green, "Str.Color.Green"),
        (PilotLightColor.Red, "Str.Color.Red"),
        (PilotLightColor.Yellow, "Str.Color.Yellow"),
        (PilotLightColor.White, "Str.Color.White")
    ];

    private sealed record OptionItem(string Label, bool IsActive, Action OnSelect);

    private static void AddChoiceWrapSection(
        StackPanel root,
        string sectionTitle,
        IEnumerable<OptionItem> options,
        SheetPalette palette,
        bool enabled)
    {
        root.Children.Add(CreateSectionLabel(sectionTitle, palette));
        var wrap = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var opt in options)
        {
            var captured = opt;
            var btn = CreateSecondaryButton(
                FormatCheckLabel(captured.Label, captured.IsActive),
                palette,
                isActive: captured.IsActive,
                enabled: enabled,
                onClick: captured.OnSelect);
            btn.Margin = new Thickness(0, 0, 8, 8);
            wrap.Children.Add(btn);
        }
        root.Children.Add(wrap);
    }

    private static void CommitProp(PropertySheetCallbacks callbacks, string targetName, string valueSummary, bool rebuildRoutes = false)
    {
        callbacks.CommitChange(
            SanitizeDisplayLabel(LocalizationManager.Format("Str.Status.UpdatedProp", targetName, valueSummary)),
            rebuildRoutes);
    }

    // =========================================================================
    // LÀM SẠCH NHÃN HIỂN THỊ (ĐÓNG INFO-L3a-1 & INFO-L3a-2, 0 SỬA JSON/SANITIZER)
    // =========================================================================

    private static string SanitizeDisplayLabel(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        string cleaned = TextSanitizer.Clean(raw);

        // Lọc/thay thế khối mũi tên U+2190..U+21FF (vd: ⇄ U+21C4, ⇅ U+21C5) gây ô vuông NO GLYPH trên Skia Android
        var sb = new StringBuilder(cleaned.Length);
        for (int i = 0; i < cleaned.Length; i++)
        {
            char c = cleaned[i];
            if (c == '\u2194')
            {
                sb.Append("<->");
                continue;
            }
            if (c == '\u2192')
            {
                sb.Append("->");
                continue;
            }
            if (c >= '\u2190' && c <= '\u21FF')
                continue;
            sb.Append(c);
        }

        string s = sb.ToString();
        while (s.Contains("  ", StringComparison.Ordinal))
            s = s.Replace("  ", " ", StringComparison.Ordinal);
        s = s.Trim();

        // Loại bỏ tiền tố "CW "/"CCW " bị trùng do TextSanitizer đổi ↻/↺ khi chuỗi đã chứa sẵn CW/CCW
        if (s.StartsWith("CW ", StringComparison.Ordinal))
        {
            string rest = s.Substring(3).TrimStart();
            if (rest.Contains("CW", StringComparison.OrdinalIgnoreCase))
                s = rest;
        }
        else if (s.StartsWith("CCW ", StringComparison.Ordinal))
        {
            string rest = s.Substring(4).TrimStart();
            if (rest.Contains("CCW", StringComparison.OrdinalIgnoreCase))
                s = rest;
        }

        return s;
    }

    private sealed record SheetPalette(
        IBrush TextPrimary,
        IBrush TextSecondary,
        IBrush ButtonBg,
        IBrush ButtonBorder,
        IBrush InputBg,
        IBrush Divider,
        IBrush AccentBlue,
        IBrush AccentFill,
        IBrush SuccessFill,
        IBrush SuccessBorder,
        IBrush DangerFill,
        IBrush DangerRed,
        IBrush WarningFill,
        IBrush WarningBorder,
        IBrush PlcFill,
        IBrush PlcTeal,
        IBrush ActiveBg);

    private static SheetPalette ResolveSheetPalette()
    {
        var tokens = ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark);
        return new SheetPalette(
            TextPrimary: ComponentRenderer.CreateSolid(tokens["TextPrimaryBrush"]),
            TextSecondary: ComponentRenderer.CreateSolid(tokens["TextSecondaryBrush"]),
            ButtonBg: ComponentRenderer.CreateSolid(tokens["ButtonBgBrush"]),
            ButtonBorder: ComponentRenderer.CreateSolid(tokens["ButtonBorderBrush"]),
            InputBg: ComponentRenderer.CreateSolid(tokens["InputBgBrush"]),
            Divider: ComponentRenderer.CreateSolid(tokens["DividerBrush"]),
            AccentBlue: ComponentRenderer.CreateSolid(tokens["AccentBlueBrush"]),
            AccentFill: ComponentRenderer.CreateSolid(tokens["AccentPrimaryFillBrush"]),
            SuccessFill: ComponentRenderer.CreateSolid(tokens["AccentSuccessFillBrush"]),
            SuccessBorder: ComponentRenderer.CreateSolid(tokens["AccentGreenBrush"]),
            DangerFill: ComponentRenderer.CreateSolid(tokens["AccentDangerFillBrush"]),
            DangerRed: ComponentRenderer.CreateSolid(tokens["DangerRedBrush"]),
            WarningFill: ComponentRenderer.CreateSolid(tokens["AccentWarningFillBrush"]),
            WarningBorder: ComponentRenderer.CreateSolid(tokens["AccentWarningBrush"]),
            PlcFill: ComponentRenderer.CreateSolid(tokens["AccentPlcFillBrush"]),
            PlcTeal: ComponentRenderer.CreateSolid(tokens["AccentPlcTealBrush"]),
            ActiveBg: ComponentRenderer.CreateSolid(tokens["CardHoverBrush"]));
    }

    private static string FormatCheckLabel(string label, bool isChecked) =>
        isChecked ? $"[x] {label}" : label;

    private static Control CreateTitleHeader(string title, SheetPalette palette) =>
        new TextBlock
        {
            Text = title,
            FontSize = 14.5,
            FontWeight = FontWeight.Bold,
            Foreground = palette.AccentBlue,
            TextWrapping = TextWrapping.Wrap
        };

    private static Control CreateSectionLabel(string text, SheetPalette palette) =>
        new TextBlock
        {
            Text = text,
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            Foreground = palette.TextSecondary,
            Margin = new Thickness(0, 2, 0, 0)
        };

    private static Control CreateDivider(SheetPalette palette) =>
        new Border
        {
            Height = 1,
            Background = palette.Divider,
            Margin = new Thickness(0, 2, 0, 2)
        };

    private static Button CreateActionButton(
        string text,
        IBrush background,
        IBrush foreground,
        IBrush borderBrush,
        bool enabled,
        Action onClick)
    {
        var btn = new Button
        {
            Content = new TextBlock
            {
                Text = text,
                FontSize = 12.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = foreground,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            },
            MinHeight = TouchButtonMinHeight,
            Padding = new Thickness(12, 8),
            CornerRadius = new CornerRadius(9),
            Background = background,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1.2),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            IsEnabled = enabled
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }

    private static Button CreateSecondaryButton(
        string text,
        SheetPalette palette,
        bool isActive,
        bool enabled,
        Action onClick)
    {
        var btn = new Button
        {
            Content = new TextBlock
            {
                Text = text,
                FontSize = 12.5,
                FontWeight = isActive ? FontWeight.Bold : FontWeight.SemiBold,
                Foreground = isActive ? palette.AccentBlue : palette.TextPrimary,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            },
            MinHeight = TouchButtonMinHeight,
            Padding = new Thickness(12, 8),
            CornerRadius = new CornerRadius(9),
            Background = isActive ? palette.ActiveBg : palette.ButtonBg,
            BorderBrush = isActive ? palette.AccentBlue : palette.ButtonBorder,
            BorderThickness = new Thickness(isActive ? 1.5 : 1.0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            IsEnabled = enabled
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }
}
