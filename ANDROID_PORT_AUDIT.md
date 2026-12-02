# Báo cáo Kiểm toán Hiện trạng Mã nguồn & Môi trường Build Android — WiringSim v1.4.0

- **Phiên bản mã nguồn kiểm tra:** WiringSim `1.4.0` (`TargetFramework: net8.0-windows`, `UseWPF: true`)
- **Mục tiêu:** Đánh giá độ sẵn sàng để tách tầng lõi (`WiringSim.Core` — `net8.0` thuần) và port giao diện sang Android bằng **Avalonia UI** (không chỉnh sửa mã nguồn trong đợt kiểm tra này).
- **Ngày kiểm toán:** 02/12/2026

---

## Tóm tắt Điều hành (Executive Summary)

| Hạng mục | Hiện trạng | Mức độ sẵn sàng / Độ phức tạp |
|---|---|---|
| **1. Tầng lõi (`Models/` + `Simulation/`)** | 35 file (20.461 dòng): **12 file sạch hoàn toàn**, **23 file có ràng buộc** nhưng chỉ quy về đúng 3 điểm (`Point`/`Rect`, `DispatcherTimer`, `LocalizationManager`). Không có bất kỳ ràng buộc `Color`/`Brush`/Win32 nào. | **Thấp – Trung bình thấp** (~1–2 ngày công để tách `WiringSim.Core` chạy `net8.0` thuần) |
| **2. Lớp vẽ (`ComponentRenderer*.cs` + `SchematicRenderer.cs`)** | 11 file (5.986 dòng). Không dùng `VisualTreeHelper` hay `Geometry.Parse`. Các API đặc thù WPF (`FormattedText`, `Typeface`, `Brush`/`Gradient`, `ColorConverter`) đều đã gom gọn vào 2 file gốc. | **Thấp – Trung bình** (~2–3 ngày công chuyển sang `Avalonia.Media.DrawingContext`, tái sử dụng >90% code vector) |
| **3. Môi trường build Android trên máy** | Đã có sẵn **Android SDK** & **ADB 1.0.41** trong `%LOCALAPPDATA%\Android\Sdk`, nhưng **chưa cài workload `android`**, **chưa có Java JDK 17+**, và **chưa cấu hình `ANDROID_HOME`/`PATH`**. | **Cần thiết lập bổ sung** (~15–30 phút cài JDK 17, cài workload `android` và khai báo biến môi trường) |

---

## 1. Kiểm tra Ràng buộc WPF trong Tầng Lõi (`Models/` và `Simulation/`)

Tổng quy mô tầng lõi hiện tại: **35 file `.cs` — 20.461 dòng code** (trong đó `Models/`: 32 file, `Simulation/`: 3 file).

### 1.1. Danh sách chính xác các file có ràng buộc WPF (`System.Windows*`) hoặc `WiringSim.UI*`

Tổng cộng có **23 / 35 file** có tham chiếu đến `System.Windows*` hoặc `WiringSim.UI*`. Lưu ý: không có file nào trong tầng lõi dùng `Color`, `Colors`, `Brush`, `Pen`, `System.Drawing`, `System.Media`, `MessageBox`, `Application.Current` hay P/Invoke Win32.

#### A. Nhóm ràng buộc đồng thời `System.Windows*` và `WiringSim.UI*` (3 file)

| # | Đường dẫn file | Số dòng | Khai báo `using` / Gọi trực tiếp | Kiểu / API sử dụng cụ thể |
|---|---|---|---|---|
| 1 | `Models/Components/Control/V11ControlComponents.cs` | 640 | `using WiringSim.UI.Services;`<br>Gọi đầy đủ `System.Windows.Point` *(không có `using System.Windows;`)* | `System.Windows.Point` (1 lần — L624 `WireJunctionComponent.CenterPoint`)<br>`LocalizationManager.Format` (2 lần — L74, L263) |
| 2 | `Models/Terminal.cs` | 108 | `using System.Windows;` *(L1 — dư thừa, không gọi trực tiếp tên kiểu nhưng `CanvasX`/`CanvasY` đọc `.X`/`.Y` từ `Point` của `ElectricalComponent`)*<br>`using WiringSim.UI.Services;` | `LocalizationManager.Get/Format` (11 lần — L92–L106) |
| 3 | `Simulation/CircuitSimulationEngine.cs` | 1.203 | `using System.Windows;`<br>`using System.Windows.Threading;`<br>`using WiringSim.UI.Services;` | `Point` (8 lần — tính `faultPoint` ở L1014–L1048)<br>`DispatcherTimer` & `DispatcherPriority.Render` (3 lần — L23, L44)<br>`LocalizationManager.Get/Format` (17 lần — chuỗi báo lỗi ngắn mạch/sự cố) |

