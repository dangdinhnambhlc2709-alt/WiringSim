# FEAT-002 — Trình Soạn Thảo Data Block (UI Data Block Editor — Parity WPF ↔ Avalonia)

- **Phiên bản đặc tả (Spec Version):** `v1.2` *(`v1.1` ký ngày `2026-12-10`; `v1.2` Batch B2 đã được Chủ dự án ký xác nhận ngày `2026-12-12` tại §10.1)*
- **Trạng thái (Status):** `IMPLEMENTED` *(hoàn tất Batch B1, B1-Fix & Batch B2 ngày `2026-12-10`; `138/138` xUnit cases Passed; `0 Error / 0 C# Warning`; `S30 TotalAlloc = 0 B`)*
- **Ưu tiên (Priority):** `P1`
- **Phạm vi nền tảng:** `WiringSim.Core`, `WiringSim (WPF)`, `WiringSim.Avalonia`, `WiringSim.Tests` *(xác nhận `0` tệp `WiringSim.Android`)*
- **Tham chiếu bắt buộc:** [00_PROJECT_INVARIANTS.md](./00_PROJECT_INVARIANTS.md) (`v1.3`, mốc nền `138/138`), [FEAT-001-S71200-Fidelity-P0.md](./FEAT-001-S71200-Fidelity-P0.md) (`v1.3 IMPLEMENTED` @ `5d9d17b`)
- **Ngày tạo / cập nhật:** `2026-12-06` / `2026-12-10`

---

## 1. Mục tiêu & Phạm vi (Scope)

Xây dựng **Trình soạn thảo Data Block (Data Block Editor)** hoàn chỉnh và đồng nhất tính năng (parity) giữa **Windows Desktop (WPF)** và **Mobile/Cross-Platform (Avalonia)** dựa trên lõi `PlcDataBlock` / `PlcDbField` đã triển khai ở `FEAT-001`, giúp người dùng tạo, cấu hình, theo dõi trực tiếp (Live Monitor) và tham chiếu Global DB chuẩn Siemens S7-1200 (TIA Portal) ngay trên giao diện lập trình PLC mà không vi phạm Zero-GC hay phá vỡ 122 kiểm thử nền hiện hành.

Các hạng mục **trong phạm vi (In Scope)**:

- **`REQ-01` — Dịch vụ lõi `PlcDataBlockEditorService` (`WiringSim.Core`, dùng chung 100% cho 2 UI):**
  - Cung cấp trọn bộ thao tác CRUD cho Global DB và `PlcDbField`, cấp số `%DB` hợp lệ (`1..MaxDbCount = 99`) và gợi ý tên Global DB duy nhất (`Data_block_1`, ...).
  - Kiểm tra hợp lệ tức thời: trùng số `%DBn`, trùng tên DB (với DB khác, `Tags`, System/Clock), trùng tên trường trong cùng DB, định danh hợp lệ, phân tích/kiểm tra `InitialValue` theo `PlcDataType`, và bố cục offset Non-optimized (`0..MaxDbBytes-1 = 255`, chống chồng lấn).
  - Tự động lan truyền tham chiếu khi đổi tên DB, đổi số `%DBn` hoặc đổi tên Field trên toàn bộ `Networks`, `AdditionalBlocks` (`MainBranch` + `Graph`), `WatchEntries`, `ForceEntries` và `Tags`; đảm bảo tăng `LadderNetworkGraph.StructureVersion` (khi đồ thị thay đổi) và `_localMutationVersion` (ràng buộc `S1`).
  - Quét tham chiếu chéo (`FindUsages`) phục vụ cảnh báo khi xóa DB/Field đang dùng hoặc khi chuyển `IsOptimized: false → true` còn toán hạng offset tuyệt đối.
  - Hợp nhất duy nhất nguồn Instance DB chỉ đọc (`DataBlocks` có `Kind == Instance` + `GetAllDataBlocks()` legacy, khử trùng theo `%DBn` — tinh chỉnh `R1`), công khai công thức bố cục offset Non-optimized theo `OperandResolver.ComputeNonOptimizedFieldOffset` (`PlcValueAndOperandResolver.cs:1182-1249`), và sinh danh sách gợi ý `"DbName".Field` theo kiểu chân (`EnumerateDbMemberSuggestions`).
- **`REQ-02` — Tab Data Blocks trên Windows WPF (`WiringSim`):**
  - Bổ sung tab thứ 6 `RbTabDataBlocks` trong thanh chế độ (`PlcLadderEditorControl.xaml:104-158`, cạnh `RbTabTags`) với bố cục master-detail (danh sách Global DB + Instance DB chỉ đọc bên trái; bảng `Fields` chỉnh inline theo pattern `CreateEditableCell` tại `PlcLadderEditorControl.Tables.cs:1167` bên phải), nút `+ DB` mở dialog mới `PlcDataBlockDialog` (giữ nguyên `PlcCallOptionsDialog` cho Instance DB).
  - Hiển thị cột `Monitor Value` cập nhật trực tiếp tại chỗ **10 Hz** (theo bộ chia `% 2 == 0` tại `MainWindow.xaml.cs:146-155`) không dựng lại Visual Tree, bỏ qua khi ô nhập đang giữ focus; tích hợp đầy đủ với Undo/Redo cục bộ (`MaxUndoSteps = 60`, `PlcLadderEditorControl.xaml.cs:24,486-534`) và debounce `CircuitHistoryManager` (`MainWindow.xaml.cs:333-366`), Theme Light/Dark (`{DynamicResource *Brush}`, `CreateBrush`, `ApplyWindowDwmDarkMode`).
- **`REQ-03` — Tab Data Blocks trên Cross-Platform / Mobile Avalonia (`WiringSim.Avalonia`):**
  - Bổ sung tab thứ 4 `BtnTabDataBlocks` và ngăn `TabDataBlocksPanel` trong `PlcLadderView.axaml` (cạnh `BtnTabTags`, nối vào `ShowTab` tại `PlcLadderView.axaml.cs:437-454`) cùng overlay cảm ứng tạo/sửa DB và tạo/sửa Field.
  - Mọi panel và overlay DB mới bắt buộc tuân thủ **`ApplySafeAreaInsets` đủ cả 4 cạnh (`Left`, `Top`, `Right`, `Bottom`)** (`PlcLadderView.axaml.cs:291-296`, `SafeAreaService.cs:10-30`).
  - Hiển thị `Monitor Value` cập nhật trực tiếp tại chỗ **20 Hz** (theo `AvaloniaSimulationTimer` 50 ms tại `MainView.axaml.cs:484-495` → `RefreshLiveState` tại `PlcLadderView.axaml.cs:327-356`) không dựng lại Visual Tree; nối đầy đủ vào Undo/Redo (`MaxUndoSteps = 50`, `PlcLadderView.axaml.cs:56,362-401`) và Theme (`MobileTiaPalette`, `GetPalette`, `ComponentRenderer.CreateSolid`, `OnThemeChanged`).
- **`REQ-04` (`R3`) — Bề mặt chẩn đoán `[E-DB-xxx]` & Điều hướng chạm/click toàn diện trên cả 2 nền tảng:**
  - Hiển thị tiền tố mã `[E-DB-xxx]` (và `[E-CPU-001]` / `[E-OP-001]` khi `PlcDiagnostic.Code` khác rỗng) trên thanh Diagnostics của cả WPF (`CompileCurrentProgram`, `PlcLadderEditorControl.Tables.cs:1311-1329`) và Avalonia (`RenderDiagnostics`, `PlcLadderView.axaml.cs:519-543`).
  - Bổ sung thao tác chạm/click nhảy đúng vị trí cho **MỌI dòng chẩn đoán** trên cả 2 nền tảng (parity đầy đủ giữa `RenderDiagnostics` Avalonia và `JumpToDiagnostic` WPF): lỗi nhóm `E-DB-*` (kể cả khi `NetworkNumber == 0` như `E-DB-003` tại `PlcCompilerAndRuntime.cs:283-298`) chuyển sang tab `Data Blocks` và chọn đúng DB liên quan; lỗi có `NetworkNumber > 0` nhảy tới đúng Network/Node trên tab Ladder.
- **`REQ-05` (`R4`) — Gợi ý toán hạng `"DbName".Field` tập trung tại Core & Đồng nhất `GetAllDataBlocks()`:**
  - Cung cấp `PlcDataBlockEditorService.EnumerateDbMemberSuggestions(PlcProgramModel program, string? pinType = null)` dùng chung cho cả **Autocomplete WPF** (`PlcLadderEditorControl.xaml.cs:3823,3945,3987`) lẫn **`BuildQuickTagAndConstChips()` Avalonia** (`PlcLadderView.axaml.cs:2888-2921`).
  - Đồng nhất `PlcProgramModel.GetAllDataBlocks()` (`PlcLadderModels.cs:1247`) đọc thêm `program.DataBlocks` (khử trùng theo `%DBn`) và bổ sung chế độ gợi ý tên Global DB không trùng `DataBlocks`/`Tags`/System-Clock.
- **`REQ-06` — Đa ngôn ngữ `vi` / `en` dùng chung 1 nguồn sự thật:**
  - Đăng ký toàn bộ khóa chuỗi `Str.Plc.TabDb` và `Str.Plc.Db*` đồng bộ 1:1 trong `WiringSim.Core/Resources/Strings.vi.json` (`956` dòng) và `WiringSim.Core/Resources/Strings.en.json` (`956` dòng).
  - WPF dùng `{DynamicResource Str.Plc.*}` / `LocalizationManager.Get(...)`; toàn bộ phần DB Editor mới trên Avalonia dùng trực tiếp `LocalizationManager.Get("Str.Plc.*")` (thống nhất từ vựng 100% giữa 2 nền tảng).

---

## 2. Những gì KHÔNG làm (Out of Scope)

- **KHÔNG** chỉnh sửa dự án `WiringSim.Android` (khảo sát xác nhận `0` tham chiếu PLC/DB trong `MainActivity.cs` — mọi UI chạy qua `WiringSim.Avalonia`).
- **KHÔNG** bổ sung tab Watch Table hay Force Table lên Avalonia trong `FEAT-002` (sẽ tách đặc tả riêng nếu cần).
- **KHÔNG** hỗ trợ kiểu dữ liệu phức hợp lồng nhau (`Struct`, `Array[...]`, `UDT`, `FB Multi-Instance`) bên trong `PlcDbField` ở P1; chỉ hỗ trợ các kiểu nguyên thủy & chuẩn hiện có của `PlcAddressHelper.SupportedDataTypes` (`PlcLadderModels.cs:92-95`).
- **KHÔNG** chỉnh sửa cơ chế biên dịch/thực thi lõi Timer, Counter, PII/PIQ, `:P`, `EN`/`ENO`, hay bổ sung `OB121`/`OB122`.
- **KHÔNG** triển khai nhập/xuất tệp nguồn `.db` / SimaticML Data Block XML.
- **KHÔNG** viết lại hàng loạt chuỗi inline ternary `isVi ? ... : ...` hiện hữu của `PlcLadderView.axaml.cs:3253-3269` nằm ngoài phạm vi DB Editor (ghi nhận tại `DEV-09`).
- **KHÔNG** sửa đổi, vô hiệu hóa (`Skip`) hay xóa bất kỳ test nào trong **122 Unit Tests nền hiện hành** (`87` nền cũ + `35` cases `S01..S30` của `FEAT-001`), và **KHÔNG** nới ngưỡng Zero-GC của `S30` (`TotalAlloc = 0 B`).

---

## 3. Bảng hành vi chi tiết & Trường hợp biên (Behavior & Edge Cases)

