Canary UTF-8: » ← %DB

# 00 — Quy Tắc Bất Biến Của Dự Án WiringSim (Project Invariants)

- **Phiên bản (Version):** `v1.11`
- **Ngày cập nhật:** `2026-12-25`
- **Phạm vi áp dụng:** Toàn bộ đặc tả `specs/FEAT-*.md` và mọi lượt triển khai trong quy trình **Spec-Driven Development (SDD)** của **WiringSim**.

> Tài liệu này là **hiến pháp kỹ thuật (Project Invariants)** của WiringSim. Mọi thay đổi mã nguồn không được phép vi phạm bất kỳ quy tắc nào dưới đây trừ khi được ghi nhận tường minh vào **Sổ lệch chuẩn (`DEV-xx`)** của đặc tả tính năng và có phê duyệt từ chủ dự án.

---

## 1. Kiến trúc 4 tầng bắt buộc

Dự án WiringSim tổ chức theo kiến trúc 4 tầng độc lập rõ ràng:

| Tầng | Project | Target Framework | Vai trò & Ràng buộc |
|---|---|---|---|
| **Tầng 1 — Core** | `WiringSim.Core` | `net10.0` | Toàn bộ mô hình mạch điện, mô phỏng dòng điện, bộ biên dịch/thực thi PLC (`PlcProgramCompiler`, `PlcRuntimeEngine`, `LadderGraphEditorService`, `LadderGraphLayoutEngine`, `LadderBranchCloseService` *(đã tồn tại từ PLC Branch Đợt 1, commit `c9413bb`)*, `OperandResolver`), tuần tự hóa JSON (`PlcProgramSerializer`, `CircuitSerializer`). **Tuyệt đối không tham chiếu** `System.Windows.*`, `Avalonia.*`, `Android.*` hay bất kỳ thư viện UI nào. |
| **Tầng 2 — Windows Desktop** | `WiringSim` | `net10.0-windows` | Giao diện Windows WPF (canvas đi dây, trình soạn thảo Ladder chuẩn TIA Portal, bảng Watch/Force/Tags/Diagnostics). Chỉ phụ thuộc `WiringSim.Core`, không tự định nghĩa lại thuật toán mô phỏng hay biên dịch PLC. |
| **Tầng 3 — Cross-Platform UI** | `WiringSim.Avalonia` | `net10.0` | Giao diện dùng chung Avalonia (tối ưu cảm ứng cho Mobile/Tablet và chạy được trên Desktop). Dùng chung 100% dịch vụ lõi từ `WiringSim.Core`. |
| **Tầng 4 — Android App** | `WiringSim.Android` | `net10.0-android` | Vỏ đóng gói Android APK, vòng đời Activity, Safe Area và cấu hình phần cứng; ủy quyền toàn bộ giao diện cho `WiringSim.Avalonia` và logic cho `WiringSim.Core`. |

- **Kiểm thử độc lập**: `WiringSim.Tests` (`net10.0`, xUnit) tham chiếu `WiringSim.Core` và kiểm chứng cả logic lõi lẫn quy tắc đồng bộ cross-platform.
- **Trạng thái các thành phần PLC Branch đã tồn tại trong mã nguồn hiện hành (từ commit `c9413bb`):**
  - `LadderElementKind.OpenBranchStub = 213` *(đã tồn tại — `WiringSim.Core/Models/Enums/ElectricalEnums.cs`)*
  - `CloseTargetKind` (`InputPin`, `AfterOutputPin`, `WireSplit`) *(đã tồn tại — `WiringSim.Core/Models/Plc/LadderBranchCloseService.cs`)*
  - `LadderBranchCloseService` *(đã tồn tại — `WiringSim.Core/Models/Plc/LadderBranchCloseService.cs`, đã nối UI WPF & Avalonia ở PLC Branch Đợt 2)*
  - Các nâng cấp nhánh nâng cao tiếp theo (nếu có trong tương lai) sẽ được mở đặc tả riêng dưới dạng `FEAT-002+`.

---

## 2. Quy tắc tương thích ngược (Backward Compatibility)

1. **Enum chỉ mở rộng ở cuối (Append-Only Enums):**
   - Mọi giá trị mới bổ sung vào các enum đã có (`LadderElementKind`, `PlcDataType`, `PlcMemoryArea`, `PlcCpuState`, `PlcBlockKind`, `PlcStopOutputMode`, `PlcDiagSeverity`, `CloseTargetKind`...) **chỉ được thêm ở vị trí cuối cùng** với giá trị số tường minh không trùng lặp.
   - **Cấm** đổi tên, xóa hoặc đánh lại số các thành viên enum hiện có để bảo toàn khả năng đọc các tệp `.json` cũ (cả dạng số v1 và dạng chuỗi v2).