#### B. Nhóm chỉ ràng buộc `System.Windows` — thuần kiểu hình học `Point` / `Rect` (6 file)

| # | Đường dẫn file | Số dòng | Khai báo `using` | Kiểu / API sử dụng cụ thể |
|---|---|---|---|---|
| 4 | `Models/ElectricalComponent.cs` | 203 | `using System.Windows;` | `Point` (6 lần), `Rect` (6 lần) — `TransformLocalPointToCanvas`, `TransformCanvasRectBySelf`, `GetVisualBounds` |
| 5 | `Models/WireModel.cs` | 104 | `using System.Windows;` | `Point` (5 lần) — `Waypoints`, `RoutedPoints` |
| 6 | `Models/Schematic/SchematicModels.cs` | 399 | `using System.Windows;` | `Point` (15 lần), `Rect` (2 lần) — `TransformLocalPoint`, `GetVisualBounds`, `Waypoints`, `RoutedPoints` |
| 7 | `Models/Presets/PresetSchematicBuilder.cs` | 434 | `using System.Windows;` | `Point` (37 lần) — tọa độ waypoint cho các mạch nguyên lý mẫu |
| 8 | `Models/Serialization/CircuitSerializer.cs` | 478 | `using System.Windows;` | `Point` (2 lần — L255, L308 khi deserialize `Waypoints`) |
| 9 | `Simulation/ShortCircuitFaultInfo.cs` | 17 | `using System.Windows;` | `Point` (1 lần — L13 `FaultCanvasPoint`) |

#### C. Nhóm chỉ ràng buộc `WiringSim.UI.Services` — 100% chỉ gọi `LocalizationManager` (14 file)

| # | Đường dẫn file | Số dòng | Cách tham chiếu | Số lần gọi `LocalizationManager` |
|---|---|---|---|---|
| 10 | `Models/ComponentRegistry.cs` | 116 | `using WiringSim.UI.Services;` | 2 (`Get`) |
| 11 | `Models/Components/Control/ControlComponents.cs` | 676 | Gọi đầy đủ `WiringSim.UI.Services.LocalizationManager` *(không có `using`)* | 1 (`Format` — L648) |
| 12 | `Models/Components/Control/RelayComponents.cs` | 623 | Gọi đầy đủ `WiringSim.UI.Services.LocalizationManager` *(không có `using`)* | 2 (`Format` — L130, L489) |
| 13 | `Models/Components/Control/RotaryTimerAh3Component.cs` | 226 | `using WiringSim.UI.Services;` | 1 (`Format` — L181) |
| 14 | `Models/Components/Control/SensorAndSwitchComponents.cs` | 661 | `using WiringSim.UI.Services;` | 1 (`Format` — L356) |
| 15 | `Models/Components/Loads/LoadComponents.cs` | 652 | `using WiringSim.UI.Services;` | 12 (`Get`/`Format`) |
| 16 | `Models/Components/Loads/MotorLinearTrackComponent.cs` | 189 | `using WiringSim.UI.Services;` | 1 (`Get` — L121) |
| 17 | `Models/Plc/PlcCompilerAndRuntime.cs` | 3.259 | `using WiringSim.UI.Services;` | 51 (`Get`/`Format`) |
| 18 | `Models/Plc/PlcInstructionCatalog.cs` | 717 | `using WiringSim.UI.Services;` | 1 (`Get` — L286) |
| 19 | `Models/Plc/PlcRuntimeEngine.Extended.cs` | 844 | `using WiringSim.UI.Services;` | 5 (`Get`/`Format`) |
| 20 | `Models/Plc/PlcValueAndOperandResolver.cs` | 1.661 | `using WiringSim.UI.Services;` | 34 (`Get`/`Format`) |
| 21 | `Models/Presets/PresetCircuitFactory.cs` | 1.025 | `using WiringSim.UI.Services;` | 2 (`Get` — L17, L18) |
| 22 | `Models/Schematic/SchematicComponentLinkHelper.cs` | 557 | `using WiringSim.UI.Services;` | 1 (`Get` — L16) |
| 23 | `Simulation/WiringNetlistChecker.cs` | 398 | `using WiringSim.UI.Services;` | 15 (`Get`/`Format`) |