| Mã | Ngữ cảnh / Điều kiện vào | Hành vi mong đợi (Expected Behavior) | Trường hợp biên & Ngoại lệ (Edge Cases) |
|---|---|---|---|
| `BH-01` | Tạo mới Global DB qua `PlcDataBlockEditorService.AddGlobalDataBlock` (WPF `PlcDataBlockDialog` hoặc Avalonia overlay) | Tự gợi ý số `%DBn` nhỏ nhất chưa dùng (`1..99`) và tên duy nhất (`Data_block_1`, `Data_block_2`, ...), mặc định `Kind = Global`, `IsOptimized = true`. Gọi `program.CreateDataBlock(...)` (tự tăng `_localMutationVersion`), ghi 1 snapshot Undo trước thao tác. | Nếu tất cả `%DB1..%DB99` đều đã dùng: từ chối tạo và trả lỗi xác thực rõ ràng (`MaxDbCount = 99`), không tạo DB số `100` gây `E-DB-003`. Tên trống hoặc có ký tự cấm (`.`, `"`, khoảng trắng đầu/cuối): từ chối tạo. |
| `BH-02` | Kiểm tra trùng số `%DBn`, trùng tên DB và trùng tên Field | Từ chối tạo/sửa nếu: (a) số `%DBn` ngoài `[1..99]` hoặc trùng bất kỳ DB nào trong `DataBlocks` hay Instance DB trong `Tags`/`Networks`; (b) tên DB trùng (không phân biệt hoa/thường) với DB khác, `Tags` hoặc `GetSystemAndClockTagsCached()`; (c) tên Field trùng (không phân biệt hoa/thường) với Field khác trong cùng DB. | So sánh tên sau khi `StripQuotes` và `Trim`. Cho phép giữ nguyên tên/số của chính DB/Field đang sửa mà không tự báo trùng chính mình. |
| `BH-03` | Xác thực định danh & `InitialValue` theo `PlcDataType` | Định danh DB/Field phải bắt đầu bằng chữ cái hoặc `_`, chỉ gồm chữ/số/`_`, không chứa dấu chấm `.` hay dấu ngoặc kép `"`. `InitialValue` rỗng luôn hợp lệ (mặc định `0`/`false`/`""`); nếu khác rỗng phải parse hợp lệ theo miền `PlcDataType` (`Bool`, `Byte`/`Word`/`DWord`, `SInt`..`UDInt`, `Real`/`LReal`, `Time`, `Char`, `String` ≤ 254 ký tự, `DTL`). | Không chấp nhận giá trị ngoài miền (VD: `SInt = 200`, `Bool = "abc"`) trên UI Editor — hiển thị thông báo lỗi tại chỗ và không ghi giá trị hỏng vào model (giữ an toàn cho `CreateInitialDbFieldValue` tại `PlcCompilerAndRuntime.cs:1332`). |
| `BH-04` | Thêm, sửa, sắp xếp thứ tự, xóa trường `PlcDbField` trên Global DB | Cập nhật `db.Fields`, cập nhật `MutationVersion` của Field/DB và gọi `program.MarkLocalMutation()` (`_localMutationVersion++`). Tự cập nhật cột `Offset` tức thời khi `IsOptimized == false`. | Xóa Field đang được tham chiếu: quét `FindFieldUsages` trước → cảnh báo danh sách vị trí tham chiếu cho người dùng chọn *Hủy* hoặc *Vẫn xóa* (nhất quán `BH-07`). |
| `BH-05` | Đổi tên Global DB, đổi số `%DBn` hoặc đổi tên `PlcDbField` (tự động lan truyền + `S1`) | Kiểm tra không trùng tên/số mới → cập nhật model và tự động lan truyền toàn bộ tham chiếu trong `Networks`, `AdditionalBlocks` (`MainBranch` + `Graph` gồm `Operand`, `SymbolName`, `Pins[*].SymbolName`, `Pins[*].Expression`), `WatchEntries`, `ForceEntries`, `Tags`:<br>- Đổi tên DB: `"OldDb".Field` → `"NewDb".Field`, `OldDb.Field` → `"NewDb".Field`.<br>- Đổi số `%DBold` → `%DBnew`: `%DBold.Field` → `%DBnew.Field`, `%DBold.DBX/DBB/DBW/DBD...` → `%DBnew...`, `%DBold` → `%DBnew`.<br>- Đổi tên Field: `"Db".OldField` / `%DBn.OldField` / `DBn.OldField` → `...NewField`.<br>Với mọi `LadderNetworkGraph` có ít nhất 1 nút/chân bị sửa, **bắt buộc gọi `graph.IncrementStructureVersion()`**, và gọi **`program.MarkLocalMutation()`** (`S1`). | Không ghi đè sai chuỗi con trùng đầu (VD: đổi `DB1` không được đụng `DB10`; đổi field `Speed` không được đụng `SpeedMax`). Nếu giá trị mới giống hệt giá trị cũ: trả `0` cập nhật và **không** tạo snapshot Undo giả. |
| `BH-06` | Chuyển đổi `IsOptimized` (`false ↔ true`) — **Tinh chỉnh `R2` (`[VERIFY-06]` A & `[VERIFY-04]` A)** | - **Khi `false → true`:** gọi `FindAbsoluteOffsetUsages(program, db.Number)`. Nếu có tham chiếu `%DBn.DBX/DBB/DBW/DBD...` (trực tiếp hoặc qua Tag/Tag Slice): hiển thị hộp thoại cảnh báo liệt kê các vị trí ảnh hưởng và cho người dùng chọn *Hủy* hoặc *Vẫn chuyển*. Nếu xác nhận: đặt `db.IsOptimized = true`, **GIỮ NGUYÊN `ByteOffset`/`BitOffset` đã lưu (KHÔNG xóa về `null`)** nhưng ẩn cột Offset trên UI; khi phân giải/biên dịch, `OperandResolver` bỏ qua `ByteOffset`/`BitOffset` và phát đúng **`E-DB-001`** nếu còn truy cập tuyệt đối.<br>- **Khi `true → false`:** đặt `db.IsOptimized = false`, hiển thị lại cột Offset, tự động áp giá trị `ByteOffset`/`BitOffset` đã lưu (nếu còn hợp lệ) hoặc tính tự sinh theo `BH-08`. | Nhờ giữ nguyên `ByteOffset`/`BitOffset` (`R2`), người dùng bật thử `Optimized` rồi tắt lại sẽ không bị mất bố cục offset thủ công trước đó. |
| `BH-07` | Xóa Global DB đang được sử dụng (`[VERIFY-05]` A) | Gọi `FindDataBlockUsages(program, db)` quét `Networks`, `AdditionalBlocks`, `WatchEntries`, `ForceEntries`, `Tags`. Nếu số tham chiếu `> 0`: hiển thị cảnh báo kèm tổng số & danh sách vị trí tham chiếu (lưu ý thêm nếu có `%DBn.DBW...` sẽ rơi về chế độ legacy Non-optimized raw DB) cho chọn *Hủy* hoặc *Vẫn xóa*. Nếu xác nhận: xóa DB khỏi `program.DataBlocks`, gọi `program.MarkLocalMutation()`. Nếu `0` tham chiếu: xóa trực tiếp sau 1 bước Undo snapshot. | Sau khi xóa DB vẫn có thể `Undo` (`Ctrl+Z` / nút Undo) khôi phục nguyên vẹn DB và toàn bộ `Fields` vì snapshot là `DraftProgram.Clone()`. |
| `BH-08` | Bố cục tự sinh & chỉnh tay `ByteOffset`/`BitOffset` trên Non-optimized DB (`R2`) | Công khai hàm tính bố cục `ComputeNonOptimizedLayout(PlcDataBlock db)` dùng chung đúng thuật toán của `OperandResolver.ComputeNonOptimizedFieldOffset` (`PlcValueAndOperandResolver.cs:1182-1249`: gói `Bool` liên tiếp bit `0..7`, căn lề 2 byte cho kiểu `ByteSize >= 2`). Khi chỉnh tay `ByteOffset` (`0..255`) và `BitOffset` (`0..7` cho `Bool`, `null`/`0` cho kiểu khác): kiểm tra `byteOffset + size <= MaxDbBytes (256)` và phát hiện chồng lấn byte/bit với các trường khác trong cùng DB; nếu hợp lệ thì lưu trực tiếp vào `fld.ByteOffset`/`fld.BitOffset` (tự tăng `MutationVersion`). | Nếu chỉnh tay vượt `255` hoặc đè vùng nhớ trường khác: từ chối lưu trên UI và hiển thị thông báo cụ thể trường bị chồng lấn (không làm hỏng `S27`/`E-DB-002`). |
| `BH-09` | Hợp nhất & hiển thị Instance DB chỉ đọc — **Tinh chỉnh `R1` (`[VERIFY-03]` A)** | `PlcDataBlockEditorService.GetReadOnlyInstanceDataBlocks(program)` hợp nhất duy nhất 2 nguồn: (1) `program.DataBlocks` có `Kind == PlcDataBlockKind.Instance` và (2) Instance DB legacy từ `program.GetAllDataBlocks()` (`Tags` / `Networks` mang kiểu Timer/Counter/Trig/PID/Modbus/FB), khử trùng theo số `%DBn` (ưu tiên bản ghi trong `DataBlocks` nếu cùng `%DBn`). Trên cả 2 UI, mục Instance DB hiển thị rõ huy hiệu `Instance (Read-only)`, danh sách thành viên chuẩn (VD: `TON`: `IN`, `PT`, `Q`, `ET`; `CTU`: `CU`, `R`, `PV`, `Q`, `CV`), **khóa mọi nút sửa tên/số/IsOptimized/thêm-sửa-xóa Field/xóa DB**. Đồng thời **guard ở tầng Core trên 8 hàm** (`RenameDataBlock`, `RenumberDataBlock`, `SetOptimizedMode`, `DeleteDataBlock`, `AddField`, `RenameField`, `UpdateField`, `DeleteField`) khi `db.Kind == PlcDataBlockKind.Instance` (không chỉ khóa nút UI; return sớm / ném `ArgumentException` ở `AddField`, không bump `MutationVersion`/`StructureVersion`/`_localMutationVersion`, không lan truyền tham chiếu). | Đảm bảo người dùng thấy ngay `%DB1` đã bị `IEC_Timer_0_DB` chiếm dụng và tránh tạo trùng số gây `E-DB-003`; chặn tuyệt đối đột biến Instance DB ngay cả khi gọi trực tiếp API Core (`S45`). |
| `BH-10` | Tab Data Blocks & Dialog tạo DB trên WPF (`REQ-02`) | Thêm `RbTabDataBlocks` vào `PlcLadderEditorControl.xaml:104-158` (`Icon.DataBlocks` trong `SharedControls.xaml`) và container `DataBlockTableContainer` theo bố cục master-detail (trái: danh sách DB chia nhóm Global / Instance; phải: thanh thuộc tính DB `Name`, `%DBn`, toggle `IsOptimized`, nút `+ Field` và bảng `Fields`). Nút `+ DB` mở `PlcDataBlockDialog` với `owner is { IsVisible: true }` + `ApplyWindowDwmDarkMode` + `AttachDialogDpiClamp`. `PlcCallOptionsDialog` giữ nguyên 100% không đổi. | `Ctrl+Z` / `Ctrl+Y` (khi focus ngoài `TextBox`) và `Esc` hoạt động liền mạch trên tab Data Blocks theo `OnEditorPreviewKeyDown` (`PlcLadderEditorControl.xaml.cs:1197-1201`). |
| `BH-11` | Tab Data Blocks & Overlay cảm ứng trên Avalonia (`REQ-03`) | Thêm `BtnTabDataBlocks` (`Icon.PlcDb` trong `AppIcons.axaml`) và `TabDataBlocksPanel` vào `PlcLadderView.axaml` (`ShowTab(3)`), hiển thị bộ chọn DB + thuộc tính (`Name`, `%DBn`, toggle `IsOptimized`) + danh sách card `Fields` hỗ trợ chạm để mở overlay sửa Field và nút `+ DB` / `+ Field` mở overlay thêm mới. `OnUndoClick`/`OnRedoClick` và `OnThemeChanged` đều gọi `RebuildDataBlocksUi()`. | Toàn bộ `TabDataBlocksPanel`, `DbEditorOverlay`, `DbFieldEditorOverlay` phải áp dụng `ApplySafeAreaInsets` đủ **4 cạnh** (`Left`, `Top`, `Right`, `Bottom`) để tránh tai thỏ/camera/thanh điều hướng Android ngang. |
| `BH-12` | Làm mới `Monitor Value` Live tại chỗ không dựng lại Visual Tree (`[VERIFY-10]` A) | Khi tab Data Blocks đang hiển thị và CPU đang RUN / Online Monitoring: đọc giá trị live của từng trường Global DB bằng `PlcRuntimeEngine.ReadWatchFormatted(program, $"\"{db.Name}\".{fld.Name}")` (tận dụng `API-F2` đã chốt ở `FEAT-001 v1.2`) và cập nhật trực tiếp `TextBlock.Text` + `Foreground` thông qua từ điển `_dbFieldLiveTextBlocks` đã cache — **tuyệt đối không gọi rebuild bảng**:<br>- WPF: gọi `RefreshDbLiveValuesInPlace()` trong `RefreshOnlineMonitoring()` (**10 Hz**), bỏ qua nếu ô nhập đang giữ keyboard focus.<br>- Avalonia: gọi `RefreshDbLiveValuesInPlace()` trong `RefreshLiveState()` (**20 Hz**), bỏ qua khi overlay chỉnh sửa đang mở. | Khi CPU chưa cấp nguồn hoặc offline: hiển thị `"-"` ổn định, không cấp phát chuỗi mới nếu `tb.Text` không đổi (`!string.Equals(tb.Text, liveVal, StringComparison.Ordinal)`). |
| `BH-13` | Hiển thị mã chẩn đoán `[E-DB-xxx]` & Điều hướng chạm/click toàn diện — **Tinh chỉnh `R3` (`[VERIFY-07]` A)** | - Cả WPF (`CompileCurrentProgram`, `PlcLadderEditorControl.Tables.cs:1318`) và Avalonia (`RenderDiagnostics`, `PlcLadderView.axaml.cs:536`) đều hiển thị tiền tố `[<code>]` khi `!string.IsNullOrWhiteSpace(diag.Code)` (VD: `[E-DB-001]`, `[E-DB-002]`, `[E-DB-003]`, `[E-CPU-001]`, `[E-OP-001]`).<br>- **Cả WPF (`JumpToDiagnostic`) và Avalonia (mỗi dòng chẩn đoán trong `DiagnosticsHost` là button/tap-target)** hỗ trợ chạm/click cho **MỌI dòng chẩn đoán**:<br>  1. Nếu `diag.Code` bắt đầu bằng `"E-DB-"` và (`diag.NetworkNumber <= 0` hoặc thông điệp chỉ đích danh `%DBn`/tên DB): chuyển sang tab `Data Blocks` và chọn đúng DB tương ứng.<br>  2. Nếu `diag.NetworkNumber > 0`: chuyển sang tab `Ladder`, chọn đúng Network và highlight/cuộn tới `diag.NodeId` (nếu có). | Với lỗi `E-DB-001`/`E-DB-002` phát sinh trong một Network cụ thể (`NetworkNumber > 0`, `NodeId != null`): ưu tiên nhảy đúng tới Network/Node chứa toán hạng lỗi để sửa ngay; riêng `E-DB-003` (`NetworkNumber == 0`) luôn nhảy sang tab `Data Blocks` và chọn DB xung đột. |
| `BH-14` | Gợi ý `"DbName".Field` tập trung tại Core & Đồng nhất `GetAllDataBlocks()` — **Tinh chỉnh `R4` (`[VERIFY-08]` A)** | `PlcDataBlockEditorService.EnumerateDbMemberSuggestions(program, pinType)` duyệt toàn bộ Global DB trong `program.DataBlocks` và sinh danh sách gợi ý dạng `"DbName".FieldName` (kèm `DataType`, `DbNumber`, độ ưu tiên khớp `pinType`, thứ tự ổn định theo `DbNumber` tăng dần → thứ tự trường). Cả Autocomplete WPF (`PlcLadderEditorControl.xaml.cs:3823-3987`) lẫn `BuildQuickTagAndConstChips()` Avalonia (`PlcLadderView.axaml.cs:2888-2921`) đều tiêu thụ trực tiếp hàm này. Đồng thời `PlcProgramModel.GetAllDataBlocks()` (`PlcLadderModels.cs:1247`) được cập nhật để bao gồm cả các DB khai báo trong `program.DataBlocks` (khử trùng theo `%DBn`). | Khi `pinType` là `"Bool"` thì đẩy các trường `Bool` lên trước; khi `pinType` là `"Time"`/`"Int"`/`"DInt"`/`"Real"` thì đẩy kiểu số/thời gian lên trước; khi `pinType` là `null`/rỗng trả đầy đủ theo thứ tự ổn định. Không làm thay đổi kết quả của các test cũ gọi `GetAllDataBlocks()`. |
| `BH-15` | Đa ngôn ngữ `Str.Plc.TabDb` & `Str.Plc.Db*` (`REQ-06`, `[VERIFY-09]` A) | Toàn bộ nhãn tab, tiêu đề cột, nút thao tác, hộp thoại cảnh báo và thông báo lỗi xác thực của DB Editor đều đăng ký đối xứng 1:1 trong `Strings.vi.json` và `Strings.en.json`. WPF bind `{DynamicResource Str.Plc.*}` / `LocalizationManager.Get(...)`; Avalonia gọi `LocalizationManager.Get("Str.Plc.*")` và cập nhật lại trong `RefreshLocalizedTexts()`. | Khi đổi ngôn ngữ `vi ↔ en` lúc đang mở tab DB Editor, cả 2 nền tảng cập nhật tức thời không cần đóng/mở cửa sổ PLC. |
| `BH-16` | Bảo toàn Undo/Redo không sinh bản ghi giả (`S39`) | Mọi thao tác mở dialog/overlay rồi bấm *Hủy* hoặc bấm *Lưu* nhưng không thay đổi bất kỳ giá trị nào **tuyệt đối không** đẩy snapshot mới vào `_undoStack` và không phát `ProgramEdited` / `NotifyModified()` (không tạo bản ghi Undo giả trong `CircuitHistoryManager`). | Kiểm chứng trực tiếp trong `S39` cùng vòng round-trip `PlcProgramSerializer.Serialize/Deserialize` bảo toàn 100% `DataBlocks`, `IsOptimized`, `Retain`, `InitialValue`, `ByteOffset`, `BitOffset`. |
| `BH-17` | Đồng bộ hóa tức thời cache runtime khi sửa thuộc tính DB trên model đang chạy (`S44`) | Sửa trực tiếp bất kỳ thuộc tính ảnh hưởng phân giải nào (`PlcDataBlock.IsOptimized`, `Number`, `Name`, `Kind`; `PlcDbField.Name`, `DataType`, `ByteOffset`, `BitOffset`) trên `PlcProgramModel` đang chạy phải làm `ComputeLocalMutationStamp()` đổi ngay và `PlcRuntimeEngine.EnsureOperandCacheValid` vô hiệu `_operandCache` tức thì ở vòng quét kế tiếp (không cần tạo mới `PlcRuntimeEngine`). | Giữ nguyên cách ly model `API-F7`: sửa `DraftProgram` vẫn **0 B/scan** trên `LoadedProgram` (`S30` hồi quy giữ `TotalAlloc = 0 B`). |
| `BH-18` | Tuân thủ tương thích ngược & Bảo toàn 122 test nền | Không thay đổi bất kỳ chữ ký `public` nào đang dùng trong `WiringSim`, `WiringSim.Avalonia`, `WiringSim.Tests`, `App.xaml.cs:617`; mọi giá trị JSON mới (nếu có) đều có mặc định an toàn; 122/122 test nền xanh 100%, biên dịch 5 project đạt `0 Error / 0 C# Warning`. | Không làm sai khác hành vi DB legacy chưa khai báo trong `DataBlocks` (`DEV-02`). |

