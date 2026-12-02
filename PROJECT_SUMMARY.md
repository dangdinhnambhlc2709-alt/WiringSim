# Tổng Quan Dự Án WiringSim (`PROJECT_SUMMARY.md`)

> Tài liệu tổng hợp kỹ thuật được trích xuất trực tiếp từ toàn bộ mã nguồn hiện tại của dự án **WiringSim** (phiên bản `1.3.4_Release`, ngày quét: `2026-12-02`).

---

## 1. Thông tin kỹ thuật

| Hạng mục | Chi tiết |
| :--- | :--- |
| **Tên ứng dụng / Sản phẩm** | `WiringSim` (`DDN Software`) |
| **Phiên bản hiện tại** | `1.3.4` (`AssemblyVersion`: `1.3.4.0`, `InformationalVersion`: `1.3.4_Release`) |
| **Ngôn ngữ lập trình** | **C#** (tận dụng các tính năng C# 12 như collection expressions `[]`, `record struct`, `GeneratedRegex`, `Nullable` bật, `ImplicitUsings` bật) + **XAML** |
| **Nền tảng & phiên bản .NET** | **.NET 8.0** (`<TargetFramework>net8.0-windows</TargetFramework>`, `<OutputType>WinExe</OutputType>`) |
| **UI Framework** | **WPF** (Windows Presentation Foundation — `<UseWPF>true</UseWPF>`), hỗ trợ `PerMonitorV2` High DPI (`app.manifest` & `ApplicationHighDpiMode`) |
| **Quy mô mã nguồn** | ~31.766 dòng C# và ~4.562 dòng XAML (trong thư mục `WiringSim/`, không tính `bin`/`obj`) |
| **Đóng gói & phân phối** | 2 kênh song song: **Inno Setup** (`installer.iss`, có giao diện Tiếng Việt) và **Microsoft Store MSIX** (`Packaging/AppxManifest.xml`, `build_msix.ps1`, chạy `runFullTrust` x64) |

### Danh sách thư viện / NuGet Package đang dùng

- **Không sử dụng bất kỳ NuGet Package bên thứ ba nào (`0` `<PackageReference>` trong `WiringSim/WiringSim.csproj`).**
- Toàn bộ ứng dụng được xây dựng hoàn toàn trên **.NET 8 BCL (Base Class Library) + WPF** và một số lời gọi **Win32 P/Invoke** trực tiếp:
  - **Serialization & Parsing**: `System.Text.Json` (lưu/mở sơ đồ mạch `.json`, snapshot Undo/Redo, lưu chương trình PLC & cấu hình người dùng), `System.Xml.Linq` + `System.IO.Compression` (nhập tệp TIA Portal SimaticML `.xml` và bảng PLC Tags `.xlsx` OpenXML thuần không cần EPPlus/ClosedXML).
  - **Cập nhật tự động**: `System.Net.Http` (`HttpClient`) + `System.IO.Compression` trong `UpdateService.cs` (kiểm tra bản phát hành, tải gói cài đặt/portable hoặc mở Microsoft Store khi chạy dạng MSIX).
  - **Win32 P/Invoke**:
    - `user32.dll` & `shcore.dll` (`WindowChromeHelper.cs`): tùy biến khung cửa sổ không viền (Custom WindowChrome), xử lý maximize/snap đa màn hình và Per-Monitor V2 DPI.
    - `dwmapi.dll` (`ThemeAndLocalizationManagers.cs`): đồng bộ thanh tiêu đề / bo góc Windows 11 theo Dark/Light Mode.
    - `kernel32.dll` (`UpdateService.cs`): nhận diện ứng dụng đang chạy ở chế độ đóng gói MSIX/UWP (`GetCurrentPackageFullName`).

---

## 2. Cấu trúc thư mục & kiến trúc

### Cấu trúc thư mục chính

```text
WiringSim/
├── WiringSim.sln                         # Solution Visual Studio (1 project duy nhất)
├── installer.iss, installer/             # Script đóng gói Inno Setup + ngôn ngữ Tiếng Việt
├── Packaging/, build_msix.ps1            # Manifest, assets, ảnh chụp Store & script đóng gói MSIX
├── Samples/TiaPortal_V20_Demo/           # Bộ tệp mẫu OB1.xml, Tag Table .xml/.xlsx (TIA Portal V20)
└── WiringSim/                            # Project ứng dụng chính (WiringSim.csproj)
    ├── App.xaml / App.xaml.cs            # Khởi chạy ứng dụng & bộ tự kiểm thử tự động (--verify)
    ├── app.manifest                      # Khai báo tương thích Windows 10/11 & PerMonitorV2 DPI
    ├── Assets/                           # Biểu tượng ứng dụng (app.ico)
    ├── Resources/                        # Đa ngôn ngữ XAML ResourceDictionary (Strings.vi.xaml, Strings.en.xaml)
    ├── Themes/                           # Hệ thống giao diện Sáng/Tối (ThemeDark.xaml, ThemeLight.xaml, SharedControls.xaml)
    ├── Models/                           # Lớp dữ liệu thiết bị, dây dẫn, PLC, mạch mẫu & JSON serializer
    │   ├── Enums/                        # ElectricalEnums.cs (toàn bộ enum điện, thiết bị, lệnh PLC)
    │   ├── Components/
    │   │   ├── Sources/                  # Nguồn DC, AC 1 pha, AC 3 pha
    │   │   ├── Control/                  # MCB, nút nhấn, công tắc, Contactor, Rơ-le, Timer, Cảm biến, VFD, PLC, T-Junction
    │   │   └── Loads/                    # Đèn báo, bóng đèn, động cơ 1P/3P/6P, bàn trượt tuyến tính, đồng hồ đo & CT
    │   ├── Plc/                          # Hệ sinh thái PLC IEC 61131-3 (Models, Catalog, Compiler, Runtime, Advanced, SimaticML Importer)
    │   ├── Presets/                      # PresetCircuitFactory.cs (7 mạch mẫu điện công nghiệp/dân dụng & PLC)
    │   └── Serialization/                # CircuitSerializer.cs (lưu/mở .json & Undo/Redo snapshot)
    ├── Simulation/                       # Lõi mô phỏng điện thời gian thực (CircuitSimulationEngine.cs, ShortCircuitFaultInfo.cs)
    └── UI/                               # Lớp giao diện WPF
        ├── MainWindow.xaml(.cs)          # Cửa sổ chính, thanh công cụ CAD, bảng thư viện thiết bị, điều phối chế độ Thiết kế/Mô phỏng
        ├── Controls/                     # WiringCanvasControl, ComponentRenderer, PlcLadderEditorControl (+Advanced/Tables), HorizontalScrollToolbar
        ├── Dialogs/                      # Cửa sổ Ladder PLC nổi, Keypad VFD, hộp thoại lệnh PLC (Calculate/Call/DefineTag), Cài đặt & Cập nhật
        ├── Helpers/                      # WireRouter (định tuyến & giao cắt dây), ContextMenuBuilder, WindowChromeHelper
        └── Services/                     # ThemeManager, LocalizationManager, AppSettingsStore, UpdateService
```