#### D. Danh sách 12 file đã hoàn toàn sạch (thuần `net8.0`, chuyển thẳng sang `WiringSim.Core` không cần sửa)

1. `Models/Components/Control/MccbComponent.cs` (105 dòng)
2. `Models/Components/Control/PlcControllerComponent.cs` (295 dòng)
3. `Models/Components/Control/VfdComponent.cs` (378 dòng)
4. `Models/Components/Loads/MeterComponents.cs` (258 dòng)
5. `Models/Components/Sources/SourceComponents.cs` (185 dòng)
6. `Models/ElectricalAnalysisHelper.cs` (164 dòng)
7. `Models/Enums/ElectricalEnums.cs` (468 dòng)
8. `Models/InternalPaths.cs` (22 dòng)
9. `Models/Plc/PlcAdvancedFeatures.cs` (735 dòng)
10. `Models/Plc/PlcLadderModels.cs` (1.098 dòng)
11. `Models/Plc/SimaticMlImporter.cs` (1.497 dòng)
12. `Models/Schematic/SchematicEnums.cs` (66 dòng)

---

### 1.2. Đánh giá mức độ phức tạp để tách sang `WiringSim.Core` (`TargetFramework: net8.0`)

**Đánh giá tổng thể: THẤP – TRUNG BÌNH THẤP (ước lượng ~1 – 2 ngày công, rủi ro rất thấp).**

Kiến trúc tách lớp của WiringSim v1.4.0 vốn đã rất tốt: toàn bộ logic mô phỏng BFS/DFS, mô hình thiết bị, bộ biên dịch/runtime PLC S7-1200/1500 (~9.800 dòng), SimaticML Importer và Netlist Checker đều **không đụng vào bất kỳ API UI/đồ họa/Windows nào**. Toàn bộ 23 file phụ thuộc chỉ xoay quanh đúng **3 hạng mục cơ học**:

1. **Thay thế `System.Windows.Point` (75 chỗ) & `System.Windows.Rect` (8 chỗ) trên 8 file:**
   - Tạo 2 `readonly record struct` thuần C# trong `WiringSim.Core` (ví dụ `SimPoint(double X, double Y)` và `SimRect(double X, double Y, double Width, double Height)` với các property `Left`, `Top`, `Right`, `Bottom`).
   - Tại lớp UI (WPF và Avalonia), bổ sung extension method chuyển đổi `ToWpf()` / `ToAvalonia()` khi vẽ hoặc hit-test.
2. **Tách `DispatcherTimer` trong `CircuitSimulationEngine.cs` (1 file duy nhất):**
   - Hàm `StepSimulation(double deltaSeconds)` hiện đã hoàn toàn thuần logic, không chạm vào UI.
   - Chỉ cần trừu tượng hóa bộ đếm 50 ms qua một interface nhỏ `ISimulationTimer` (gồm `Start()`, `Stop()`, `event Action Tick`) để dự án WPF truyền vào `DispatcherTimer` của WPF, còn dự án Avalonia/Android truyền vào `Avalonia.Threading.DispatcherTimer`.