---

## 4. Hợp đồng API & Danh sách tệp được phép sửa (API Contracts & File Allowlist)

### 4.1. Chữ ký API hiện có được bảo toàn (Existing Contracts — No Breaking Changes)

Toàn bộ các chữ ký công khai sau đây bắt buộc **giữ nguyên tương thích ngược 100%**:
- `WiringSim.Models.Plc.PlcDataBlockKind` (`Global = 0`, `Instance = 1`), `PlcDbField`, `PlcDataBlock` (`PlcDataBlockModels.cs:6-153`).
- `PlcProgramModel.DataBlocks`, `CreateDataBlock(int, string, PlcDataBlockKind = Global, bool = true, string? = null)`, `FindDataBlock(int)`, `FindDataBlockByName(string?)`, `AllocateNextDbNumber()`, `AllocateNextDbAddress()`, `SuggestNextDbName(bool isTimer, bool isTrig = false)`, `GetAllDataBlocks()`, `RenameTagEverywhere(string, string)` (`PlcLadderModels.cs:628-1399`).
- `PlcDiagnostic(bool IsError, int NetworkNumber, string? NodeId, string Message, string? Code = null)` và `PlcDiagnosticCodes` (`DbOptimizedAbsoluteAccess`, `DbMemberOrBlockNotFound`, `DbNumberConflictOrInvalid`, `CpuConfigurationInvalid`, `OperandInvalidOrAccess`) (`PlcLadderModels.cs:1444-1458`).
- `PlcRuntimeEngine.ReadWatchFormatted(PlcProgramModel, string)` và `ExecuteScanCycle(PlcProgramModel, double)` / `(PlcProgramModel, long)` (`PlcCompilerAndRuntime.cs`).
- `PlcCallOptionsDialog(string instructionSymbol, string suggestedName, int autoDbNumber)` (`WiringSim\UI\Dialogs\PlcCallOptionsDialog.xaml.cs:22`, được gọi tại `App.xaml.cs:617`).

### 4.2. Kiểu dữ liệu & Phương thức mới / mở rộng

#### A. Tầng Core (`WiringSim.Core`, namespace `WiringSim.Models.Plc`)