### Vai trò của từng lớp kiến trúc

1. **Lớp `Models` (Thiết bị, Dây dẫn & Serialization)**:
   - `ElectricalComponent` là lớp cơ sở trừu tượng định nghĩa hình học (`X`, `Y`, `Width`, `Height`, `RotationAngle`, `IsFlippedHorizontal/Vertical`), danh sách chân đấu nối (`Terminals`), và giao thức mô phỏng đa hình (`GetSourceOutputs()`, `GetInternalConductivePaths()`, `GetActiveLoadPaths()`, `EvaluateSimulationStep()`, `UpdateVisualAnimation()`).
   - `ComponentRegistry` đăng ký tập trung toàn bộ thiết bị vào 7 nhóm cho thanh thư viện và cung cấp Factory tạo thiết bị theo `TypeKey`.
   - `ElectricalAnalysisHelper` tính hiệu điện thế làm việc, góc lệch pha 3 pha, thứ tự pha thuận/ngược và trạng thái khớp điện áp định mức (quá áp gây cháy, thấp áp, sai dòng AC/DC).
   - `CircuitSerializer` tuần tự hóa mạch sang JSON (`FormatVersion = "WiringSim-3.0"`) và phục vụ cơ chế Undo/Redo dựa trên snapshot bộ nhớ.
2. **Lớp `Simulation` (`CircuitSimulationEngine`)**:
   - Chạy vòng lặp mô phỏng theo chu kỳ `50 ms` (`DispatcherTimer`).
   - Mỗi chu kỳ: thu thập các nguồn thế (`PotentialToken`), tiền kiểm tra cảm biến/công tắc 2 dây, dựng đồ thị dẫn điện (dây nối + đường dẫn nội bộ đóng), duyệt **BFS/DFS** để gom các nút đẳng thế (`NetId`), phát hiện ngắn mạch / xung đột pha (tự động nhảy MCB/đứt cầu chì hoặc khóa lỗi nếu không có thiết bị bảo vệ), tính sụt áp nối tiếp trên cảm biến 2 dây, lan truyền thế điện áp lên mọi chân/dây, cập nhật trạng thái thiết bị, tính dòng tải qua VFD / Rơ-le nhiệt / Cầu chì / Ampe kế / Biến dòng CT.
3. **Lớp `Models/Plc` (Động cơ PLC chuẩn IEC 61131-3)**:
   - `PlcLadderModels.cs`: mô hình chương trình (`PlcProgramModel`), bảng Tag, Data Blocks, Watch Table, cây nhánh song song `LadderNetwork` / `LadderBranch` / `LadderNode`.
   - `PlcInstructionCatalog.cs`: danh mục đầy đủ 13 nhóm lệnh IEC/S7-1200 (Bit logic, Timer, Counter, Comparator, Math, Move, Conversion, Program control, Word logic, Shift/Rotate, Extended RTC/String/Call, Technology PWM/HSC/PID, Communication Modbus RTU/TCP).
   - `PlcValueAndOperandResolver.cs`: phân giải địa chỉ vùng nhớ (`%I`, `%Q`, `%M`, `%DB`, `:P`, System/Clock Memory) và chuyển đổi kiểu dữ liệu.
   - `PlcCompilerAndRuntime.cs` & `PlcRuntimeEngine.Extended.cs`: bộ biên dịch kiểm lỗi Ladder và vòng quét scan cycle (OB100 khởi động, OB1 chính, gọi khối FC/FB, Timer/Counter, xung PWM, HSC, PID Compact, Modbus Master giao tiếp trực tiếp với danh sách `VfdComponent` trên mạch).
   - `PlcAdvancedFeatures.cs`: hỗ trợ Multi-Block (`OB1`, `OB100`, `FC`, `FB`), Force Table ngoại vi (`:P`), Diagnostics Buffer, lưu giữ trạng thái ngõ ra khi STOP.
   - `SimaticMlImporter.cs`: nhập trực tiếp khối OB/FC/FB (`.xml` SimaticML) và bảng Tag (`.xml` / `.xlsx`) xuất từ TIA Portal V15–V21.