3. **Tách `LocalizationManager` khỏi `WiringSim.UI.Services` (159 lời gọi trên 17 file):**
   - Hiện `LocalizationManager` nằm trong `UI/Services/ThemeAndLocalizationManagers.cs` và tra cứu chuỗi trực tiếp qua `System.Windows.ResourceDictionary` + `Application.Current.TryFindResource(...)`.
   - Cách tách gọn nhất: tạo `CoreLocalizer` (hoặc giữ tên lớp `LocalizationManager` ở `WiringSim.Core.Services`) hoạt động dựa trên provider delegate (`Func<string, string>`) hoặc chuyển bộ từ điển `Strings.vi.xaml` / `Strings.en.xaml` sang file JSON/RESX nhúng trong `WiringSim.Core`. Cả WPF và Avalonia đều dùng chung một nguồn từ điển duy nhất.

---

## 2. Kiểm tra Lớp Vẽ (`UI/Controls/ComponentRenderer*.cs` và `SchematicRenderer.cs`)

### 2.1. Danh sách các file vẽ và tổng số dòng code

| # | File | Số dòng | Vai trò |
|---|---|---|---|
| 1 | `UI/Controls/ComponentRenderer.cs` | 540 | Điều phối vẽ, cache Brush/Pen/Gradient, `FormatText`, `DrawTerminal`, ốc vít kim loại |
| 2 | `UI/Controls/ComponentRenderer.Automation.cs` | 336 | Biến tần VFD, PLC công nghiệp 14DI/10DQ/2AI |
| 3 | `UI/Controls/ComponentRenderer.Breakers.cs` | 476 | MCB 1P/3P, MCCB 3P |
| 4 | `UI/Controls/ComponentRenderer.Contactor.cs` | 290 | Contactor LC1D/MC |
| 5 | `UI/Controls/ComponentRenderer.Loads.cs` | 465 | Đèn báo pha, bóng đèn E27, động cơ 1P/3P/6P, bàn trượt tuyến tính |
| 6 | `UI/Controls/ComponentRenderer.Meters.cs` | 344 | Voltmeter, Ammeter, biến dòng CT, chuyển mạch KDE |
| 7 | `UI/Controls/ComponentRenderer.Relays.cs` | 647 | Rơ-le trung gian MY2N/MY4N, rơ-le nhiệt LRD, Timer H3CR, Timer xoay AH3-3 |
| 8 | `UI/Controls/ComponentRenderer.Sensors.cs` | 653 | Cảm biến công nghiệp, SMC D-A93, KSD301, phao nước |
| 9 | `UI/Controls/ComponentRenderer.Sources.cs` | 282 | Nguồn DC, nguồn AC 1 pha / 3 pha |
| 10 | `UI/Controls/ComponentRenderer.Switches.cs` | 971 | Cầu chì RT18, cầu dao, công tắc, nút nhấn LA38/LED, E-Stop, công tắc hành trình |
| — | **Tổng `ComponentRenderer*.cs` (10 file)** | **5.004** | |
| 11 | `UI/Controls/SchematicRenderer.cs` | 982 | Bộ ký hiệu chuẩn IEC 60617 & dây mạch nguyên lý |
| — | **Tổng toàn bộ lớp Renderer (11 file)** | **5.986** | *(Lưu ý phụ: `SchematicRenderer.cs` gọi thêm `UI/Helpers/WireRouter.cs` — 1.185 dòng — để dựng `StreamGeometry` dây dẫn & cầu nhảy)* |

---

### 2.2. Kiểm toán API đặc thù WPF & mức độ chuyển đổi sang `DrawingContext` của Avalonia 11

**Tin rất tốt:** Toàn bộ 11 file vẽ **không sử dụng `VisualTreeHelper` (0 lần)** và **không sử dụng `Geometry.Parse` (0 lần)**. Các nguyên thủy vẽ cơ bản (`DrawLine`: 209 lần, `DrawEllipse`: 207 lần, `DrawRectangle`: 37 lần, `DrawGeometry`: 19 lần, `DrawText`: 156 lần) đều có chữ ký tương đồng gần như 1:1 với `Avalonia.Media.DrawingContext`.