2. **Bảo toàn chữ ký API công khai (API Compatibility Wrappers):**
   - Không phá vỡ chữ ký của các phương thức/thuộc tính `public` đang được `WiringSim`, `WiringSim.Avalonia`, `WiringSim.Android` hoặc `WiringSim.Tests` sử dụng (`PlcRuntimeEngine.ExecuteScanCycle(PlcProgramModel, double)`, `PlcProgramCompiler.Compile(PlcProgramModel)`, `LadderGraphEditorService.*`, `PlcDiagnostic(...)`).
   - Khi mở rộng tham số hoặc hành vi mới, phải giữ overload, tham số mặc định ở cuối hoặc lớp wrapper tương thích ngược.
3. **Bảo toàn định dạng tệp lưu `.json` & Snapshot Undo/Redo:**
   - `PlcProgramSerializer` (Schema v2.0) phải đọc được trơn tru cả tệp Schema v1 (có `MainBranch`/`ParallelBlock`, enum số) lẫn Schema v2.0 hiện hành; mọi thuộc tính mới trên `PlcProgramModel`, `LadderGraphNode`, `PlcTagEntry`, `PlcCodeBlock` phải có giá trị mặc định an toàn khi trường JSON bị thiếu.
   - Mọi `Clone()` phục vụ Undo/Redo (`PlcProgramModel.Clone()`, `LadderNetwork.Clone()`, `CircuitHistoryManager`) phải sao chép đầy đủ cả các trường dữ liệu mới và không tạo bản ghi Undo giả khi dữ liệu không thay đổi.

---

## 3. Quy tắc đồng nhất đa nền tảng (Windows ↔ Mobile/Android Parity)

- Mọi hành vi lập trình PLC (tạo phần tử, cấp phát `%DB`, mở/đóng nhánh song song, chèn lệnh vào `OpenBranchStub`, gán chân Pin, biên dịch, nạp chương trình, chạy Online Monitoring, Watch/Force), đi dây mạch điện và mô phỏng vật lý phải **đồng nhất kết quả bit-exact** giữa Windows WPF và Mobile/Android Avalonia.
- Mọi logic nghiệp vụ mới phải đặt tại `WiringSim.Core` trước; hai tầng giao diện WPF và Avalonia chỉ thực hiện kết xuất (render), bắt cử chỉ người dùng (chuột/phím vs cảm ứng) và gọi chung API từ `WiringSim.Core`.
- Bất kỳ đặc tả nào có thay đổi UI phải nêu rõ cả hai nhánh Windows (WPF) và Mobile/Android (Avalonia) hoặc ghi tường minh trong mục **Out of Scope** nếu giai đoạn hiện tại chỉ tác động tầng Core.

---

## 4. Quy tắc hiệu năng (60–120 FPS & Zero-GC)

- **Mục tiêu tốc độ khung hình**: Duy trì **60–120 FPS** mượt mà khi pan/zoom, kéo dây, kéo thả đóng nhánh `»` và chạy Online Monitoring.
- **Zero-GC trong đường nóng (Hot Path):**
  - Trong vòng quét PLC (`PlcRuntimeEngine.ExecuteScanCycle` và các đường thực thi `EvaluateCompiledNetwork` / `EvaluateCompiledNode` / `EvaluateCompiledTimer` / `EvaluateCompiledCounter` khi `CollectLiveOverlay = false`): **không** cấp phát LINQ, không tạo `List`/`Dictionary`/`string` trung gian theo từng vòng quét; tái sử dụng bộ đệm (`_operandCache`, `_timeSecondsCache`, `CompiledNetwork.PinSignals`, `_scratchDoubles`, `_scratchUints`, `PlcDbKeyTable`, mảng slot Optimized DB).
  - Trong vòng vẽ Canvas / Renderer & thao tác kéo thả trực tiếp (`WiringCanvasControl`, `AvaloniaWiringCanvas`, `PlcLadderEditorControl.GraphCanvas`, `PlcLadderView`): **không** dựng lại toàn bộ Visual Tree (`RenderNetworks()` / `RebuildNetworksUi()`) trong sự kiện `MouseMove` / `PointerMoved` hoặc chu kỳ cập nhật live 10 Hz; cập nhật tại chỗ trên lớp phủ hoặc danh sách updater đã đăng ký.
  - Luôn tăng `LadderNetworkGraph.StructureVersion` khi có thay đổi cấu trúc đồ thị để bộ nhớ đệm layout (`_graphLayoutCache` / `_layoutCache`) vô hiệu hóa chính xác.

---

## 5. Quy tắc kiểm thử & Kỷ luật SDD (Spec-Driven Development)

