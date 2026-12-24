using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using WiringSim.Avalonia.Controls;
using WiringSim.Avalonia.Services;
using WiringSim.Core.Services;
using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Enums;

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
/// - 100% đồng bộ Theme Warm Drafting Light / Warm Dark từ ThemeTokenCatalog (WCAG 2.1 AA, 0 mã hex cấm).
/// - 100% tái sử dụng khóa i18n sẵn có qua LocalizationManager + TextSanitizer.Clean (0 sửa JSON, 0 chuỗi isVi ?).
/// - Đổi nhãn thiết bị dùng TextBox inline ngay trong sheet (DEV-18, không mở popup chồng popup).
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
            TextSanitizer.Clean($"{comp.DisplayName}  ({typeLabel})"),
            palette));

        // 2. Sửa cháy / thay mới cảm biến (hoạt động cả Design & Simulation)
        if (comp.IsBurnedOut)
        {
            string repairKey = comp is ITwoWireSensorDevice { IsTwoWireActiveMode: true }
                ? "Str.Menu.RepairSensor"
                : "Str.Menu.RepairBurnout";

            var repairBtn = CreateActionButton(
                TextSanitizer.Clean(LocalizationManager.Get(repairKey)),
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
                    callbacks.CommitChange(
                        TextSanitizer.Clean(LocalizationManager.Format("Str.Status.UpdatedProp", comp.DisplayName, "OK")),
                        false);
                    callbacks.CloseSheet();
                });
            root.Children.Add(repairBtn);
        }

        // 3. Đổi nhãn thiết bị inline (DEV-18 — không mở modal chồng modal)
        root.Children.Add(CreateSectionLabel(TextSanitizer.Clean(LocalizationManager.Get("Str.Menu.RenameTitle")), palette));
        var renameRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 8
        };
        var renameBox = new TextBox
        {
            Text = comp.DisplayName,
            Watermark = TextSanitizer.Clean(LocalizationManager.Format("Str.Menu.RenamePrompt", comp.DisplayName)),
            MinHeight = TouchButtonMinHeight,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = palette.InputBg,
            Foreground = palette.TextPrimary,
            BorderBrush = palette.ButtonBorder,
            IsEnabled = isDesign
        };
        Grid.SetColumn(renameBox, 0);

        var applyRenameBtn = CreateActionButton(
            TextSanitizer.Clean(LocalizationManager.Get("Str.Dialog.Apply")),
            palette.AccentFill,
            Brushes.White,
            palette.AccentBlue,
            enabled: isDesign,
            onClick: () =>
            {
                string nextName = (renameBox.Text ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(nextName) || string.Equals(nextName, comp.DisplayName, StringComparison.Ordinal))
                    return;

                callbacks.PushUndo();
                comp.DisplayName = nextName;
                callbacks.CommitChange(
                    TextSanitizer.Clean(LocalizationManager.Format("Str.Status.UpdatedProp", comp.DisplayName, nextName)),
                    false);
                callbacks.CloseSheet();
            });
        applyRenameBtn.Padding = new Thickness(16, 0);
        Grid.SetColumn(applyRenameBtn, 1);

        renameRow.Children.Add(renameBox);
        renameRow.Children.Add(applyRenameBtn);
        root.Children.Add(renameRow);

        // 4. Biến đổi hình học: Xoay CW/CCW & Lật ngang/dọc (chỉ Design)
        root.Children.Add(CreateSectionLabel(TextSanitizer.Clean(LocalizationManager.Get("Str.Menu.Transform")), palette));

        var transformGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            ColumnSpacing = 8,
            RowSpacing = 8
        };

        var btnCw = CreateSecondaryButton(
            TextSanitizer.Clean(LocalizationManager.Get("Str.Menu.RotateCW")),
            palette,
            isActive: false,
            enabled: isDesign,
            onClick: () =>
            {
                callbacks.PushUndo();
                comp.RotateCW();
                callbacks.CommitChange(
                    TextSanitizer.Clean(LocalizationManager.Format("Str.Status.UpdatedProp", comp.DisplayName, $"{comp.RotationAngle}°")),
                    true);
            });
        Grid.SetRow(btnCw, 0);
        Grid.SetColumn(btnCw, 0);

        var btnCcw = CreateSecondaryButton(
            TextSanitizer.Clean(LocalizationManager.Get("Str.Menu.RotateCCW")),
            palette,
            isActive: false,
            enabled: isDesign,
            onClick: () =>
            {
                callbacks.PushUndo();
                comp.RotateCCW();
                callbacks.CommitChange(
                    TextSanitizer.Clean(LocalizationManager.Format("Str.Status.UpdatedProp", comp.DisplayName, $"{comp.RotationAngle}°")),
                    true);
            });
        Grid.SetRow(btnCcw, 0);
        Grid.SetColumn(btnCcw, 1);

        var btnFlipH = CreateSecondaryButton(
            FormatCheckLabel(TextSanitizer.Clean(LocalizationManager.Get("Str.Menu.FlipH")), comp.IsFlippedHorizontal),
            palette,
            isActive: comp.IsFlippedHorizontal,
            enabled: isDesign,
            onClick: () =>
            {
                callbacks.PushUndo();
                comp.FlipHorizontal();
                callbacks.CommitChange(
                    TextSanitizer.Clean(LocalizationManager.Format("Str.Status.UpdatedProp", comp.DisplayName, "FlipH")),
                    true);
            });
        Grid.SetRow(btnFlipH, 1);
        Grid.SetColumn(btnFlipH, 0);

        var btnFlipV = CreateSecondaryButton(
            FormatCheckLabel(TextSanitizer.Clean(LocalizationManager.Get("Str.Menu.FlipV")), comp.IsFlippedVertical),
            palette,
            isActive: comp.IsFlippedVertical,
            enabled: isDesign,
            onClick: () =>
            {
                callbacks.PushUndo();
                comp.FlipVertical();
                callbacks.CommitChange(
                    TextSanitizer.Clean(LocalizationManager.Format("Str.Status.UpdatedProp", comp.DisplayName, "FlipV")),
                    true);
            });
        Grid.SetRow(btnFlipV, 1);
        Grid.SetColumn(btnFlipV, 1);

        transformGrid.Children.Add(btnCw);
        transformGrid.Children.Add(btnCcw);
        transformGrid.Children.Add(btnFlipH);
        transformGrid.Children.Add(btnFlipV);
        root.Children.Add(transformGrid);

        // 5. Xóa thiết bị & Đóng sheet
        root.Children.Add(CreateDivider(palette));

        var footerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            ColumnSpacing = 8
        };
        var deleteBtn = CreateActionButton(
            TextSanitizer.Clean(LocalizationManager.Get("Str.Menu.DeleteComp")),
            palette.DangerFill,
            Brushes.White,
            palette.DangerRed,
            enabled: isDesign,
            onClick: () =>
            {
                callbacks.DeleteSelected();
                callbacks.CloseSheet();
            });
        Grid.SetColumn(deleteBtn, 0);

        var closeBtn = CreateSecondaryButton(
            TextSanitizer.Clean(LocalizationManager.Get("Str.Dialog.Close")),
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
        string wireTitle = TextSanitizer.Clean(LocalizationManager.Format(
            "Str.Menu.WireHeader",
            $"{wire.TerminalA.Owner.DisplayName}:{wire.TerminalA.Name}",
            $"{wire.TerminalB.Owner.DisplayName}:{wire.TerminalB.Name}"));
        root.Children.Add(CreateTitleHeader(wireTitle, palette));

        // 2. Kéo nhánh dây T-Junction từ điểm ấn giữ (chỉ Design)
        if (callbacks.StartWireBranch is not null)
        {
            var branchBtn = CreateActionButton(
                TextSanitizer.Clean(LocalizationManager.Get("Str.Menu.WireBranchHere")),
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
        root.Children.Add(CreateSectionLabel(TextSanitizer.Clean(LocalizationManager.Get("Str.Menu.WireChangeColor")), palette));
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
            string label = TextSanitizer.Clean(LocalizationManager.Get(key));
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
                        TextSanitizer.Clean(LocalizationManager.Format("Str.Status.UpdatedProp", wireTitle, label)),
                        false);
                });
            btn.Margin = new Thickness(0, 0, 8, 8);
            colorPanel.Children.Add(btn);
        }
        root.Children.Add(colorPanel);

        // 4. Đổi cỡ dây / độ dày nét (4 cỡ, chỉ Design)
        root.Children.Add(CreateSectionLabel(TextSanitizer.Clean(LocalizationManager.Get("Str.Menu.WireChangeGauge")), palette));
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
            string label = TextSanitizer.Clean(LocalizationManager.Get(gauges[i].Key));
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
                        TextSanitizer.Clean(LocalizationManager.Format("Str.Status.UpdatedProp", wireTitle, label)),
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
            TextSanitizer.Clean(LocalizationManager.Get("Str.Menu.WireAddWp")),
            palette,
            isActive: false,
            enabled: isDesign && callbacks.AddWireWaypoint is not null,
            onClick: () =>
            {
                callbacks.AddWireWaypoint?.Invoke(wire, canvasPt);
                callbacks.CloseSheet();
            }));
        wpStack.Children.Add(CreateSecondaryButton(
            TextSanitizer.Clean(LocalizationManager.Get("Str.Menu.WireRemoveWp")),
            palette,
            isActive: false,
            enabled: isDesign && hasWaypoints && callbacks.RemoveNearestWireWaypoint is not null,
            onClick: () =>
            {
                callbacks.RemoveNearestWireWaypoint?.Invoke(wire, canvasPt);
                callbacks.CloseSheet();
            }));
        wpStack.Children.Add(CreateSecondaryButton(
            TextSanitizer.Clean(LocalizationManager.Get("Str.Menu.WireResetAuto")),
            palette,
            isActive: false,
            enabled: isDesign && hasWaypoints && callbacks.ResetWireAutoRoute is not null,
            onClick: () =>
            {
                callbacks.ResetWireAutoRoute?.Invoke(wire);
                callbacks.CloseSheet();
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
            TextSanitizer.Clean(LocalizationManager.Get("Str.Menu.WireDelete")),
            palette.DangerFill,
            Brushes.White,
            palette.DangerRed,
            enabled: isDesign,
            onClick: () =>
            {
                if (callbacks.DeleteWire is not null)
                    callbacks.DeleteWire(wire);
                else
                    callbacks.DeleteSelected();
                callbacks.CloseSheet();
            });
        Grid.SetColumn(deleteBtn, 0);

        var closeBtn = CreateSecondaryButton(
            TextSanitizer.Clean(LocalizationManager.Get("Str.Dialog.Close")),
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