1. **Tệp mới `WiringSim.Core/Models/Plc/PlcDataBlockEditorService.cs`:**
   ```csharp
   public sealed record PlcDbValidationResult(bool IsValid, string? ErrorKey, string? ErrorMessage);

   public sealed record PlcDbFieldLayoutRow(
       int FieldIndex,
       string FieldName,
       string DataType,
       int ByteOffset,
       int BitOffset,
       int SizeBytes,
       bool IsManualOverride,
       bool IsOutOfRange,
       bool HasOverlap);

   public sealed record PlcDbUsageReference(
       string LocationKind,   // "Network" | "Watch" | "Force" | "Tag"
       int NetworkNumber,
       string? NodeId,
       string Expression,
       bool IsAbsoluteOffset);

   public sealed record PlcReadOnlyInstanceDbInfo(
       int DbNumber,
       string Name,
       string DataType,
       string? OwnerBlockRef,
       IReadOnlyList<PlcDbMemberDescriptor> Members);

   public sealed record PlcDbMemberSuggestion(
       int DbNumber,
       string DbName,
       string FieldName,
       string DataType,
       string SymbolicOperand); // "\"DbName\".FieldName"

   public static class PlcDataBlockEditorService
   {
       public static bool TryAllocateNextGlobalDbNumber(PlcProgramModel program, out int dbNumber);
       public static string SuggestNextGlobalDbName(PlcProgramModel program, int? preferredNumber = null);

       public static PlcDbValidationResult ValidateDataBlock(
           PlcProgramModel program, int dbNumber, string name, PlcDataBlock? editingDb = null);
       public static PlcDbValidationResult ValidateField(
           PlcDataBlock db, string fieldName, string dataType, string initialValue,
           int? manualByteOffset = null, int? manualBitOffset = null, PlcDbField? editingField = null);
       public static PlcDbValidationResult ValidateInitialValue(string dataType, string initialValue);

       public static PlcDataBlock AddGlobalDataBlock(
           PlcProgramModel program, int dbNumber, string name, bool isOptimized = true);
       public static int RenameDataBlock(PlcProgramModel program, PlcDataBlock db, string newName);
       public static int RenumberDataBlock(PlcProgramModel program, PlcDataBlock db, int newNumber);
       public static bool SetOptimizedMode(PlcProgramModel program, PlcDataBlock db, bool isOptimized);
       public static bool DeleteDataBlock(PlcProgramModel program, PlcDataBlock db);

       public static PlcDbField AddField(
           PlcProgramModel program, PlcDataBlock db, string name, string dataType = "Bool",
           string initialValue = "", bool retain = false, string comment = "");
       public static int RenameField(PlcProgramModel program, PlcDataBlock db, PlcDbField field, string newName);
       public static bool UpdateField(
           PlcProgramModel program, PlcDataBlock db, PlcDbField field,
           string newDataType, string newInitialValue, bool newRetain,
           int? manualByteOffset, int? manualBitOffset, string newComment);
       public static bool DeleteField(PlcProgramModel program, PlcDataBlock db, PlcDbField field);

       public static IReadOnlyList<PlcDbFieldLayoutRow> ComputeNonOptimizedLayout(PlcDataBlock db, out int totalBytes);
       public static IReadOnlyList<PlcDbUsageReference> FindDataBlockUsages(PlcProgramModel program, PlcDataBlock db);
       public static IReadOnlyList<PlcDbUsageReference> FindAbsoluteOffsetUsages(PlcProgramModel program, int dbNumber);
       public static IReadOnlyList<PlcDbUsageReference> FindFieldUsages(PlcProgramModel program, PlcDataBlock db, string fieldName);

       // R1: Hợp nhất duy nhất Instance DB chỉ đọc (DataBlocks Kind=Instance + GetAllDataBlocks legacy, khử trùng %DBn)
       public static IReadOnlyList<PlcReadOnlyInstanceDbInfo> GetReadOnlyInstanceDataBlocks(PlcProgramModel program);

       // R4: Nguồn gợi ý "DbName".Field duy nhất cho WPF Autocomplete & Avalonia Quick Chips
       public static IReadOnlyList<PlcDbMemberSuggestion> EnumerateDbMemberSuggestions(
           PlcProgramModel program, string? pinType = null);
   }
   ```

2. **Mở rộng tối thiểu trên các tệp Core hiện có:**
   - `PlcLadderModels.cs`:
     - Bổ sung `internal void MarkLocalMutation() => _localMutationVersion++;` trên `PlcProgramModel` (phục vụ `S1` trong `PlcDataBlockEditorService`).
     - Cập nhật `GetAllDataBlocks()` (`PlcLadderModels.cs:1247`) hợp nhất thêm các DB khai báo trong `program.DataBlocks` (khử trùng theo `%DBn`, giữ tương thích ngược kiểu trả về `List<PlcTagEntry>`).
     - Bổ sung `public string SuggestNextGlobalDbName()` (hoặc ủy quyền sang `PlcDataBlockEditorService.SuggestNextGlobalDbName`).
   - `PlcValueAndOperandResolver.cs`:
     - Bổ sung wrapper công khai/internal `internal static void ComputeNonOptimizedFieldOffsetPublic(PlcDataBlock db, int targetIndex, out int byteOff, out int bitOff)` (hoặc nâng `ComputeNonOptimizedFieldOffset` tại `:1182` lên `internal static`) để `PlcDataBlockEditorService.ComputeNonOptimizedLayout` dùng chính xác cùng một công thức với `OperandResolver`.
   - `PlcDataBlockModels.cs`:
     - Chỉ bổ sung helper nhỏ nếu cần (VD: `internal void MarkMutated() => MutationVersion++;`), không thay đổi hành vi `Clone()` hay JSON hiện có.
   - `Strings.vi.json` & `Strings.en.json`:
     - Thêm nhóm khóa `Str.Plc.TabDb`, `Str.Plc.Db*` đối xứng 1:1 cho cả `vi` và `en`.

#### B. Tầng WPF (`WiringSim`) & Avalonia (`WiringSim.Avalonia`)
- **WPF:** `PlcDataBlockDialog(PlcProgramModel program, PlcDataBlock? editingDb = null)` (`SelectedDbNumber`, `SelectedDbName`, `SelectedIsOptimized`), partial `PlcLadderEditorControl.DataBlocks.cs` (`RenderDataBlockTab`, `RefreshDbLiveValuesInPlace`, `SelectDataBlockInTab`), cập nhật `CompileCurrentProgram` & `JumpToDiagnostic` (`R3`), nối Autocomplete vào `EnumerateDbMemberSuggestions` (`R4`).
- **Avalonia:** partial `PlcLadderView.DataBlocks.cs` (`RebuildDataBlocksUi`, `RefreshDbLiveValuesInPlace`, `OpenDbCreateEditOverlay`, `OpenDbFieldEditorOverlay`, `SelectDataBlockInTab`), cập nhật `ShowTab`, `OnUndoClick`/`OnRedoClick`, `RefreshLiveState`, `OnThemeChanged`, `ApplySafeAreaInsets` (đủ 4 cạnh cho panel & overlay DB), `RefreshLocalizedTexts` (dùng `LocalizationManager.Get("Str.Plc.Db*")`), `RenderDiagnostics` (hiện `[Code]` + tap-to-jump cho **mọi** dòng chẩn đoán `R3`), `BuildQuickTagAndConstChips` (dùng `EnumerateDbMemberSuggestions` `R4`).

### 4.3. Danh sách tệp được phép sửa / tạo mới (`File Allowlist` — Dự kiến khóa tại G4)

> **Kiểm tra Single-Active-FEAT (`00_PROJECT_INVARIANTS.md §5.3`):**
> Danh sách dưới đây có **3 tệp Core** giao với Allowlist của `FEAT-001` (`PlcDataBlockModels.cs`, `PlcLadderModels.cs`, `PlcValueAndOperandResolver.cs`). Quy tắc **Single-Active-FEAT đã thỏa hoàn toàn** vì `FEAT-001` đã chuyển `v1.3 IMPLEMENTED`, đẩy lên `origin/main` (`5d9d17b`) và nâng mốc nền `122/122` tại `00_PROJECT_INVARIANTS.md v1.2`.
> **Xác nhận Android:** **`0` tệp** trong `WiringSim.Android`.

| STT | Tầng | Thao tác | Đường dẫn tương đối từ gốc dự án | Số dòng hiện tại (G2) | Batch dự kiến | Mục đích thay đổi |
|---:|---|---|---|---:|:---:|---|
| 1 | Core | `CREATE` | `WiringSim.Core/Models/Plc/PlcDataBlockEditorService.cs` | `0` *(mới)* | B1 | Dịch vụ lõi DB Editor dùng chung WPF & Avalonia (`REQ-01`, `R1`, `R2`, `R4`, `S1`) |
| 2 | Core | `MODIFY` | `WiringSim.Core/Models/Plc/PlcLadderModels.cs` | `1.466` | B1 | `MarkLocalMutation()`, đồng nhất `GetAllDataBlocks()` phủ `DataBlocks`, `SuggestNextGlobalDbName()` (`R4`) |
| 3 | Core | `MODIFY` | `WiringSim.Core/Models/Plc/PlcValueAndOperandResolver.cs` | `2.064` | B1 | Mở quyền gọi `ComputeNonOptimizedFieldOffset` (`:1182`) cho `PlcDataBlockEditorService` (`R2`) |
| 4 | Core | `MODIFY` | `WiringSim.Core/Models/Plc/PlcDataBlockModels.cs` | `153` | B1 | Helper nội bộ nhỏ nếu cần (`MarkMutated()`), giữ nguyên Zero-GC & `MutationVersion` |
| 5 | Core | `MODIFY` | `WiringSim.Core/Resources/Strings.vi.json` | `956` | B1 | Bộ khóa chuỗi `Str.Plc.TabDb`, `Str.Plc.Db*` tiếng Việt (`REQ-06`) |
| 6 | Core | `MODIFY` | `WiringSim.Core/Resources/Strings.en.json` | `956` | B1 | Bộ khóa chuỗi `Str.Plc.TabDb`, `Str.Plc.Db*` tiếng Anh (`REQ-06`) |
| 7 | WPF | `MODIFY` | `WiringSim/Themes/SharedControls.xaml` | `618` | B2 | Thêm icon vector `Icon.DataBlocks` |
| 8 | WPF | `MODIFY` | `WiringSim/UI/Controls/PlcLadderEditorControl.xaml` | `1.086` | B2 | Thêm `RbTabDataBlocks` + `DataBlockTableContainer` (`REQ-02`) |
| 9 | WPF | `MODIFY` | `WiringSim/UI/Controls/PlcLadderEditorControl.xaml.cs` | `4.288` | B2 | Nối `RefreshAllViews`, `RefreshOnlineMonitoring` (10 Hz), Autocomplete `EnumerateDbMemberSuggestions` (`REQ-02`, `R4`) |
| 10 | WPF | `MODIFY` | `WiringSim/UI/Controls/PlcLadderEditorControl.Tables.cs` | `1.682` | B2 | Hiển thị `[Code]` và mở rộng `JumpToDiagnostic` hỗ trợ `E-DB-*` / `NetworkNumber == 0` (`REQ-04`, `R3`) |
| 11 | WPF | `CREATE` | `WiringSim/UI/Controls/PlcLadderEditorControl.DataBlocks.cs` | `0` *(mới)* | B2 | Partial riêng cho UI Data Block Editor WPF & `RefreshDbLiveValuesInPlace` (`REQ-02`) |
| 12 | WPF | `CREATE` | `WiringSim/UI/Dialogs/PlcDataBlockDialog.xaml` | `0` *(mới)* | B2 | Giao diện dialog tạo/cấu hình Global DB (theme `{DynamicResource}`) |
| 13 | WPF | `CREATE` | `WiringSim/UI/Dialogs/PlcDataBlockDialog.xaml.cs` | `0` *(mới)* | B2 | Logic dialog `PlcDataBlockDialog` (gọi `PlcDataBlockEditorService.ValidateDataBlock`) |
| 14 | Avalonia | `MODIFY` | `WiringSim.Avalonia/Assets/AppIcons.axaml` | `73` | B2 | Thêm icon vector `Icon.PlcDb` |
| 15 | Avalonia | `MODIFY` | `WiringSim.Avalonia/Views/PlcLadderView.axaml` | `525` | B2 | Thêm `BtnTabDataBlocks`, `TabDataBlocksPanel`, `DbEditorOverlay`, `DbFieldEditorOverlay` (`REQ-03`) |
| 16 | Avalonia | `MODIFY` | `WiringSim.Avalonia/Views/PlcLadderView.axaml.cs` | `3.270` | B2 | Nối `ShowTab`, Undo/Redo, `RefreshLiveState` (20 Hz), `OnThemeChanged`, `ApplySafeAreaInsets` (4 cạnh), `RefreshLocalizedTexts`, `RenderDiagnostics` tap-to-jump (`R3`), `BuildQuickTagAndConstChips` (`R4`) |
| 17 | Avalonia | `CREATE` | `WiringSim.Avalonia/Views/PlcLadderView.DataBlocks.cs` | `0` *(mới)* | B2 | Partial riêng cho DB Editor Avalonia, overlay cảm ứng & `RefreshDbLiveValuesInPlace` (`REQ-03`) |
| 18 | Tests | `CREATE` | `WiringSim.Tests/PlcDataBlockEditorTests.cs` | `0` *(mới)* | B1 + B2 | Bộ 16 `[Fact]` kiểm thử `S31`..`S46` (không sửa/xóa bất kỳ test nền nào) |