4. **Lớp `UI` (Giao diện, Vẽ mạch & Tương tác)**:
   - Không dùng MVVM framework; sử dụng mô hình **Event-Driven + Immediate-Mode Vector Rendering**.
   - `MainWindow` điều phối giữa `WiringCanvasControl`, `CircuitSimulationEngine`, `CircuitHistoryManager`, các hộp thoại `VfdKeypadDialog` và cửa sổ nổi `PlcLadderWindow` (chứa `PlcLadderEditorControl`).
   - `WiringCanvasControl` quản lý Zoom/Pan, lưới bắt dính, kéo thả thiết bị (có Drag Ghost preview), đi dây/tách nhánh T-Junction, tương tác chuột trong mô phỏng và gọi `ComponentRenderer` + `WireRouter` trong `OnRender()`.

### Đánh giá mức độ tách biệt giữa Logic lõi và Giao diện

- **Mức độ tách biệt hiện tại: Trung bình – Khá (tách rõ theo thư mục và trách nhiệm ở cấp mã nguồn, nhưng còn gộp chung trong 1 project WPF và còn một số ràng buộc nhẹ với WPF/UI).**
- **Điểm tách biệt tốt**:
  - `Models/` và `Simulation/` **hoàn toàn không phụ thuộc** vào các lớp hiển thị (`DrawingContext`, `Brush`, `Pen`, `Window`, `Control`, `ComponentRenderer`, `WiringCanvasControl`).
  - Lõi mô phỏng điện và PLC có thể chạy headless không cần mở cửa sổ UI — thực tế `App.xaml.cs` tích hợp sẵn bộ tự kiểm thử tự động qua cờ dòng lệnh `--verify` kiểm tra hàng loạt kịch bản mạch điện, cảm biến, VFD, PLC và SimaticML.
- **Điểm còn ràng buộc (Coupling) cần lưu ý nếu muốn tách thành thư viện lõi độc lập (`.NET Core Class Library`)**:
  1. **Kiểu hình học WPF (`System.Windows.Point`, `System.Windows.Rect`)**: được sử dụng trực tiếp trong `ElectricalComponent`, `Terminal`, `WireModel`, `CircuitSerializer`, `ShortCircuitFaultInfo`, `CircuitSimulationEngine`.
  2. **Bộ định thời WPF (`System.Windows.Threading.DispatcherTimer`)**: `CircuitSimulationEngine` khởi tạo trực tiếp `DispatcherTimer(DispatcherPriority.Render)` thay vì tách qua interface timer độc lập.
  3. **Gọi trực tiếp `WiringSim.UI.Services.LocalizationManager`**: nhiều lớp trong `Models/` và `Simulation/` (`ComponentRegistry`, `Terminal`, `CircuitSimulationEngine`, các thiết bị tải/cảm biến/rơ-le, `PresetCircuitFactory`, và một số lớp PLC) gọi thẳng `LocalizationManager.Get/Format(...)` (đọc từ WPF `Application.Current.Resources`) để tạo thông báo lỗi, nhãn và tooltip.
  4. **Thông số hiển thị gắn trong Model**: `ElectricalComponent` lưu tọa độ/kích thước pixel (`X`, `Y`, `Width`, `Height`) và từng lớp con tự khai báo tọa độ pixel cục bộ (`RelX`, `RelY`) cho các `Terminal`.

---

## 3. Cơ chế vẽ thiết bị & đi dây hiện tại

### 3.1. Cách vẽ thiết bị và dây dẫn lên Canvas

- **Cơ chế chính trên vùng vẽ mạch (`WiringCanvasControl`)**: Sử dụng **Immediate-Mode Vector Rendering với `DrawingContext`**, **KHÔNG** tạo XAML `UserControl` hay các `Shape`/`Path` con trong Visual Tree cho từng thiết bị hoặc từng sợi dây.
  - `WiringCanvasControl` kế thừa trực tiếp từ `FrameworkElement` (tại `UI/Controls/WiringCanvasControl.cs`) và ghi đè `protected override void OnRender(DrawingContext dc)`.
  - Trong mỗi lần vẽ `OnRender(dc)`:
    1. Tô nền Canvas, đẩy ma trận biến đổi Zoom/Pan (`MatrixTransform`) bằng `dc.PushTransform(...)`.
    2. Vẽ lưới chấm (`DrawDotGrid`) với bước lưới `GridStep = 20.0`.
    3. Phân tích topology giao cắt dây qua `WireRouter.AnalyzeWireTopology(...)` để xác định cầu nhảy không nối điện (`WireCrossingJump` — bán nguyệt trên dây vuông góc) và chấm tròn rẽ nhánh cùng nút điện (`ImplicitJunctionDots`).
    4. Vẽ từng sợi dây (`DrawWire`) bằng `StreamGeometry` tạo bởi `WireRouter.BuildWireGeometry(...)`:
       - **Chế độ Vuông góc (`Orthogonal`)**: tự động né vật cản (`ObstaclePadding = 10px`), phân làn song song (`LaneSpacing = 12px`), bo góc mượt `6px`, vẽ cầu nhảy giao cắt; hỗ trợ kéo nắn waypoints thủ công và độ dày dây riêng (`StrokeWidth`: mặc định `2.0px` cho dây điều khiển, `4.0px` cho dây động lực).
       - **Chế độ Đường cong (`Curved`)**: nội suy chuỗi **Cubic Bezier / Catmull-Rom Spline** đi qua chính xác điểm đầu, toàn bộ waypoints và điểm cuối; hiển thị tay cầm chấm vàng tại waypoint và nút `[+]` tại đúng trung điểm `t = 0.5` của từng nhịp cong.
    5. Xóa danh sách `_hitZones` và duyệt từng `ElectricalComponent` gọi `ComponentRenderer.DrawComponent(dc, ...)` (`UI/Controls/ComponentRenderer.cs`).
       - `ComponentRenderer` là lớp tĩnh vẽ thuần bằng các hàm `dc.DrawRoundedRectangle`, `dc.DrawEllipse`, `dc.DrawLine`, `dc.DrawGeometry`, `dc.DrawText`, đồng thời cache và `Freeze()` toàn bộ `SolidColorBrush`, `Pen`, `LinearGradientBrush`, `RadialGradientBrush` để tối ưu hiệu năng.
       - Nếu thiết bị bị xoay (`0°/90°/180°/270°`) hoặc lật ngang/dọc, `ComponentRenderer` đẩy `TransformGroup` (`ScaleTransform` + `RotateTransform`) quanh tâm thiết bị trước khi vẽ thân thiết bị, sau đó `dc.Pop()` để vẽ nhãn tên (`DisplayName`), huy hiệu cháy (`IsBurnedOut`) luôn đứng thẳng, và cuối cùng vẽ tất cả các chân `Terminal`.
       - Ngoài ra `ComponentRenderer` có cơ chế mở rộng `RegisterCustomRenderer(typeKey, ...)` cho thiết bị tùy biến.
    6. Vẽ bóng mờ xem trước khi kéo từ thư viện (`_dragGhostComponent` với `PushOpacity(0.62)`), dấu chấm sét ngắn mạch (`DrawShortCircuitMarker`), rồi `dc.Pop()` khỏi ma trận Zoom/Pan để vẽ hộp Tooltip chân đấu nối theo tọa độ màn hình.
