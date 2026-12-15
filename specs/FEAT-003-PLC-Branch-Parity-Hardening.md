# FEAT-003 — Hợp Thức Hóa SDD, Khóa Parity UI & Kiểm Chứng Zero-GC Cụm PLC Branch (PLC Branch Parity & Hardening)

- **Phiên bản đặc tả (Spec Version):** `v1.0`
- **Trạng thái (Status):** `IMPLEMENTED` *(triển khai hoàn tất ngày `2026-12-15` trong Allowlist 5 tệp; `141/141` Passed Debug; `0 Error / 0 C# Warning` Debug + Release; `S30 = S49 TotalAlloc = 0 B`; chờ Audit Lớp 3b)*
- **Ưu tiên (Priority):** `P1`
- **Phạm vi nền tảng:** `WiringSim.Core` *(chỉ Resources `.json` — `0` sửa `.cs`)*, `WiringSim.Tests` *(đọc tĩnh mã nguồn `WiringSim` WPF & `WiringSim.Avalonia` để kiểm parity; **`0` sửa tệp `.cs` sản phẩm** trong `WiringSim.Core`, `WiringSim`, `WiringSim.Avalonia`, `WiringSim.Android`)*
- **Tham chiếu bắt buộc:** [00_PROJECT_INVARIANTS.md](./00_PROJECT_INVARIANTS.md) (`v1.3`, mốc nền `138/138`), [FEAT-001-S71200-Fidelity-P0.md](./FEAT-001-S71200-Fidelity-P0.md) (`v1.3 IMPLEMENTED`), [FEAT-002-DataBlock-Editor-UI.md](./FEAT-002-DataBlock-Editor-UI.md) (`v1.2 IMPLEMENTED` @ `a509974`)
- **Ngày tạo / cập nhật:** `2026-12-14` / `2026-12-15`

---

## 1. Mục tiêu & Phạm vi (Scope)

Cụm tính năng **PLC Branch (Đợt 1 & Đợt 2 @ commit `c9413bb`)** gồm `OpenBranchStub`, `LadderBranchCloseService` và thao tác kéo thả đóng nhánh `»` trên cả hai giao diện **Windows WPF** và **Cross-Platform/Mobile Avalonia** đã được triển khai trước khi áp dụng quy trình SDD chính thức. Hiện tại cụm này mới có **9 `[Fact]` kiểm thử lõi** trong `WiringSim.Tests/PlcBranchAndLayoutTests.cs` (thuộc mốc 87 test nền cũ), nhưng **chưa có kiểm thử tự động khóa parity UI WPF ↔ Avalonia**, **chưa có phép đo thực nghiệm Zero-GC cho đường nóng kéo thả**, và chuỗi đa ngôn ngữ `"Str.Plc.OpenBranch"` vẫn dùng ký hiệu cũ `"//"` thay vì glyph chuẩn `"»"` (`U+00BB`).

Theo **Phương án A (Hardening & Parity SDD)** và **Lựa chọn 2a (Đồng bộ glyph `»`)** đã thống nhất sơ bộ tại Cổng `G1`, các hạng mục **trong phạm vi (In Scope)** gồm:

- **`REQ-01` — Khóa Parity tĩnh UI Nhánh & Kéo Thả Đóng Nhánh WPF ↔ Avalonia (`S47`, `S48`):**
  - Bổ sung kiểm thử tự động `S47` (cụm hành vi **Drag-Close `»` & Zero-Rebuild**) kiểm chứng đối xứng tĩnh trên cả `WiringSim/UI/Controls/PlcLadderEditorControl.GraphCanvas.cs` (WPF) và `WiringSim.Avalonia/Views/PlcLadderView.axaml.cs` (Avalonia): cùng sử dụng `LadderBranchCloseService` (`CollectTargets`, `Validate`, `BuildPreviewPoints`, `ApplyClose`), bộ đệm tái sử dụng `_dragCloseTargets` (`List<CloseTarget>`) và `_dragPreviewPoints4` (`SimPoint[4]`), gọi `CollectTargets` đúng 1 lần trong `BeginActiveDragCloseSession`, và **tuyệt đối không** dựng lại Visual Tree (`RenderNetworks()` / `RebuildNetworksUi()`) trong đường nóng `UpdateDragClosePreview`.
  - Bổ sung kiểm thử tự động `S48` (cụm hành vi **Render & Chỉnh sửa `OpenBranchStub` + Đồng bộ Localization `Str.Plc.OpenBranch`**) kiểm chứng đối xứng tĩnh giữa WPF (`RenderStubOnCanvas`, `BuildStubContextMenu`, `UpdatePropertyBarForGraphNode`) và Avalonia (`RenderStubNode`, `UpdateSelectionStatusBar`, `OpenGraphNodeEditor`), cùng bộ 4 API đồ thị nhánh (`OpenEmptyBranchAfterPin`, `OpenEmptyBranchFromSourceOf`, `InsertNodeBeforeStub`, `RemoveEmptyStub`) và xác minh khóa `Str.Plc.OpenBranch` đã đồng bộ glyph `»` (`U+00BB`) trên cả `Strings.vi.json` & `Strings.en.json`.
- **`REQ-02` — Kiểm chứng thực nghiệm Zero-GC đường nóng kéo thả đóng nhánh (`S49`):**
  - Bổ sung kiểm thử tự động `S49` đo trực tiếp cấp phát bộ nhớ trên đường nóng kéo thả bằng `GC.GetAllocatedBytesForCurrentThread()` qua **1.000 khung hình (frames) liên tiếp** sau pha warm-up, xác minh **`TotalAlloc == 0 B` (`0,000 B/frame`)** cho vòng lặp hit-test tuyến tính trên `List<CloseTarget>` (kiểu `readonly record struct`) kết hợp `LadderBranchCloseService.BuildPreviewPoints(anchor, cursor, preview4)` trên mảng `SimPoint[4]` tái sử dụng; đồng thời xác minh `CollectTargets(..., reuseBuffer)` tái sử dụng chính `List<CloseTarget>` không tăng `Capacity` khi gọi lặp lại ở pha mở phiên kéo (`BeginActiveDragCloseSession`).
- **`REQ-03` — Đồng bộ glyph `»` (`U+00BB`) cho `Str.Plc.OpenBranch` & Hợp thức hóa SDD cho cụm `PLC_Branch` (`c9413bb`):**
  - Cập nhật giá trị khóa `"Str.Plc.OpenBranch"` (dòng `475`) trong `WiringSim.Core/Resources/Strings.vi.json` từ `"Mở nhánh //"` → **`"Mở nhánh »"`** và trong `WiringSim.Core/Resources/Strings.en.json` từ `"Open Branch //"` → **`"Open Branch »"`** để đồng bộ 100% với glyph `»` (`U+00BB`) trên Canvas WPF/Avalonia và `PlcInstructionCatalog` (`Symbol: "»"`).
  - Khóa toàn bộ hợp đồng API, ma trận hành vi, ngân sách hiệu năng, sổ lệch chuẩn và checklist kiểm toán Lớp 3b cho cụm `PLC_Branch` vào hệ thống đặc tả chính thức của dự án (`specs/FEAT-003-PLC-Branch-Parity-Hardening.md`), nâng mốc nền kiểm thử dự phóng từ **`138 → 141/141`** xUnit cases Passed.

---

## 2. Những gì KHÔNG làm (Out of Scope)

- **KHÔNG** tạo, chỉnh sửa hoặc xóa **bất kỳ tệp `.cs` sản phẩm nào** trong 4 project ứng dụng:
  - `WiringSim.Core/*.cs` (`0` tệp `.cs`)
  - `WiringSim/*.cs` & `*.xaml` (`0` tệp)
  - `WiringSim.Avalonia/*.cs` & `*.axaml` (`0` tệp)
  - `WiringSim.Android/*` (`0` tệp)