*(Tổng: **18 tệp** = `6 CREATE` + `12 MODIFY`; `0` tệp `WiringSim.Android`.)*

---

## 5. Ma trận kiểm thử bắt buộc (`S31`..`S46` — `16 [Fact]`)

> **Ràng buộc hồi quy bắt buộc:**
> - Toàn bộ **122/122 Unit Tests nền hiện hành** (`87` nền cũ + `35` cases `S01..S30` của `FEAT-001`) bắt buộc giữ **100% Passed** (`0 Failed`, `0 Skipped`), biên dịch toàn Solution đạt **0 Error, 0 C# Warning**.
> - **`S30` Zero-GC (`TotalAlloc = 0 B`, `0,000 B/scan`) là ràng buộc hồi quy bắt buộc** — không cấp mã `S` mới cho `S30` (xem §8).
> - **Dự kiến mốc nền sau merge (Baseline Projection):** **`122 + 16 = 138` xUnit cases** *(chốt theo tổng số xUnit case THỰC TẾ của `dotnet test` khi merge theo `00_PROJECT_INVARIANTS.md §5`)*.

Toàn bộ `16 [Fact]` dưới đây đặt trong tệp mới `WiringSim.Tests/PlcDataBlockEditorTests.cs`:

| Mã Test | Nhóm | Kịch bản đầu vào (Given / When) | Kết quả kỳ vọng (Then) |
|---|---|---|---|
| `S31` | Core CRUD & Cấp phát | Tạo liên tiếp nhiều Global DB bằng `TryAllocateNextGlobalDbNumber` + `SuggestNextGlobalDbName` + `AddGlobalDataBlock` khi `%DB1` đã bị `TON` chiếm dụng; thử cấp phát khi đủ `1..99`. | Tự bỏ qua `%DB1`, cấp `%DB2` (`Data_block_1`, `IsOptimized = true`); khi đủ `99` DB trả `false` không vượt `MaxDbCount = 99`. |
| `S32` | Core Validate trùng & định danh | Thử tạo/sửa DB với: số `%DB0` / `%DB100` / số trùng DB khác hoặc Instance DB; tên trùng DB khác / trùng Tag / trùng `FirstScan`; tên chứa dấu `.` hoặc `"`; tên Field trùng trong cùng DB (hoa/thường). | Mọi trường hợp không hợp lệ đều trả `IsValid = false` với `ErrorKey` hợp lệ; sửa giữ nguyên tên/số chính nó trả `IsValid = true`. |
| `S33` | Core Validate `InitialValue` & Offset | Kiểm tra `ValidateInitialValue` trên đủ kiểu (`Bool`, `SInt`, `Int`, `DInt`, `Real`, `Time`, `String` ≤ 254 vs > 254, `DTL`); kiểm tra `ComputeNonOptimizedLayout` (gói `Bool` 0..7 + căn lề 2 byte) và chỉnh tay `ByteOffset`/`BitOffset` hợp lệ vs vượt `255` vs chồng lấn trường khác. | Giá trị hợp lệ qua; ngoài miền/sai cú pháp bị từ chối; offset tự sinh khớp 100% `OperandResolver.ComputeNonOptimizedFieldOffset`; chồng lấn hoặc vượt `255` bị gắn cờ lỗi / từ chối. |
| `S34` | Core Lan truyền tham chiếu & `S1` | Đổi tên DB (`"MotorData"` → `"PumpData"`), đổi số (`%DB2` → `%DB5`), và đổi tên Field (`Speed` → `TargetRpm`) trên chương trình có `MainBranch`, `Graph` (`Pins`/`Operand`/`SymbolName`), `WatchEntries`, `ForceEntries`, `Tags`. | Mọi tham chiếu `"MotorData".Speed`, `%DB2.Speed`, `%DB2.DBW0` được viết lại chính xác (không đụng `%DB20` hay `SpeedMax`); `LadderNetworkGraph.StructureVersion` của mọi đồ thị bị sửa đều tăng và `ComputeLocalMutationStamp()` đổi ngay (`S1`). |
| `S35` | Core Cross-Reference xóa DB & Field | Gọi `FindDataBlockUsages` và `FindFieldUsages` trên DB đang được dùng trong OB1/FC, Watch, Force, Tag; sau đó gọi `DeleteDataBlock` / `DeleteField`. | Trả đúng danh sách vị trí (Network/Node/Watch/Force/Tag); xóa thành công làm `ComputeLocalMutationStamp()` đổi và biên dịch lại phát đúng `E-DB-002` trên toán hạng mồ côi. |
| `S36` | Core Toggle `IsOptimized` (`R2`) | Tạo Non-optimized DB có `ByteOffset = 10` thủ công và toán hạng `%DB2.DBW10` trong Network; gọi `FindAbsoluteOffsetUsages`, bật `SetOptimizedMode(..., true)` rồi tắt lại `false`. | `FindAbsoluteOffsetUsages` báo đúng vị trí `%DB2.DBW10`; khi bật `IsOptimized = true`, `ByteOffset = 10` **vẫn được giữ nguyên** (không về `null`) nhưng biên dịch phát **`E-DB-001`**; khi tắt lại `false`, `ByteOffset = 10` hoạt động lại bình thường và biên dịch 0 lỗi. |
| `S37` | Core Hợp nhất Instance DB chỉ đọc (`R1`) | Chương trình có đồng thời Instance DB khai báo trong `DataBlocks` (`%DB1`), Instance DB legacy chỉ có trong `Tags`/`TON` (`%DB1` trùng số & `%DB3` riêng), và Global DB (`%DB2`). Gọi `GetReadOnlyInstanceDataBlocks(program)` và `GetAllDataBlocks()`. | `GetReadOnlyInstanceDataBlocks` trả đúng `%DB1` (khử trùng, không nhân đôi) và `%DB3` kèm danh sách thành viên chuẩn, **không** chứa Global DB `%DB2`; `GetAllDataBlocks()` phủ đầy đủ cả `DataBlocks` lẫn legacy không trùng `%DBn`. |
| `S38` | Core Runtime Live Value DB | Khởi tạo Global DB (cả `Optimized` và `Non-optimized`) có `InitialValue`, chạy `ExecuteScanCycle` cập nhật giá trị, gọi `PlcRuntimeEngine.ReadWatchFormatted` cho `"DbName".Field`. | Đọc đúng giá trị live định dạng chuẩn cho cả Optimized và Non-optimized DB, khớp giá trị sau các vòng quét và ngay trước vòng quét đầu tiên (`API-F2`). |
| `S39` | JSON Round-Trip & Undo/Redo không bản ghi giả | Tuần tự hóa `PlcProgramSerializer.Serialize/Deserialize` chương trình có Global DB (`IsOptimized = true/false`, `Retain`, `InitialValue`, `ByteOffset`, `BitOffset`); kiểm tra `Clone()` + thao tác no-op (đổi tên giống cũ / mở-hủy) không làm thay đổi trạng thái hay tạo snapshot thừa. | Round-trip JSON bảo toàn 100% mọi trường `DataBlocks`; `Clone()` tách biệt hoàn toàn không chia sẻ tham chiếu; thao tác no-op trả `0` thay đổi (không tạo bản ghi Undo giả). |
| `S40` | Parity tĩnh WPF ↔ Avalonia: Tab, Safe Area, Theme & Localization | Đọc trực tiếp `.xaml`/`.axaml`/`.cs` + `Strings.vi.json` + `Strings.en.json` bằng `File.ReadAllText` & `XDocument.Parse` (mẫu `CrossPlatformSyncTests` Fact 3). | Xác nhận cả WPF (`RbTabDataBlocks`, `DataBlockTableContainer`, `PlcDataBlockDialog`) và Avalonia (`BtnTabDataBlocks`, `TabDataBlocksPanel`, `DbEditorOverlay`, `DbFieldEditorOverlay`) tồn tại đủ control `x:Name`; `ApplySafeAreaInsets` phủ cả panel & overlay DB đủ 4 cạnh; `OnThemeChanged` & `RefreshDbLiveValuesInPlace` tồn tại trên cả 2 nền tảng; 100% khóa `Str.Plc.TabDb`/`Str.Plc.Db*` khớp 1:1 giữa `Strings.vi.json` & `Strings.en.json` và được Avalonia đọc qua `LocalizationManager.Get`. |
| `S41` | Parity tĩnh WPF ↔ Avalonia: Diagnostics `[E-DB-xxx]` & Tap-to-Jump (`R3`) | Audit tĩnh `PlcLadderEditorControl.Tables.cs` (`CompileCurrentProgram`, `JumpToDiagnostic`) và `PlcLadderView.axaml.cs` (`RenderDiagnostics`). | Xác nhận cả 2 nền tảng đọc `PlcDiagnostic.Code` để hiển thị `[Code]`, cả 2 nền tảng gắn click/tap điều hướng cho **MỌI** dòng chẩn đoán (không chỉ `E-DB-*`), và đều có nhánh chuyển tab Data Blocks khi mã là `E-DB-*` (`NetworkNumber <= 0`). |
| `S42` | Parity tĩnh WPF ↔ Avalonia: Core-First Mutation & Suggestions (`R4`) | Audit tĩnh các tệp UI WPF (`PlcLadderEditorControl.DataBlocks.cs`, `.xaml.cs`, `PlcDataBlockDialog.xaml.cs`) và Avalonia (`PlcLadderView.DataBlocks.cs`, `.axaml.cs`). | Xác nhận cả Autocomplete WPF lẫn `BuildQuickTagAndConstChips` Avalonia đều gọi `PlcDataBlockEditorService.EnumerateDbMemberSuggestions(...)`, và mọi đột biến tạo/sửa/xóa/đổi tên/đổi chế độ DB từ UI đều đi qua `PlcDataBlockEditorService` (không tự tính offset hay tự viết lại tham chiếu rời rạc trên UI). |
| `S43` | Core `EnumerateDbMemberSuggestions` (`R4`) | Chương trình có 2 Global DB (`%DB2` và `%DB5`) với các trường `Bool`, `Int`, `Time`, `Real`. Gọi `EnumerateDbMemberSuggestions(program, null)`, `("Bool")`, `("Time")`. | Trả đúng dạng `"DbName".Field`, thứ tự xác định (`DbNumber` tăng dần → thứ tự trường trong nhóm ưu tiên), lọc/đẩy đúng kiểu chân lên đầu khi truyền `pinType`. |
| `S44` | Khóa độ phủ setter `MutationVersion++` trên model đang chạy | Nạp 1 chương trình đang chạy trên `PlcRuntimeEngine`, chạy warm-up để nạp `_operandCache`; lần lượt sửa trực tiếp `IsOptimized`, `ByteOffset`, `BitOffset`, `Name`, `Number`, `DataType` trên chính model đang chạy và gọi `ExecuteScanCycle` ngay vòng kế tiếp. | Mỗi thay đổi thuộc tính đều làm `_operandCache` tự vô hiệu tức thì ở vòng quét kế tiếp và phản ánh ngay kết quả phân giải/thực thi mới (không giữ giá trị cache cũ). |
| `S45` | Core Guard Instance DB (`BH-09`) | Tạo `PlcDataBlock` có `Kind == PlcDataBlockKind.Instance` kèm field sẵn có và các tham chiếu trên Graph/Watch/Force/Tag; gọi lần lượt đủ **8 hàm đột biến** (`RenameDataBlock`, `RenumberDataBlock`, `SetOptimizedMode`, `DeleteDataBlock`, `AddField`, `RenameField`, `UpdateField`, `DeleteField`). | Mọi hàm trả đúng giá trị thất bại (`0` / `false` / ném `ArgumentException` ở `AddField`), model & tham chiếu không đổi 100%, `MutationVersion` / `StructureVersion` / `ComputeLocalMutationStamp()` giữ nguyên. |
| `S46` | Core Chống trùng `%DBn` với Instance DB trong `DataBlocks` (`BH-02`) | Chương trình chỉ khai báo Instance DB `%DB1` trong `program.DataBlocks` (không có trong `Tags`/`Networks`); gọi `TryAllocateNextGlobalDbNumber`, `ValidateDataBlock(..., 1, ...)` và `RenumberDataBlock` đổi Global DB `%DB2` sang `%DB1`. | `TryAllocateNextGlobalDbNumber` bỏ qua `%DB1` và cấp `%DB2`; `ValidateDataBlock` trả `IsValid = false` (`Str.Plc.DbErrNumberDuplicate`); `RenumberDataBlock` từ chối (ném `ArgumentException`) và giữ nguyên `%DB2`. |