1. **Bảo toàn tuyệt đối bộ kiểm thử hiện có & Quy trình nâng mốc nền sau mỗi merge:**
   - **Cấm** sửa đổi, vô hiệu hóa (`Skip`) hoặc xóa bất kỳ Unit Test hiện có nào để ép kết quả xanh *(ngoại lệ duy nhất có phê duyệt `DEV-17` tại `FEAT-006` Batch `R0`: cập nhật cơ khí đúng `2` dòng chuỗi TFM `L1113` & `L1184` của `S54` trong `WiringSim.Tests/UiStabilizationTests.cs` khi nâng `net8.0`/`net8.0-windows` → `net10.0`/`net10.0-windows`, tuyệt đối không suy yếu bất kỳ assertion nào)*.
   - **Mốc nền kiểm thử hiện hành (Current Test Baseline):** **173/173 Unit Tests Passed** (`WiringSim.Tests`, 0 Failed, 0 Skipped — gồm **87** xUnit cases nền cũ + **35** xUnit cases thực tế từ **30** kịch bản `S01..S30` của `FEAT-001` + **16** xUnit cases thực tế từ **16** kịch bản `S31..S46` của `FEAT-002` + **3** xUnit cases thực tế từ **3** kịch bản `S47..S49` của `FEAT-003` + **10** xUnit cases thực tế từ **10** kịch bản `S50..S59` của `FEAT-004` + **7** `[Fact]` `S60..S66` của `FEAT-005` trong `LocalizationTests.cs` + **6** `[Fact]` `S67..S72` của `FEAT-006` trong `WiringSim.Tests/ThemeAndRendererTests.cs` + **4** `[Fact]` `S73..S76` của `POST-FEAT-006` + **5** `[Fact]` `S77..S81` của `POST-FEAT-006b` trong `WiringSim.Tests/LayoutAndMobileUxTests.cs`, tổng `9 [Fact]` / `0 [Theory]` trong `LayoutAndMobileUxTests.cs`), biên dịch toàn Solution **0 Error, 0 C# Warning** (`WiringSim.Core`, `WiringSim`, `WiringSim.Avalonia`, `WiringSim.Android`, `WiringSim.Tests`; giữ nguyên ghi chú `2` cảnh báo đóng gói Android `XA0141` của `SkiaSharp.NativeAssets.Android 2.88.9`). Khóa bất biến & hiệu năng bảo toàn nguyên văn: `S30 = S49 = 0 B` (số đo `FEAT-006 R4` / `Evidence v6.7`: `S30 TotalAlloc = 0 B | 0,0102 ms/scan`), `AdvanceForScan` (`1` định nghĩa tại `PlcScanScheduler.cs:41` + `1` điểm gọi tại `PlcCompilerAndRuntime.cs:1400`), `PlcBranchAndLayoutTests.cs` (`12` `[Fact]`), quy tắc mặc định **`0` tệp Android** (đã giữ trọn `0` tệp Android trong `POST-FEAT-006` & `POST-FEAT-006b`; ngoại lệ `DEV-16` `≤ 5` tệp Android của `FEAT-006` đã kết thúc hiệu lực), `Strings.en.json` / `Strings.vi.json` (`1096/1096` khóa, `44` `S60` orphan keys, `0` thay đổi trong `FEAT-006`, `POST-FEAT-006` & `POST-FEAT-006b`), và **4 khóa bất biến `Str.Plc.*` khóa theo KEY/VALUE** (kiểm chứng bằng parse JSON theo tên khóa theo mô hình `S48`/`S63`, **không phụ thuộc vị trí dòng hay tổng số dòng** của `Strings.vi.json` / `Strings.en.json`):
     - `"Str.Plc.OpenBranch"` = `"Mở nhánh »"` (`vi`) / `"Open Branch »"` (`en`)
     - `"Str.Plc.CloseBranch"` = `"Đóng nhánh"` (`vi`) / `"Close Branch"` (`en`)
     - `"Str.Plc.ErrOpenBranchNoOutput"` = `"Network {0}: Nhánh hở — thiếu cuộn hút đầu ra hoặc khối hàm thực thi ở cuối nhánh!"` (`vi`) / `"Network {0}: Open branch — missing output coil or execution block at branch end!"` (`en`)
     - `"Str.Plc.ErrEmptyParallel"` = `"Network {0}: Nhánh rẽ song song đang bị để trống!"` (`vi`) / `"Network {0}: Parallel branch contains an empty rung!"` (`en`)
   - **Quy trình nâng mốc nền (Baseline Ratchet Protocol):**
     1. Mỗi đặc tả `FEAT-xxx` bắt buộc bổ sung bộ kiểm thử mới tương ứng với Ma trận kiểm thử trong đặc tả (ví dụ `FEAT-001` bổ sung `30` kịch bản `S01`..`S30`, tương ứng `35` xUnit cases thực tế do `S28` dùng `[Theory]` với 6 kiểu nguyên).
     2. **Quy tắc đếm chuẩn (Actual xUnit Case Count):** Mốc nền ratchet luôn đếm theo **tổng số xUnit case thực tế** mà trình chạy `dotnet test` báo cáo (mỗi `[Fact]` = 1 case; mỗi dòng `[InlineData]` / `[MemberData]` của `[Theory]` = 1 case), **KHÔNG** đếm theo số mã kịch bản `S`.
     3. Ngay trong hoặc ngay sau khi commit/merge `FEAT-xxx` vào nhánh chính (`main`/`master`) với 100% test xanh, **bắt buộc cập nhật mốc nền tại mục này** theo công thức `Baseline_mới = Baseline_cũ + Số_xUnit_case_thực_tế_của_FEAT` (đã hoàn tất sau `FEAT-001`: **`87 + 35 = 122`**, sau `FEAT-002`: **`122 + 16 = 138`**, sau `FEAT-003`: **`138 + 3 = 141`**, sau `FEAT-004`: **`141 + 10 = 151`**, sau `FEAT-005`: **`151 + 7 = 158`**, sau `FEAT-006`: **`158 + 6 = 164`**, sau `POST-FEAT-006`: **`164 + 4 = 168`**, và sau `POST-FEAT-006b`: **`168 + 5 = 173`** — tổng `87 + 35 + 16 + 3 + 10 + 7 + 6 + 4 + 5 = 173/173` Unit Tests Passed).
     4. Mốc nền chỉ được phép **tăng đơn điệu**, không bao giờ hạ xuống.
