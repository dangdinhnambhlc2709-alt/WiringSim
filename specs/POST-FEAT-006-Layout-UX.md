Canary UTF-8: » ← %DB

# POST-FEAT-006 — Khắc Phục Chồng Đè Mạch Mẫu, Thanh Trạng Thái Android & Ấn Giữ Chỉnh Thuộc Tính Thiết Bị Trên Mobile

- **Phiên bản đặc tả (Spec Version):** `v1.3`
- **Trạng thái (Status):** `IMPLEMENTED (v1.3 — G5 ký đóng ngày 2026-12-24)` *(đã hoàn tất đủ `4` batch `L1 → L2 → L3a → L3b` trên Allowlist `6` tệp duy nhất, `0` tệp Android, `0` sửa `Strings.*.json`, `168/168 Passed`, Release APK `43.92 MB` `APP_CRASH_LINES = 0`)*
- **Ưu tiên (Priority):** `P1`
- **Phạm vi nền tảng:** `WiringSim.Core` / `WiringSim (WPF — hưởng lợi tự động từ PresetCircuitFactory.cs, 0 tệp sửa riêng)` / `WiringSim.Avalonia` / `WiringSim.Tests` *(**`0` tệp `WiringSim.Android`**)*
- **Tham chiếu bắt buộc:** [00_PROJECT_INVARIANTS.md](./00_PROJECT_INVARIANTS.md) (`v1.10`, mốc nền `168/168` — nâng từ `v1.9`, `164/164`)
- **Ngày tạo / cập nhật:** `2026-12-24` (`v1.3`)

---

## 1. Mục tiêu & Phạm vi (Scope)

Giải quyết dứt điểm `3` vấn đề Layout/UX đã được ghi nhận và tách riêng sau khi đóng `FEAT-006` (`v1.3 IMPLEMENTED`, commit `e33c000`), giữ nguyên kỷ luật `0` tệp Android, `0` chỉnh sửa `Strings.en/vi.json`, `0` chuỗi nội tuyến `isVi ?`, và giữ xanh tuyệt đối nền `164/164` + `S30 = S49 = 0 B`:

- **`REQ-01` (`INFO-R2-PRESET-OVERLAP` — Bố cục mạch mẫu sạch 7/7 trên cả PC WPF & Mobile):**
  - Chỉnh tọa độ mạch mẫu số 6 (`PRESET_PLC_3MOTORS_SEQ`) trong `PresetCircuitFactory.cs` để loại bỏ hoàn toàn chồng đè thân (`KM1 ↔ KM2 ↔ KM3`, đang đè `20 × 140 px`) và chồng đè nhãn tên (`OL2`, `OL3`, `STOP`, `PLC1`).
  - Giãn nhẹ khoảng cách đèn báo trên mạch mẫu số 2 (`PRESET_DOL`: `H2 (TRIP)`) và mạch mẫu số 5 (`PRESET_PLC_SEQ`: `H1..H4`), dời `STOP` khỏi `START` trên `#5` & `#7` (`420 → 440`), và nới bước cột `KM/KD/KY` trên `#3 PRESET_STAR_DELTA` (`300 → 320 px`) để toàn bộ `7/7` mạch mẫu vượt qua công thức `NameTag` bảo thủ của `S73`.
- **`REQ-02` (`INFO-R3-STATUSBAR-OVERLAP` — Thanh đáy Avalonia/Android không chồng đè & không lặp tên mạch):**
  - Chuyển khu vực đáy trong `MainView.axaml` sang `<Grid x:Name="BottomHudGrid" VerticalAlignment="Bottom" ColumnDefinitions="Auto,*" ColumnSpacing="8">` sao cho `StatusPillBorder` không bao giờ đè lên `BtnUndo`, `BtnRedo`, `BtnRotate`, `BtnDelete` ở bất kỳ độ rộng nào (cả portrait lẫn landscape).
  - Ẩn `TxtStatusMessage` khi `width < 1050 dp` **HOẶC** khi thông điệp lặp lại `_projectTitle` (khử lặp tên mạch từ `LoadPreset` / `OpenProjectAsync`).
  - Bổ sung bố cục gọn riêng cho màn hình dọc **portrait `< 640 dp`** (như `Pixel 4a (5G)` dọc `~393 dp`) để không ép nát `StatusPillBorder`.
- **`REQ-03` (`UX-MOBILE-LONGPRESS` Lõi + Thao tác chung & Dây dẫn — Batch `L3a`):**
  - Thêm bộ phát hiện cử chỉ ấn giữ (`DispatcherTimer` ~`480 ms`, slop `10–12 dp`) trên `AvaloniaWiringCanvas` với đầy đủ chốt hủy an toàn (ngón thứ 2 pinch-zoom, kéo vượt slop, thả tay, mất capture, đang nối dây nháp, kéo nhánh T-Junction, đang giữ `HitZone` khi Simulate, detach khỏi visual tree) và chống `Tap`/`Drag` giả.
  - Thêm overlay/bottom-sheet cuộn được (`DevicePropertySheetOverlay` trên `HudLayerGrid` trong `MainView.axaml`, nút chạm `>= 42 dp`, token động `ThemeTokenCatalog` đạt WCAG 2.1 AA) hỗ trợ đầy đủ thao tác chung linh kiện (Sửa cháy hỏng, Xoay CW/CCW, Lật H/V, Đổi nhãn inline `TextBox` không mở popup chồng popup, Xóa) và toàn bộ menu dây dẫn (Tạo nhánh T-Junction, 5 màu IEC, 4 cỡ dây, Thêm/Xóa waypoint, Khôi phục auto-route, Xóa dây).
- **`REQ-04` (`UX-MOBILE-LONGPRESS` 24 Nhóm / 33 Nhánh Thiết Bị — Batch `L3b`):**
  - Hoàn thiện `AvaloniaPropertySheetBuilder.cs` bao phủ đầy đủ `24` nhóm thiết bị (tương ứng toàn bộ `33` nhánh `case` + `ITwoWireSensorDevice` trong WPF `ContextMenuBuilder.cs`), tái sử dụng `100%` khóa `Str.Menu.*` / `Str.Dialog.*` / `Str.Color.*` / `Str.Wire.*` sẵn có qua `TextSanitizer.Clean(...)`.

---

## 2. Những gì KHÔNG làm (Out of Scope)

- **KHÔNG** chỉnh sửa bất kỳ tệp nào trong **`WiringSim.Android/`** (`0` tệp Android, không thêm rung haptic — `[VERIFY-36](A)`, `[VERIFY-42](A)`).
- **KHÔNG** chỉnh sửa **`WiringSim.Core/Resources/Strings.en.json`** hay **`Strings.vi.json`** (`0` sửa JSON, giữ nguyên `1096/1096` khóa, `4/4` khóa `Str.Plc.*`, và `44` khóa mồ côi — `[VERIFY-41](A)`).
- **KHÔNG** chỉnh sửa **`SchematicView.axaml(.cs)`** hay **`AvaloniaSchematicCanvas.cs`** (`[VERIFY-40](A)`).
- **KHÔNG** chỉnh sửa bất kỳ tệp mã nguồn nào thuộc **`WiringSim/` (WPF)** (WPF tự động nhận sửa đổi tọa độ mạch mẫu từ `WiringSim.Core/Models/Presets/PresetCircuitFactory.cs`).
- **KHÔNG** sửa `PlcLadderView.*`, `App.axaml(.cs)`, `AvaloniaThemeManager.cs`, `ThemeTokenCatalog.cs`, `AppSettingsService.cs`, `*.csproj`, `global.json`, hay các tệp đặc tả cũ `FEAT-001..006*.md`.
- **KHÔNG** sửa đổi, vô hiệu hóa (`Skip`) hay xóa bất kỳ Unit Test nào trong nền `164/164` hiện có.

---

## 3. Bảng hành vi chi tiết & Trường hợp biên (Behavior & Edge Cases)