---

## 6. Danh sách điểm cần xác nhận trước khi code (`[VERIFY-01]`..`[VERIFY-10]`)

> **Vết kiểm toán (Audit Trail):** Toàn bộ 10 mục `[VERIFY-01]`..`[VERIFY-10]` giữ nguyên văn bối cảnh khảo sát và 2 phương án A/B từ `D:\APPS\FEAT002_UI_Survey_Report.md`, đã được Chủ dự án chốt Phương án A ngày `2026-12-06` kèm 4 tinh chỉnh `R1`–`R4`.

- **`[VERIFY-01]` (`V-a`) DB Editor là TAB mới trong màn hình PLC hay DIALOG mở từ toolbar/context-menu?**
  - *Bối cảnh / Hiện trạng mã nguồn:* Cả WPF (`PlcLadderEditorControl.xaml:104-158`) lẫn Avalonia (`PlcLadderView.axaml:119-137`) đều dùng kiến trúc Tab cho bảng (`PLC Tags`, `Watch`, `Force`) để xem Live Monitor Value đồng thời khi CPU đang RUN mà không khóa thao tác `Compile`/`Download`/`RUN`/`STOP` hay `Undo`/`Redo` trên toolbar chung.
  - *Phương án A (Đề xuất):* **TAB mới** (`Data Blocks`) ngay trong thanh chế độ của cả WPF (`RbTabDataBlocks`, cạnh `PLC Tags`) và Avalonia (`BtnTabDataBlocks`, cạnh `PLC Tags`), dùng bố cục master-detail (danh sách DB bên trái/trên + bảng `Fields` bên phải/dưới), kèm nút tạo nhanh `+ DB` (và modal nhỏ nhập tên/số DB khi tạo mới).
  - *Phương án B:* **DIALOG modal** mở từ nút trên toolbar (trên Avalonia là overlay toàn màn hình).
  - *Quyết định đã chốt:* **`[x] Phương án A (Đã chốt — Chủ dự án — 2026-12-06)`**

- **`[VERIFY-02]` (`V-b`) Tái sử dụng/mở rộng `PlcCallOptionsDialog` hay tạo dialog mới `PlcDataBlockDialog`?**
  - *Bối cảnh / Hiện trạng mã nguồn:* `PlcCallOptionsDialog` (`WiringSim\UI\Dialogs\PlcCallOptionsDialog.xaml.cs:18-39`, `108` dòng) gắn cứng với `instructionSymbol`, radio `Automatic/Manual` cho Instance DB, và được `App.xaml.cs:617-620` self-test trực tiếp constructor 3 tham số.
  - *Phương án A (Đề xuất):* **Tạo dialog mới `PlcDataBlockDialog`** (WPF) và **overlay tương đương** (Avalonia) cho thao tác tạo/cấu hình Global DB (`Number`, `Name`, `IsOptimized`), **giữ nguyên `PlcCallOptionsDialog`** cho Instance DB của lệnh `TON`/`CTU`/`FB`.
  - *Phương án B:* Mở rộng `PlcCallOptionsDialog` bằng cờ mode `Global` / `Instance`.
  - *Quyết định đã chốt:* **`[x] Phương án A (Đã chốt — Chủ dự án — 2026-12-06)`**

- **`[VERIFY-03]` (`V-c`) Phạm vi quản lý: chỉ Global DB hay cho mở xem Instance DB ở chế độ chỉ đọc?**
  - *Bối cảnh / Hiện trạng mã nguồn:* Instance DB hiện nằm phân tán giữa `DataBlocks` (`Kind == Instance`) và `Tags`/`Networks` (`GetAllDataBlocks()`). Người học cần thấy số `%DB1` đã bị `IEC_Timer_0_DB` chiếm để tránh gây `E-DB-003`.
  - *Phương án A (Đề xuất):* **Cho phép tạo/sửa/xóa Global DB**, đồng thời hiển thị danh sách **Instance DB** (đọc từ `DataBlocks` loại `Instance` + `GetAllDataBlocks()` legacy) ở chế độ **chỉ đọc** (hiện tên, `%DBn`, kiểu Timer/Counter/FB, các thành viên chuẩn như `IN`/`PT`/`Q`/`ET`, cấm sửa cấu trúc/xóa tay vì do lệnh/FB sở hữu).
  - *Phương án B:* Chỉ hiển thị và quản lý Global DB (`Kind == Global`); ẩn hoàn toàn Instance DB khỏi DB Editor.
  - *Quyết định đã chốt:* **`[x] Phương án A (Đã chốt — Chủ dự án — 2026-12-06 — kèm tinh chỉnh R1: 1 helper Core duy nhất hợp nhất 2 nguồn & khử trùng theo %DBn)`**

- **`[VERIFY-04]` (`V-d`) Toggle `IsOptimized` (`false → true`) khi DB đang có toán hạng offset tuyệt đối (`%DBn.DBW0`...) → cảnh báo hay chặn?**
  - *Bối cảnh / Hiện trạng mã nguồn:* `OperandResolver` phát `E-DB-001` tại `PlcValueAndOperandResolver.cs:748, 1026, 1304` khi truy cập offset tuyệt đối vào DB `IsOptimized == true`.
  - *Phương án A (Đề xuất):* **Cảnh báo rõ kèm danh sách vị trí đang dùng offset tuyệt đối và cho phép xác nhận chuyển** (nếu người dùng vẫn chuyển sang `Optimized`, lần `Compile` kế tiếp compiler sẽ phát đúng mã **`E-DB-001`** để người học thấy lỗi chuẩn S7-1200 và tự sửa sang truy cập biểu tượng `"DB".Field`).
  - *Phương án B:* **Chặn cứng** không cho bật `IsOptimized = true` cho đến khi người dùng xóa/sửa hết mọi toán hạng `%DBn.DB...`.
  - *Quyết định đã chốt:* **`[x] Phương án A (Đã chốt — Chủ dự án — 2026-12-06)`**

- **`[VERIFY-05]` (`V-e`) Xóa / đổi tên DB (hoặc trường) đang được Network / Watch / Force sử dụng → chặn cứng hay cảnh báo mềm / tự lan truyền?**
  - *Bối cảnh / Hiện trạng mã nguồn:* `RenameTagEverywhere` (`PlcLadderModels.cs:1078`) đã thiết lập UX tự lan truyền đổi tên; xóa DB mồ côi sẽ báo `E-DB-002`/`E-OP-001` lúc biên dịch (riêng `%DBn.DBW0` rơi về legacy raw DB).
  - *Phương án A (Đề xuất):* **Tách 2 hành vi chuẩn TIA Portal:** (1) Đổi tên DB / đổi tên Field / đổi số `%DBn`: tự động **lan truyền (refactor)** toàn bộ tham chiếu trong `Networks`, `AdditionalBlocks`, `WatchEntries`, `ForceEntries`, `Tags` sau khi kiểm tra không trùng; (2) Xóa DB / xóa Field đang được dùng: hiện **cảnh báo kèm số lượng & danh sách vị trí tham chiếu**, cho chọn *Hủy* hoặc *Vẫn xóa*.
  - *Phương án B:* **Chặn cứng** không cho xóa (và/hoặc không cho đổi số DB) khi còn bất kỳ tham chiếu nào.
  - *Quyết định đã chốt:* **`[x] Phương án A (Đã chốt — Chủ dự án — 2026-12-06 — kèm ràng buộc S1: lan truyền bắt buộc gọi IncrementStructureVersion + _localMutationVersion++)`**

- **`[VERIFY-06]` (`V-f`) `ByteOffset` / `BitOffset` chỉnh tay hay tự sinh khi chuyển Non-optimized ↔ Optimized?**
  - *Bối cảnh / Hiện trạng mã nguồn:* `PlcDbField` đã có sẵn `int? ByteOffset` & `int? BitOffset` (`PlcDataBlockModels.cs:50-60`) kèm `API-F3`, và `OperandResolver.ComputeNonOptimizedFieldOffset` (`PlcValueAndOperandResolver.cs:1182-1249`) thực hiện tự sinh gói bit Bool + căn lề 2 byte.
  - *Phương án A (Đề xuất):* **Tự sinh tự động theo chuẩn S7-1200 làm mặc định** khi ở chế độ Non-optimized; cho phép **chỉnh tay (override) có kiểm tra biên `0..255` & chồng lấn** trên DB Non-optimized; khi bật `Optimized = true` thì ẩn cột Offset.
  - *Phương án B:* **Chỉ tự sinh tự động (chỉ đọc)** theo thứ tự trường — không cho nhập tay `ByteOffset`/`BitOffset` trên UI ở `FEAT-002`.
  - *Quyết định đã chốt:* **`[x] Phương án A (Đã chốt — Chủ dự án — 2026-12-06 — kèm tinh chỉnh R2: khi bật IsOptimized = true GIỮ nguyên ByteOffset/BitOffset không xóa null, bỏ qua khi phân giải và ẩn cột Offset)`**

- **`[VERIFY-07]` (`V-g`) Bề mặt chẩn đoán (`Compile` Diagnostics) trên WPF & Avalonia có hiển thị `PlcDiagnostic.Code` (`[E-DB-001..003]`) và hỗ trợ click nhảy sang DB Editor không?**
  - *Bối cảnh / Hiện trạng mã nguồn:* WPF `PlcLadderEditorControl.Tables.cs:1318, 1417` và Avalonia `PlcLadderView.axaml.cs:536` hiện đều bỏ qua `PlcDiagnostic.Code`; `E-DB-003` phát với `NetworkNumber = 0`; Avalonia chưa có tap-to-jump.
  - *Phương án A (Đề xuất):* **Có:** tiền tố hóa `[E-DB-xxx]` khi `diag.Code` khác rỗng trên cả WPF (`CompileCurrentProgram`) và Avalonia (`RenderDiagnostics`), đồng thời mở rộng `JumpToDiagnostic` (WPF) chuyển sang tab DB khi `Code` thuộc nhóm `E-DB-*` và `NetworkNumber == 0`.
  - *Phương án B:* Giữ nguyên hiển thị Diagnostics hiện tại (chỉ `Message`), không chạm `PlcLadderEditorControl.Tables.cs` hay `RenderDiagnostics` trong `FEAT-002`.
  - *Quyết định đã chốt:* **`[x] Phương án A (Đã chốt — Chủ dự án — 2026-12-06 — kèm tinh chỉnh R3: Avalonia thêm tap-to-jump cho MỌI dòng RenderDiagnostics, parity đầy đủ với JumpToDiagnostic của WPF)`**