Bảng chi tiết các API đặc thù WPF phát hiện được và phương án ánh xạ sang Avalonia 11:

| API đặc thù WPF | Tần suất & Vị trí | Khác biệt trong Avalonia 11 | Độ khó chuyển đổi |
|---|---|---|---|
| `dc.DrawRoundedRectangle(brush, pen, rect, rx, ry)` | **300 lần** (trải đều cả 11 file) | Avalonia 11 không có `DrawRoundedRectangle`; thay bằng `dc.DrawRectangle(brush, pen, rect, rx, ry)` (hoặc `RoundedRect`). | **Rất dễ** — viết 1 extension method `DrawRoundedRectangle` cho `Avalonia.Media.DrawingContext` để **giữ nguyên 100% 300 dòng gọi hàm**. |
| `new FormattedText(..., dpiScale)` (`PixelsPerDip`) | **2 chỗ tập trung** (`ComponentRenderer.cs` L436, `SchematicRenderer.cs` L72) | Avalonia 11 `FormattedText` **không có tham số `pixelsPerDip`**. | **Rất dễ** — chỉ sửa 2 hàm helper `FormatText(...)` và `Text(...)`. |
| `Typeface` + Font `"Segoe UI"`, `"Consolas"` | **6 khai báo tập trung** (`ComponentRenderer.cs` L39–41, `SchematicRenderer.cs` L24–26), 161 tham chiếu | Avalonia 11 dùng enum số ít (`FontStyle`, `FontWeight`, `FontStretch`), `Typeface` là `struct`. **Cảnh báo Android:** Android không cài sẵn `"Segoe UI"` / `"Consolas"`, bắt buộc nhúng font đa nền tảng (ví dụ *Inter* / *Roboto* + *JetBrains Mono* qua `avares://`). | **Dễ** (nhưng bắt buộc nhúng font TTF/OTF để không vỡ bố cục chữ trên PLC/đồng hồ). |
| `PushTransform(...)` / `Pop()` & `RotateTransform` / `ScaleTransform` / `TransformGroup` | **10 cặp** trên 7 file (`ComponentRenderer.cs`, `Loads`, `Meters`, `Relays`, `Sensors`, `Switches`, `SchematicRenderer`) | Avalonia 11 **không có `dc.Pop()`**. `dc.PushTransform(Matrix)` nhận `Avalonia.Matrix` và trả về `IDisposable` (`using (dc.PushTransform(...))`). | **Dễ** — viết helper `PushRotate(dc, angleDeg, cx, cy)` và `PushFlipAndRotate(...)` trả về `IDisposable` rồi thay 10 cặp `PushTransform`/`Pop()`. |
| `StreamGeometry` (`Open()`, `BeginFigure`, `LineTo`, `ArcTo`) | **19 geometry** (15 `BeginFigure`, 24 `LineTo`, 7 `ArcTo`) trên 6 file (`Breakers`, `Meters`, `Relays`, `Sensors`, `Switches`, `SchematicRenderer`) + `WireRouter.cs` | Trong Avalonia 11:<br>• `ctx.BeginFigure(pt, isFilled)` (2 tham số, bỏ `isClosed`, thêm `ctx.EndFigure(isClosed)`)<br>• `ctx.LineTo(pt)` (1 tham số, bỏ `isStroked, isSmoothJoin`)<br>• `ctx.ArcTo(pt, size, angle, isLargeArc, sweepDir)` (5 tham số, bỏ `isStroked, isSmoothJoin`) | **Trung bình thấp** — số lượng ít (19 khối), chỉnh sửa tuần tự có kiểm soát. |
| `ColorConverter.ConvertFromString` | **10 lần** (100% tập trung trong `ComponentRenderer.cs` và `SchematicRenderer.cs`) | Đổi sang `Color.Parse(hex)`. | **Rất dễ** (tập trung tại 2 file gốc). |
| `LinearGradientBrush(c1, c2, angle)` & `RadialGradientBrush(c1, c2)` | **6** `LinearGradientBrush` + **6** `RadialGradientBrush` (100% tập trung trong `ComponentRenderer.cs` và `SchematicRenderer.cs`) | Avalonia 11 không có constructor nhận góc `double` hay `(c1, c2)`; cần khởi tạo bằng `StartPoint`/`EndPoint` (`RelativePoint`), `Center`/`GradientOrigin`/`RadiusX`/`RadiusY` và `GradientStops`. | **Rất dễ** — chỉ sửa đúng 4 hàm factory cache (`CreateVerticalGradient`, `CreateHorizontalGradient`, `CreateRadialGlow`, `Glow`). |
| `Pen.StartLineCap` / `EndLineCap` & `DashStyles` | `StartLineCap`/`EndLineCap`: **2 chỗ** (`ComponentRenderer.cs`, `SchematicRenderer.cs`)<br>`DashStyles.Dash`/`.Dot`: **2 chỗ** (`Contactor.cs` L127, `Sources.cs` L256)<br>`new DashStyle(...)`: **1 chỗ** (`SchematicRenderer.cs` L51) | Avalonia `Pen` dùng 1 thuộc tính `LineCap` thay vì `StartLineCap`/`EndLineCap`; dùng `DashStyle.Dash` / `DashStyle.Dot` (số ít). | **Rất dễ**. |
| `.Freeze()` | **27 lần** trên 9 file | Avalonia không có `Freezable.Freeze()`. Có thể xóa bỏ hoặc gọi `.ToImmutable()` cho Brush/Pen trong cache. | **Rất dễ**. |
| `Geometry.Parse` / `VisualTreeHelper` | **0 lần** | Không phát sinh công việc. | **Không có**. |