2. **Kỷ luật Spec trước — Code sau (Spec-First Discipline) & Khóa Allowlist:**
   - Không viết hoặc sửa mã nguồn `.cs` trước khi đặc tả `specs/FEAT-xxx-*.md` hoàn tất đầy đủ 4 cổng kiểm duyệt (`G1` chốt `[VERIFY]`, `G2` kiểm chứng mã nguồn & Allowlist, `G3` kiểm chứng test hồi quy, `G4` ký chốt `APPROVED`).
   - Trong quá trình triển khai, **chỉ được phép chỉnh sửa hoặc tạo mới các tệp nằm trong `File Allowlist` chính thức** của đặc tả đó. Nếu phát sinh nhu cầu chạm tới tệp ngoài danh sách, phải dừng lại, cập nhật đặc tả và xin phê duyệt trước.
3. **Quy tắc tuần tự trên vùng `File Allowlist` chồng lấn (Single-Active-FEAT Rule):**
   - Tại một thời điểm, **chỉ được phép chạy duy nhất MỘT đặc tả `FEAT-xxx`** nếu hai đặc tả có bất kỳ tệp nào giao nhau trong `File Allowlist` (ví dụ `PlcCompilerAndRuntime.cs`, `PlcRuntimeEngine.Graph.cs`, `PlcLadderModels.cs`).
   - Đặc tả tiếp theo có Allowlist chồng lấn chỉ được chuyển sang trạng thái triển khai sau khi đặc tả trước đó đã chuyển sang `IMPLEMENTED`, xanh 100% test và nâng mốc nền xong.
4. **Minh bạch điểm chưa chắc chắn (`[VERIFY]`) & Sổ lệch chuẩn (`DEV-xx`):**
   - Mọi hành vi biên hoặc lựa chọn thiết kế có nhiều cách hiểu phải gắn nhãn `[VERIFY]` và chốt phương án trước khi code.
   - Mọi sai khác có chủ đích giữa hành vi WiringSim với phần cứng Siemens S7-1200 thực tế (ví dụ do tương thích ngược test cũ hoặc giới hạn môi trường mô phỏng) phải ghi nhận vào **Sổ lệch chuẩn (`DEV-xx`)** của đặc tả.
5. **Cổng `G5` đầy đủ, Tuyến kiểm toán 5 bước & `G5-smoke-lite` (`INFO-RATCHET-1`):**
   - **Cổng `G5` đầy đủ (Full Device Smoke Gate):** Bắt buộc vượt qua kiểm thử khói tương tác trên thiết bị thật (PC Windows WPF và Mobile/Android) trước khi đóng bất kỳ `FEAT` nào có thay đổi tầng UI (`APPROVED → IMPLEMENTED`).
   - **Tuyến kiểm toán 5 bước (5-Step Audit Pipeline):** Mọi batch/mốc triển khai và nâng chuẩn tuân thủ chuỗi khép kín: **(1) `Antigravity`** (triển khai đúng Allowlist) → **(2) `Evidence` cơ học khóa `SHA256`** (script chỉ đọc repo) → **(3) `Gemini` kiểm toán độc lập `A1–A6`** → **(4) `Qwen Lớp 1`** xét duyệt & ký chốt → **(5) `commit` riêng** tách bạch từng batch/mốc.
   - **Sổ bài học quy trình — Bắt buộc `G5-smoke-lite` sau mỗi batch UI:** Rút kinh nghiệm từ sự cố crash `.cctor()` `WARN-P0-1` (`NullReferenceException` do thứ tự khởi tạo `static` giữa các tệp `partial` phát hiện tại G5 Smoke của `FEAT-004`), mọi batch có thay đổi tầng UI ở các `FEAT` kế tiếp phải chạy kiểm tra khói nhanh **`G5-smoke-lite`** (khởi chạy thực tế các màn hình/control bị tác động để xác nhận `0` crash `.cctor()`/runtime) ngay sau khi build + xUnit xanh, trước khi chuyển sang batch tiếp theo.

---

## 6. Quản trị Artifact SDD (SDD Artifact Governance)