- **Lưu ý riêng cho trình soạn thảo Ladder PLC (`PlcLadderEditorControl`)**: Khác với vùng đấu dây chính, trình soạn thảo Ladder là một WPF `UserControl` kết hợp XAML và dựng động các phần tử WPF (`Border`, `Grid`, `Canvas`, `Line`, `TextBlock`...) cho từng Network/Node, kèm danh sách callback `_liveOnlineUpdaters` để cập nhật màu trạng thái Online Monitoring tại chỗ mà không tái tạo Visual Tree.

### 3.2. Khai báo tọa độ chân đấu nối (`Terminal/Pin`) & vùng bắt dính dây

- **Nơi khai báo tọa độ chân đấu nối (`Terminal`)**:
  - Khai báo trực tiếp trong **constructor** (hoặc hàm `RebuildTerminals()` đối với thiết bị đổi cấu hình chân động như Contactor, Rơ-le trung gian MY2N/MY4N, Nút nhấn, Cảm biến 2/3/4 dây, Cầu dao, Chuyển mạch KDE...) của **từng lớp thiết bị con** trong `Models/Components/**` thông qua `ElectricalComponent.AddTerminal(id, name, relX, relY, side, description)` hoặc `AddOrReuseTerminal(...)`.
  - Mỗi đối tượng `Terminal` (`Models/Terminal.cs`) lưu tọa độ cục bộ `(RelX, RelY)` tính từ góc trên-trái của thiết bị (thường căn trên bội số của lưới `20px` và đặt tại mép `0`, `Width`, hoặc `Height`) cùng hướng thoát dây gốc `TerminalSide` (`Top`, `Bottom`, `Left`, `Right`).
  - Khi cần tọa độ thực tế trên Canvas (phục vụ vẽ, đi dây, hit-test), `Terminal` tính động thông qua:
    - `Terminal.CanvasX` / `Terminal.CanvasY` → gọi `Owner.TransformLocalPointToCanvas(RelX, RelY)` (tự động áp dụng phép Lật ngang/dọc và Xoay `0°/90°/180°/270°` quanh tâm thiết bị).
    - `Terminal.EffectiveSide` → gọi `Owner.TransformSide(Side)` để hướng thoát dây của `WireRouter` tự đồng bộ khi xoay/lật thiết bị.
  - Khi một thiết bị thay đổi số lượng hoặc vị trí chân (ví dụ đổi cảm biến từ 3 dây sang 4 dây), nó gọi `NotifyTerminalsChanged()` để `WiringCanvasControl.OnComponentTerminalsChanged` tự dọn dây mồ côi và định tuyến lại toàn bộ dây.
- **Nơi khai báo vùng bắt dính dây & tương tác (Hit-Testing / Snapping)**:
  - Khai báo trong `WiringCanvasControl.cs`:
    - **Vùng bắt dính chân đấu nối (`Terminal`)**: bán kính cố định `TerminalHitRadius = 11.5` (tọa độ Canvas) trong hàm `FindTerminalAt(Point canvasPt)` — duyệt toàn bộ `Terminal` của mọi thiết bị và chọn chân gần nhất có khoảng cách `<= 11.5`.
    - **Vùng bắt dính tách nhánh T-Junction trên thân dây**: trong hàm `TryFindWireBranchSnap(...)` với ngưỡng khoảng cách `11.5 / Math.Max(0.6, ZoomScale)` (bỏ qua nếu cách hai đầu mút `< 10.0`), khi bấm sẽ tự chèn một `WireJunctionComponent` (`WIRE_JUNCTION`, kích thước `16x16`, có 1 chân duy nhất ở tâm `(8, 8)`) và chia đôi sợi dây gốc.
    - **Vùng chọn dây dẫn**: dùng `WireHitTestPen` có độ dày cố định `13.0px` kết hợp `StreamGeometry.StrokeContains(WireHitTestPen, canvasPt)` trong `FindWireAt(...)`.
    - **Vùng tay cầm chỉnh dây (Waypoints & nút `[+]`)**: bán kính `HandleHitRadius = 9.5` chia tỷ lệ theo zoom (`9.5 / Math.Max(0.6, ZoomScale)`).
    - **Vùng bấm cục bộ bên trong thiết bị (`ComponentHitZone`)**: được sinh động trong quá trình vẽ tại `ComponentRenderer` (ví dụ cần gạt MCB `"MCB_TOGGLE"`, nút nhấn/công tắc, nút `+/-1s` của Timer H3CR, vòng núm xoay `"AH3_DIAL"`, đầu cảm biến, nút `RUN/STOP`/Keypad của VFD & PLC...), tự động biến đổi qua `TransformCanvasRectBySelf` nếu thiết bị đang xoay/lật, lưu vào `_hitZones` và kiểm tra bằng `FindHitZone(canvasPt)`.
    - **Lưới bắt dính tọa độ (`Snap to Grid`)**: bước lưới `GridStep = 20.0` (`Snap(value) = Math.Round(value / 20.0) * 20.0`), có thể tạm tắt khi giữ phím `Shift`.