- **`[VERIFY-08]` (`V-h`) Autocomplete (WPF) và Quick Tag Picker Chips (Avalonia) có bổ sung gợi ý trường Global DB (`"DBName".Field`) trong `FEAT-002` không?**
  - *Bối cảnh / Hiện trạng mã nguồn:* WPF autocomplete (`PlcLadderEditorControl.xaml.cs:3823, 3945, 3987`) chỉ gọi `GetAllDataBlocks()` (chưa bao gồm `DataBlocks`), còn Avalonia `BuildQuickTagAndConstChips` (`PlcLadderView.axaml.cs:2888-2921`) chỉ nạp `Tags` + `System/Clock` + 8 hằng cứng (`0` DB members).
  - *Phương án A (Đề xuất):* **Có:** mở rộng autocomplete WPF và `BuildQuickTagAndConstChips()` Avalonia để liệt kê các trường `"DbName".Field` từ `DraftProgram.DataBlocks` (lọc/ưu tiên theo kiểu chân).
  - *Phương án B:* Chưa tích hợp vào autocomplete/picker ở `FEAT-002`; người dùng gõ tay `"DbName".Field` như hiện nay.
  - *Quyết định đã chốt:* **`[x] Phương án A (Đã chốt — Chủ dự án — 2026-12-06 — kèm tinh chỉnh R4: tập trung sinh gợi ý tại Core EnumerateDbMemberSuggestions & cập nhật GetAllDataBlocks() phủ DataBlocks)`**

- **`[VERIFY-09]` (`V-i`) Chiến lược Localization cho UI DB Editor mới trên Avalonia (`PlcLadderView`)?**
  - *Bối cảnh / Hiện trạng mã nguồn:* Avalonia `PlcLadderView.axaml.cs:14, 157-158, 3253-3269` đã `using WiringSim.Core.Services` và lắng nghe `LocalizationManager.LanguageChanged`, nhưng chưa từng gọi `Str.Plc.*` (dùng ternary `isVi ? ... : ...`).
  - *Phương án A (Đề xuất):* **Dùng chung `LocalizationManager.Get("Str.Plc.Db*")`** đọc từ `Strings.vi.json` / `Strings.en.json` cho toàn bộ phần DB Editor mới trên cả WPF và Avalonia (đảm bảo 100% parity từ vựng, 1 nguồn sự thật).
  - *Phương án B:* Giữ kiểu ternary `isVi ? "..." : "..."` inline trên Avalonia cho khớp phần còn lại của `PlcLadderView.axaml.cs:3253-3269`.
  - *Quyết định đã chốt:* **`[x] Phương án A (Đã chốt — Chủ dự án — 2026-12-06 — ghi nhận phần chuỗi cũ ngoài DB Editor vào DEV-09)`**

- **`[VERIFY-10]` (`V-j`) Hiển thị cột giá trị `Monitor Value` Live (cập nhật tại chỗ Zero-rebuild) cho từng trường Global DB trên cả 2 nền tảng?**
  - *Bối cảnh / Hiện trạng mã nguồn:* WPF có `RefreshTagLiveValuesInPlace` (`Tables.cs:328`, 10 Hz), Avalonia có `RefreshTagsLiveValuesInPlace` (`:3162`, 20 Hz) và **Avalonia không có Watch Table** nên cột live trong DB Editor đặc biệt cần thiết cho parity Mobile.
  - *Phương án A (Đề xuất):* **Có:** hiển thị giá trị thực thời của trường Global DB khi CPU RUN / Online Monitoring thông qua `PlcRuntimeEngine.ReadWatchFormatted` (`API-F2`), cập nhật tại chỗ không dựng lại Visual Tree (10 Hz trên WPF, 20 Hz trên Avalonia).
  - *Phương án B:* Chỉ hiển thị cấu hình tĩnh (`InitialValue`, `Retain`, `Offset`); người dùng theo dõi giá trị qua Watch Table (WPF).
  - *Quyết định đã chốt:* **`[x] Phương án A (Đã chốt — Chủ dự án — 2026-12-06)`**

---

## 7. Ma trận truy vết (`REQ → BH → S`)

| Mã Yêu cầu (`REQ`) | Các hành vi (`BH`) | Các kịch bản kiểm thử (`S`) |
|---|---|---|
| `REQ-01` (`PlcDataBlockEditorService` Core) | `BH-01`, `BH-02`, `BH-03`, `BH-04`, `BH-05`, `BH-06`, `BH-07`, `BH-08`, `BH-09`, `BH-16`, `BH-17`, `BH-18` | `S31`, `S32`, `S33`, `S34`, `S35`, `S36`, `S37`, `S38`, `S39`, `S44`, `S45` (`BH-09`), `S46` (`BH-02`) |
| `REQ-02` (Tab Data Blocks WPF) | `BH-09`, `BH-10`, `BH-12`, `BH-16`, `BH-18` | `S38`, `S39`, `S40`, `S42` |
| `REQ-03` (Tab Data Blocks Avalonia + Safe Area 4 cạnh) | `BH-09`, `BH-11`, `BH-12`, `BH-16`, `BH-18` | `S38`, `S39`, `S40`, `S42` |
| `REQ-04` (`R3`: Diagnostics `[E-DB-xxx]` + Tap-to-Jump toàn diện) | `BH-13` | `S41` |
| `REQ-05` (`R4`: `EnumerateDbMemberSuggestions` + `GetAllDataBlocks`) | `BH-14` | `S37`, `S42`, `S43` |
| `REQ-06` (`Str.Plc.TabDb` / `Str.Plc.Db*` `vi`/`en` dùng chung) | `BH-15` | `S40` |

---

## 8. Ngân sách hiệu năng & Cấp phát bộ nhớ (Performance & Allocation Budget)

Đối chiếu [00_PROJECT_INVARIANTS.md §4](./00_PROJECT_INVARIANTS.md):

| Đường nóng / Tác vụ | Ngân sách cấp phát (Allocation Budget) | Ngân sách thời gian / FPS | Cách đo kiểm chứng |
|---|---|---|---|
| **Vòng quét PLC (`ExecuteScanCycle`, `CollectLiveOverlay = false`)** | **`0 B / scan`** sau warm-up (bảo toàn 100% hồi quy `S30` của `FEAT-001`) | `< 0,5 ms / scan` trên mạch 10 Network chuẩn | Ràng buộc hồi quy: chạy lại `S30` trong `PlcS71200FidelityP0Tests.cs` bắt buộc `TotalAlloc = 0 B` |
| **Làm mới `Monitor Value` Live trên DB Editor (WPF 10 Hz / Avalonia 20 Hz)** | **Không dựng lại Visual Tree**; chỉ gán `TextBlock.Text`/`Foreground` khi giá trị đổi (bỏ qua khi ô nhập đang focus hoặc overlay đang mở) | Duy trì mượt **60–120 FPS** toàn cửa sổ | Audit tĩnh `S40` kiểm tra tồn tại `RefreshDbLiveValuesInPlace` riêng tách khỏi `RenderDataBlockTab` / `RebuildDataBlocksUi` |
| **Các helper on-demand (`EnumerateDbMemberSuggestions`, `FindUsages`, `ComputeNonOptimizedLayout`, `GetReadOnlyInstanceDataBlocks`)** | Cấp phát danh sách theo thao tác người dùng (cold path — **tuyệt đối KHÔNG nằm trên đường nóng `ExecuteScanCycle`**) | `< 5 ms` mỗi thao tác mở picker / validate / đổi tên | Rà soát mã nguồn & kiểm chứng `S30` hồi quy vẫn đạt `0 B/scan` |

---

## 9. Sổ lệch chuẩn có kiểm soát (`DEV-01`..`DEV-09`)

Kế thừa đầy đủ `DEV-01`..`DEV-08` đã phê duyệt trong [FEAT-001-S71200-Fidelity-P0.md §Phụ lục A.1](./FEAT-001-S71200-Fidelity-P0.md) và bổ sung:

| Mã | Nội dung lệch chuẩn / Nợ kỹ thuật | Lý do kỹ thuật / Tương thích ngược | Phạm vi & Kế hoạch về sau |
|---|---|---|---|
| `DEV-01`..`DEV-08` | *(Kế thừa nguyên vẹn từ `FEAT-001 v1.3` — không thay đổi)* | Bảo toàn tương thích ngược lõi S7-1200 P0 và 122 kiểm thử nền. | Tiếp tục duy trì theo `FEAT-001 v1.3`. |
| `DEV-09` | Các chuỗi giao diện Avalonia hiện hữu **ngoài phạm vi DB Editor** trong `PlcLadderView.axaml.cs:3253-3269` vẫn giữ kiểu ternary inline `isVi ? "..." : "..."`, trong khi toàn bộ phần DB Editor mới của Avalonia dùng chung `LocalizationManager.Get("Str.Plc.Db*")` đọc từ `Strings.vi.json` / `Strings.en.json`. | Tránh phình phạm vi sửa hàng chục chuỗi cũ không liên quan trong `PlcLadderView.axaml.cs` (`3.270` dòng), đồng thời bảo đảm 100% parity từ vựng cho tính năng mới (`FEAT-002`). **Đây là nợ kỹ thuật tầng UI, KHÔNG phải lệch chuẩn mô phỏng PLC.** | Có thể gom chuyển đổi nốt chuỗi cũ của `PlcLadderView` sang `Str.Plc.*` trong một đợt dọn UI riêng sau `FEAT-002`. |

---

## 10. Khối ký chốt chủ dự án, Cổng kiểm duyệt & Changelog

### 10.1. Bảng ký chốt `[VERIFY-01]`..`[VERIFY-10]`