1. **Vị trí & Phạm vi lưu trữ:**
   - Toàn bộ tài liệu đặc tả chính thức nằm trong `specs/` tại thư mục gốc Git (`00_PROJECT_INVARIANTS.md`, `TEMPLATE_FEATURE_SPEC.md`, `FEAT-xxx-*.md`) và được quản lý phiên bản cùng mã nguồn.
   - Các tệp báo cáo kiểm toán, biên bản review hoặc nhật ký kiểm thử xuất ngoài thư mục dự án (`D:\APPS\*.txt`) là artifact vận hành độc lập — **tuyệt đối không** đưa vào commit mã nguồn Git.
2. **Vòng đời trạng thái đặc tả (`Status Lifecycle`):**
   - `DRAFT` → soạn thảo ban đầu, chưa đối chiếu đầy đủ mã nguồn.
   - `IN_REVIEW` → đã hoàn thiện cấu trúc, đang chờ chốt các mục `[VERIFY]` (`G1`) và hoàn tất kiểm chứng cổng `G2`/`G3`.
   - `APPROVED` → đã vượt qua đủ 4 cổng `G1..G4`, `File Allowlist` đã khóa, được phép triển khai mã nguồn `.cs`.
   - `IMPLEMENTED` → đã hoàn tất mã nguồn trong Allowlist, build toàn Solution **0 Error / 0 Warning**, đạt **100% test xanh**, và đã cập nhật đầy đủ đặc tả + Changelog của `FEAT-xxx`. Việc nâng mốc nền (ratchet) tại §5 là **bước bắt buộc thực hiện ngay trong/sau commit hoặc merge vào nhánh chính**, **KHÔNG** phải điều kiện tiên quyết để chuyển trạng thái đặc tả sang `IMPLEMENTED` (tránh phụ thuộc vòng tròn với §5).
3. **Kỷ luật thay đổi đặc tả sau khi `APPROVED`:**
   - Mọi điều chỉnh phát sinh sau khi đặc tả đã `APPROVED` (thêm tệp vào Allowlist, đổi phương án `[VERIFY]`, bổ sung `DEV-xx`) phải nâng số phiên bản đặc tả (VD: `v1.1 → v1.2`), ghi rõ lý do trong mục **Changelog**, và nhận xác nhận lại của chủ dự án trước khi áp dụng vào code.
4. **English-Only SDD Policy (`CONSTRAINT C4`):**
   - All new `specs/*.md` files, Antigravity prompts, generated reports (`*_Report.md` / `*_Step0.md`), mechanical evidence files (`*_Evidence.md`), and PowerShell `.ps1` scripts must be written strictly in clear, plain English and saved as **UTF-8 without BOM** (`HasBOM = False`, Line 1: `Canary UTF-8: » ← %DB` for specs/reports).
   - Existing Vietnamese specs and legacy sections in `00_PROJECT_INVARIANTS.md` remain untouched (do **not** retro-translate).
   - Preserve exact verbatim text only when quoting repository source code, git/dotnet/adb stdout, existing localized strings (e.g., `Strings.vi.json` values), proper nouns, file paths, and the UTF-8 canary (`» ← %DB`).

---

### Bảng hoàn tất FEAT (Baseline Ratchet History)

| FEAT | Phiên bản đóng | Mốc nền sau đóng | Công thức xUnit case | Ghi chú chính |
|---|---|---|---|---|
| **FEAT-001** | `v1.2 IMPLEMENTED` (`ed985e2`) | `122/122` | `87 + 35` (`S01..S30`) | S7-1200 Fidelity P0; `S30 TotalAlloc = 0 B` |
| **FEAT-002** | `v1.2 IMPLEMENTED` | `138/138` | `122 + 16` (`S31..S46`) | DataBlock Editor UI & WPF ↔ Avalonia parity |
| **FEAT-003** | `v1.0 IMPLEMENTED` (`4e9e2f3`) | `141/141` | `138 + 3` (`S47..S49`) | PLC Branch parity hardening; `S30 = S49 = 0 B` |
| **FEAT-004** | `v1.5 IMPLEMENTED` (`fba0da4` + close) | `151/151` | `141 + 10` (`S50..S59`) | UI Performance & Stability Stabilization (`0` tệp Android, `0` Core `.cs`); vá P0 `G5-fix` |
| **FEAT-005** | `v1.3 IMPLEMENTED` (`4ae0a16` + close) | `158/158` | `151 + 7` (`S60..S66`) | English-First I18N & Glossary (`0` tệp Android, `DEV-15`, đóng `DEV-09` `97 → 0`, `158/158` Passed) |
| **FEAT-006** | `v1.3 IMPLEMENTED` (`d20348b` + close) | `164/164` | `158 + 6` (`S67..S72`) | UI Restyle (Warm Drafting Light + Warm Dark, WCAG 2.1 AA), `.NET 10` (`DEV-17`) & dọn 7 nợ renderer 2D (`Strings.en/vi.json` `1096/1096` `0` thay đổi; **ngoại lệ `DEV-16` `≤ 5` tệp Android đã kết thúc hiệu lực → quy tắc mặc định quay về `0` tệp Android**) |
| **POST-FEAT-006** | `v1.3 IMPLEMENTED` (`1cf03f7` + close) | `168/168` | `164 + 4` (`S73..S76`) | Khắc phục chồng đè 7/7 mạch mẫu (đồng bộ `#6` = `54` dây: `33` động lực + `21` điều khiển), thanh đáy Avalonia không chồng đè & ấn giữ chỉnh thuộc tính `24` nhóm / `33` nhánh (`0` tệp `WiringSim.Android/`, `0` sửa `Strings.en/vi.json`, `DEV-18`, Release APK `43.92 MB` `APP_CRASH_LINES = 0` trên `Pixel 4a (5G)` API 34; tách `INFO-L3b-3` sang `POST-FEAT-006b`) |
| **POST-FEAT-006b** | `v1.2 IMPLEMENTED` (`b87b4a8..e36a427` + close) | `173/173` | `168 + 5` (`S77..S81`) | `PlcLadderView` mobile polish (glyph hygiene, centralized `TextSanitizer.CleanDisplayLabel`, `TextBox` `Inter` style, `0` hardcoded VI, responsive 2-row top toolbar & compact `36 dp` bottom toolbar, ligature-free node editor & `<WrapPanel>` chips) + `AddInlineDelayEditor` inline validation hint (`0` Core / `0` JSON / `0` Android / `0` WPF changes; `INFO-L3b-3` & `INFO-L3b-2` closed; Release APK `43.94 MB`, `TRUE_APP_CRASH_LINES = 0` on `Pixel 4a (5G)` API 34; deferred `PLC-01..PLC-10` to `POST-FEAT-006c`) |