- **KHÔNG** thay đổi thuật toán, chữ ký, độ phức tạp hay cấu trúc dữ liệu bên trong `LadderGraphLayoutEngine`, `LadderBranchCloseService`, `LadderGraphEditorService`, `PlcProgramCompiler`, `PlcRuntimeEngine` hoặc `PlcScanScheduler` (`AdvanceForScan` giữ bất biến đúng 1 định nghĩa tại `PlcScanScheduler.cs:41` và 1 điểm gọi tại `PlcCompilerAndRuntime.cs:1400`).
- **KHÔNG** tái cấu trúc `LadderBranchCloseService.Validate` / `CollectTargets` để loại bỏ `graph.Clone()` trong `FEAT-003` (vì nằm ở cold-path `BeginActiveDragCloseSession`, không thuộc đường nóng 60–120 FPS; ghi nhận tường minh tại `DEV-10`).
- **KHÔNG** chỉnh sửa 3 khóa localization nhóm Branch còn lại (`Str.Plc.CloseBranch`, `Str.Plc.ErrOpenBranchNoOutput`, `Str.Plc.ErrEmptyParallel`), không sửa chuỗi inline cũ ngoài phạm vi DB Editor trên `PlcLadderView.axaml.cs` (kế thừa `DEV-09`), và không sửa `PlcInstructionCatalog.cs:263` (`BoxHeader: "Open Branch"` đang được test nền `PlcBranchAndLayoutTests.cs:21` kiểm chứng).
- **KHÔNG** sửa đổi, vô hiệu hóa (`Skip`) hoặc xóa bất kỳ test nào trong **138/138 Unit Tests nền hiện hành** (bao gồm **100% 9 `[Fact]` hiện có** trong `WiringSim.Tests/PlcBranchAndLayoutTests.cs`), và **KHÔNG** nới ngưỡng Zero-GC của `S30` (`TotalAlloc = 0 B`).

---

## 3. Bảng hành vi chi tiết & Trường hợp biên (Behavior & Edge Cases)

| Mã | Ngữ cảnh / Điều kiện vào | Hành vi mong đợi (Expected Behavior) | Trường hợp biên & Ngoại lệ (Edge Cases) |
|---|---|---|---|
| `BH-01` | Kiểm tra parity tĩnh đường kéo thả đóng nhánh `»` trên mã nguồn thật WPF (`PlcLadderEditorControl.GraphCanvas.cs`) & Avalonia (`PlcLadderView.axaml.cs`) (`S47`) | Đọc mã nguồn thật qua đường dẫn động `FindSolutionRoot()` (cross-platform, cấm hardcode ổ đĩa). Xác nhận cả 2 nền tảng đều khai báo bộ đệm `_dragCloseTargets` (`List<CloseTarget>`) + `_dragPreviewPoints4` (`SimPoint[4]`), có đầy đủ cụm phương thức `AttachDragCloseBehavior`, `BeginActiveDragCloseSession`, `UpdateDragClosePreview`, `TryFindDragCloseCandidate`, `CancelDragCloseSession`, và gọi đủ 4 API công khai `LadderBranchCloseService` (`CollectTargets`, `Validate`, `BuildPreviewPoints`, `ApplyClose`). | Chịu được sự khác biệt có chủ đích giữa chuột Desktop và cảm ứng Mobile (`DragCloseHitRadiusPx`: `12.0` trên WPF vs `18.0` trên Avalonia; sự kiện `MouseLeftButtonDown`/`MouseMove` vs `PointerPressed`/`PointerMoved`; kiểu phiên `DragCloseSession` vs `MobileDragCloseSession`). |
| `BH-02` | Kiểm tra kỷ luật Zero-Rebuild Visual Tree trong đường nóng di chuyển con trỏ `UpdateDragClosePreview` trên cả WPF & Avalonia (`S47`) | Trích xuất thân phương thức `UpdateDragClosePreview(...)` từ cả 2 tệp UI và xác nhận: (1) có gọi `LadderBranchCloseService.BuildPreviewPoints(..., _dragPreviewPoints4)`, (2) **KHÔNG** chứa bất kỳ lời gọi `RenderNetworks(` (WPF) hay `RebuildNetworksUi(` (Avalonia), và (3) **KHÔNG** gọi `LadderBranchCloseService.CollectTargets(` bên trong `UpdateDragClosePreview` (vì `CollectTargets` chỉ được phép gọi 1 lần khi mở phiên kéo tại `BeginActiveDragCloseSession`). | Nếu có phương thức phụ cùng tên prefix hoặc comment nhắc tới `RenderNetworks`/`RebuildNetworksUi`, bước trích xuất thân phương thức & kiểm tra lời gọi phải tránh trùng nhầm ngoài phạm vi `UpdateDragClosePreview`. |
| `BH-03` | Kiểm tra parity tĩnh render, chọn, biên tập và vòng đời `OpenBranchStub` giữa WPF & Avalonia (`S48`) | Xác nhận cả 2 nền tảng đều: (1) nhánh render riêng cho `LadderElementKind.OpenBranchStub` (`RenderStubOnCanvas` trên WPF ↔ `RenderStubNode` trên Avalonia) với glyph nút đóng nhánh `"»"` (`U+00BB`) trong `CreateCloseBranchArrowVisual`; (2) gọi đủ 4 API lõi nhánh rỗng từ `LadderGraphEditorService` (`OpenEmptyBranchAfterPin`, `OpenEmptyBranchFromSourceOf`, `InsertNodeBeforeStub`, `RemoveEmptyStub`); (3) có guard chuyên biệt khi chọn/mở editor cho `OpenBranchStub` (`UpdatePropertyBarForGraphNode` trên WPF ↔ `UpdateSelectionStatusBar` & `OpenGraphNodeEditor` trên Avalonia). | WPF mở menu ngữ cảnh `BuildStubContextMenu` còn Avalonia dùng overlay/banner chạm cảm ứng `OpenGraphNodeEditor` + `CloseBranchBanner` — cả hai đều bảo đảm không hiển thị ô nhập Operand/Pin sai ngữ cảnh cho `OpenBranchStub`. |
| `BH-04` | Đồng bộ hóa khóa localization `"Str.Plc.OpenBranch"` giữa `Strings.vi.json`, `Strings.en.json` và mã nguồn tiêu thụ (`S48`) | Cập nhật duy nhất khóa `"Str.Plc.OpenBranch"` (dòng `475`): `Strings.vi.json` = `"Mở nhánh »"`, `Strings.en.json` = `"Open Branch »"` (ký tự `\u00BB` UTF-8 hợp lệ, không chứa `"//"`). Bảo toàn nguyên vẹn định dạng JSON hợp lệ (parse thành công bằng `System.Text.Json.JsonDocument`), giữ nguyên số dòng (`1.007`) và đối xứng 1:1 với toàn bộ khóa còn lại (gồm 3 khóa bất biến `Str.Plc.CloseBranch`, `Str.Plc.ErrOpenBranchNoOutput`, `Str.Plc.ErrEmptyParallel` và toàn bộ nhóm `Str.Plc.Db*`). | Xác minh ký tự cuối chính xác là `U+00BB` (`»`), không bị lỗi encoding (`Ã‚Â»` / `?`) và không làm gãy bất kỳ test nền nào (`PlcBranchAndLayoutTests.cs:21` vẫn giữ `meta.BoxHeader == "Open Branch"`). |
| `BH-05` | Đo thực nghiệm Zero-GC đường nóng kéo thả đóng nhánh qua **1.000 khung hình** (`S49`) | Dựng đồ thị Ladder tiêu chuẩn có `OpenBranchStub` + nhiều nhánh/chân (`InputPin`, `AfterOutputPin`, `WireSplit`). (1) **Pha Drag-Start:** gọi `LadderBranchCloseService.CollectTargets(graph, layout, stub.Id, PlcPinNames.Out, targetBuffer)` với `targetBuffer = new List<CloseTarget>(32)`, kiểm chứng đủ cả 3 `CloseTargetKind` và gọi lặp lại lần 2 xác nhận `targetBuffer.Capacity` không tăng (tái sử dụng buffer). (2) **Warm-up:** chạy `100` vòng lặp hit-test tuyến tính trên `targetBuffer` + `BuildPreviewPoints(anchor, cursor, preview4)`. (3) **Pha đo 1.000 frame:** đo `GC.GetAllocatedBytesForCurrentThread()` quanh `1.000` vòng lặp hit-test tuyến tính trên `targetBuffer` (không LINQ, không boxing) + `LadderBranchCloseService.BuildPreviewPoints(anchor, endPt, preview4)` → bắt buộc **`TotalAlloc == 0 B`** và tọa độ gấp khúc `preview4[0..3]` chính xác. | Chạy trên cùng một luồng (`GetAllocatedBytesForCurrentThread`) nên miễn nhiễm nhiễu GC từ các test song song của xUnit. Không gọi `Assert.*` hay tạo chuỗi/interpolation bên trong đoạn giữa `before` và `after` để tránh cấp phát từ chính framework test. |
| `BH-06` | Bảo toàn tuyệt đối 138/138 test nền, 9 `[Fact]` cũ & Zero-GC `S30` | Toàn bộ 9 `[Fact]` hiện có trong `WiringSim.Tests/PlcBranchAndLayoutTests.cs` giữ nguyên không chỉnh sửa; toàn bộ 138 xUnit cases nền hiện hành đạt `100% Passed`, cộng 3 `[Fact]` mới (`S47..S49`) đạt **`141/141 Passed`** (`0 Failed`, `0 Skipped`); biên dịch toàn Solution `0 Error / 0 C# Warning`; hồi quy `S30 TotalAlloc = 0 B`. | Không có test nào đọc chuỗi cũ `"Mở nhánh //"` hay `"Open Branch //"` (đã xác nhận `0` kết quả trên toàn `WiringSim.Tests/` tại Cổng `G2.1`). |