| Mã | Phương án chốt | Người chốt | Ngày chốt | Ghi chú tích hợp tinh chỉnh `R1`–`R4` & ràng buộc `S1`–`S2` |
|---|---|---|---|---|
| `[VERIFY-01]` (`V-a`) | `A (Đã chốt)` | Chủ dự án | 2026-12-06 | Tab `Data Blocks` mới cạnh `PLC Tags` ở cả WPF & Avalonia (master-detail + modal/overlay tạo DB) |
| `[VERIFY-02]` (`V-b`) | `A (Đã chốt)` | Chủ dự án | 2026-12-06 | Tạo mới `PlcDataBlockDialog` (WPF) + overlay riêng (Avalonia); giữ nguyên `PlcCallOptionsDialog` |
| `[VERIFY-03]` (`V-c`) | `A (Đã chốt)` | Chủ dự án | 2026-12-06 | **`R1`:** Tạo/sửa/xóa Global DB + 1 helper Core duy nhất hợp nhất Instance DB chỉ đọc (khử trùng `%DBn`) |
| `[VERIFY-04]` (`V-d`) | `A (Đã chốt)` | Chủ dự án | 2026-12-06 | Bật `IsOptimized` khi còn offset tuyệt đối → cảnh báo danh sách vị trí & cho xác nhận (compiler phát `E-DB-001`) |
| `[VERIFY-05]` (`V-e`) | `A (Đã chốt)` | Chủ dự án | 2026-12-06 | **`S1`:** Đổi tên/số tự lan truyền kèm `IncrementStructureVersion` + `_localMutationVersion++`; Xóa đang dùng → cảnh báo & cho chọn |
| `[VERIFY-06]` (`V-f`) | `A (Đã chốt)` | Chủ dự án | 2026-12-06 | **`R2`:** Non-optimized tự sinh offset + cho chỉnh tay kiểm biên `0..255` & chống chồng lấn; bật `IsOptimized` GIỮ nguyên `ByteOffset`/`BitOffset` (không null), bỏ qua khi phân giải & ẩn cột |
| `[VERIFY-07]` (`V-g`) | `A (Đã chốt)` | Chủ dự án | 2026-12-06 | **`R3`:** Hiện `[Code]` ở cả 2 UI + Avalonia thêm tap-to-jump cho **MỌI** dòng `RenderDiagnostics` (parity đầy đủ với WPF `JumpToDiagnostic`) |
| `[VERIFY-08]` (`V-h`) | `A (Đã chốt)` | Chủ dự án | 2026-12-06 | **`R4`:** Tập trung gợi ý tại `Core EnumerateDbMemberSuggestions(program, pinType)` + cập nhật `GetAllDataBlocks()` phủ `DataBlocks` |
| `[VERIFY-09]` (`V-i`) | `A (Đã chốt)` | Chủ dự án | 2026-12-06 | Avalonia DB Editor dùng chung `LocalizationManager.Get("Str.Plc.Db*")` với WPF; chuỗi cũ ghi nhận tại `DEV-09` |
| `[VERIFY-10]` (`V-j`) | `A (Đã chốt)` | Chủ dự án | 2026-12-06 | Cột `Monitor Value` Live cập nhật tại chỗ không rebuild Visual Tree (10 Hz WPF / 20 Hz Avalonia) |
| `v1.1` *(B1-Fix)* | Da xac nhan v1.1 - Chu du an (2026-12-10); Lop 4 dong thuan: Gemini Web (2026-12-09), Qwen Web (2026-12-10) | Chu du an | 2026-12-10 | Guard tầng Core trên 8 hàm đột biến cho Instance DB (`BH-09`, `S45`), xác nhận thực nghiệm nhánh (a) chống trùng `%DBn` (`BH-02`, `S46`), nâng projection `122 + 16 = 138` |
| `v1.2` *(Batch B2)* | Đã xác nhận v1.2 — Chủ dự án (2026-12-12); Lớp 4 đồng thuận: Gemini Web, DeepSeek (2026-12-12) | Chủ dự án | 2026-12-12 | Hoàn tất 11 tệp UI WPF ↔ Avalonia (`BH-06`..`BH-16`), bổ sung 3 `[Fact]` parity tĩnh `S40..S42`, cổng xanh `138/138 Passed` (`S30 = 0 B`), chuyển trạng thái `IMPLEMENTED` & ratchet `00_PROJECT_INVARIANTS.md v1.3` |

### 10.2. Cổng kiểm duyệt bắt buộc trước khi lập trình (`G1..G4`)

- `[x] G1` — Chủ dự án đã chốt Phương án A cho toàn bộ 10 mục `[VERIFY-01]`..`[VERIFY-10]` kèm tinh chỉnh `R1`–`R4` và ràng buộc kiểm thử `S1`–`S2` (`2026-12-06`).
- `[x] G2` — Đã chạy kiểm chứng mã nguồn thật (chỉ đọc, `2026-12-06`):
  - `(a)` Xác minh đủ `18/18` tệp Allowlist (§4.3): `6` tệp `CREATE` đều chưa tồn tại (`MISSING`), `12` tệp `MODIFY` đều tồn tại đúng đường dẫn & số dòng; `0` tệp `WiringSim.Android`.
  - `(b)` Đối chiếu giao với `10` tệp Allowlist `FEAT-001`: giao đúng `3` tệp Core (`PlcDataBlockModels.cs`, `PlcLadderModels.cs`, `PlcValueAndOperandResolver.cs`) — quy tắc **Single-Active-FEAT thỏa 100%** (`FEAT-001 = v1.3 IMPLEMENTED` @ `5d9d17b`, nền `122/122`).
  - `(c)` Grep toàn Solution (`.cs`/`.xaml`/`.axaml`): **`0` trùng tên** cho `PlcDataBlockEditorService`, `PlcDataBlockDialog`, `EnumerateDbMemberSuggestions`.
  - `(d)` Grep `Strings.vi.json` & `Strings.en.json`: **`0` khóa** `Str.Plc.TabDb` / `Str.Plc.Db*` hiện hữu (thêm mới hoàn toàn sạch).
- `[x] G3` — Đã rà soát bộ kiểm thử hồi quy (chỉ đọc, `2026-12-06`):
  - `(a)` Grep `WiringSim.Tests\*.cs`: **`0` trùng tên** cho `S31`..`S44`; tệp `WiringSim.Tests/PlcDataBlockEditorTests.cs` chưa tồn tại.
  - `(b)` Đối chiếu `specs/00_PROJECT_INVARIANTS.md` (`v1.2`) và `specs/FEAT-001-S71200-Fidelity-P0.md` (`v1.3`): nền kiểm thử hiện hành xác nhận **`122/122` xUnit cases Passed** (`87` nền cũ + `35` từ `S01..S30`), dự kiến sau merge `FEAT-002`: **`122 + 14 = 136`** xUnit cases.
- `[x] G4` — `File Allowlist` 18 tệp khóa chính thức; Chủ dự án ký xác nhận ngày `2026-12-06` chuyển trạng thái `IN_REVIEW → APPROVED`.

### 10.3. Changelog (`FEAT-002-DataBlock-Editor-UI.md`)

- **`v1.2` (`2026-12-10` — Đã được Chủ dự án ký xác nhận ngày `2026-12-12` tại §10.1):** Hoàn tất **Batch B2** và chuyển trạng thái đặc tả sang **`IMPLEMENTED`**:
  - **11 tệp UI (parity WPF ↔ Avalonia, `0` tệp Core, `0` tệp Android):**
    - **WPF (`7` tệp):** `SharedControls.xaml` (`Icon.DataBlocks`), `PlcLadderEditorControl.xaml` (`RbTabDataBlocks`, `DataBlockTableContainer`), `PlcLadderEditorControl.DataBlocks.cs` (master-detail, Instance DB read-only `BH-09`, cảnh báo `FindAbsoluteOffsetUsages`/`FindDataBlockUsages`/`FindFieldUsages` `BH-06`/`BH-07`, chỉnh tay `ByteOffset`/`BitOffset` khi Non-optimized & ẩn khi Optimized `BH-08`, Live Monitor 10 Hz `RefreshDbLiveValuesInPlace` `BH-12`, Undo/Redo dương không sinh bản ghi giả `BH-16`), `PlcDataBlockDialog.xaml/.xaml.cs`, `PlcLadderEditorControl.xaml.cs` (`OnThemeChanged`, `EnumerateDbMemberSuggestions` `R4`), `PlcLadderEditorControl.Tables.cs` (`[Code]` + `JumpToDiagnostic` `R3`).
    - **Avalonia (`4` tệp):** `AppIcons.axaml` (`Icon.PlcDb`), `PlcLadderView.axaml` (`BtnTabDataBlocks`, `TabDataBlocksPanel`, `DbEditorOverlay`, `DbFieldEditorOverlay`, `DbConfirmOverlay`), `PlcLadderView.DataBlocks.cs` (parity đầy đủ `BH-04`..`BH-16`, Live Monitor 20 Hz `RefreshDbLiveValuesInPlace`, localization qua `LocalizationManager.Get("Str.Plc.TabDb"/"Str.Plc.Db*")`), `PlcLadderView.axaml.cs` (`ShowTab(3)`, `ApplySafeAreaInsets` đủ 4 cạnh, `OnThemeChanged`, `OnUndoClick`/`OnRedoClick`, `RenderDiagnostics` tap-to-jump mọi dòng `R3`, `BuildQuickTagAndConstChips` `R4`, giữ nguyên chuỗi cũ tại `:3318-3334` theo `DEV-09`).
  - **Kiểm thử & Cổng nghiệm thu:** Bổ sung đúng **3 `[Fact]` parity tĩnh `S40..S42`** vào `WiringSim.Tests/PlcDataBlockEditorTests.cs` (đủ `16 [Fact]` cho `FEAT-002`); `dotnet build WiringSim.sln --no-restore -m:1 -v minimal` đạt **`0 Error / 0 C# Warning`** (+ 2 cảnh báo đóng gói Android `XA0141` của `SkiaSharp.NativeAssets.Android 2.88.9`); `dotnet test` đạt **`138/138 Passed`** (`0 Failed`, `0 Skipped`); **`S30 TotalAlloc = 0 B (0,000 B/scan) | 0,0157 ms/scan`**. Đã nâng mốc nền ratchet tại `specs/00_PROJECT_INVARIANTS.md` lên **`v1.3` (`138/138`)**.
- **`v1.1` (`2026-12-08` — Đã được Chủ dự án ký xác nhận ngày `2026-12-10` tại §10.1):** Bản vá `B1-Fix` theo kết quả 2 lượt audit độc lập Batch B1 (Lớp 3: Qwen 3.6-35B-A3B & Nemotron 3 Ultra; đồng thuận Lớp 1 Gemini Web + Qwen Web; kết luận Lớp 2 Nemotron 3.5 Super):
  - **Chốt nhánh (a) cho `CollectUsedDbNumbers` (`PlcDataBlockEditorService.cs:104-109`):** Vòng lặp duyệt `program.DataBlocks` KHÔNG lọc `Kind` (thu đủ cả `Global` và `Instance` đúng theo `BH-02`). Kiểm chứng thực nghiệm bằng test mới `S46` chạy PASS ngay (`1/1 Passed`) trước khi chỉnh sửa mã nguồn Core → giữ nguyên `CollectUsedDbNumbers`, không áp dụng khuyến nghị lọc `Kind == Global` vì ngược `BH-02` và gây `E-DB-003`.
  - **Bổ sung guard cứng ở tầng Core khi `db.Kind == PlcDataBlockKind.Instance` trên đủ 8 hàm đột biến (`BH-09`, `S45`):** `RenameDataBlock` (`:489`, trả `0`), `RenumberDataBlock` (`:544`, trả `0`), `SetOptimizedMode` (`:593`, trả `false` — hàm thứ 8), `DeleteDataBlock` (`:610`, trả `false`), `AddField` (`:625`, ném `ArgumentException` theo đường thất bại sẵn có và giữ nguyên chữ ký `public static PlcDbField AddField(...)`), `RenameField` (`:659`, trả `0`), `UpdateField` (`:714`, trả `false`), `DeleteField` (`:764`, trả `false`). Guard trả sớm trước mọi validate/đột biến, không bump `MutationVersion`/`StructureVersion`/`_localMutationVersion`, không phát sinh lan truyền tham chiếu.
  - **Cập nhật Ma trận kiểm thử & Truy vết:** Đăng ký `S45` (`BH-09`), `S46` (`BH-02`) tại §5 và §7; cập nhật Baseline Projection sau merge từ `122 + 14 = 136` lên **`122 + 16 = 138` xUnit cases** (cổng B1-Fix đạt `135/135 Passed`, `0 Error / 0 C# Warning`, `S30 TotalAlloc = 0 B`). Giữ nguyên `Status: APPROVED` (Batch B2 chưa triển khai).
  - *Ghi chú tương thích:* `PlcDbMemberDescriptor` (`PlcLadderModels.cs:85`) là kiểu phần tử bắt buộc của `PlcReadOnlyInstanceDbInfo.Members` (§4.2.A) — không phải API mới, không cần đăng ký bổ sung.
- **`v1.0` (`2026-12-06`):** Khởi tạo đặc tả ở trạng thái `IN_REVIEW` tuân thủ đầy đủ 10 mục của `TEMPLATE_FEATURE_SPEC.md v1.1` và `00_PROJECT_INVARIANTS.md v1.2`; khóa chốt `G1` (`[VERIFY-01]`..`[VERIFY-10]` Phương án A + tinh chỉnh `R1`–`R4` + ràng buộc `S1`–`S2`), hoàn tất kiểm chứng chỉ đọc cổng `G2` và `G3`.
  - `2026-12-06`: Chủ dự án ký G4 → `APPROVED`; Allowlist 18 tệp khóa; không đổi nội dung kỹ thuật.