### Changelog (`00_PROJECT_INVARIANTS.md`)
- **`v1.11` (2026-12-25):** Ratcheted §5 Unit Test baseline from **`168 -> 173/173`** Unit Tests Passed (`+5 [Fact]`: `S77..S81` in `WiringSim.Tests/LayoutAndMobileUxTests.cs`, total `9 [Fact]` / `0 [Theory]`, `0 Failed`, `0 Skipped`) upon closing `POST-FEAT-006b` (`v1.2 IMPLEMENTED`, commits `b87b4a8` spec `v1.1`, `2ea4628` `P1` `170/170` Evidence `13/13`, `997bc78` `P2` `172/172` Evidence `12/12`, `e36a427` `P3` `173/173` Evidence `10/10`; PASS Full Gate `G5` PC Windows WPF Debug `8.3s` `0` Error / `0` Warning + Android Release Signed APK `43.94 MB` `0` Error / `2 XA0141` on `Pixel 4a (5G)` `0B301JECB11228` API 34, `PID = 27191`, `TRUE_APP_CRASH_LINES = 0`; API 35+ device `25113PN0EG` not connected / unverified). Closed `INFO-L3b-3` (`P1`+`P2`) and `INFO-L3b-2` (`P3`) with `0` `WiringSim.Core`, `0` `Strings.*.json`, `0` `WiringSim.Android`, and `0` `WiringSim` (WPF) changes. Added §6.4 **English-Only SDD Policy (`CONSTRAINT C4`)** for all new specs, prompts, reports, evidence files, and `.ps1` scripts (UTF-8 without BOM, preserving existing Vietnamese specs without retro-translation). Preserved all immutable locks verbatim (`S30 = S49 = 0 B`, `AdvanceForScan` `1` def + `1` call, `PlcBranchAndLayoutTests.cs` `12 [Fact]`, `4/4` `Str.Plc.*` KEY/VALUE locks, `Strings.en/vi.json` `1096/1096` parity & `44` `S60` orphans, and `0` default Android files). Deferred separate PLC audit findings `PLC-01..PLC-10` (audited in `D:\APPS\PLC_PT_And_BlockLogic_Audit.md`) to `POST-FEAT-006c`.
- **`v1.10` (2026-12-24):** Nâng mốc nền kiểm thử §5 từ **`164 → 168/168`** Unit Tests Passed sau khi hoàn tất & đóng `POST-FEAT-006` (`v1.3 IMPLEMENTED`, chuỗi commit triển khai thật `76c5aa8` (`L1`, `165/165`), `251467c` (`L2`, `166/166`), `06febc7` (`L3a`, `167/167`), `1cf03f7` (`L3b`, `168/168`) cùng 2 commit đặc tả `89ee0a9`, `62d598e`; Evidence SHA256 `L1` `7/7`, `L2` `11/11`, `L3a` `12/12`, `L3b` `13/13`; PASS Cổng `G5` đầy đủ PC Windows WPF & Android thật `Pixel 4a (5G)` `0B301JECB11228` API 34 với Release APK `43.92 MB` cold-start sạch `APP_CRASH_LINES = 0` — ghi nhận giới hạn chưa kiểm phần cứng API 35+ do thiếu `25113PN0EG`): cộng **`+4` `[Fact]` (`S73`, `S74`, `S75`, `S76`)** trong `WiringSim.Tests/LayoutAndMobileUxTests.cs` (`0 Failed`, `0 Skipped`); biên dịch `0 Error / 0 C# Warning` (giữ `2 XA0141`); giữ nguyên **`0` tệp `WiringSim.Android/`**, `DEV-18` (inline `TextBox` cho Rename & CustomDelay trong sheet), đồng bộ số dây Mạch mẫu `#6` = `54` (`33` động lực + `21` điều khiển), và tách `INFO-L3b-3` (`PlcLadderView.*`) sang batch kế tiếp `POST-FEAT-006b`; bảo toàn nguyên văn mọi khóa bất biến hiện có: `S30 = S49 = 0 B`, `AdvanceForScan` (`1` def + `1` call), `PlcBranchAndLayoutTests.cs` (`12` `[Fact]`), `4/4` khóa `Str.Plc.*` theo KEY/VALUE, `Strings.en/vi.json` (`1096/1096`, `0` thay đổi), nguyên tắc ratchet đơn điệu, tuyến kiểm toán 5 bước, và `G5` / `G5-smoke-lite`.
- **`v1.9` (2026-12-24):** Nâng mốc nền kiểm thử §5 từ **`158 → 164/164`** Unit Tests Passed sau khi hoàn tất & đóng `FEAT-006` (`v1.3 IMPLEMENTED`, chuỗi commit `10fda1c → e0c1d2c → 73ab5bc → ed7bd31 → 09cb7ea → a353715 → d20348b`, `Evidence v6.7` `SHA256 = 0DDB368A3621BA7893F24D047C210C043E9C03F830EB14EB4EB54F6C17DE2603` `9/9 PASS` + PASS `8/8` Cổng `G5` đầy đủ PC WPF & Android `Pixel 4a (5G)` `0B301JECB11228` API 34 Debug/Release — ghi nhận giới hạn chưa kiểm phần cứng API 35+ do thiếu `25113PN0EG`): cộng **`+6` `[Fact]` (`S67..S72`)** trong `WiringSim.Tests/ThemeAndRendererTests.cs` (`0 Failed`, `0 Skipped`); biên dịch `0 Error / 0 C# Warning` (giữ `2 XA0141`); bảo toàn nguyên văn `S30 = S49 = 0 B`, `AdvanceForScan` (`1` def + `1` call), `PlcBranchAndLayoutTests.cs` (`12` `[Fact]`), `4/4` khóa `Str.Plc.*` theo KEY/VALUE, `Strings.en/vi.json` (`1096/1096`, `0` thay đổi trong `FEAT-006`), quy trình kiểm toán 5 bước / `G5` / `G5-smoke-lite`; **khẳng định ngoại lệ `DEV-16` (`≤ 5` tệp Android) đã kết thúc hiệu lực → quy tắc mặc định quay về `0` tệp Android**.
- **`v1.8` (2026-12-23):** Batch `R0` của `FEAT-006` (`DEV-17`, phạm vi hẹp, **KHÔNG ratchet mốc nền**): nâng Target Framework §1 từ `net8.0`/`net8.0-windows` → `net10.0`/`net10.0-windows` cho `WiringSim.Core`, `WiringSim`, `WiringSim.Avalonia`, `WiringSim.Tests` (đồng bộ `WiringSim.Android` `net10.0-android`), ghim `global.json` (`10.0.405` / `latestPatch`, đóng `WARN-BuildEnv`), và ghi nhận ngoại lệ `DEV-17` tại §5.1 (đúng `2` dòng chuỗi TFM `L1113`/`L1184` của `S54` trong `UiStabilizationTests.cs`, không suy yếu assertion). **Giữ nguyên mốc nền `158/158`**, `S30 = S49 = 0 B`, `AdvanceForScan` (`1` def + `1` call), `PlcBranchAndLayoutTests.cs` (`12` `[Fact]`), `4/4` khóa `Str.Plc.*` theo KEY/VALUE.
- **`v1.7` (2026-12-22):** Nâng mốc nền kiểm thử §5 từ **`151 → 158/158`** Unit Tests Passed sau khi hoàn tất & đóng `FEAT-005` (`v1.3 IMPLEMENTED`, chuỗi commit `9a0a780 → 21c3820 → cb4b69f → bff851e → 7e985c6 → b13919a → 4ae0a16` + PASS `8/8` Cổng `G5` đầy đủ PC WPF & Android `25113PN0EG` Debug + Release): cộng **`+7` `[Fact]` (`S60..S66`)** trong `WiringSim.Tests/LocalizationTests.cs`; `0 Error / 0 C# Warning` (giữ `2` cảnh báo đóng gói Android `XA0141` từ `SkiaSharp.NativeAssets.Android 2.88.9`); bảo toàn `S30 = S49 = 0 B`, `AdvanceForScan` (`1` def + `1` call), `PlcBranchAndLayoutTests.cs` (`12` `[Fact]`), `4/4` khóa `Str.Plc.*` theo KEY/VALUE, `0` tệp Android; ghi nhận `DEV-15` và đóng hoàn toàn `DEV-09` (`97 → 0`) + `INFO-B2-2`.
- **`v1.6` (2026-12-22):** Batch `I1` của `FEAT-005` (docs-only, `INFO-RATCHET-1`): chuyển khóa 4 khóa bất biến `Str.Plc.*` (`Str.Plc.OpenBranch`, `Str.Plc.CloseBranch`, `Str.Plc.ErrOpenBranchNoOutput`, `Str.Plc.ErrEmptyParallel`) từ số dòng cố định (`:475/:476/:506/:507`, `1007` dòng) sang khóa **key/value** (kiểm chứng bằng parse JSON theo tên khóa, mô hình `S48`/`S63`, không phụ thuộc vị trí dòng hay tổng số dòng); chính thức hóa **cổng `G5` đầy đủ** (smoke thiết bị thật khi đóng FEAT chạm UI), **tuyến kiểm toán 5 bước** (`Antigravity → Evidence khóa SHA256 → Gemini A1–A6 → Qwen Lớp 1 → commit riêng`), và **`G5-smoke-lite`** sau mỗi batch UI. **Giữ nguyên mốc nền `151/151` (chưa ratchet)**, `AdvanceForScan` (`1` def + `1` call), `S30 = S49 = 0 B`, `PlcBranchAndLayoutTests.cs` (`12` `[Fact]`), ghi chú `2` cảnh báo Android `XA0141`, quy tắc ratchet đơn điệu, `Single-Active-FEAT` và `Spec-First`.
- **`v1.5` (2026-12-22):** Nâng mốc nền kiểm thử §5 từ **`141 → 151/151`** Unit Tests Passed sau khi hoàn tất & đóng `FEAT-004` (`v1.5 IMPLEMENTED` — `87` nền cũ + `35` `FEAT-001` `S01..S30` + `16` `FEAT-002` `S31..S46` + `3` `FEAT-003` `S47..S49` + `10` `FEAT-004` `S50..S59`); `0 Error / 0 C# Warning` (giữ `2` cảnh báo đóng gói Android `XA0141` từ `SkiaSharp.NativeAssets.Android 2.88.9`); bảo toàn `S30 = S49 = 0 B` (số đo `G5-fix`: `S30 TotalAlloc = 0 B | 0,0091 ms/scan`), `AdvanceForScan` (`1` def + `1` call) và 4 khóa `Str.Plc.*` (`vi` + `en` tại `:475, :476, :506, :507`); bổ sung sổ bài học quy trình áp dụng **`G5-smoke-lite`** sau mỗi batch cho các FEAT kế tiếp (từ crash `.cctor()` `WARN-P0-1`).
- **`v1.4` (2026-12-15):** Nâng mốc nền 138 → 141/141 sau FEAT-003 (87 nền + 35 FEAT-001 + 16 FEAT-002 + 3 FEAT-003 S47..S49); 0 Error/0 C# Warning; S30=S49 TotalAlloc=0 B.
- **`v1.3` (2026-12-10):** Nâng mốc nền kiểm thử §5 từ **`122 → 138/138`** Unit Tests Passed sau khi hoàn tất toàn bộ `FEAT-002` (`v1.2 IMPLEMENTED` — Batch B1 Core + B1-Fix + Batch B2 UI parity WPF ↔ Avalonia + `S40..S42`: `87` nền cũ + `35` từ `FEAT-001` `S01..S30` + `16` từ `FEAT-002` `S31..S46`; `0 Error / 0 C# Warning`; `S30 TotalAlloc = 0 B`).
- **`v1.2` (2026-12-06):** Nâng mốc nền kiểm thử §5 từ **`87 → 122/122`** Unit Tests Passed sau khi hoàn tất và commit `FEAT-001` (`v1.2`, commit `ed985e2`) vào nhánh `main` (`87` nền cũ + `35` xUnit cases thực tế từ `30` kịch bản `S01..S30`); chuẩn hóa quy tắc ratchet đếm theo **xUnit case thực tế** (không đếm theo số mã kịch bản); gỡ phụ thuộc vòng tròn giữa §5 và §6 bằng cách tách bước nâng mốc nền (ratchet) khỏi điều kiện tiên quyết của trạng thái `IMPLEMENTED`.
- **`v1.1` (2026-12-05):** Ghi rõ trạng thái đã tồn tại của `LadderBranchCloseService` / `CloseTargetKind` / `OpenBranchStub` từ PLC Branch Đợt 1–2 (`c9413bb`); bổ sung Quy trình nâng mốc nền kiểm thử (`87 → 117` sau `FEAT-001`), Quy tắc chỉ chạy một FEAT trên vùng `File Allowlist` chồng lấn, và Mục 6 Quản trị artifact SDD.
- **`v1.0` (2026-12-05):** Khởi tạo bộ quy tắc bất biến SDD ban đầu cho WiringSim.