---

## 4. Hợp đồng API & Danh sách tệp được phép sửa (API Contracts & File Allowlist)

### 4.1. Chữ ký API, Bộ kiểm thử nền & Khóa Localization bất biến được bảo toàn (Existing Contracts — No Breaking Changes)

Toàn bộ các thành phần sau **KHÔNG ĐƯỢC THAY ĐỔI** trong `FEAT-003`:

1. **Chữ ký công khai `LadderBranchCloseService` (`WiringSim.Core/Models/Plc/LadderBranchCloseService.cs`, `438` dòng, `namespace WiringSim.Models.Plc`):**
   ```csharp
   public enum CloseTargetKind
   {
       InputPin = 0,
       AfterOutputPin = 1,
       WireSplit = 2
   }

   public readonly record struct CloseTarget(
       CloseTargetKind Kind,
       string TargetNodeId,
       string TargetPin,
       string? ConnectionId,
       SimPoint AnchorPoint);

   public readonly record struct CloseValidateResult(
       bool IsValid,
       string? RejectReason = null);

   public static class LadderBranchCloseService
   {
       public static void CollectTargets(
           LadderNetworkGraph graph,
           LadderNetworkLayout layout,
           string tailNodeId,
           string tailPin,
           List<CloseTarget> reuseBuffer);

       public static CloseValidateResult Validate(
           LadderNetworkGraph graph,
           string tailNodeId,
           string tailPin,
           in CloseTarget target);

       public static void BuildPreviewPoints(
           SimPoint anchor,
           SimPoint cursor,
           SimPoint[] reuseBuffer4);

       public static bool ApplyClose(
           LadderNetwork network,
           string tailNodeId,
           string tailPin,
           in CloseTarget target);
   }
   ```
2. **Enum & API đồ thị nhánh hiện có (`WiringSim.Core`):**
   - `LadderElementKind.OpenBranchStub = 213` (`WiringSim.Core/Models/Enums/ElectricalEnums.cs`).
   - `PlcInstructionCatalog.Get(LadderElementKind.OpenBranchStub)` (`Symbol: "»"`, `BoxHeader: "Open Branch"`, `DescKey: "Str.Plc.OpenBranch"` — `PlcInstructionCatalog.cs:257-264`).
   - `LadderGraphEditorService`: `OpenEmptyBranchAfterPin` (`:131`), `OpenEmptyBranchFromSourceOf` (`:174`), `InsertNodeBeforeStub` (`:234`), `RemoveEmptyStub` (`:278`), `OpenParallelBranchAfterPin` (`:349`), `OpenParallelBranchFromSourceOf` (`:714`), `CloseOpenBranchAfterOutputPin` (`:756`), `CloseEmptyBranch` (`:873`), `CloseOpenBranchOntoConnection` (`:959`).
   - Bất biến lõi `FEAT-001`: `PlcScanScheduler.AdvanceForScan(long)` giữ đúng 1 định nghĩa (`PlcScanScheduler.cs:41`) và 1 điểm gọi (`PlcCompilerAndRuntime.cs:1400`).
3. **Toàn bộ 9 `[Fact]` nền hiện có trong `WiringSim.Tests/PlcBranchAndLayoutTests.cs` (`476` dòng — bảo toàn nguyên văn 100%):**
   1. `OpenBranchStub_MetadataPinsAndCompiler_BehavePerWave1Spec` (`:11`)
   2. `OpenEmptyBranch_AndInsertRowBelow_ShiftsLowerBranchesAndSetsCoordinates` (`:63`)
   3. `InsertNodeBeforeStub_AndRemoveEmptyStub_MaintainTailStubAndStructureVersion` (`:103`)
   4. `CloseEmptyBranch_OntoInputPin_AndAfterOutputPin_SucceedsAndCompilesCleanly` (`:147`)
   5. `CloseOpenBranchOntoConnection_WireSplit_InsertsJunctionAndRejectsRailWire` (`:193`)
   6. `CloseBranch_RejectsCycleAndRailToJunction_SafelyWithoutMutatingGraph` (`:228`)
   7. `LayoutEngine_KeepsHorizontalPrimaryLineForCoil_AndMeasuresStubZeroSize` (`:274`)
   8. `LayoutEngine_ParallelBranchOnCtuCu_WithResetBranchOnR_HasZeroWireCrossings` (`:312`)
   9. `LadderBranchCloseService_CollectValidatePreviewAndApply_WorksEndToEnd` (`:384`)
4. **4 cặp khóa Localization nhóm Branch (`Strings.vi.json` & `Strings.en.json`, `1.007` dòng mỗi tệp):**

   | Khóa Localization | Dòng | Trạng thái trong `FEAT-003` | `Strings.vi.json` | `Strings.en.json` |
   |---|---:|---|---|---|
   | `Str.Plc.OpenBranch` | `475` | **Cập nhật (Lựa chọn 2a)** | `"Mở nhánh //"` → **`"Mở nhánh »"`** | `"Open Branch //"` → **`"Open Branch »"`** |
   | `Str.Plc.CloseBranch` | `476` | **Bất biến (Bảo toàn)** | `"Đóng nhánh"` | `"Close Branch"` |
   | `Str.Plc.ErrOpenBranchNoOutput` | `506` | **Bất biến (Bảo toàn)** | `"Network {0}: Nhánh hở — thiếu cuộn hút đầu ra hoặc khối hàm thực thi ở cuối nhánh!"` | `"Network {0}: Open branch — missing output coil or execution block at branch end!"` |
   | `Str.Plc.ErrEmptyParallel` | `507` | **Bất biến (Bảo toàn)** | `"Network {0}: Nhánh rẽ song song đang bị để trống!"` | `"Network {0}: Parallel branch contains an empty rung!"` |

---

### 4.2. Quy cách kỹ thuật cho 3 `[Fact]` mới (`S47`, `S48`, `S49`) & Helper đường dẫn động