### 3.3. Cơ chế cập nhật trạng thái động của thiết bị lên giao diện

Trạng thái động được cập nhật theo mô hình **2 vòng lặp đồng bộ + Vẽ lại toàn bộ Canvas (`InvalidateVisual()`)**, hoàn toàn không dùng WPF Data Binding:

1. **Vòng lặp Mô phỏng Điện (20 Hz — mỗi `50 ms`)**:
   - `CircuitSimulationEngine` dùng `DispatcherTimer(Interval = 50ms)` gọi `StepSimulation(0.05)`.
   - Từng thiết bị cập nhật các thuộc tính trạng thái thuần C# trên Model (ví dụ: `Mcb.IsOn` / `IsTripped`, `Contactor.IsCoilEnergized`, `PilotLight.IsLit`, `Timer.ElapsedSeconds` / `IsTimedOut`, `Plc.Runtime.Di/Dq/Ai`, `Vfd.CurrentSignedFreqHz`, `Wire.IsEnergized` / `HasCurrentFlow` / `IsShortCircuitPath`, `Component.IsBurnedOut`...).
   - Khi người dùng tương tác trực tiếp trong chế độ Mô phỏng (bật/tắt CB, nhấn nút, gạt công tắc hành trình, kích cảm biến...), `WiringCanvasControl` phát sự kiện `UserInteractedInSimulation` → `MainWindow` gọi ngay `_simEngine.StepSimulation(0.0)` để phản hồi tức thì không cần chờ tick 50ms kế tiếp.
   - Sau mỗi bước mô phỏng, `CircuitSimulationEngine` phát `SimulationTickCompleted` → `MainWindow` gọi `WiringCanvas.InvalidateVisual()` (và cập nhật Online Monitoring cho cửa sổ PLC Ladder ở tần suất 10 Hz, tức chia đôi nhịp tick).
2. **Vòng lặp Hoạt ảnh 60 FPS (`CompositionTarget.Rendering`)**:
   - `WiringCanvasControl` đăng ký `CompositionTarget.Rendering += OnCompositionRendering`.
   - Trong chế độ `AppMode.Simulation`, mỗi khung hình nó:
     - Cập nhật pha chạy nét đứt dòng điện (`_dashPhase`) và pha nhấp nháy ngắn mạch (`_faultPulsePhase`).
     - Gọi `comp.UpdateVisualAnimation(dt, isSimulating: true)` cho mọi thiết bị để làm mượt góc quay rô-to động cơ (`RotorAngle`), chuyển động thanh trượt vít me (`CarriagePosition`, `LeadscrewPhase`), kim đồng hồ Analog (`NeedleRatio`), nhịp nhấp nháy LED PLC (`LedBlinkPhase`), tăng/giảm tốc VFD...
     - Gọi `InvalidateVisual()` khi trong mạch có dây đang mang dòng/ngắn mạch, có cảnh báo lỗi, hoặc có thiết bị có chuyển động/đồng hồ/PLC/VFD/Timer xoay.
3. **Phản ánh trực tiếp trong `OnRender` & `ComponentRenderer`**:
   - Mỗi lần `InvalidateVisual()` kích hoạt `OnRender(dc)`, `ComponentRenderer` đọc trực tiếp các cờ trạng thái hiện tại trên Model để đổi hình vẽ ngay lập tức:
     - **MCB**: đổi màu ô trạng thái (`I • ON` đỏ / `O • OFF` xanh / `⚡ TRIP` cam) và dịch chuyển tọa độ `handleY` của cần gạt lên/giữa/xuống.
     - **Contactor / Rơ-le trung gian**: đóng/mở các lưỡi tiếp điểm động lực & phụ, đổi màu hộp cuộn hút, bật quầng sáng `RadialGradientBrush` cho LED báo hút và đổi chữ trạng thái.
     - **Đèn báo / Bóng đèn / Nút nhấn có đèn**: khi `IsLit && !IsBurnedOut`, vẽ thêm vòng hào quang `CreateRadialGlow(...)`, đổi màu tâm sáng và vẽ 8 tia sáng (bóng đèn).
     - **Dây dẫn có dòng điện (`HasCurrentFlow`)**: vẽ 3 lớp chồng nhau gồm lớp phát sáng ngoài (`glowHex`), lõi dây sáng (`brightHex`), và nét đứt trắng di chuyển theo `_dashPhase`.
     - **Cháy thiết bị (`IsBurnedOut`)**: tô nền thân màu đỏ cháy, viền đỏ và đóng dấu huy hiệu cảnh báo đứng thẳng lên trên thiết bị.

---

## 4. Danh sách thiết bị hiện có

Theo `ComponentRegistry.cs` và các lớp trong `Models/Components/`, hệ thống hiện hỗ trợ **39 thiết bị hiển thị trong 7 nhóm thư viện** cùng **1 nút rẽ nhánh nội bộ (`WireJunctionComponent`)**:

### Nhóm 1: Nguồn cấp (`PowerSource` — 3 thiết bị)
1. **Nguồn DC (5–48V)** (`DC_SOURCE` — `DcSourceComponent`): cấu hình 5V / 12V / 24V / 48VDC, hỗ trợ thay đổi điện áp trực tiếp.
2. **Nguồn AC 1 Pha** (`AC_1P_SOURCE` — `Ac1PhaseSourceComponent`): 220V / 380VAC (L, N, PE), hỗ trợ giả lập mất pha.
3. **Nguồn AC 3 Pha** (`AC_3P_SOURCE` — `Ac3PhaseSourceComponent`): 220V / 380VAC 50Hz, 5 chân (L1, L2, L3, N, PE), hỗ trợ giả lập mất từng pha L1/L2/L3 độc lập.

### Nhóm 2: Khí cụ đóng cắt & Điều khiển (`SwitchingAndControl` — 14 thiết bị)
4. **Aptomat MCB 1 Pha** (`MCB_1P` — `Mcb1PhaseComponent`): dòng định mức 6A–63A, đặc tuyến B/C/D, tự nhảy `TRIP` khi ngắn mạch.
5. **Aptomat MCB 3 Pha** (`MCB_3P` — `Mcb3PhaseComponent`): 3 cực liên động 1-2, 3-4, 5-6; 6A–63A, đặc tuyến B/C/D, tự nhảy `TRIP` khi ngắn mạch 3P.
6. **Cầu chì bảo vệ (RT18)** (`FUSE_RT18` — `FuseComponent`): 1A–32A, tự đứt khi ngắn mạch hoặc quá tải theo thời gian.
7. **Cầu dao đóng cắt / Đảo chiều** (`KNIFE_SWITCH` — `KnifeSwitchComponent`): 3 cấu hình — 1 pha 2 cực, 3 pha 3 cực, và cầu dao đảo chiều 3 pha 1-0-2.
8. **Công tắc 1 chiều (1-2)** (`SWITCH_2P` — `SwitchComponent` / `Switch2PoleComponent`): đóng cắt dân dụng cơ bản.
9. **Công tắc 2 chiều (Cầu thang)** (`SWITCH_3WAY` — `SwitchComponent` / `Switch3WayComponent`): chuyển nhánh COM – L1 – L2.
10. **Công tắc xoay 3 vị trí (1-0-2)** (`SWITCH_ROTARY_3POS` — `SwitchComponent`): chọn chế độ Man / Off / Auto.
11. **Nút nhấn LA38 (Xanh)** (`PUSHBUTTON_NO` — `PushButtonComponent`): mặc định tiếp điểm kép NC(11-12) + NO(23-24) hoặc chọn riêng 1NO/1NC; chế độ nhấn nhả (Momentary) hoặc nhấn giữ (Latching).
12. **Nút nhấn LA38 (Đỏ)** (`PUSHBUTTON_NC` — `PushButtonComponent`): tương tự LA38 màu đỏ, hỗ trợ tiếp điểm kép và chọn chế độ Momentary/Latching.
13. **Nút nhấn có đèn (6 chân)** (`PUSHBUTTON_ILLUMINATED` — `IlluminatedPushButtonComponent`): chân đèn X1-X2 (nhiều mức áp & màu) + cặp tiếp điểm NC(11-12) & NO(23-24).
14. **Nút dừng khẩn cấp (E-Stop)** (`EMERGENCY_STOP` — `EmergencyStopComponent`): nhấn khóa – xoay nhả, chọn cấu hình tiếp điểm 1NC+1NO / 1NC / 2NC.
15. **Công tắc hành trình (ME-8104)** (`LIMIT_SWITCH` — `LimitSwitchComponent`): tay gạt con lăn, tiếp điểm NC(1-2) + NO(3-4), hỗ trợ nhấn giữ hoặc chốt.
16. **Contactor (LC1D / MC)** (`CONTACTOR` — `ContactorComponent`): 3 tiếp điểm động lực, cuộn hút A1-A2 (12VDC đến 380VAC), tiếp điểm phụ tùy chọn 1NO / 1NC / cả 1NO+1NC.
17. **Biến tần (VFD / Inverter)** (`VFD_INVERTER` — `VfdComponent`): 17 chân tiêu chuẩn (vào R,S,T,PE; ra U,V,W; điều khiển FWD, REV, DI1, DI2, COM; analog 10V, AI1, GND; rơ-le báo lỗi FA/FB/FC), hộp thoại Keypad lập trình P01–P06 (ACC/DEC, đa cấp tốc độ) và nhận lệnh **Modbus RTU/TCP** từ PLC.

### Nhóm 3: Rơ-le chuyên dụng (`Relay` — 4 thiết bị)
18. **Rơ-le trung gian (MY2N / MY4N)** (`INTERMEDIATE_RELAY` — `IntermediateRelayComponent`): cấu hình 8 chân DPDT (MY2N) hoặc 14 chân 4PDT (MY4N), nhiều mức áp cuộn hút.
19. **Rơ-le nhiệt (LRD / MT)** (`THERMAL_RELAY` — `ThermalOverloadRelayComponent`): 3 cực nhiệt L1-T1..L3-T3, dải chỉnh dòng (4–6A, 9–13A, 12–18A), tiếp điểm 95-96(NC) và 97-98(NO), nút Test/Reset.
20. **Rơ-le thời gian (Omron H3CR)** (`TIMER_ONDELAY` — `TimerOnDelayComponent`): 3 chế độ ON-Delay / OFF-Delay / Sao-Tam giác (Star-Delta), chỉnh thời gian `-1s`/`+1s`, tùy chọn tiếp điểm 1C hoặc 8 chân (tức thời + định thời).
21. **Rơ-le thời gian xoay (CKC AH3-3)** (`TIMER_AH3_3` — `RotaryTimerAh3Component`): đế tròn 8 chân (2-7 nguồn, 1-3-4 tức thời, 8-5-6 định thời), kéo xoay trực tiếp núm cơ trên mặt đồng hồ, 4 dải thời gian (10s / 30s / 60s / 10m).