| Mã | Ngữ cảnh / Điều kiện vào | Hành vi mong đợi (Expected Behavior) | Trường hợp biên & Ngoại lệ (Edge Cases) |
|---|---|---|---|
| `BH-01` | Nạp Mạch mẫu số 6 (`PRESET_PLC_3MOTORS_SEQ` trong `PresetCircuitFactory.cs:524–615`) trên PC WPF hoặc Mobile | Giữ bước lưới `20 px`, dãn bước cột động lực lên **`300 px`** (đồng bộ Mạch mẫu #3): Cột 1 `X=40` (`3P 380V (40,40)`, `QF1 (40,180)`, `KM1 (40,340)`, `OL1 (40,520)`, `M1 (40,700)`); Cột 2 `X=340` (`KM2 (340,340)`, `OL2 (340,520)`, `M2 (340,700)`); Cột 3 `X=640` (`KM3 (640,340)`, `OL3 (640,520)`, `M3 (640,700)`); Khối điều khiển/PLC dời phải `+220 px`: `DC 24V (960,40)`, `START (1140,40)`, `STOP (1300,40)`, `PLC1 (960,220)`, `H_FAULT (OL) (1300,520)`. | Khoảng hở thực tế: `KM1→KM2` & `KM2→KM3` = `60 px` (nhãn ~`38 px`); `OL1→OL2→OL3` = `100 px`; `KM3→PLC1` = `80 px`; `START→STOP` = `60 px`. Không đổi dây nối logic (`54` dây auto-route tự cập nhật: `33` dây động lực + `21` dây điều khiển — đồng bộ từ con số ghi chú `46` ở `v1.0–v1.2` theo `INFO-L1-1`, khớp `S73 Assert.Equal(54, ...)`), không đổi chương trình PLC. |
| `BH-02` | Nạp Mạch mẫu `#2` (`PRESET_DOL`), `#3` (`PRESET_STAR_DELTA`), `#5` (`PRESET_PLC_SEQ`) và `#7` (`PRESET_PLC_TRAFFIC_LIGHT`) | `#2`: dời `H2 (TRIP)` `(880, 520)` → **`(920, 520)`** (`gapX = 100 px` từ `H1 (RUN)`). `#5`: dãn 4 đèn `H1..H4` `X = 180, 310, 440, 570` → **`180, 360, 540, 760`** (`Y = 500`, `gapX = 100 / 100 / 140 px`). `#5` & `#7`: dời `STOP` `X = 420` → **`440`** (`Y = 40`, `gapX = 60 px` từ `START [280..380]`, sửa lỗi đè nhãn thật ~`4 px`). `#3`: nới bước cột `KM / KD (Δ) / KY (Y)` từ `300 → 320 px` (**`120 / 440 / 760`**, `gapX = 80 px`), đồng thời dời đồng bộ các linh kiện cùng trục cột 2 (`+20 px`), cột 3 (`+40 px`) và cụm điều khiển phải (`+40 px`). | Chỉ giữ nguyên tọa độ Mạch mẫu `#1` (`PRESET_LAMP`) và `#4` (`PRESET_2WIRE_AC_RELAY`). Giữ nguyên công thức bảo thủ `width = DisplayName.Length * 7.5 + 16`, `right = X - 4` trong `S73`; mọi tọa độ mới là bội số của `20 px` khớp snap-to-grid. |
| `BH-03` | Hiển thị thanh đáy trong `MainView.axaml` ở chế độ ngang/rộng (`width >= 640 dp`, gồm `Pixel 4a (5G)` landscape `~851 dp`) | Gói cụm 4 nút đáy trái (`BtnUndo`, `BtnRedo`, `BtnRotate`, `BtnDelete`) và `StatusPillBorder` vào chung `<Grid x:Name="BottomHudGrid" VerticalAlignment="Bottom" ColumnDefinitions="Auto,*" ColumnSpacing="8">`: cụm nút ở `Grid.Column="0"`, `StatusPillBorder` ở `Grid.Column="1"` (`HorizontalAlignment="Right"`). | `StatusPillBorder` bị giới hạn hình học trong `Column 1` — **tuyệt đối không thể tràn sang đè `BtnRotate`/`BtnDelete`** ngay cả khi `SafeAreaInsets` trừ rộng notch + nav bar. Giữ nguyên `x:Name` của mọi control (`S40`). |
| `BH-04` | Cập nhật `TxtStatusMessage` và responsive breakpoint `< 1050 dp` (`MainView.axaml.cs`) | (1) `ApplyResponsiveLayout`: tách riêng `bool isCompactStatus = width < 1050.0;` và `bool isPortraitNarrow = width < 640.0;`, **KHÔNG** dùng chung `isWideOrTablet` (`>= 800.0`). Chỉ cho phép `TxtStatusMessage` hiển thị khi `!isCompactStatus && !_statusRepeatsProjectTitle`. (2) Khử lặp tên mạch qua **helper bắt buộc `SetStatusMessage(string? msg)`**: mọi lệnh gán `TxtStatusMessage.Text` (kể cả `MainView.axaml.cs:70` `StatusMessageChanged`, `LoadPreset` `L1094`, `OpenProjectAsync` `L339`) phải đi qua `SetStatusMessage(string? msg)` (đặt `_statusRepeatsProjectTitle`, kiểm `width >= 1050.0`, cập nhật `TxtStatusMessage.IsVisible`). Không gán trực tiếp `TxtStatusMessage.Text = ...` ngoài helper này. Khi phát sinh thông điệp vận hành khác (đổi chế độ, Undo/Redo, lỗi ngắn mạch, cập nhật thuộc tính) thì `_statusRepeatsProjectTitle = false` và hiển thị bình thường nếu `width >= 1050.0`. | Trên `Pixel 4a (5G)` landscape (`~851 dp`), `width < 1050 dp` ⇒ `TxtStatusMessage` ẩn sạch, `TxtProjectName.MaxWidth = 170 dp` → `StatusPillBorder` chỉ rộng ~`370 dp`, cộng `294 dp` (4 nút) + `8 dp` = `672 dp < ~750 dp` khả dụng ⇒ cả 4 nút và pill đều hiển thị trọn vẹn, 0 chồng đè. |
| `BH-05` | Hiển thị thanh đáy trên màn hình dọc **portrait `< 640 dp`** *(đã chốt `v1.1` khi ký `G4`: giữ ngưỡng icon-only `< 420.0 dp`)* | Khi `width < 640.0`: chuyển `BottomHudGrid` sang bố cục **2 hàng** (`Row 0` = `StatusPillBorder` căn phải/giãn ngang gọn, ẩn `TxtCircuitStats` & `TxtStatusMessage`, `TxtProjectName.MaxWidth = Math.Max(110, width - 210)`; `Row 1` = cụm 4 nút `BtnUndo`, `BtnRedo`, `BtnRotate`, `BtnDelete` căn trái, đồng thời ẩn chữ `TxtBtnRotate`/`TxtBtnDelete` về dạng nút icon `44 × 42` nếu `width < 420.0`). Khi `width >= 640.0`: trả về 1 hàng (`Row 0`, `Column 0` & `Column 1`), khôi phục `TxtCircuitStats` và chữ `TxtBtnRotate`/`TxtBtnDelete`. | Trên `Pixel 4a (5G)` portrait (`~393 dp`): không ép nát `StatusPillBorder`, 4 nút vẫn chạm thoải mái (`>= 42 dp`), không va chạm nút `BtnPalette` hay `SafeAreaInsets`. |
| `BH-06` | Người dùng ấn giữ `1` ngón tay lên linh kiện hoặc dây dẫn trên `AvaloniaWiringCanvas` (`L3a`) | Khi `OnPointerPressed` trúng linh kiện (không đang ở `HitZone` nhấn-giữ của Simulate) hoặc trúng dây dẫn (ở chế độ `Design` hoặc `Simulate` — với dây dẫn chỉ bật thao tác phù hợp chế độ): khởi chạy `DispatcherTimer` chu kỳ **`480 ms`**, lưu `_longPressPointerId`, `_longPressStartScreenPt`, `_longPressStartCanvasPt`, `_longPressTargetComponent` hoặc `_longPressTargetWire`. Khi hết `480 ms` mà chưa bị hủy: đặt `_longPressTriggered = true`, chọn đối tượng mục tiêu + `InvalidateVisual()` (phản hồi thị giác nhẹ), hủy trạng thái drag/branch đang chờ, và phát sự kiện `ComponentLongPressed` hoặc `WireLongPressed`. | Giữ nguyên ngưỡng `CheckDoubleTap` (`380 ms` / `28 px`) cho VFD/PLC — thả tay trước `480 ms` không kích hoạt ấn giữ. Không tạo cấp phát mới trong `OnPointerMoved` (chỉ so sánh khoảng cách bình phương `dx*dx + dy*dy > 100.0` cho slop `10 dp`). |
| `BH-07` | Các điều kiện hủy ấn giữ & chống `Tap`/`Drag` giả (`AvaloniaWiringCanvas.cs`) | Hủy dừng `_longPressTimer` ngay lập tức khi: (1) `_activePointers.Count >= 2` / `BeginMultiTouchNavigation()`, (2) con trỏ dịch chuyển `> 10 dp` so với `_longPressStartScreenPt`, (3) `OnPointerReleased`, (4) `OnPointerCaptureLost`, (5) `OnDetachedFromVisualTree`, (6) `ResetInteractionState()`, (7) đang nối dây nháp (`_wireStartTerminal is not null`), (8) `_pendingWireDragBranchSource` chuyển sang kéo nhánh, (9) ở chế độ `Simulate` có `_heldComponent is not null` hoặc `_draggingAh3 is not null` hoặc trúng `HitZone` loại `PUSHBUTTON_HOLD` / `SENSOR_HOLD` / `AH3_DIAL`. | Khi `_longPressTriggered == true`: hủy `_isDraggingComponent = false` mà **không** ghi lịch sử Undo, hủy `_pendingWireDragBranchSource = null`, và nuốt trọn sự kiện `OnPointerReleased` tương ứng để không gây chọn lại hay thả kéo giả. |
| `BH-08` | Mở/đóng & hiển thị `DevicePropertySheetOverlay` (`MainView.axaml(.cs)`, `L3a`) | Đặt `<Border x:Name="DevicePropertySheetBackdrop">` (Z-order **trên** `HudLayerGrid`, cùng tầng với `VfdOverlay` / `PresetsModal`) chứa card cuộn (`ScrollViewer`) neo đáy (mobile portrait) hoặc căn giữa gọn (`MaxWidth="460"`, `MaxHeight = Math.Max(280, height - 48)`). Mọi nút thao tác có `MinHeight="42"`. Toàn bộ màu nền/viền/chữ dùng `{DynamicResource ...}` từ `ThemeTokenCatalog` (đạt WCAG 2.1 AA ở cả Light & Dark, 0 mã hex cấm `S69`). Chạm vùng tối nền, bấm nút Đóng (`Str.Dialog.Close`), hoặc chuyển chế độ ứng dụng sẽ đóng sheet sạch sẽ. | Đang mở sheet mà xoay màn hình → `ApplyResponsiveLayout` tự cập nhật `MaxHeight`. Đang mở sheet mà đổi Light/Dark → `DynamicResource` tự đổi màu đồng bộ. |
| `BH-09` | Thao tác chung cho mọi linh kiện trong Sheet (`L3a`) | Hiển thị tiêu đề `TextSanitizer.Clean($"{comp.DisplayName}  ({typeLabel})")` *(Pre-check `L3a`: xác nhận `ElectricalComponent.TypeKey` tồn tại; nếu không có, dùng `comp.GetType().Name` cho tiêu đề sheet)*, sau đó: (1) Nếu `comp.IsBurnedOut`: nút sửa cháy (`Str.Menu.RepairSensor` cho `ITwoWireSensorDevice { IsTwoWireActiveMode: true }`, ngược lại `Str.Menu.RepairBurnout`) — hoạt động ở cả Design/Simulate. (2) Khối Đổi nhãn inline: `TextBox` điền sẵn `comp.DisplayName` + nút `Str.Dialog.Apply` (tiêu đề `Str.Menu.RenameTitle`, placeholder `Str.Menu.RenamePrompt`, **không mở dialog chồng dialog**). (3) Khối Biến đổi hình học (`Str.Menu.Transform`, chỉ bật khi `AppMode.Design`): `Str.Menu.RotateCW`, `Str.Menu.RotateCCW`, `Str.Menu.FlipH` (hiện trạng thái bật/tắt), `Str.Menu.FlipV`. (4) Nút xóa (`Str.Menu.DeleteComp`, màu `DangerRedBrush`, chỉ bật khi `Design`). | Mọi sửa đổi thành công phải gọi `PushUndoSnapshotForExternalEdit()` trước khi mutate, rồi `CommitExternalCircuitChange(statusMsg, rebuildRoutes: ..., invalidate: true)` và tự re-simulate nếu đang ở `AppMode.Simulate`. |
| `BH-10` | Menu dây dẫn khi ấn giữ lên dây (`L3a`) | Tiêu đề `Str.Menu.WireHeader` (`CompA:TermA ↔ CompB:TermB`). Các nhóm điều khiển: (1) `Str.Menu.WireBranchHere` (chỉ Design — đóng sheet và bắt đầu kéo nhánh T-Junction tại điểm ấn giữ `canvasPt`), (2) `Str.Menu.WireChangeColor` (5 màu IEC: `Str.Wire.FullRed/Yellow/Blue/Black/Green`, đánh dấu màu đang chọn), (3) `Str.Menu.WireChangeGauge` (`1.5 / 2.0 / 3.0 / 4.0 px` dùng `Str.Menu.WireGauge15/20/30/40`, chỉ Design), (4) `Str.Menu.WireAddWp` (Design), `Str.Menu.WireRemoveWp` (Design & `wire.Waypoints.Count > 0`), `Str.Menu.WireResetAuto` (Design & `wire.Waypoints.Count > 0`), (5) `Str.Menu.WireDelete` (`DangerRedBrush`, Design). | Chọn đổi màu/cỡ dây cập nhật tức thì trên canvas và cập nhật trạng thái nút chọn trong sheet (hoặc đóng sheet theo thao tác hủy/nhánh). Khi ở chế độ `Simulate`: chỉ cho phép xem/đổi màu dây (khớp `ContextMenuBuilder.BuildWireMenu`), vô hiệu hóa sửa hình học/xóa dây. |
| `BH-11` | Đầy đủ `24` nhóm / `33` nhánh thiết bị đặc thù (`L3b`) | `AvaloniaPropertySheetBuilder.AppendDeviceSpecificControls(...)` đối chiếu `1:1` toàn bộ `33` nhánh `case` trong `ContextMenuBuilder.BuildComponentMenu`: (1) `DcSourceComponent`, (2) `Ac1PhaseSourceComponent`, (3) `Ac3PhaseSourceComponent`, (4) `MccbComponent`, (5) `ICircuitBreaker` (`Mcb1Phase`/`Mcb3Phase`), (6) `PushButtonComponent`, (7) `IlluminatedPushButtonComponent`, (8) `EmergencyStopComponent`, (9) `FuseComponent`, (10) `KnifeSwitchComponent`, (11) `CamSwitchComponent`, (12) `SwitchComponent`, (13) `LimitSwitchComponent`, (14) `MicroSwitchComponent`, (15) `VfdComponent` (mở `VfdOverlay`), (16) `PlcControllerComponent` (Mở Ladder / Mở Tag Table / CPU RUN-STOP / System Memory / Clock Memory), (17) `ContactorComponent`, (18) `IntermediateRelayComponent`, (19) `ThermalOverloadRelayComponent`, (20) `TimerOnDelayComponent`, (21) `RotaryTimerAh3Component`, (22) `IndustrialSensorComponent`, (23) `CylinderReedSwitchComponent`, (24) `ThermalSwitchComponent`, (25) `FloatSwitchComponent`, (26) `VoltmeterComponent`, (27) `AmmeterComponent`, (28) `CurrentTransformerComponent`, (29) `PilotLightComponent`, (30) `ResidentialLampComponent`, (31) `MotorLinearTrackComponent`, (32) `Motor3Phase3PinComponent`, (33) `Motor3Phase6PinComponent`. | Với `TimerOnDelayComponent` và `RotaryTimerAh3Component` (`Str.Menu.CustomDelay`): dùng **`TextBox` nhập số inline + nút `Str.Dialog.Apply`** ngay trong sheet (kiểm `double.TryParse` với `CultureInfo.InvariantCulture` / thay `,`→`.`, kẹp dải hợp lệ giống WPF), **không mở modal chồng modal**. Các thiết bị đổi cấu trúc chân (PushButton ContactCfg, EmergencyStop, KnifeSwitch, Contactor Aux, Relay 8/14 chân, Timer 1C/8 chân, Sensor wiring mode) chỉ bật ở `AppMode.Design` giống `ContextMenuBuilder.cs`. |
| `BH-12` | Kỷ luật i18n & làm sạch chuỗi (`0` sửa JSON) | Mọi nhãn hiển thị lấy từ `LocalizationManager.Get/Format(...)` đi qua `TextSanitizer.Clean(...)` (tái sử dụng `163` khóa đã xác minh có mặt `100%` trong `Strings.en.json` & `Strings.vi.json`, cộng `Str.Dialog.Apply` / `Str.Dialog.Close` / `Str.Dialog.Cancel`). Không thêm bất kỳ chuỗi điều kiện `isVi ?` nào (`DEV-09 = 0`). | Nếu có giá trị số kỹ thuật không phụ thuộc ngôn ngữ (`24V DC`, `380V AC`, `16A`, `2.2 kW`, `50/5A`) thì định dạng bằng `CultureInfo.InvariantCulture` giống `ContextMenuBuilder.cs`. |

---

## 4. Hợp đồng API & Danh sách tệp được phép sửa (API Contracts & File Allowlist)

### 4.1. Chữ ký API hiện có được bảo toàn (Existing Contracts — No Breaking Changes)
- **`WiringSim.Core.Models.Presets.PresetCircuitFactory`**: giữ nguyên danh sách 7 `PresetCircuitDefinition` (`Presets`), tên ID `PRESET_*`, chữ ký `Build(...)` / `BuildWithSchematic()`, và các phương thức `public static PlcProgramModel Build*Program()`.
- **`WiringSim.Avalonia.Views.MainView`** (`MainView.axaml` & `MainView.axaml.cs`):
  - Giữ nguyên toàn bộ `x:Name` nhạy cảm (`HudLayerGrid`, `BtnUndo`, `BtnRedo`, `BtnRotate`, `TxtBtnRotate`, `BtnDelete`, `TxtBtnDelete`, `StatusPillBorder`, `TxtProjectName`, `TxtModeBadge`, `TxtStatusMessage`, `TxtCircuitStats`, `TxtZoomInfo`, `VfdOverlay`, `PlcLadderOverlayView`, `SchematicOverlayView`).
  - Bảo toàn `ApplySafeAreaInsets(Thickness insets)` đủ 4 cạnh (`S40`), `OnToggleThemeClick` gọi `AppSettingsService.SaveThemePreference(` (`S72`), `ApplyUiChromeTheme`, bộ chia `/2` (10 Hz) PLC monitor (`S53`/`S58`), `0` chuỗi `isVi ?` (`S64`).
- **`WiringSim.Avalonia.Controls.AvaloniaWiringCanvas`**:
  - Giữ nguyên toàn bộ thuộc tính & sự kiện `public` hiện có (`Components`, `Wires`, `SelectedComponent`, `SelectedWire`, `CanUndo`, `CanRedo`, `CurrentMode`, `ZoomScale`, `CircuitModified`, `SelectionChanged`, `UserInteractedInSimulation`, `StatusMessageChanged`, `ZoomChanged`, `VfdControlRequested`, `PlcControlRequested`, `ResetInteractionState`, `RotateSelectedComponent`, `DeleteSelected`, `Undo`, `Redo`, `FitToContent`, `RebuildWireRoutes`).
  - Bảo toàn tuyệt đối các chốt `S53` & `S58`: `GridBrushCache`, `TileMode.Tile`, ngưỡng `ZoomScale < 0.42` / `>= 12.0`, dòng comment nguyên văn `// _hitZones chỉ lưu thiết bị trong viewport +100px đệm (DEV-12, [VERIFY-20](a))`, `_animationRafCallback`, không gọi `AnalyzeWireTopology` trong `OnPointerMoved`/`FlushPendingDragMove`, không `.Take(2).ToArray()`.

### 4.2. Kiểu dữ liệu, Sự kiện & Phương thức mới / mở rộng
1. **Trên `WiringSim.Avalonia.Controls.AvaloniaWiringCanvas` (Batch `L3a`):**
   - Sự kiện mới:
     ```csharp
     public event Action<ElectricalComponent>? ComponentLongPressed;
     public event Action<WireModel, Point>? WireLongPressed;
     ```
   - Phương thức trợ giúp an toàn cho sheet thao tác từ ngoài (không phá vỡ đóng gói stack Undo nội bộ):
     ```csharp
     public void PushUndoSnapshotForExternalEdit();
     public void CommitExternalCircuitChange(string? statusMessage = null, bool rebuildRoutes = true, bool markModified = true);
     public void StartBranchWireFromSheet(WireModel wire, Point canvasPt);
     public void AddWireWaypointAt(WireModel wire, Point canvasPt);
     public void RemoveNearestWireWaypoint(WireModel wire, Point canvasPt);
     public void ResetWireToAutoRoute(WireModel wire);
     ```
2. **Tệp helper mới `WiringSim.Avalonia/Helpers/AvaloniaPropertySheetBuilder.cs` (namespace `WiringSim.Avalonia.Helpers`, tạo ở `L3a`, mở rộng ở `L3b` — *Pre-check `L3a`: xác nhận `ElectricalComponent.TypeKey` tồn tại; nếu không có, dùng `comp.GetType().Name` cho tiêu đề sheet*):**
   ```csharp
   public sealed record PropertySheetCallbacks(
       Action PushUndo,
       Action<string, bool> CommitChange,
       Action CloseSheet,
       Action DeleteSelected,
       Action<VfdComponent> OpenVfdKeypad,
       Action<PlcControllerComponent, bool> OpenPlcLadder,
       Action<WireModel, Point> StartWireBranch,
       Action<WireModel, Point> AddWireWaypoint,
       Action<WireModel, Point> RemoveNearestWireWaypoint,
       Action<WireModel> ResetWireAutoRoute);

   public static class AvaloniaPropertySheetBuilder
   {
       public static Control BuildComponentSheetContent(
           ElectricalComponent comp,
           AppMode currentMode,
           PropertySheetCallbacks callbacks);

       public static Control BuildWireSheetContent(
           WireModel wire,
           Point canvasPt,
           AppMode currentMode,
           PropertySheetCallbacks callbacks);
   }
   ```

### 4.3. Danh sách tệp được phép sửa / tạo mới (`File Allowlist` — 4 Batch tuần tự `L1 → L2 → L3a → L3b`)

> **Kỷ luật SDD:** Tổng cộng chỉ có **`6` tệp duy nhất** trong toàn bộ `POST-FEAT-006` (`4` tệp `MODIFY`, `2` tệp `CREATE`), chia thành 4 batch độc lập, mỗi batch qua đủ tuyến kiểm toán 5 bước + `G5-smoke-lite` trước khi sang batch kế tiếp.

| Batch | Thao tác | Đường dẫn tương đối từ gốc dự án | Mục đích thay đổi | Mốc Test sau Batch |
|---|---|---|---|---|
| **`L1`** | `MODIFY` | `WiringSim.Core/Models/Presets/PresetCircuitFactory.cs` | Sửa tọa độ `#6` (`KM1/KM2/KM3`, `OL2/OL3`, `PLC1/START/STOP`) + giãn nhãn đèn `#2` (`H2`), `#5` (`H1..H4`) + dời `STOP` `#5`/`#7` (`420 → 440`) + nới cột `#3 PRESET_STAR_DELTA` (`300 → 320 px`, dời đồng bộ cột 2/3 & cụm phải) | `165/165` (`+S73`) |
| **`L1`** | `CREATE` | `WiringSim.Tests/LayoutAndMobileUxTests.cs` | Tạo bộ kiểm thử mới, thêm `[Fact] S73_*` kiểm `0` body overlap & `0` NameTag overlap trên cả `7/7` mạch mẫu | `165/165` |
| **`L2`** | `MODIFY` | `WiringSim.Avalonia/Views/MainView.axaml` | Đặt thanh đáy vào `BottomHudGrid` (`ColumnDefinitions="Auto,*"`, `ColumnSpacing="8"`), chống chồng đè tuyệt đối | `166/166` (`+S74`) |
| **`L2`** | `MODIFY` | `WiringSim.Avalonia/Views/MainView.axaml.cs` | Tách biến `isCompactStatus` (`< 1050 dp`) & `isPortraitNarrow` (`< 640 dp`, icon-only `< 420 dp`) trong `ApplyResponsiveLayout`; mọi gán `TxtStatusMessage.Text` đi qua helper `SetStatusMessage(string? msg)` khử lặp tên mạch | `166/166` |
| **`L2`** | `MODIFY` | `WiringSim.Tests/LayoutAndMobileUxTests.cs` | Thêm `[Fact] S74_*` khóa cấu trúc thanh đáy, breakpoint, khử lặp tên mạch & chốt `S40`/`S69`/`S72` | `166/166` |
| **`L3a`** | `MODIFY` | `WiringSim.Avalonia/Controls/AvaloniaWiringCanvas.cs` | Bộ phát hiện ấn giữ `DispatcherTimer` (`480 ms`, slop `10 dp`), hủy an toàn, sự kiện `ComponentLongPressed`/`WireLongPressed` & helper sheet | `167/167` (`+S75`) |
| **`L3a`** | `CREATE` | `WiringSim.Avalonia/Helpers/AvaloniaPropertySheetBuilder.cs` | Dựng UI Bottom-sheet cho thao tác chung linh kiện (kèm Rename inline) + toàn bộ menu dây dẫn, dùng `ThemeTokenCatalog` & `Str.Menu.*` | `167/167` |
| **`L3a`** | `MODIFY` | `WiringSim.Avalonia/Views/MainView.axaml` | Thêm `DevicePropertySheetBackdrop` / `DevicePropertySheetOverlay` (Z-order trên `HudLayerGrid`, nút `>= 42 dp`) | `167/167` |
| **`L3a`** | `MODIFY` | `WiringSim.Avalonia/Views/MainView.axaml.cs` | Nối sự kiện long-press → mở/đóng sheet, callback Undo/refresh/re-simulate, giới hạn `MaxHeight` khi xoay màn hình | `167/167` |
| **`L3a`** | `MODIFY` | `WiringSim.Tests/LayoutAndMobileUxTests.cs` | Thêm `[Fact] S75_*` khóa timer/slop/cancel guards/Simulate-hold guard/detach cleanup/common+wire actions/`0` `isVi ?`/`0` Android | `167/167` |
| **`L3b`** | `MODIFY` | `WiringSim.Avalonia/Helpers/AvaloniaPropertySheetBuilder.cs` | Bổ sung đầy đủ `24` nhóm / `33` nhánh thiết bị đối chiếu `1:1` `ContextMenuBuilder.cs` (kèm inline numeric input cho Timer/AH3) | `168/168` (`+S76`) |
| **`L3b`** | `MODIFY` | `WiringSim.Avalonia/Views/MainView.axaml.cs` | Nối đầy đủ callback hành động đặc thù (Mở VFD/PLC Ladder/Tag Table, Test Trip, Reset quá nhiệt, CPU RUN/STOP, refresh simulate) | `168/168` |
| **`L3b`** | `MODIFY` | `WiringSim.Tests/LayoutAndMobileUxTests.cs` | Thêm `[Fact] S76_*` khóa đủ `24` nhóm / `33` kiểu thiết bị parity, `0` `isVi ?`, `0` hex cấm WCAG `#2DD4BF`/`#FDE047`/`#FCA5A5` | `168/168` |

---

## 5. Ma trận kiểm thử bắt buộc (Test Matrix)

Mọi mục dưới đây triển khai trong **`WiringSim.Tests/LayoutAndMobileUxTests.cs`** (UTF-8 không BOM, `0` `[Theory]`, đúng `+4` `[Fact]`), nâng mốc nền từ **`164/164` → `168/168`** (0 Error, 0 C# Warning, giữ `2 XA0141`, giữ xanh toàn bộ `164/164` cũ và `S30 = S49 = 0 B`):

| Mã Test | Batch | Tên `[Fact]` chính xác | Kịch bản kiểm chứng (Given / When / Then) |
|---|---|---|---|
| **`S73`** | `L1` | `S73_PresetCircuitLayouts_HaveZeroBodyAndNameTagOverlapAcrossAllPresets` | Duyệt toàn bộ `7/7` mạch mẫu trong `PresetCircuitFactory.Presets`: (1) Kiểm mọi cặp linh kiện `(i, j)` có giao nhau trên `GetVisualBounds()` = **`0`**; (2) Với mọi linh kiện có nhãn bên trái (`!leftHasTerminals` khi `topHasTerminals`), tính hộp nhãn ước lượng bảo thủ (`width = DisplayName.Length * 7.5 + 16`, cách mép trái `4 px`) và kiểm giao nhau với thân linh kiện khác trên cùng băng Y = **`0`**; (3) Xác nhận riêng Mạch mẫu #6 còn đủ `16` linh kiện, `54` dây nối (`33` động lực + `21` điều khiển — đồng bộ `INFO-L1-1`, khớp `S73 Assert.Equal(54, ...)`), và `KM1/KM2/KM3` có khoảng hở ngang `>= 60 px`. |
| **`S74`** | `L2` | `S74_AvaloniaBottomStatusBar_NonOverlappingGrid_ResponsiveBreakpoints_AndNoDuplicateTitle` | Quét tĩnh `MainView.axaml` & `MainView.axaml.cs`: (1) Xác nhận `BottomHudGrid` đặt cụm nút đáy (`BtnUndo`, `BtnRedo`, `BtnRotate`, `BtnDelete`) ở `Column 0` và `StatusPillBorder` ở `Column 1` (không còn nằm chồng cùng ô không chia cột); (2) Xác nhận `ApplyResponsiveLayout` tách riêng `isCompactStatus` (`< 1050`), `isPortraitNarrow` (`< 640`) và ngưỡng icon-only `< 420` (theo quyết định Chủ dự án, không hạ xuống `< 340`); (3) Xác nhận helper `SetStatusMessage(string? msg)` kiểm soát duy nhất việc gán `TxtStatusMessage.Text` & chống lặp `_projectTitle` trên `LoadPreset`/`OpenProjectAsync`/`StatusMessageChanged`; (4) Khẳng định không phá `ApplySafeAreaInsets` 4 cạnh (`S40`), `SaveThemePreference` (`S72`) và `0` hex cấm (`S69`). |
| **`S75`** | `L3a` | `S75_AvaloniaLongPressCore_TimerSlopCancelGuards_SimulateHoldGuard_AndCommonWireActions` | Quét tĩnh `AvaloniaWiringCanvas.cs`, `AvaloniaPropertySheetBuilder.cs`, `MainView.axaml(.cs)`: (1) `DispatcherTimer` cấu hình `450–500 ms` và slop `8–12 dp` (tính khoảng cách không cấp phát mới trong `OnPointerMoved`); (2) Có lệnh hủy timer trong `BeginMultiTouchNavigation`, `OnPointerMoved`, `OnPointerReleased`, `OnPointerCaptureLost`, `OnDetachedFromVisualTree`, `ResetInteractionState`, khi `_wireStartTerminal is not null`, và khi `_heldComponent is not null` / `_draggingAh3 is not null` / `PUSHBUTTON_HOLD` / `SENSOR_HOLD` / `AH3_DIAL`; (3) Có cờ `_longPressTriggered` chặn drag/Undo giả; (4) `AvaloniaPropertySheetBuilder` bao phủ đủ thao tác chung (`RepairBurnout`, `RepairSensor`, `RotateCW`, `RotateCCW`, `FlipH`, `FlipV`, `Rename` inline `TextBox`, `DeleteComp`) và đủ thao tác dây (`WireBranchHere`, 5 màu IEC, 4 cỡ dây, `WireAddWp`, `WireRemoveWp`, `WireResetAuto`, `WireDelete`); (5) `0` `isVi ?`, `0` thay đổi `Strings.en/vi.json`, `0` tệp `WiringSim.Android/`. |
| **`S76`** | `L3b` | `S76_AvaloniaPropertySheet_All24DeviceGroupsParity_ZeroInlineIsVi_AndWcagTokens` | Quét tĩnh đối chiếu `AvaloniaPropertySheetBuilder.cs` với `ContextMenuBuilder.cs`: (1) Xác nhận đủ toàn bộ `33` kiểu thiết bị (`DcSourceComponent` .. `Motor3Phase6PinComponent`) tương ứng `24` nhóm thiết bị được xử lý trong `AvaloniaPropertySheetBuilder.cs`; (2) Mọi khóa `Str.*` sử dụng đều tồn tại trong cả `Strings.en.json` và `Strings.vi.json` (`0` khóa bịa); (3) `0` chuỗi nội tuyến `isVi ?` (`DEV-09 = 0`); (4) `0` mã hex cấm WCAG (`#2DD4BF`, `#FDE047`, `#FCA5A5`) và `DevicePropertySheetOverlay` có nút chạm `MinHeight >= 42`. |

---

## 6. Danh sách điểm cần xác nhận trước khi code (`[VERIFY-36..42]`)

> **Trạng thái Cổng `G1`:** Toàn bộ `7` mục `[VERIFY-36..42]` đã được Chủ dự án chốt ngày `2026-12-24`. Riêng phần bổ sung bố cục **portrait `< 640 dp`** trong `[VERIFY-38] (A+)` được đánh dấu nổi bật để Chủ dự án xác nhận lại lần cuối khi ký `G4`.

- **`[VERIFY-36]` Tên đặc tả & quy tắc Android:**
  - *Quyết định đã chốt:* `[x] (A)` — Dùng **`specs/POST-FEAT-006-Layout-UX.md`**, giữ **`0` tệp** trong `WiringSim.Android/`. Không va chạm bất kỳ test/script `Single-Active-FEAT` nào (`G2` đã xác minh `0` script/test kiểm glob `FEAT-*.md`).
- **`[VERIFY-37]` Phạm vi `INFO-R2-PRESET-OVERLAP`:**
  - *Quyết định đã chốt (cập nhật `v1.2`):* `[x] (A)` — Giữ nguyên công thức `NameTag` bảo thủ của `S73`; sửa **Mạch mẫu #6**, giãn nhãn đèn **#2 & #5**, dời `STOP` `420 → 440` trên **#5 & #7**, và nới bước cột **#3 `PRESET_STAR_DELTA`** `300 → 320 px` để `7/7` mạch mẫu sạch hoàn toàn (kể cả trên ký tự `Δ` đậm giữa WPF DirectWrite và Android Skia).
- **`[VERIFY-38]` Bố cục thanh đáy `INFO-R3-STATUSBAR-OVERLAP` & lặp tên mạch:**
  - *Quyết định đã chốt:* `[x] (A+)` — Chuyển thanh đáy sang `<Grid x:Name="BottomHudGrid" VerticalAlignment="Bottom" ColumnDefinitions="Auto,*" ColumnSpacing="8">`; ẩn `TxtStatusMessage` khi `width < 1050 dp` HOẶC khi lặp lại `_projectTitle`; bổ sung bố cục gọn **2 hàng cho portrait `< 640 dp`** (`Row 0` = `StatusPillBorder` gọn ẩn stats/status, `Row 1` = 4 nút đáy, thu gọn nhãn `Rotate`/`Delete` thành chỉ-icon nếu `< 420 dp`).
  - **Đã chốt khi ký `G4` (`v1.1`, `2026-12-24`):** Đồng ý bố cục **2 hàng cho portrait `< 640 dp`**, **giữ ngưỡng icon-only `< 420 dp`** theo quyết định Chủ dự án (thay vì khuyến nghị `< 340 dp` của Lớp 1; gọn hàng nút hơn trên `Pixel 4a (5G)` dọc `~393 dp`).
- **`[VERIFY-39]` Thiết kế UX `UX-MOBILE-LONGPRESS` & tách `L3a`/`L3b`:**
  - *Quyết định đã chốt:* `[x] (A)` — **Bottom-sheet/Overlay modal cuộn được** (`DevicePropertySheetOverlay` trên `HudLayerGrid`, nút `>= 42 dp`, token động `ThemeTokenCatalog`, `Rename` & Timer `CustomDelay` dùng inline `TextBox` ngay trong sheet không mở popup chồng popup), dùng `DispatcherTimer` (`480 ms`, slop `10 dp`) kèm đầy đủ chốt hủy an toàn; chia làm **`L3a`** (Engine + Common & Wire actions) và **`L3b`** (đủ `24` nhóm / `33` nhánh thiết bị).
- **`[VERIFY-40]` Phạm vi Canvas:**
  - *Quyết định đã chốt:* `[x] (A)` — Chỉ áp dụng trên **`AvaloniaWiringCanvas`** (`MainView`). Không chạm `SchematicView` / `AvaloniaSchematicCanvas`.
- **`[VERIFY-41]` Chính sách i18n `Strings.en/vi.json`:**
  - *Quyết định đã chốt:* `[x] (A)` — Chỉ tái sử dụng khóa i18n sẵn có qua `TextSanitizer.Clean(...)` (`163/163` khóa đã đối chiếu khớp 100% EN/VI ở `G2`), **`0` sửa `Strings.en/vi.json`**, **`0` `isVi ?`**.
- **`[VERIFY-42]` Phản hồi rung (Haptic Feedback):**
  - *Quyết định đã chốt:* `[x] (A)` — Bỏ qua rung haptic, dùng phản hồi thị giác nhẹ (highlight thiết bị chọn + mở sheet tức thì), giữ **`0` tệp Android**.

---

## 7. Ma trận truy vết (`REQ → BH → S`)

| Mã Yêu cầu (`REQ`) | Batch | Các hành vi (`BH`) | Các kịch bản kiểm thử (`S`) |
|---|---|---|---|
| `REQ-01` (`INFO-R2-PRESET-OVERLAP`) | `L1` | `BH-01`, `BH-02` | `S73` |
| `REQ-02` (`INFO-R3-STATUSBAR-OVERLAP`) | `L2` | `BH-03`, `BH-04`, `BH-05` | `S74` |
| `REQ-03` (`UX-MOBILE-LONGPRESS` Core + Common/Wire) | `L3a` | `BH-06`, `BH-07`, `BH-08`, `BH-09`, `BH-10`, `BH-12` | `S75` |
| `REQ-04` (`UX-MOBILE-LONGPRESS` 24 Nhóm Thiết Bị) | `L3b` | `BH-11`, `BH-12` | `S76` |

---

## 8. Ngân sách hiệu năng & Cấp phát bộ nhớ (Performance & Allocation Budget)

| Đường nóng (Hot Path) | Ngân sách cấp phát (Allocation Budget) | Ngân sách thời gian / FPS | Cách đo kiểm chứng |
|---|---|---|---|
| Vòng quét PLC (`S30`, `CollectLiveOverlay = false`) | **`0 B / scan`** (sau warm-up) | `< 1 ms / scan` *(nền `G3`: `0,0101 ms/scan`)* | `S30_ZeroGcHotPath_*` (`GC.GetAllocatedBytesForCurrentThread()`) |
| Kéo thả đóng nhánh PLC (`S49`) | **`0 B / frame`** (1000 frames) | `60–120 FPS` | `S49_DragCloseHotPath_*` |
| `AvaloniaWiringCanvas.OnPointerMoved` (khi đang đếm long-press) | **`0 B` cấp phát bổ sung** (chỉ tính `dx*dx + dy*dy > 100.0` và so sánh trường giá trị, tái dùng duy nhất `1` instance `_longPressTimer`) | `60–120 FPS` | Kiểm tĩnh `S75` + bảo toàn `S53`/`S58` (không gọi `AnalyzeWireTopology` hay dựng lại Visual Tree khi move) |
| Mở `DevicePropertySheetOverlay` (sự kiện rời rạc khi người dùng ấn giữ) | Dựng cây điều khiển gọn cho duy nhất 1 thiết bị/dây được chọn; giải phóng toàn bộ tham chiếu khi đóng sheet | `< 16 ms` (1 frame) | `G5-smoke-lite` trên thiết bị Android thật (`Pixel 4a (5G)`) |

---

## 9. Sổ lệch chuẩn có kiểm soát (`DEV-xx` — Deviations Register)

| Mã | Nội dung lệch chuẩn | Lý do kỹ thuật / Tương thích ngược | Phạm vi & Kế hoạch về sau |
|---|---|---|---|
| **`DEV-18`** | Trên Mobile Avalonia, hai tác vụ nhập liệu văn bản/số của menu ngữ cảnh (**Đổi nhãn thiết bị** `Str.Menu.Rename` và **Thời gian tùy chỉnh Timer/AH3** `Str.Menu.CustomDelay`) sử dụng **`TextBox` inline + nút `Str.Dialog.Apply` ngay trong `DevicePropertySheetOverlay`** thay vì mở modal dialog phụ chồng lên nhau như `InputPromptDialog` trên Windows WPF; đồng thời **không kích hoạt rung haptic Android** (`[VERIFY-42](A)`). | (1) Trên màn hình điện thoại nhỏ (~`393 dp` dọc / `~393 dp` cao khi ngang), mở modal chồng lên sheet kèm bàn phím ảo gây che khuất và khó đóng; nhập liệu inline mượt và an toàn hơn. (2) Giữ tuyệt đối nguyên tắc **`0` tệp `WiringSim.Android/`** của `00_PROJECT_INVARIANTS.md v1.9`. | Chỉ áp dụng cho tầng `WiringSim.Avalonia`; không ảnh hưởng `WiringSim.Core` hay Windows WPF. Nếu sau này có yêu cầu trải nghiệm rung xúc giác trên toàn app sẽ mở đặc tả Android riêng. |

---

## 10. Khối ký chốt chủ dự án, Cổng kiểm duyệt, Kế hoạch G5 & Changelog

### 10.1. Bảng ký chốt `[VERIFY-36..42]`

| Mã | Phương án chốt | Người chốt | Ngày chốt | Ghi chú |
|---|---|---|---|---|
| `[VERIFY-36]` | `(A)` `specs/POST-FEAT-006-Layout-UX.md`, `0` tệp Android | Chủ dự án | `2026-12-24` | Không va chạm glob `FEAT-*.md` |
| `[VERIFY-37]` | `(A)` Sửa `#6`, giãn đèn `#2`/`#5`, dời `STOP` `#5`/`#7`, nới `#3` (`300 → 320 px`) | Chủ dự án | `2026-12-24` | Cập nhật `v1.2`, giữ nguyên công thức `S73` |
| `[VERIFY-38]` | `(A+)` Grid đáy `Auto,*` + `< 1050 dp` + `SetStatusMessage` + portrait `< 640 dp` (icon `< 420 dp`) | Chủ dự án & Lớp 1 | `2026-12-24` | Chủ dự án chốt giữ icon-only `< 420 dp` khi ký `G4` |
| `[VERIFY-39]` | `(A)` Bottom-sheet cuộn được, chia `L3a`/`L3b`, Rename/CustomDelay inline | Chủ dự án | `2026-12-24` | `DispatcherTimer` `480 ms`, slop `10 dp`, đủ chốt hủy |
| `[VERIFY-40]` | `(A)` Chỉ `AvaloniaWiringCanvas` (`MainView`) | Chủ dự án | `2026-12-24` | Không chạm `SchematicView` / `AvaloniaSchematicCanvas` |
| `[VERIFY-41]` | `(A)` Chỉ tái sử dụng khóa i18n sẵn có (`0` sửa JSON) | Chủ dự án | `2026-12-24` | `163/163` khóa đã kiểm khớp 100% EN/VI ở `G2` |
| `[VERIFY-42]` | `(A)` Bỏ qua haptic feedback (`0` tệp Android) | Chủ dự án | `2026-12-24` | Phản hồi thị giác nhẹ, ghi nhận `DEV-18` |

### 10.2. Kế hoạch `G5-smoke-lite` (sau từng batch) & `G5` đầy đủ (trước khi đóng)
- **`G5-smoke-lite L1`:** Mở cả PC WPF lẫn Android thật, nạp lần lượt Mạch mẫu `#6`, `#2`, `#3`, `#5`, `#7`, bấm `Fit`, xác nhận trực quan 0 đè thân `KM1/KM2/KM3`, 0 đè nhãn `OL2/OL3/STOP/PLC1/H2/H1..H4/KD (Δ)/KY (Y)`, soi kỹ khoảng hở `DC 24V → START` (`60 px`), và bấm Simulate kiểm tra mạch `#6` & `#3` chạy bình thường.
- **`G5-smoke-lite L2`:** Mở Android thật (`Pixel 4a (5G)` `0B301JECB11228`), xoay **ngang (~`851 dp`)** và **dọc (~`393 dp`)**, nạp Mạch mẫu `#4` và `#6`, xác nhận: (1) cả `BtnUndo`, `BtnRedo`, `BtnRotate`, `BtnDelete` hiển thị trọn vẹn không bị `StatusPillBorder` che; (2) tên mạch không bị lặp 2 lần trong `StatusPillBorder`; (3) đổi Light ↔ Dark và EN ↔ VI không tràn chữ.
- **`G5-smoke-lite L3a`:** Trên Android thật, thử ấn giữ (`~0,5s`) lên linh kiện (xoay CW/CCW, lật H/V, đổi tên inline, sửa cháy, xóa, Undo/Redo) và lên dây dẫn (đổi màu, đổi cỡ dây, tạo nhánh T-Junction, waypoint, xóa dây); xác nhận kéo linh kiện nhanh, pinch-zoom 2 ngón, nối dây, và nhấn giữ nút nhấn ở chế độ `Simulate` **không** kích hoạt sheet nhầm.
- **`G5-smoke-lite L3b`:** Trên Android thật, ấn giữ kiểm thử đại diện trên các nhóm thiết bị trọng điểm (Nguồn 3P mất pha, MCB dòng/đường cong, Contactor cuộn/tiếp điểm phụ, Relay nhiệt dải dòng/Test Trip, Timer H3CR/AH3 nhập thời gian inline, Cảm biến 2W/3W, Đồng hồ Volt/Amp, Motor 3P/6P/LinearTrack, VFD mở keypad, PLC mở Ladder/Tag Table/RUN-STOP) trên cả 2 theme Light/Dark và cả 2 ngôn ngữ EN/VI.
- **Cổng `G5` đầy đủ (khi đóng `POST-FEAT-006`):** Kiểm tổng thể trên PC Windows WPF + Android thật (`Debug` + `Release` APK, `APP_CRASH_LINES = 0`, kiểm toàn bộ 4 hạng mục `L1..L3b` + hồi quy không vỡ theme/i18n/PLC).

### 10.3. Phụ lục Tripwires bắt buộc bảo toàn (`00_PROJECT_INVARIANTS.md v1.9`)
- **`S40` (`PlcDataBlockEditorTests.cs`):** Giữ toàn bộ `x:Name` trong `MainView.axaml`, `ApplySafeAreaInsets` 4 cạnh, `OnThemeChanged(`.
- **`S53` & `S58` (`UiStabilizationTests.cs`):** Giữ `GridBrushCache`, `TileMode.Tile`, ngưỡng `ZoomScale < 0.42` / `>= 12.0`, comment `DEV-12` trong `AvaloniaWiringCanvas.cs`, `_animationRafCallback`, không `AnalyzeWireTopology` khi move, không `.Take(2).ToArray()`, giữ `/2` PLC monitor divider trong `MainView.axaml.cs`.
- **`S60`–`S64` (`LocalizationTests.cs`):** `0` chỉnh sửa `Strings.en/vi.json` (`1096/1096` khóa, `4/4` khóa `Str.Plc.*`, `44` khóa mồ côi), `0` chuỗi `isVi ?` (`DEV-09 = 0`), không chạm `PlcLadderView.axaml` / `SchematicView.axaml.cs`.
- **`S67`–`S72` (`ThemeAndRendererTests.cs`):** `0` mã hex cấm WCAG (`#2DD4BF`, `#FDE047`, `#FCA5A5`), bảo toàn `AppSettingsService.SaveThemePreference(` trong `MainView.axaml.cs`.
- **`CrossPlatformSyncTests`:** Không chạm `PlcLadderView.axaml` hay 28 thẻ lệnh PLC.
- **`S30` & `S49`:** Giữ tuyệt đối `TotalAlloc = 0 B`.

### 10.4. Cổng kiểm duyệt (`G1..G5`)

- `[x] G1` (`2026-12-24`) — Chủ dự án đã chốt toàn bộ `[VERIFY-36..42]` (`(A)` cho `36, 37, 39, 40, 41, 42` và `(A+)` cho `38`).
- `[x] G2` (`2026-12-24`) — Đã kiểm chứng mã nguồn thật (`PresetCircuitFactory.cs`, `MainView.axaml(.cs)`, `AvaloniaWiringCanvas.cs`, `ContextMenuBuilder.cs`, `Strings.en/vi.json` `163/163` khóa khớp, `0` va chạm `LayoutAndMobileUxTests.cs` & `S73..S76`); chi tiết tại `D:\APPS\POST_FEAT006_G2_G3_Report.md`.
- `[x] G3` (`2026-12-24`) — Đã chạy kiểm chứng nền không sửa code: `164/164 Passed` (`0 Failed`, `0 Skipped`), `S30 TotalAlloc = 0 B (0,000 B/scan) | 0,0101 ms/scan`, `S49 Passed`.
- `[x] G4` (`2026-12-24`) — Đã ký chốt **`APPROVED` (`v1.1`)** bởi Chủ dự án & Qwen Web (Lớp 1); khóa cứng Allowlist §4.3 (`6` tệp duy nhất, `4` batch `L1 → L2 → L3a → L3b`, `0` tệp Android, `0` sửa `Strings.*.json`), chốt `BH-05` giữ icon-only **`< 420 dp`** theo quyết định Chủ dự án (thay vì `< 340 dp`), helper `SetStatusMessage`, pre-check `TypeKey`, theo dõi gap `DC 24V → START` tại `G5-smoke-lite L1`, và lộ trình test `164 → 168/168` (`S73..S76`).

> **Khối ký chốt Cổng `G4` (`v1.1 — APPROVED`):**
> *"Tôi ký chốt Cổng G4 cho `specs/POST-FEAT-006-Layout-UX.md` **`v1.1 APPROVED`** ngày `2026-12-24`, khóa cứng Allowlist §4.3 (`6` tệp duy nhất, `4` batch `L1 → L2 → L3a → L3b`, `0` tệp Android, `0` sửa `Strings.*.json`), xác nhận `BH-05` giữ ngưỡng icon-only **`< 420 dp`**, helper `SetStatusMessage`, pre-check `TypeKey`, và lộ trình test `164 → 168/168` (`S73..S76`)."*
> — **Người ký:** Đặng Đình Nam (Chủ dự án) & Qwen Web (Lớp 1 — phê duyệt khung `G4`) · **Ngày:** `2026-12-24`

- `[x] G4 (v1.2)` (`2026-12-24`) — Ký sửa đổi **`v1.2`** (Phương án A sau `STOP-ON-ERROR` `L1`): giữ nguyên công thức bảo thủ `S73` (`len * 7.5 + 16`, `right = X - 4`), mở rộng `BH-02` trong cùng Allowlist `L1` (`PresetCircuitFactory.cs`) để dời `STOP` `420 → 440` trên `#5`/`#7` và nới bước cột `#3 PRESET_STAR_DELTA` `300 → 320 px` (`+20 px` cột 2, `+40 px` cột 3 & cụm phải).
- `[x] G5` (`2026-12-24`) — Hoàn tất kiểm thử khói đầy đủ trên PC Windows WPF (`WiringSim.exe` mở song song ổn định) & Android thật **`Pixel 4a (5G)`** (`0B301JECB11228`, **API 34**) sau khi hoàn tất `L1..L3b` (`168/168 Passed`, Evidence `L1` `7/7` + `L2` `11/11` + `L3a` `12/12` + `L3b` `13/13`):
  - **Release APK (AOT):** `com.ddnsoftware.wiringsim-Signed.apk` (`43.92 MB`, `12/24/2026 22:55:52`, `adb install -r Success`); cold-start sạch sau `install -r` (`pm clear com.ddnsoftware.wiringsim` → `logcat -c` → `monkey LAUNCHER` → nạp Mạch mẫu `#6` + Simulate ~30s) đạt **`APP_CRASH_LINES = 0`**.
  - **Giới hạn thiết bị:** Thiết bị `25113PN0EG` (**API 35+**) chưa cắm nên **chưa kiểm phần cứng API 35+**.
  - **Báo cáo đầy đủ:** `D:\APPS\POST_FEAT006_G5_Full_Report.md`.
  - **Mục tách batch kế tiếp (`POST-FEAT-006b` — `INFO-L3b-3`, lỗi cũ ngoài phạm vi trong `PlcLadderView.*`):** (1) `4` ô `NO GLYPH` (nút trái Network 1, mũi tên tiêu đề Network 1, nút nổi, nút Open Br); (2) nhãn `"Sửa"` tiếng Việt khi giao diện đang EN (`DEV-09`); (3) nút `Download` bị cắt thành `"Dow"` ở màn ngang kèm thanh cuộn ngang trên `2` thanh toolbar; (4) hộp sửa tiếp điểm `%I0.2` có ký hiệu `--||--` lệch nét trên font Android và thẻ `"OL2_TRIP"` cắt sát mép phải.
  - **Ghi chú nhỏ khác (`INFO-L3b-2`):** `AddInlineDelayEditor` giữ giá trị cũ khi nhập chuỗi sai, chưa hiện hint inline (có thể bổ sung ở batch polish).

> **Khối ký chốt Cổng `G5` (`v1.3 — IMPLEMENTED`):**
> *"Tất cả đã chạy tốt, chỉ còn vài lỗi hiển thị nhỏ như trước đó đã chỉ ra (tách `INFO-L3b-3` trong `PlcLadderView.*` sang `POST-FEAT-006b`). Chấp thuận đóng `POST-FEAT-006` ở trạng thái `v1.3 IMPLEMENTED` (`168/168 Passed`, `Pixel 4a (5G)` API 34, Release APK `43.92 MB`, `APP_CRASH_LINES = 0`, ghi nhận giới hạn chưa kiểm phần cứng API 35+)."*
> — **Người ký:** Đặng Đình Nam (Chủ dự án) · **Ngày:** `2026-12-24`

### 10.5. Changelog

- **`v1.3` (`2026-12-24`, `IMPLEMENTED`):** Hoàn tất trọn vẹn `4` batch triển khai đúng Allowlist `6` tệp (`0` tệp Android, `0` sửa `Strings.en/vi.json`, giữ nguyên `DEV-18`), nâng mốc kiểm thử `164 → 168/168 Passed` (`+4 [Fact]: S73..S76`), chuỗi commit `89ee0a9 → 62d598e → 76c5aa8 → 251467c → 06febc7 → 1cf03f7` *(docs đóng chờ commit)*. Đánh dấu `[x] G5` ngày `2026-12-24` trên PC Windows WPF & Android thật `Pixel 4a (5G)` (`0B301JECB11228`, API 34, Release APK `43.92 MB`, cold-start sạch `APP_CRASH_LINES = 0`; ghi nhận giới hạn `25113PN0EG` API 35+ chưa cắm). Đồng bộ số dây Mạch mẫu `#6` từ `46 → 54` (`INFO-L1-1`: `33` động lực + `21` điều khiển, khớp `S73 Assert.Equal(54, ...)`). Ghi nhận `INFO-L3b-3` (`PlcLadderView.*` mobile polish) tách sang batch kế tiếp **`POST-FEAT-006b`** và ghi chú `INFO-L3b-2`.
- **`v1.2` (`2026-12-24`, `APPROVED`):** Bản sửa đổi sau `STOP-ON-ERROR` khi chạy `L1` (`S73` phát hiện `4` va chạm `NameTag` trên `#3`, `#5`, `#7`): Chủ dự án chốt **Phương án (A)** — giữ nguyên công thức bảo thủ `width = DisplayName.Length * 7.5 + 16`, `right = X - 4` trong `S73`; bổ sung vào `BH-02` việc dời `STOP` `420 → 440` trên `#5 PRESET_PLC_SEQ` & `#7 PRESET_PLC_TRAFFIC_LIGHT` (sửa lỗi đè nhãn thật ~`4 px`) và nới bước cột `#3 PRESET_STAR_DELTA` từ `300 → 320 px` (`120 / 440 / 760`, dời đồng bộ cột 2 `+20 px`, cột 3 `+40 px` và cụm điều khiển phải `+40 px`); giữ nguyên Allowlist `6` tệp duy nhất (`0` tệp Android, `0` sửa JSON).
- **`v1.1` (`2026-12-24`, `APPROVED`):** Lớp 1 & Chủ dự án duyệt ký `G4`: **giữ nguyên ngưỡng icon/text `BH-05` tại `< 420.0 dp`** theo quyết định Chủ dự án (thay vì khuyến nghị `< 340 dp` của Lớp 1); tách biến responsive (`isCompactStatus < 1050.0`, `isPortraitNarrow < 640.0`) và bắt buộc helper `SetStatusMessage(string? msg)` cho `L2`; bổ sung pre-check `ElectricalComponent.TypeKey` (fallback `comp.GetType().Name`) cho `L3a`; đồng bộ `S74`; ghi chú theo dõi gap `DC 24V → START` (`60 px`) tại `G5-smoke-lite L1`.
- **`v1.0` (`2026-12-24`, `IN_REVIEW`):** Khởi tạo đặc tả `POST-FEAT-006` (4 batch `L1 → L2 → L3a → L3b`, 6 tệp Allowlist duy nhất, `0` tệp Android, `0` sửa JSON, dự phóng `164 → 168/168` với `S73..S76`), hoàn tất cổng `G1`, `G2`, `G3` chờ ký `G4`.