> **⚠️ NHẮC NHỞ BẮT BUỘC CHO AGENT CODE TẠI CỔNG G4:**
> 1. **TUYỆT ĐỐI CẤM hardcode đường dẫn ổ đĩa** (như `"D:\\APPS\\WiringSim"`, `"D:/..."` hay đường dẫn tuyệt đối phụ thuộc máy cá nhân) trong `S47` và `S48`.
> 2. Phải sử dụng **dynamic path resolution (cross-platform)** đi ngược từ `AppContext.BaseDirectory` (có fallback sang `System.Reflection.Assembly.GetExecutingAssembly().Location`) cho tới khi tìm thấy tệp neo `WiringSim.sln` — đồng nhất 100% với mẫu đã chuẩn hóa tại `CrossPlatformSyncTests.cs:442-452` và `PlcDataBlockEditorTests.cs:24-34`:
>
> ```csharp
> private static string FindSolutionRoot()
> {
>     string? startDir = AppContext.BaseDirectory;
>     if (string.IsNullOrWhiteSpace(startDir))
>         startDir = Path.GetDirectoryName(typeof(PlcBranchAndLayoutTests).Assembly.Location);
>
>     var dir = startDir is not null ? new DirectoryInfo(startDir) : null;
>     while (dir is not null)
>     {
>         if (File.Exists(Path.Combine(dir.FullName, "WiringSim.sln")))
>             return dir.FullName;
>         dir = dir.Parent;
>     }
>
>     throw new DirectoryNotFoundException("Could not locate WiringSim.sln from test assembly directory.");
> }
> ```
>
> 3. Dùng `Path.Combine(root, ...)` với từng đoạn thư mục riêng biệt (không dùng chuỗi có dấu `\` cứng) để chạy xanh trên cả Windows lẫn Linux CI.

Quy cách chi tiết 3 `[Fact]` bổ sung vào cuối lớp `PlcBranchAndLayoutTests` trong `WiringSim.Tests/PlcBranchAndLayoutTests.cs`:

1. **`S47` — `S47_UiParity_WpfAndAvalonia_DragCloseFlowAndZeroRebuildHotPath()`:**
   - Đọc nội dung 2 tệp nguồn qua `FindSolutionRoot()`:
     - `Path.Combine(root, "WiringSim", "UI", "Controls", "PlcLadderEditorControl.GraphCanvas.cs")`
     - `Path.Combine(root, "WiringSim.Avalonia", "Views", "PlcLadderView.axaml.cs")`
   - Xác nhận **trên cả 2 tệp** đều tồn tại:
     - Buffer tái sử dụng đường nóng: `List<CloseTarget> _dragCloseTargets` và `SimPoint[] _dragPreviewPoints4`.
     - Đủ 5 phương thức vòng đời phiên kéo thả: `AttachDragCloseBehavior`, `BeginActiveDragCloseSession`, `UpdateDragClosePreview`, `TryFindDragCloseCandidate`, `CancelDragCloseSession`.
     - Đủ 4 lời gọi API lõi `LadderBranchCloseService`: `LadderBranchCloseService.CollectTargets(`, `LadderBranchCloseService.Validate(`, `LadderBranchCloseService.BuildPreviewPoints(`, `LadderBranchCloseService.ApplyClose(`.
   - Trích xuất thân phương thức `UpdateDragClosePreview` (từ chữ ký `private void UpdateDragClosePreview(` tới trước `private bool TryFindDragCloseCandidate(` hoặc đếm cân bằng ngoặc `{ ... }`) trên **cả 2 tệp** và xác nhận:
     - Có gọi `LadderBranchCloseService.BuildPreviewPoints(`.
     - **KHÔNG** gọi `LadderBranchCloseService.CollectTargets(`.
     - WPF **KHÔNG** gọi `RenderNetworks(`; Avalonia **KHÔNG** gọi `RebuildNetworksUi(`.
   - Trích xuất thân `BeginActiveDragCloseSession` trên **cả 2 tệp** và xác nhận có gọi `LadderBranchCloseService.CollectTargets(`.

2. **`S48` — `S48_UiParity_WpfAndAvalonia_StubRenderingLifecycleAndOpenBranchLocalization()`:**
   - Đọc 2 tệp UI trên cùng 2 tệp localization qua `FindSolutionRoot()`:
     - `Path.Combine(root, "WiringSim.Core", "Resources", "Strings.vi.json")`
     - `Path.Combine(root, "WiringSim.Core", "Resources", "Strings.en.json")`
   - Xác nhận **parity Stub UI**:
     - WPF có `RenderStubOnCanvas(`, `CreateCloseBranchArrowVisual(`, `BuildStubContextMenu(`, `UpdatePropertyBarForGraphNode(` và xử lý `LadderElementKind.OpenBranchStub` trong `UpdatePropertyBarForGraphNode`.
     - Avalonia có `RenderStubNode(`, `CreateCloseBranchArrowVisual(`, `UpdateSelectionStatusBar(`, `OpenGraphNodeEditor(` và guard `node.Kind == LadderElementKind.OpenBranchStub` trong `OpenGraphNodeEditor`.
     - Cả 2 tệp đều chứa glyph `"»"` (`\u00BB`) trong nút mũi tên đóng nhánh và đều gọi đủ 4 API lõi nhánh rỗng: `OpenEmptyBranchAfterPin(`, `OpenEmptyBranchFromSourceOf(`, `InsertNodeBeforeStub(`, `RemoveEmptyStub(`.
   - Xác nhận **Localization `Str.Plc.OpenBranch` & 3 khóa Branch bất biến** bằng `System.Text.Json.JsonDocument.Parse`:
     - `Strings.vi.json["Str.Plc.OpenBranch"] == "Mở nhánh »"` (chứa `\u00BB`, không chứa `"//"`).
     - `Strings.en.json["Str.Plc.OpenBranch"] == "Open Branch »"` (chứa `\u00BB`, không chứa `"//"`).
     - Các khóa `Str.Plc.CloseBranch`, `Str.Plc.ErrOpenBranchNoOutput`, `Str.Plc.ErrEmptyParallel` đều tồn tại khác rỗng ở cả `vi` và `en`.
     - `PlcInstructionCatalog.Get(LadderElementKind.OpenBranchStub)` có `Symbol == "»"` và `DescKey == "Str.Plc.OpenBranch"`.

3. **`S49` — `S49_DragCloseHotPath_ZeroGcAllocationAcross1000FramesAndBufferReuse()`:**
   - Khởi tạo đồ thị Ladder gồm `c1 (%I0.0)` → `c2 (%I0.1)` → `q (%Q0.0)`, mở nhánh rỗng `stub` từ nguồn `c1` và chèn `cPar (%I0.2)` trước `stub`; tính `layout = LadderGraphLayoutEngine.ComputeLayout(graph, 900.0)`.
   - Khởi tạo trước bộ đệm tái sử dụng: `var targetBuffer = new List<CloseTarget>(32);` và `var preview4 = new SimPoint[4];`.
   - **Bước 1 (Pha Drag-Start — `CollectTargets` tái sử dụng buffer):**
     - Gọi `LadderBranchCloseService.CollectTargets(graph, layout, stub.Id, PlcPinNames.Out, targetBuffer);`
     - Xác nhận `targetBuffer.Count >= 3` và chứa đủ 3 loại `CloseTargetKind.InputPin`, `CloseTargetKind.AfterOutputPin`, `CloseTargetKind.WireSplit`.
     - Lưu `int capAfterFirst = targetBuffer.Capacity;`, gọi `CollectTargets` lần thứ 2 vào chính `targetBuffer`, xác nhận `targetBuffer.Capacity == capAfterFirst` và `targetBuffer.Count` không đổi (không tái cấp phát mảng backing của `List<CloseTarget>`).
   - **Bước 2 (Warm-up `100` frames):**
     - Chạy `100` vòng lặp gồm hit-test tuyến tính `for (int i = 0; i < targetBuffer.Count; i++)` trên `List<CloseTarget>` (không LINQ, tìm điểm gần nhất trong `hitRadiusSq = 144.0`) + `LadderBranchCloseService.BuildPreviewPoints(anchor, endPt, preview4)` để hoàn tất JIT.
   - **Bước 3 (Đo Zero-GC thực nghiệm qua `1.000` frames đường nóng):**
     - Đo `long allocBefore = GC.GetAllocatedBytesForCurrentThread();`
     - Lặp `const int frames = 1000;`:
       - Dịch chuyển `cursor = new SimPoint(100.0 + (f % 250), 80.0 + ((f * 3) % 160))`;
       - Chạy vòng lặp `for (int i = 0; i < targetBuffer.Count; i++)` tìm mục tiêu gần nhất trong `targetBuffer` (kiểu `CloseTarget` struct — không boxing, không LINQ);
       - Chọn `SimPoint endPt = matched ? bestAnchor : cursor;`
       - Gọi `LadderBranchCloseService.BuildPreviewPoints(anchor, endPt, preview4);`
       - Tích lũy `checksum += preview4[1].X + preview4[2].Y;` (tránh JIT loại bỏ mã chết).
     - Đo `long totalAlloc = GC.GetAllocatedBytesForCurrentThread() - allocBefore;`
     - Xác nhận **`Assert.Equal(0L, totalAlloc);`**, `Assert.True(double.IsFinite(checksum));`, và `preview4[0] == anchor`, `preview4[1].Y == anchor.Y`, `preview4[1].X == preview4[2].X`, `preview4[2].Y == preview4[3].Y`.

---

### 4.3. Danh sách tệp được phép sửa / tạo mới (`File Allowlist` — Dự kiến khóa tại Cổng G4)

> **Kiểm tra quy tắc Single-Active-FEAT (`00_PROJECT_INVARIANTS.md §5.3`):**
> Danh sách dưới đây có **2 tệp Resources `.json`** (`Strings.vi.json`, `Strings.en.json`) giao với Allowlist của `FEAT-002`. Quy tắc **Single-Active-FEAT đã thỏa 100%** vì `FEAT-002` đã đóng hoàn toàn ở trạng thái `v1.2 IMPLEMENTED` (Chủ dự án ký `2026-12-12` @ commit `a509974`) và đã nâng mốc nền tại `00_PROJECT_INVARIANTS.md v1.3` (`138/138`).
>
> **Xác nhận khóa cứng `0` tệp `.cs` sản phẩm:** `0` tệp `.cs` trong `WiringSim.Core`, `0` tệp trong `WiringSim` (WPF), `0` tệp trong `WiringSim.Avalonia`, `0` tệp trong `WiringSim.Android`.

#### A. Tệp triển khai chính thức (`3` tệp — chỉ được sửa sau khi Chủ dự án ký `G4 APPROVED`)

| STT | Tầng | Thao tác | Đường dẫn tương đối từ gốc dự án | Số dòng hiện tại (G2) | Mục đích thay đổi |
|---:|---|---|---|---:|---|
| 1 | Tests | `MODIFY` | `WiringSim.Tests/PlcBranchAndLayoutTests.cs` | `476` | Bổ sung `FindSolutionRoot()` cross-platform và đúng **3 `[Fact]` mới (`S47`, `S48`, `S49`)** vào cuối lớp; bảo toàn nguyên văn 100% **9 `[Fact]` hiện có** |
| 2 | Core (Resources) | `MODIFY` | `WiringSim.Core/Resources/Strings.vi.json` | `1.007` | Cập nhật đúng 1 dòng (`:475`): `"Str.Plc.OpenBranch": "Mở nhánh »"` (`U+00BB`) |
| 3 | Core (Resources) | `MODIFY` | `WiringSim.Core/Resources/Strings.en.json` | `1.007` | Cập nhật đúng 1 dòng (`:475`): `"Str.Plc.OpenBranch": "Open Branch »"` (`U+00BB`) |

#### B. Tệp đặc tả & quản trị SDD (`2` tệp — phục vụ vòng đời duyệt G4 & ratchet mốc nền sau triển khai)

| STT | Tầng | Thao tác | Đường dẫn tương đối từ gốc dự án | Mục đích thay đổi |
|---:|---|---|---|---|
| 4 | Specs | `CREATE` → `MODIFY` | `specs/FEAT-003-PLC-Branch-Parity-Hardening.md` | Khởi tạo `v1.0 IN_REVIEW`, cập nhật ký chốt G4 (`APPROVED`) và nghiệm thu (`IMPLEMENTED`) |
| 5 | Specs | `MODIFY` *(khi ratchet)* | `specs/00_PROJECT_INVARIANTS.md` | Nâng mốc nền §5 từ `138/138` → `141/141` (`v1.3 → v1.4`) ngay trong/sau commit triển khai `FEAT-003` |

---

## 5. Ma trận kiểm thử bắt buộc (`S47`..`S49` — `3 [Fact]` mới)

> **Ràng buộc hồi quy & Dự phóng mốc nền (`Baseline Ratchet Projection`):**
> - Toàn bộ **138/138 Unit Tests nền hiện hành** (`87` nền cũ — gồm `9 [Fact]` trong `PlcBranchAndLayoutTests.cs` — + `35` từ `FEAT-001 S01..S30` + `16` từ `FEAT-002 S31..S46`) bắt buộc giữ **100% Passed** (`0 Failed`, `0 Skipped`).
> - Biên dịch toàn Solution (`WiringSim.sln`: `WiringSim.Core`, `WiringSim`, `WiringSim.Avalonia`, `WiringSim.Android`, `WiringSim.Tests`) đạt **`0 Error, 0 C# Warning`**.
> - Hồi quy hiệu năng: **`S30 TotalAlloc = 0 B`** (`PlcS71200FidelityP0Tests.cs`) và **`S49 TotalAlloc = 0 B`** (`PlcBranchAndLayoutTests.cs`).
> - **Dự phóng mốc nền sau merge:** **`138 + 3 = 141/141` xUnit cases Passed** *(đếm theo tổng số xUnit case thực tế của `dotnet test` theo `00_PROJECT_INVARIANTS.md §5`)*.

| Mã Test | Nhóm | Kịch bản đầu vào (Given / When) | Kết quả kỳ vọng (Then) |
|---|---|---|---|
| `S47` | Parity tĩnh UI WPF ↔ Avalonia (Drag-Close & Zero-Rebuild) | Đọc `PlcLadderEditorControl.GraphCanvas.cs` và `PlcLadderView.axaml.cs` qua `FindSolutionRoot()` (dynamic path). Kiểm tra khai báo bộ đệm tái sử dụng, 5 hàm phiên kéo thả, 4 API `LadderBranchCloseService`, và trích xuất thân `UpdateDragClosePreview` + `BeginActiveDragCloseSession`. | Cả 2 nền tảng có đủ `_dragCloseTargets`, `_dragPreviewPoints4`, `AttachDragCloseBehavior`, `BeginActiveDragCloseSession`, `UpdateDragClosePreview`, `TryFindDragCloseCandidate`, `CancelDragCloseSession`, gọi đủ 4 API `LadderBranchCloseService`; `BeginActiveDragCloseSession` gọi `CollectTargets`; `UpdateDragClosePreview` gọi `BuildPreviewPoints`, **KHÔNG** gọi `CollectTargets`, và **KHÔNG** gọi `RenderNetworks(` / `RebuildNetworksUi(`. |
| `S48` | Parity tĩnh UI Stub Lifecycle & Localization `»` | Đọc `PlcLadderEditorControl.GraphCanvas.cs`, `PlcLadderView.axaml.cs`, `Strings.vi.json`, `Strings.en.json` qua `FindSolutionRoot()`, và kiểm tra `PlcInstructionCatalog.Get(OpenBranchStub)`. | WPF có `RenderStubOnCanvas`, `BuildStubContextMenu`, `UpdatePropertyBarForGraphNode` xử lý `OpenBranchStub`; Avalonia có `RenderStubNode`, `UpdateSelectionStatusBar`, `OpenGraphNodeEditor` guard `OpenBranchStub`; cả 2 gọi đủ 4 API nhánh rỗng (`OpenEmptyBranchAfterPin`, `OpenEmptyBranchFromSourceOf`, `InsertNodeBeforeStub`, `RemoveEmptyStub`) và hiển thị glyph `"»"`; `Strings.vi.json["Str.Plc.OpenBranch"] == "Mở nhánh »"`, `Strings.en.json["Str.Plc.OpenBranch"] == "Open Branch »"`, không chứa `"//"`, bảo toàn 3 khóa Branch còn lại. |
| `S49` | Thực nghiệm Zero-GC đường nóng kéo thả (`1.000` frames) | Dựng đồ thị Ladder có `OpenBranchStub` + `InputPin`/`AfterOutputPin`/`WireSplit`. Gọi `CollectTargets` 2 lần vào `List<CloseTarget>(32)`, warm-up `100` frame, sau đó đo `GC.GetAllocatedBytesForCurrentThread()` qua **`1.000` frame liên tiếp** của hit-test tuyến tính trên `List<CloseTarget>` + `LadderBranchCloseService.BuildPreviewPoints(anchor, endPt, preview4)`. | `CollectTargets` thu đủ 3 `CloseTargetKind` và giữ nguyên `Capacity` khi gọi lặp lại (tái sử dụng buffer); đường nóng `1.000` frame đạt **`TotalAlloc == 0 B` (`0,000 B/frame`)**; mảng `preview4[0..3]` sinh đường gấp khúc vuông góc chính xác. |

---

## 6. Danh sách điểm cần xác nhận trước khi code (`[VERIFY-11]`..`[VERIFY-13]`)

> **Bắt buộc:** Mọi mục `[VERIFY]` dưới đây phải được Chủ dự án ký chốt chính thức tại **§10.1** trước khi chuyển trạng thái đặc tả sang `APPROVED` (Cổng `G4`). Đánh số tiếp nối `[VERIFY-01..10]` của `FEAT-002`.

- **`[VERIFY-11]` Phạm vi triển khai `FEAT-003` — Hardening & Parity SDD (không sửa `.cs` sản phẩm) hay mở rộng refactor UI/Core?**
  - *Bối cảnh / Hiện trạng mã nguồn:* Cụm `PLC_Branch` (Đợt 1–2 @ `c9413bb`) đã hoàn thiện đầy đủ về mặt tính năng trên Core, WPF (`PlcLadderEditorControl.GraphCanvas.cs`) và Avalonia (`PlcLadderView.axaml.cs`), đạt 9/9 `[Fact]` lõi trong `PlcBranchAndLayoutTests.cs`, nhưng chưa được hợp thức hóa vào SDD và thiếu test khóa parity UI + đo Zero-GC thực nghiệm.
  - *Phương án A (Đề xuất — Đã thống nhất sơ bộ tại G1):* **Hardening & Parity SDD (`0` tệp `.cs` sản phẩm):** Không sửa bất kỳ tệp `.cs` nào trong `WiringSim.Core`, `WiringSim`, `WiringSim.Avalonia`, `WiringSim.Android`; bổ sung đúng **3 `[Fact]` mới (`S47..S49`)** vào `WiringSim.Tests/PlcBranchAndLayoutTests.cs` nâng mốc nền `138 → 141/141`.
  - *Phương án B:* Mở rộng refactor `LadderBranchCloseService.Validate`/`CollectTargets` hoặc tái cấu trúc UI WPF/Avalonia để gộp thêm logic nhánh mới.
  - *Quyết định đã chốt:* **`[x] Phương án A (Đã chốt — Đặng Đình Nam — 2026-12-15)`**

- **`[VERIFY-12]` Ranh giới đo Zero-GC thực nghiệm của `S49` đối với `CollectTargets` (Cold-Path) vs `BuildPreviewPoints` + Hit-Test (Hot-Path `1.000` frames):**
  - *Bối cảnh / Hiện trạng mã nguồn (Phát hiện thực địa Cổng `G2.3`):* Đọc trực tiếp `WiringSim.Core/Models/Plc/LadderBranchCloseService.cs` cho thấy:
    - `BuildPreviewPoints(anchor, cursor, reuseBuffer4)` (`:323-334`) và vòng lặp duyệt `List<CloseTarget>` (`readonly record struct`) là **Zero-GC tuyệt đối (`0 B/frame`)** và chạy mỗi khung hình trong `UpdateDragClosePreview` (WPF `:1287`, Avalonia `:1885`).
    - `CollectTargets(..., reuseBuffer)` (`:43-135`) tái sử dụng `List<CloseTarget>` (không tăng `Capacity`), **nhưng** gọi `Validate(...)` (`:81, :103, :132`) vốn tạo `HashSet`/`Stack` (`:416-417`) và `graph.Clone()` (`:214, :282`) nên trên cả WPF (`:1187`) và Avalonia (`:1785`) chỉ được gọi **đúng 1 lần khi bắt đầu phiên kéo (`BeginActiveDragCloseSession` — cold path)**, **KHÔNG** gọi trong `UpdateDragClosePreview`.
  - *Phương án A (Đề xuất — Nhất quán với Phương án A `0` sửa `.cs` sản phẩm):* `S49` bám sát vòng đời thực tế của WPF/Avalonia: (1) kiểm chứng `CollectTargets` tái sử dụng `List<CloseTarget>` không tăng `Capacity` ở pha Drag-Start; (2) đo **`GC.GetAllocatedBytesForCurrentThread() == 0 B`** trên **1.000 frame liên tiếp** của đường nóng kéo thả (hit-test tuyến tính trên `List<CloseTarget>` + `BuildPreviewPoints(anchor, endPt, preview4)`); (3) ghi nhận bản chất cold-path của `CollectTargets`/`Validate` vào **`DEV-10`** (§9).
  - *Phương án B:* Sửa `LadderBranchCloseService.cs` để biến cả `CollectTargets`/`Validate` thành 0 B/call (vi phạm ràng buộc `0` sửa `.cs` sản phẩm của `[VERIFY-11]` Phương án A).
  - *Quyết định đã chốt:* **`[x] Phương án A (Đã chốt — Đặng Đình Nam — 2026-12-15)`**

- **`[VERIFY-13]` Chuẩn hóa chuỗi Localization `"Str.Plc.OpenBranch"` theo glyph `»` (`U+00BB`):**
  - *Bối cảnh / Hiện trạng mã nguồn (Xác minh G2.1):* `Strings.vi.json:475` hiện là `"Mở nhánh //"` và `Strings.en.json:475` hiện là `"Open Branch //"`, trong khi `PlcInstructionCatalog.cs:262` và nút đóng nhánh trên Canvas WPF (`:1014`) / Avalonia (`:1623`) đều dùng glyph `"»"` (`U+00BB`). Quét toàn Solution xác nhận **0 tệp fixture `.json` và 0 test nền** bị ảnh hưởng khi đổi 2 dòng này.
  - *Phương án 2a (Đề xuất — Đã thống nhất sơ bộ tại G1):* Cập nhật `"Str.Plc.OpenBranch"` trong `Strings.vi.json:475` thành **`"Mở nhánh »"`** và `Strings.en.json:475` thành **`"Open Branch »"`** (`U+00BB`), giữ nguyên 3 khóa Branch bất biến còn lại.
  - *Phương án 2b:* Giữ nguyên `"Mở nhánh //"` / `"Open Branch //"` để không chạm bất kỳ tệp `.json` nào.
  - *Quyết định đã chốt:* **`[x] Lựa chọn 2a (Đã chốt — Đặng Đình Nam — 2026-12-15)`**

---

## 7. Ma trận truy vết (`REQ → BH → S`)

| Mã Yêu cầu (`REQ`) | Các hành vi (`BH`) | Các kịch bản kiểm thử (`S`) |
|---|---|---|
| `REQ-01` (Parity tĩnh UI Drag-Close & Stub WPF ↔ Avalonia) | `BH-01`, `BH-02`, `BH-03`, `BH-06` | `S47`, `S48` |
| `REQ-02` (Thực nghiệm Zero-GC đường nóng kéo thả 1.000 frames) | `BH-05`, `BH-06` | `S49` |
| `REQ-03` (Đồng bộ glyph `»` `Str.Plc.OpenBranch` & Hợp thức hóa SDD `c9413bb`) | `BH-03`, `BH-04`, `BH-06` | `S48` *(cùng 9 `[Fact]` nền hiện có trong `PlcBranchAndLayoutTests.cs`)* |

---

## 8. Ngân sách hiệu năng, Cấp phát bộ nhớ & Checklist Kiểm toán Lớp 3b

### 8.1. Ngân sách hiệu năng & Cấp phát bộ nhớ (Đối chiếu [00_PROJECT_INVARIANTS.md §4](./00_PROJECT_INVARIANTS.md))

| Đường nóng / Tác vụ | Ngân sách cấp phát (Allocation Budget) | Ngân sách thời gian / FPS | Cách đo kiểm chứng |
|---|---|---|---|
| **Đường nóng kéo thả đóng nhánh (`UpdateDragClosePreview`: hit-test `List<CloseTarget>` + `BuildPreviewPoints`)** | **`0 B / frame`** (`0 B` tổng qua **`1.000` frames liên tiếp** sau warm-up); **không** dựng lại Visual Tree (`RenderNetworks` / `RebuildNetworksUi`) | **60–120 FPS** mượt mà khi di chuột/chạm kéo | Thực nghiệm `S49` dùng `GC.GetAllocatedBytesForCurrentThread() == 0L` qua `1.000` frames + Audit tĩnh `S47` khóa Zero-Rebuild trong `UpdateDragClosePreview` |
| **Mở phiên kéo (`BeginActiveDragCloseSession` → `CollectTargets`)** | Tái sử dụng `List<CloseTarget>` (`_dragCloseTargets`, cap `32`, không tăng `Capacity` sau lần cấp phát đầu); chạy **đúng 1 lần / phiên kéo** (cold path, xem `DEV-10`) | `< 2 ms` mỗi lần bắt đầu kéo | Kiểm chứng `Capacity` ổn định trong `S49` + Audit tĩnh `S47` xác nhận `CollectTargets` chỉ nằm trong `BeginActiveDragCloseSession` |
| **Vòng quét PLC (`ExecuteScanCycle`, `CollectLiveOverlay = false`)** | **`0 B / scan`** sau warm-up (bảo toàn 100% hồi quy `S30` của `FEAT-001`) | `< 0,5 ms / scan` | Hồi quy bắt buộc `S30 TotalAlloc = 0 B` trong `PlcS71200FidelityP0Tests.cs` |

### 8.2. Bảng Checklist Kiểm toán Lớp 3b (Phục vụ 2 lượt Audit độc lập WPF & Avalonia sau triển khai)

| Mã Audit | Hạng mục kiểm toán (Lớp 3b) | Tiêu chí đạt trên WPF (`PlcLadderEditorControl.GraphCanvas.cs`) | Tiêu chí đạt trên Avalonia (`PlcLadderView.axaml.cs`) | Nguồn kiểm chứng |
|---|---|---|---|---|
| `A3b-01` | **Phạm vi Allowlist & `0` sửa `.cs` sản phẩm** | `git diff` xác nhận `0` dòng thay đổi trong `WiringSim/` | `git diff` xác nhận `0` dòng thay đổi trong `WiringSim.Avalonia/` & `WiringSim.Android/` | `git status` / `git diff --stat` |
| `A3b-02` | **Tái sử dụng bộ đệm đường nóng kéo thả** | `_dragCloseTargets` (`List<CloseTarget>`, `:80`) & `_dragPreviewPoints4` (`SimPoint[4]`, `:81`) tái sử dụng xuyên suốt phiên kéo | `_dragCloseTargets` (`List<CloseTarget>`, `:98`) & `_dragPreviewPoints4` (`SimPoint[4]`, `:99`) tái sử dụng xuyên suốt phiên kéo | `S47` + đọc mã nguồn |
| `A3b-03` | **Cold-Path vs Hot-Path Separation** | `CollectTargets` chỉ gọi 1 lần trong `BeginActiveDragCloseSession` (`:1187`); `UpdateDragClosePreview` (`:1261-1328`) chỉ gọi `BuildPreviewPoints` (`:1287`) và `Validate` khi đổi mục tiêu hover (`:1271`), **0 lời gọi `RenderNetworks(`** | `CollectTargets` chỉ gọi 1 lần trong `BeginActiveDragCloseSession` (`:1785`); `UpdateDragClosePreview` (`:1859-1927`) chỉ gọi `BuildPreviewPoints` (`:1885`) và `Validate` khi đổi mục tiêu hover (`:1869`), **0 lời gọi `RebuildNetworksUi(`** | `S47` + đọc mã nguồn |
| `A3b-04` | **Parity vòng đời & hiển thị `OpenBranchStub`** | `RenderStubOnCanvas` (`:921`), glyph `"»"` (`:1014`), `BuildStubContextMenu` (`:1026`), `UpdatePropertyBarForGraphNode` guard `OpenBranchStub` (`:3238`), gọi đủ 4 API `LadderGraphEditorService` | `RenderStubNode` (`:1533`), glyph `"»"` (`:1623`), `UpdateSelectionStatusBar` (`:2737`), `OpenGraphNodeEditor` guard `OpenBranchStub` (`:2791`), gọi đủ 4 API `LadderGraphEditorService` | `S48` + đọc mã nguồn |
| `A3b-05` | **Đồng bộ Localization & UTF-8 không BOM** | `PlcLadderEditorControl.xaml.cs:3554` đọc `LocalizationManager.Get("Str.Plc.OpenBranch")` nhận đúng `"Mở nhánh »"` / `"Open Branch »"` (`U+00BB`) | `Strings.vi.json:475` & `Strings.en.json:475` parse JSON sạch, giữ nguyên 3 khóa Branch còn lại (`:476, :506, :507`) và 100% nhóm `Str.Plc.Db*` | `S48` + `S40` hồi quy |
| `A3b-06` | **Thực nghiệm Zero-GC & Tính di động CI** | `S49` đạt `TotalAlloc == 0 B` qua `1.000` frames; `S30` giữ `TotalAlloc == 0 B`; `FindSolutionRoot()` không hardcode `"D:\\"` | Toàn bộ `141/141` xUnit cases Passed (`0 Failed`, `0 Skipped`), `dotnet build WiringSim.sln` đạt `0 Error / 0 C# Warning` | `dotnet build` & `dotnet test` |

---

## 9. Sổ lệch chuẩn có kiểm soát (`DEV-01`..`DEV-11`)

Kế thừa đầy đủ `DEV-01`..`DEV-08` từ [FEAT-001-S71200-Fidelity-P0.md](./FEAT-001-S71200-Fidelity-P0.md) và `DEV-09` từ [FEAT-002-DataBlock-Editor-UI.md](./FEAT-002-DataBlock-Editor-UI.md), đồng thời bổ sung:

| Mã | Nội dung lệch chuẩn / Đặc thù kiểm chứng | Lý do kỹ thuật / Tương thích ngược | Phạm vi & Kế hoạch về sau |
|---|---|---|---|
| `DEV-01`..`DEV-09` | *(Kế thừa nguyên vẹn từ `FEAT-001 v1.3` và `FEAT-002 v1.2` — không thay đổi)* | Bảo toàn tương thích ngược lõi S7-1200 P0, DB Editor và 138 kiểm thử nền. | Tiếp tục duy trì theo `FEAT-001` & `FEAT-002`. |
| `DEV-10` | **`CollectTargets` & `Validate` thuộc Cold-Path / Transition-Frame (có cấp phát `HashSet`/`Stack`/`graph.Clone()`), trong khi chỉ `BuildPreviewPoints` + Hit-Test trên `List<CloseTarget>` là Zero-GC `0 B/frame` trong `S49`.** | Tại Cổng `G2.3`, kiểm chứng mã nguồn `LadderBranchCloseService.cs:81,103,132,214,282,416-417` xác nhận `CollectTargets` tái sử dụng `List<CloseTarget>` nhưng gọi `Validate` (dùng `graph.Clone()` & `TryTopologicalSort` để bảo đảm an toàn DAG tuyệt đối). Trên cả WPF (`:1187`) và Avalonia (`:1785`), `CollectTargets` chỉ chạy **1 lần khi mở phiên kéo (`BeginActiveDragCloseSession`)**, và trong `UpdateDragClosePreview` (`:1269-1275` / `:1867-1873`) `Validate` chỉ chạy ở khung hình chuyển mục tiêu (`!SameCloseTarget`), còn toàn bộ khung hình di chuyển tự do / giữ hover đều **0 B/frame**. Không sửa `LadderBranchCloseService.cs` trong `FEAT-003` theo G1 Phương án A. | Nếu tương lai xuất hiện mạch Ladder siêu lớn (> 200 node/network) gây độ trễ lúc bắt đầu kéo, có thể mở FEAT riêng để thêm scratch buffer DFS cho `Validate`/`CollectTargets` mà không phá chữ ký công khai. |
| `DEV-11` | **`S47` và `S48` là kiểm thử parity tĩnh trên mã nguồn `.cs`/`.json` (static source parity), không dựng cửa sổ WPF/Avalonia runtime trong `WiringSim.Tests`.** | `WiringSim.Tests` chạy trên `net8.0` trong môi trường CI headless (không phụ thuộc `PresentationFramework`/Windows STA hay Android emulator), nhất quán với mô hình đã chuẩn hóa ở `CrossPlatformSyncTests` và `FEAT-002` (`S40..S42`). Bổ sung bằng Checklist Kiểm toán Lớp 3b (§8.2) cho 2 lượt audit độc lập sau triển khai. | Phủ 100% kiểm tra hợp đồng API, Zero-Rebuild và đồng bộ Localization tự động trên mọi nền tảng CI. |

> **Ghi nhận rủi ro Test Fixture JSON (Cổng `G2.1`):** Quét toàn bộ `WiringSim.Tests/` xác nhận **`0` tệp `.json` fixture** và **`0` test nền** chứa chuỗi `"Mở nhánh //"` hay `"Open Branch //"`. Do đó việc cập nhật `Str.Plc.OpenBranch` theo Lựa chọn 2a có **rủi ro vi phạm `00_PROJECT_INVARIANTS.md §5` bằng `0`**.

---

## 10. Khối ký chốt chủ dự án, Kết quả Cổng G1..G4 & Changelog

### 10.1. Bảng ký chốt `[VERIFY-11]`..`[VERIFY-13]`

| Mã | Đề xuất đã thống nhất sơ bộ (G1 / G2.3) | Phương án chốt | Người chốt | Ngày chốt | Chữ ký / Xác nhận |
|---|---|---|---|---|---|
| `[VERIFY-11]` | Phương án A — Hardening & Parity SDD (`0` tệp `.cs` sản phẩm; +3 `[Fact]` `S47..S49` → `141/141`) | Phương án A (Đã chốt) | Đặng Đình Nam (Chủ dự án) | 2026-12-15 | Đã ký chốt (ủy quyền qua prompt Lớp 3a v4) |
| `[VERIFY-12]` | Phương án A — `S49` đo `0 B` qua `1.000` frames đường nóng (hit-test `List<CloseTarget>` + `BuildPreviewPoints`), kiểm chứng giữ nguyên `Capacity` cho `CollectTargets`, ghi nhận `DEV-10` | Phương án A (Đã chốt) | Đặng Đình Nam (Chủ dự án) | 2026-12-15 | Đã ký chốt (ủy quyền qua prompt Lớp 3a v4) |
| `[VERIFY-13]` | Lựa chọn 2a — Cập nhật `Str.Plc.OpenBranch` → `"Mở nhánh »"` / `"Open Branch »"` (`U+00BB`) | Lựa chọn 2a (Đã chốt) | Đặng Đình Nam (Chủ dự án) | 2026-12-15 | Đã ký chốt (ủy quyền qua prompt Lớp 3a v4) |

### 10.2. Kết quả kiểm chứng thực địa Cổng `G2` & `G3` (Chỉ đọc — Thực hiện `2026-12-14`)

| Bước | Hạng mục kiểm chứng | Kết quả thực địa (`file:line` chính xác) | Đánh giá |
|---|---|---|---|
| `G2.1` | Tìm chuỗi `"Mở nhánh //"` / `"Open Branch //"` & rủi ro Test Fixture JSON | Đúng **2 vị trí** toàn Solution: `WiringSim.Core/Resources/Strings.vi.json:475` (`"Mở nhánh //"`) và `Strings.en.json:475` (`"Open Branch //"`). Điểm tiêu thụ `Str.Plc.OpenBranch`: `PlcInstructionCatalog.cs:264` (`Symbol: "»"` tại `:262`) & `PlcLadderEditorControl.xaml.cs:3554`. **`0` tệp `.json` fixture** và **`0` test** trong `WiringSim.Tests/` chứa chuỗi cũ. 3 khóa Branch bất biến xác nhận tại `:476`, `:506`, `:507` (cả 2 tệp dài `1.007` dòng). | **ĐẠT (Rủi ro = 0)** |
| `G2.2` | Xác minh điểm neo Parity UI WPF ↔ Avalonia cho `S47` & `S48` | **WPF (`PlcLadderEditorControl.GraphCanvas.cs`, `3.917` dòng):** `_dragCloseTargets` (`:80`), `_dragPreviewPoints4` (`:81`), `RenderStubOnCanvas` (`:921`), `CreateCloseBranchArrowVisual` glyph `"»"` (`:1000, :1014`), `BuildStubContextMenu` (`:1026`), `AttachDragCloseBehavior` (`:1051`), `BeginActiveDragCloseSession` (`:1182`, `CollectTargets` `:1187`), `UpdateDragClosePreview` (`:1261`, `Validate` `:1271`, `BuildPreviewPoints` `:1287`, `0` lời gọi `RenderNetworks`), `TryFindDragCloseCandidate` (`:1330`), `CancelDragCloseSession` (`:1499`), `ApplyClose` (`:1154, :2354`), `UpdatePropertyBarForGraphNode` (`:3213`, guard stub `:3238`).<br>**Avalonia (`PlcLadderView.axaml.cs`, `3.338` dòng):** `_dragCloseTargets` (`:98`), `_dragPreviewPoints4` (`:99`), `RenderStubNode` (`:1533`), `CreateCloseBranchArrowVisual` glyph `"»"` (`:1610, :1623`), `AttachDragCloseBehavior` (`:1635`), `BeginActiveDragCloseSession` (`:1781`, `CollectTargets` `:1785`), `UpdateDragClosePreview` (`:1859`, `Validate` `:1869`, `BuildPreviewPoints` `:1885`, `0` lời gọi `RebuildNetworksUi`), `TryFindDragCloseCandidate` (`:1929`), `CancelDragCloseSession` (`:2098`), `ApplyClose` (`:905, :1750`), `UpdateSelectionStatusBar` (`:2715`, stub `:2737`), `OpenGraphNodeEditor` (`:2781`, guard stub `:2791`). | **ĐẠT (Khớp 100%)** |
| `G2.3` | Xác minh chữ ký Zero-GC đường nóng kéo thả cho `S49` | `WiringSim.Core/Models/Plc/LadderBranchCloseService.cs` (`438` dòng): trích nguyên văn `CloseTargetKind` (`:5-10`), `CloseTarget` (`:16-21`), `CloseValidateResult` (`:26-28`), `CollectTargets` (`:43-48`), `Validate` (`:140-144`), `BuildPreviewPoints` (`:323`), `ApplyClose` (`:339-343`). Phát hiện `CollectTargets` gọi `Validate` (`graph.Clone()`/`:214,:282`, `HashSet`/`Stack`/`:416-417`) nên chỉ chạy ở cold-path `BeginActiveDragCloseSession`; `BuildPreviewPoints` + hit-test trên `List<CloseTarget>` là `0 B/frame` → chuẩn hóa ranh giới `S49` + `[VERIFY-12]` + `DEV-10`. | **ĐẠT (Đã chặn lỗi thiết kế `S49`)** |
| `G2.4` | Xác minh cấu trúc `PlcBranchAndLayoutTests.cs` & Helper Solution Root | `WiringSim.Tests/PlcBranchAndLayoutTests.cs` (`476` dòng) có chính xác **9 `[Fact]`** (`:11, :63, :103, :147, :193, :228, :274, :312, :384`), `0 [Theory]`. Tìm thấy helper `FindSolutionRoot()` cross-platform (`AppContext.BaseDirectory` → `WiringSim.sln`) đang dùng tại `CrossPlatformSyncTests.cs:442-452` và `PlcDataBlockEditorTests.cs:24-34` (dạng `private static` theo lớp); đã đưa mẫu helper an toàn (có fallback `Assembly.Location`) vào §4.2 cho `PlcBranchAndLayoutTests.cs`. | **ĐẠT** |
| `G3` | Rà soát hồi quy 138/138 test nền, bất biến `AdvanceForScan` & Single-Active-FEAT | `0` trùng tên `S47..S49` trong `WiringSim.Tests/`; `AdvanceForScan` giữ nguyên 1 định nghĩa (`PlcScanScheduler.cs:41`) + 1 điểm gọi (`PlcCompilerAndRuntime.cs:1400`); `FEAT-002` đã đóng `v1.2 IMPLEMENTED` (`a509974`) nên Single-Active-FEAT thỏa 100%; mốc nền hiện hành `138/138` → dự phóng **`141/141`**. | **ĐẠT** |

### 10.3. Cổng kiểm duyệt bắt buộc trước khi lập trình (`G1`..`G4`)

- `[x] G1` — Chủ dự án Đặng Đình Nam đã ký chốt chính thức toàn bộ `[VERIFY-11]`..`[VERIFY-13]` tại bảng §10.1 (`2026-12-15`: Phương án A, Phương án A, Lựa chọn 2a).
- `[x] G2` — Đã hoàn tất kiểm chứng thực địa mã nguồn thật (`G2.1`..`G2.4`, chỉ đọc, `2026-12-14`), xác minh chính xác `file:line`, chữ ký API và độ an toàn Allowlist `3` tệp triển khai (`0` tệp `.cs` sản phẩm).
- `[x] G3` — Đã rà soát bộ kiểm thử hồi quy `138/138` (`0` xung đột fixture/tên test, bảo toàn 9 `[Fact]` nền trong `PlcBranchAndLayoutTests.cs`, giữ nguyên bất biến `AdvanceForScan` và quy tắc Single-Active-FEAT).
- `[x] G4` — `File Allowlist` chính thức đã khóa; Chủ dự án Đặng Đình Nam đã duyệt ngày `2026-12-15`, chuyển trạng thái đặc tả từ `IN_REVIEW` sang `APPROVED`.

### 10.4. Changelog (`FEAT-003-PLC-Branch-Parity-Hardening.md`)

- **`v1.0` (`2026-12-15` — `IMPLEMENTED`):** 2026-12-15: Triển khai hoàn tất trong Allowlist 5 tệp; 141/141 Passed (Debug); 0 Error/0 C# Warning (Debug+Release); S30=S49 TotalAlloc=0 B; Evidence: `D:\APPS\FEAT003_Evidence.md`.
- **`v1.0` (`2026-12-14`):** Khởi tạo đặc tả ở trạng thái `IN_REVIEW` đủ 10 mục theo `TEMPLATE_FEATURE_SPEC.md v1.1` và `00_PROJECT_INVARIANTS.md v1.3`; hoàn tất kiểm chứng thực địa chỉ đọc `G2.1`..`G2.4` và `G3`; khóa phạm vi Phương án A (`0` tệp `.cs` sản phẩm, +3 `[Fact]` `S47..S49` dự phóng `138 → 141/141`) và Lựa chọn 2a (`Str.Plc.OpenBranch` → glyph `»` `U+00BB`); làm rõ ranh giới Zero-GC `S49` (`[VERIFY-12]`, `DEV-10`) và bổ sung Checklist Kiểm toán Lớp 3b (§8.2).