### Nhóm 4: Cảm biến & Công tắc chuyên dụng (`Sensor` — 7 thiết bị)
22. **Cảm biến từ (Inductive)** (`SENSOR_INDUCTIVE` — `IndustrialSensorComponent`): hỗ trợ 3 dây PNP/NPN, 4 dây NO+NC và **2 dây AC / 2 dây DC** (có sụt áp nối tiếp, kiểm tra phân cực & lỗi không tải).
23. **Cảm biến điện dung (Capacitive)** (`SENSOR_CAPACITIVE` — `IndustrialSensorComponent`): hỗ trợ đầy đủ 2 dây AC/DC & 3/4 dây PNP/NPN.
24. **Cảm biến quang (Photoelectric)** (`SENSOR_PHOTO` — `IndustrialSensorComponent`): hỗ trợ đầy đủ 2 dây AC/DC & 3/4 dây PNP/NPN.
25. **Cảm biến siêu âm / Báo mức (Ultrasonic)** (`SENSOR_ULTRASONIC` — `IndustrialSensorComponent`): chế độ 3 dây PNP/NPN & 4 dây NO+NC.
26. **Cảm biến từ xi-lanh (SMC D-A93)** (`SENSOR_REED_CYL` — `CylinderReedSwitchComponent`): 2 dây BN-BU, dải AC/DC 5–240V, có LED đỏ và thanh nam châm trượt tương tác.
27. **Công tắc nhiệt độ (KSD301)** (`SWITCH_THERMAL_KSD301` — `ThermalSwitchComponent`): lưỡng kim 2 dây (1-2), chuyển đổi trạng thái Bình thường / Quá nhiệt, tùy chọn NC/NO.
28. **Phao báo mức nước 2 dây** (`SWITCH_FLOAT_2W` — `FloatSwitchComponent`): 2 chân COM – OUT, chuyển đổi mực nước Cạn / Đầy, hỗ trợ 2 chế độ Cấp nước (`WaterSupply`) và Thoát nước (`Drainage`).

### Nhóm 5: Thiết bị đo lường gắn tủ (`Meter` — 4 thiết bị)
29. **Đồng hồ đo Volt (Voltmeter)** (`VOLTMETER` — `VoltmeterComponent`): đấu song song V1-V2, chọn AC/DC, dải 50V / 300V / 500V, hiển thị Số (Digital) hoặc Kim (Analog), báo quá dải `OL`.
30. **Đồng hồ đo Ampe (Ammeter)** (`AMMETER` — `AmmeterComponent`): đấu nối tiếp I1-I2 trực tiếp (10A / 30A) hoặc qua biến dòng CT (/5A: 50/5 đến 200/5), hiển thị Digital/Analog; phát hiện ngắn mạch nếu đấu song song sai vào nguồn.
31. **Biến dòng đo lường (CT)** (`CURRENT_TRANSFORMER` — `CurrentTransformerComponent`): sơ cấp P1-P2, thứ cấp S1-S2 (/5A), chọn tỷ số 50/5, 100/5, 150/5, 200/5.
32. **Chuyển mạch đo lường (KDE)** (`CAM_SWITCH_KDE` — `CamSwitchComponent`): 3 chế độ — chuyển mạch Volt 7 vị trí, Volt 4 vị trí và Ampe 4 vị trí.

### Nhóm 6: Tải tiêu thụ (`Load` — 6 thiết bị)
33. **Đèn báo pha (Pilot Light)** (`PILOT_GREEN` + các màu đỏ/vàng/trắng/xanh dương — `PilotLightComponent`): mức áp 12VDC / 24VDC / 220VAC, đổi màu linh hoạt trong menu chuột phải (tương thích ngược các `TypeKey` cũ `PILOT_RED`, `PILOT_YELLOW`, `PILOT_WHITE`).
34. **Bóng đèn chiếu sáng** (`RESIDENTIAL_LAMP` — `ResidentialLampComponent`): mức áp 12VDC / 24VDC / 220VAC, chọn màu ánh sáng, hiệu ứng phát sáng có tia.
35. **Động cơ 1 Pha** (`MOTOR_1P` — `Motor1PhaseComponent`): 220VAC (L, N, PE), mô phỏng quay rô-to 60 FPS.
36. **Động cơ 3 Pha (3 đầu dây)** (`MOTOR_3P_3PIN` — `Motor3Phase3PinComponent`): U1, V1, W1 + PE; cấu hình đấu sẵn Sao 380V hoặc Tam giác 220V, phát hiện mất pha & đảo chiều quay theo thứ tự pha.
37. **Động cơ 3 Pha (6 đầu dây)** (`MOTOR_3P_6PIN` — `Motor3Phase6PinComponent`, alias cũ `MOTOR_3P`): U1, V1, W1 & U2, V2, W2 + PE; hỗ trợ khởi động **Sao – Tam giác (Star-Delta)** và động cơ 2 tốc độ **Dahlander**.
38. **Bàn trượt Động cơ & 2 Hành trình** (`MOTOR_LINEAR_TRACK` — `MotorLinearTrackComponent`): tổ hợp động cơ 3 pha kéo trục vít me kèm bàn trượt tịnh tiến và 2 công tắc hành trình tự động LS1 (Trái) & LS2 (Phải).