### 2.3. Kết luận đánh giá chuyển đổi lớp vẽ sang Avalonia

**Mức độ phức tạp: THẤP – TRUNG BÌNH (~2 – 3 ngày công cho toàn bộ 5.986 dòng code vẽ + 1.185 dòng `WireRouter.cs`).**

Nhờ toàn bộ bảng màu, brush cache, gradient cache, pen cache và `FormattedText` đã được đóng gói tập trung trong `ComponentRenderer.cs` và `SchematicRenderer.cs`, gần như toàn bộ 9 file partial (`Automation`, `Breakers`, `Contactor`, `Loads`, `Meters`, `Relays`, `Sensors`, `Sources`, `Switches`) chỉ gọi các helper nội bộ + lệnh `DrawRoundedRectangle`/`DrawEllipse`/`DrawLine`. Khi bổ sung lớp extension tương thích cho `Avalonia.Media.DrawingContext`, dự án có thể **tái sử dụng trên 90–95% mã vẽ thiết bị hiện có** mà không phải thiết kế lại bất kỳ linh kiện nào.

> **Lưu ý hiệu năng trên Android (SkiaSharp):** Avalonia dùng backend Skia. Do `ComponentRenderer` đã cache sẵn toàn bộ Brush/Pen/Gradient theo key Hex, nên trên Android cần ưu tiên chuyển cache sang `IImmutableBrush` / `ImmutablePen` và hạn chế tạo `StreamGeometry` mới mỗi khung hình ở 60 FPS (nên cache các `StreamGeometry` tĩnh như đầu ốc lục giác MCCB, vệt sáng kính đồng hồ, ký hiệu IEC).

---

## 3. Kiểm tra Môi trường Build Android trên Máy Hiện Tại

### 3.1. Kết quả kiểm tra chi tiết