### Nhóm 7: Điều khiển lập trình (`ProgrammableControl` — 1 thiết bị)
39. **PLC công nghiệp (14 DI / 10 DQ / 2 AI — DC/DC/DC)** (`PLC_CONTROLLER` — `PlcControllerComponent`, tương thích ngược tiền tố `PLC_*`):
    - **32 chân đấu nối**: hàng trên 20 chân (`L+`, `M`, `PE`, `1M` hỗ trợ chọn Sink/PNP hoặc Source/NPN, `I0.0–I0.7`, `I1.0–I1.5`, `AI0`, `AI1` dải 0–10V chuẩn 0..27648); hàng dưới 12 chân (nguồn phụ `L+`, `M` và 10 ngõ ra số `Q0.0–Q0.7`, `Q1.0–Q1.1`).
    - 3 đèn LED trạng thái (`RUN/STOP`, `ERROR`, `MAINT`), tích hợp trình soạn thảo Ladder nổi chuẩn IEC 61131-3 (13 nhóm lệnh, Multi-Block OB1/OB100/FC/FB, Data Blocks, Watch Table, Force Table, Diagnostics Buffer, Online Monitoring, nhập TIA Portal XML/XLSX).

### Phần tử phụ trợ nội bộ (không nằm trên Palette)
- **Nút rẽ nhánh dây dẫn (`WIRE_JUNCTION` — `WireJunctionComponent`)**: tự động sinh ra khi người dùng rẽ nhánh chữ T từ thân một sợi dây (Ctrl+Click, kéo từ thân dây hoặc nối vào thân dây đang có) và tự động dọn dẹp gộp dây khi chỉ còn 2 đoạn nối tiếp.

*(Ngoài ra hệ thống đi kèm **7 mạch mẫu dựng sẵn** trong `PresetCircuitFactory.cs`: Đèn chiếu sáng dân dụng, Khởi động từ đơn 3P tự giữ, Khởi động Sao–Tam giác, Cảm biến 2 dây AC kích Rơ-le, và 3 mạch PLC gồm Đèn tuần tự, 3 Động cơ tuần tự và Đèn giao thông.)*

---

## 5. Lịch sử thay đổi gần đây (từ `git log`)

Dự án có tổng cộng 18 commit phát triển từ bản `v1.0` đến `v1.3.4_Release`. Dưới đây là tóm tắt các mốc cập nhật gần nhất theo thứ tự mới nhất trước:

- **`aaad9e4` (2026-12-01) — Release `v1.3.4_Release`**:
  - Đóng gói phát hành lên **Microsoft Store (MSIX)** (`Packaging/`, `build_msix.ps1`, tự động nhận diện MSIX trong `UpdateService` và chuyển hướng cập nhật sang Store).
  - Thêm bộ nhập chương trình **TIA Portal XML (SimaticML OB/FC/FB, Tag Table) và Excel `.xlsx`** thuần không cần thư viện ngoài (`SimaticMlImporter.cs`, kèm bộ file mẫu TIA Portal V20).
  - Bổ sung chọn **tiết diện / độ dày dây (`StrokeWidth`)** (dây điều khiển vs dây động lực) và cơ chế tự động vẽ **cầu nhảy giao cắt (wire crossing jumps)** & chấm rẽ nhánh trong `WireRouter` / `WiringCanvasControl`.
  - Thêm **2 mạch mẫu PLC mới** (3 động cơ chạy tuần tự & đèn giao thông), thanh công cụ cuộn ngang (`HorizontalScrollToolbar`), và hỗ trợ **Per-Monitor V2 DPI** (`app.manifest`, cải tiến `WindowChromeHelper`).
- **`1d4d3eb` (2026-11-26) — Hotfix**:
  - Sửa lỗi `TypeInitializationException` khi khởi động do cache brush tĩnh trong `ComponentRenderer` và cập nhật bộ kiểm thử `--verify` cho `v1.3.3_Release`.
- **`6887564` (2026-11-26) — Release `v1.3.3_Release`**:
  - Nâng cấp toàn diện động cơ PLC chuẩn IEC: bổ sung nhóm lệnh Mở rộng (RTC, String, Block Call), **Technology (PWM, HSC, PID Compact)** và **Modbus RTU/TCP kết nối trực tiếp với Biến tần VFD**.
  - Thêm hỗ trợ **Multi-Block** (`OB1`, `OB100`, `FC`, `FB`), **Force Table** tách biệt (`:P`), **Diagnostics Buffer** và tối ưu hiệu năng kết xuất đồ họa.
- **`623ca6f` & `7db3f01` (2026-11-26) — Release `v1.3.2`**:
  - Nâng cấp trình lập trình PLC theo phong cách TIA Portal V21: tự động tăng địa chỉ bảng PLC Tags, hộp thoại Call Options tạo Instance DB (`PlcCallOptionsDialog`), gợi ý tự động hoàn thiện Tag nhanh và chuẩn hóa tên gọi PLC trung lập.
- **`990af6d` (2026-11-26) — Hotfix `v1.3.1`**:
  - Tách trình soạn thảo Ladder thành **cửa sổ nổi độc lập (`PlcLadderWindow`)** và làm mượt thao tác resize/maximize/minimize cửa sổ.
- **`b17e163` (2026-11-26) — Release `v1.3`**:
  - Ra mắt khối **PLC (14 DI / 10 DQ / 2 AI)** cùng bộ trình soạn thảo & trình biên dịch Ladder với 10 nhóm lệnh cơ bản đầu tiên.
- **`4b5f798` (2026-11-26) — Release `v1.2`**:
  - Thêm chế độ **cảm biến 2 dây AC/DC**, cảm biến từ xi-lanh SMC D-A93, công tắc nhiệt KSD301, phao nước 2 dây và cơ chế phát hiện lỗi đấu nối không tải.
- **`32fc196` & `2a5f557` (2026-11-26) — Release `v1.1` & Hotfix `v1.1.1`**:
  - Thêm Rơ-le thời gian xoay CKC AH3-3, nút nhấn 2 tiếp điểm & có đèn, E-Stop, cầu chì RT18, chuyển mạch KDE, bàn trượt động cơ tuyến tính, nút rẽ nhánh dây chữ T (T-Junction), và tự động kiểm tra/tải cập nhật sau khi khởi động 3 giây.