| Thành phần | Trạng thái | Chi tiết thực tế ghi nhận trên máy |
|---|---|---|
| **.NET SDK** | Có **.NET 10 SDK** *(chưa có .NET 8 SDK)* | Đang hoạt động: `.NET SDK 10.0.404` (đã cài các bản `10.0.203`, `10.0.401`, `10.0.402`, `10.0.403`, `10.0.404`).<br>Runtimes có sẵn: `.NET 8.0.34`, `.NET 9.0.23`, `.NET 10.0.7–10.0.15`. |
| **Workload `android` (`dotnet workload list`)** | **CHƯA CÀI** | Output `dotnet workload list` (`Workload version: 10.0.400-manifests.ad9f6d83`): danh sách workload đang **trống**. Lệnh `dotnet workload search android` xác nhận gói `android` và `maui-android` sẵn sàng cài đặt. |
| **Android SDK** | **ĐÃ CÓ SẴN** *(chưa set biến môi trường)* | • `ANDROID_HOME` = *(trống)*, `ANDROID_SDK_ROOT` = *(trống)*.<br>• Đã tìm thấy bộ SDK đầy đủ tại: `C:\Users\dangd\AppData\Local\Android\Sdk`<br>• `platforms`: `android-36.1`, `android-37.0`, `android-37.2`<br>• `build-tools`: `36.0.0`<br>• Có sẵn `emulator`, `platform-tools`, `licenses`, `sources`, `system-images` (`android-37.0\google_apis_playstore\x86_64`). |
| **Java JDK (17 trở lên)** | **CHƯA CÓ** | • `JAVA_HOME` = *(trống)*, lệnh `java -version` báo không tìm thấy trong `PATH`.<br>• Quét toàn bộ thư mục tiêu chuẩn (`C:\Program Files\Java`, `Microsoft`, `Eclipse Adoptium`, `Zulu`, `BellSoft`, `OpenJDK`, `%USERPROFILE%\.jdks`, Registry) đều chưa cài JDK. |
| **ADB (`adb version`)** | **ĐÃ CÓ SẴN** *(chưa thêm vào `PATH`)* | • Gọi trực tiếp `adb version` trong terminal bị lỗi chưa nhận lệnh.<br>• Tuy nhiên file thực thi đã tồn tại tại `C:\Users\dangd\AppData\Local\Android\Sdk\platform-tools\adb.exe`:<br>  `Android Debug Bridge version 1.0.41`<br>  `Version 37.0.3-16887417` |

### 3.2. Các bước chuẩn bị môi trường cần làm trước khi bắt đầu port

1. **Cài Java JDK 17 (hoặc JDK 21 — khuyến nghị Microsoft Build of OpenJDK 17):**
   - Cài đặt qua winget: `winget install Microsoft.OpenJDK.17`
   - Thiết lập biến môi trường hệ thống `JAVA_HOME` trỏ tới thư mục cài đặt JDK 17 và thêm `%JAVA_HOME%\bin` vào `PATH`.
2. **Khai báo biến môi trường cho Android SDK & ADB có sẵn:**
   - Đặt `ANDROID_HOME=C:\Users\dangd\AppData\Local\Android\Sdk` (và `ANDROID_SDK_ROOT` cùng giá trị).
   - Thêm `C:\Users\dangd\AppData\Local\Android\Sdk\platform-tools` vào `PATH` để chạy `adb` trực tiếp ở mọi terminal.
3. **Cài đặt .NET Android Workload (lưu ý quan trọng về phiên bản .NET SDK):**
   - Chạy bằng PowerShell với quyền Administrator:
     ```powershell
     dotnet workload install android
     ```
   - **Lưu ý phiên bản .NET:** Máy hiện chỉ cài **.NET 10 SDK (`10.0.404`)**, chưa cài `.NET 8 SDK`:
     - `WiringSim.Core` vẫn biên dịch hoàn toàn bình thường với `<TargetFramework>net8.0</TargetFramework>` trên .NET 10 SDK.
     - Với project head Android (`WiringSim.Android`), nên chọn `<TargetFramework>net10.0-android</TargetFramework>` (khớp với .NET 10 SDK và Android SDK API 36 có sẵn trên máy) — hoặc nếu bắt buộc build `net8.0-android` thì cần cài thêm `.NET 8 SDK` kèm workload tương ứng và android platform API 34.
4. **Kiểm tra lại sau khi cài đặt:**
   - Xác nhận cả 4 lệnh trả về đúng phiên bản: `dotnet workload list`, `java -version`, `adb version`, và `$env:ANDROID_HOME`.
