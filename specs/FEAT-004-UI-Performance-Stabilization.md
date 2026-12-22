# FEAT-004 — Ổn Định Hóa Hiệu Năng & Parity Giao Diện (UI Performance & Stability Stabilization)

> **Canary UTF-8:** `» ← %DB`

- **Phiên bản đặc tả (Spec Version):** `v1.5`
- **Trạng thái (Status):** `IMPLEMENTED` *(G4 ký gốc 2026-12-18, ký lại v1.2, v1.3 & v1.4 và ký đóng v1.5 ngày 2026-12-22 bởi Đặng Đình Nam — giữ nguyên 21 đường dẫn duy nhất / 0 tệp Android; hoàn tất `B1 → B3 → B4 → B2 → B2-cleanup → B5 → G5-fix`, PASS trọn bộ 7 mục G5 Smoke PC + Android, đạt mốc `151/151` Passed và ratchet `00_PROJECT_INVARIANTS.md` lên `v1.5`)*
- **Ưu tiên (Priority):** `P1`
- **Mốc nền đầu vào:** `4e9e2f3` (`main...origin/main`) · `141/141` Unit Tests Passed (`87 + 35 + 16 + 3`) · `0 Error / 0 C# Warning` (`2` cảnh báo đóng gói Android `XA0141` đã biết) · `S30 = S49 TotalAlloc = 0 B`
- **Mốc nền đạt sau FEAT-004:** **`151/151`** Unit Tests Passed (`87 + 35 + 16 + 3 + 10`, `S50..S59`; `0 Failed`, `0 Skipped`; `0 Error / 0 C# Warning`; `S30 = S49 = 0 B`)
- **Phạm vi nền tảng:** `WiringSim.Core` (**0** sửa tệp `.cs` lõi), `WiringSim` (WPF), `WiringSim.Avalonia` (Cross-Platform/Mobile), `WiringSim.Tests` (xUnit). **`0` tệp `WiringSim.Android` bị sửa** *(bảo toàn tiền lệ `FEAT-002/003`)*.
- **Tham chiếu bắt buộc:**
  - `specs/TEMPLATE_FEATURE_SPEC.md` (`v1.1`, 10 mục)
  - `specs/00_PROJECT_INVARIANTS.md` (`v1.5`)
  - `specs/FEAT-003-PLC-Branch-Parity-Hardening.md` (`v1.0 IMPLEMENTED` @ `4e9e2f3`)
  - `D:\APPS\FEAT004_Survey_Step0_v2.md` (báo cáo khảo sát Bước 0 chỉ đọc)
  - `D:\APPS\FEAT004_G2_G3_Report.md` (báo cáo kiểm chứng G2+G3 chỉ đọc)

---

## 1. Mục tiêu & Phạm vi (Scope)

### 1.1. Trong phạm vi — Phương án `(B)`: Cụm A + Cụm B không chạm Android

- **Cụm A (8 mục):** `F1, F2, F3, F4, P1, P2, P3, P4`
  - **`F1, F2, F3` (`B1`):** Phần nợ nặng ban đầu đã xử lý sẵn → chỉ khóa bất biến bằng test hồi quy `S50` và dọn nhẹ (`tbAddr` lặp diff ở `BuildTagDataRow:554-577`, tránh gọi `UpdateMemConfigPreviews()` dư khi Tab không đổi giá trị ở `ApplyMemConfigFromPopup:1054-1128`, đồng bộ diff ở `BuildForceDataRow`). **Loại `CircuitSerializer.cs` khỏi Allowlist** và **không sửa `MainWindow.xaml.cs` ở `B1`**.
  - **`F4` (`B2` + `B2-cleanup`):** Chuyển overlay in-place (`OpenInPlaceContactSwitcher`, `_closingBranchSource`) sang cập nhật tại chỗ, giữ `IsDoubleClickEvent` cho **6 điểm Graph active** (`GraphCanvas.cs:1570,1615,1794,1798,1881,2094`), giảm cấp phát brush trong `UpdateGraphSelectionInPlace()`. Tách riêng **`B2-cleanup`** để dọn ~1.700 dòng Legacy chết sau khi refactor 3 điểm gọi `SelectAndScrollNode` (`Tables.cs:1387,1420,1441`).
  - **`P1, P2` (`B3`):** Thay `WiringCanvas.InvalidateVisual()` vô điều kiện 20 Hz tại `MainWindow.xaml.cs:149` bằng `WiringCanvas.NotifySimulationTickCompleted()`. Tối ưu `AnalyzeWireTopology` (lọc AABB + tách ngang–đứng) và đồng bộ parity lọc góc `crossSin < 0.34` + `Terminal NetRoot` giữa WPF (`WireRouter.cs:284-478`) và Avalonia (`WireRouter.cs:285-486`). Cache `CubicBezierSpan` theo `RouteVersion` cho dây Curved đang chọn; khử LINQ `Take(2).ToArray()` ở `AvaloniaWiringCanvas.cs:1430`.
  - **`P3, P4` (`B4`):** Cache `DraftDashPen` (`WiringCanvasControl.cs:2323-2328`) và `Typeface` (`:2351,2355`) ở WPF; nâng cấp `FormattedTextCache` từ flush-all `2048` entries (`WPF:107,587-588`, `Avalonia:106,570-571`) sang **LRU/clock eviction (`1024` entries nóng)** + cờ `cacheable = false` cho chuỗi số đo động; thay **8 điểm `new RotateTransform`** trên WPF partials bằng helper tái sử dụng/freeze; khử nối chuỗi `DrawAuxPairColumn:478`.
- **Cụm B (4 mục không chạm Android):** `F5, F7, P5, P9`
  - **`F5` (`B2`):** Khử cấp phát chuỗi khóa `$"tag:{i}"`, `$"sys:{st.Address}"` và danh sách `GetSystemAndClockTags()` mỗi 100 ms trong `RefreshTagLiveValuesInPlace()` (`Tables.cs:328-359`).
  - **`F7` (`B2`):** Khử rebuild trùng 2 lần trong `BindPlc()` (`PlcLadderView.axaml.cs:349-350`), lazy-build tab ẩn, thêm diff cho chip tiếp điểm đang active (`:2842`), thêm divider `/2` (`10 Hz`) cho `MainView.OnSimulationTickCompleted` để parity với WPF (`10 Hz`).
  - **`P5` (`B5`):** Giữ `TopLevel.RequestAnimationFrame`, **ngừng re-schedule khi mạch tĩnh** (`AvaloniaWiringCanvas.cs:359-366`), đánh thức lại qua `NotifySimulationTickCompleted` (`:325-338`) / `UserInteracted`, và tái sử dụng delegate thay vì cấp phát closure `_ => OnAnimationFrame(gen)` (`:351`) và `FlushPendingDragMove(gen)` (`:1613,:1615`).
  - **`P9` (`B5`):** Chuyển `AvaloniaWiringCanvas.DrawGrid` (`:1069-1099`, vòng lặp `:1088-1098`) từ ~`5.184` `dc.DrawRectangle`/frame @ 1080p sang tile brush / cached geometry (**1 draw call**), đồng bộ ngưỡng ẩn lưới với WPF (`0.40 → 0.42`, minor `14 px → 12 px`).

### 1.2. Đính chính từ đối chiếu Bước 0 & kiểm chứng `G2`

1. **`F4 (ii)`:** Tổng lời gọi `RenderNetworks()` trên đường Graph active là **`21`** (`13` `GraphCanvas` + `2` `Tables.cs:1372,1405` + `3` `xaml.cs:1180,1187,1494` + `3` `xaml.cs:414,884,2004`), không phải `18` *(toàn dự án vẫn đúng `86` lời gọi + `1` định nghĩa)*.
2. **`P4` (`DrawVfd`):** Có **`13` call-site tĩnh** (`7` trực tiếp + `4` qua `DrawVfdKeyCap` ở `Automation.cs:139-142` Avalonia / `136-139` WPF + `2` `DrawPinLabel`); số lần thực thi mỗi frame phụ thuộc số chân terminal của VFD.
3. **Đủ `20/20` tệp `ComponentRenderer*.cs`:** `ComponentRenderer.Contactor.cs` (`292` Avalonia / `290` WPF) và `ComponentRenderer.Sources.cs` (`284` Avalonia / `282` WPF) đều có **`0` `new RotateTransform`** → giữ nguyên kết luận **`8` điểm WPF / `0` điểm Avalonia**.
4. **Cập nhật 6 tọa độ `G2` & neo `[VERIFY-18]`:** `Tables.cs:1054-1128` (diff `:1074-1093`), `Tables.cs:1343-1442` (`JumpToDiagnostic`), `MainWindow.xaml.cs:343-366` (debounce gồm `RecordSnapshot:361`), `WireRouter.cs` WPF `:284-478` / Avalonia `:285-486`, `PlcLadderView.axaml.cs:357-388` (`RefreshLiveState`) và `:3024-3103` (`OnSaveNodeEditClick`), `AvaloniaWiringCanvas.cs:325-338, 340-381, 766-874, 876-970`.

---

## 2. Những gì KHÔNG làm (Out of Scope)

- **`P6` (`WiringSim.Android`):** Giữ nguyên **`0` tệp Android** (`MainActivity.cs` đã có `Egl/Vulkan/Software`, `PreferredRefreshRate`, `SetFrameRate` API 30+, `hardwareAccelerated="true"`). Không sửa `App.axaml.cs`.
- **`WiringSim.Core`:** Không sửa `CircuitSerializer.cs` (`[VERIFY-15](a)`), không sửa `PlcScanScheduler.cs` / `PlcCompilerAndRuntime.cs` (`AdvanceForScan`), không sửa `Strings.vi.json` / `Strings.en.json`.
- **`F6, F8..F11, C*/D*`:** Hoãn sang `FEAT-005+`.
- **Tính năng mới trên Avalonia:** Không bổ sung Watch Table / Force Table / MemConfig Popup trong đặc tả ổn định hóa này.

---

## 3. Bảng hành vi chi tiết & Trường hợp biên (`BH-xx`)

| Mã | Ngữ cảnh / Điều kiện vào | Hành vi mong đợi | Biên & Ngoại lệ |
|---|---|---|---|
| **BH-01** | Sửa ô `MemConfig` / `Watch` / `Force` / `Tags` mà giá trị không đổi | `0` `PushUndoSnapshot`, `0` `NotifyProgramChanged` | Tab qua 3 ô `MemConfig` không đổi → `0` snapshot undo |
| **BH-02** | Ghi snapshot undo vs lưu tệp `.json` | `includeTimestamp: false` cho undo (`SavedAt = DateTime.UnixEpoch`); `true` cho `SaveToFile` / `SaveProjectAsync` | File `.json` cũ có `SavedAt` thật vẫn nạp chuẩn (backward compat) |
| **BH-03** | Bật/tắt contact switcher hoặc banner đóng nhánh trên WPF Graph | Overlay cập nhật tại chỗ, không gọi `RenderNetworks()` | `Esc` đóng overlay tại chỗ; giữ nguyên 6 điểm `IsDoubleClickEvent` Graph |
| **BH-04** | Gọi `JumpToDiagnostic` (`Tables.cs:1343-1442`) sau `B2-cleanup` | Điều hướng qua Graph mode, không rebuild toàn bộ | Phải refactor 3 điểm gọi `SelectAndScrollNode` (`:1387,:1420,:1441`) trước khi xóa Legacy |
| **BH-05** | Kéo/thả dây và `OnRender` / `Render` | `AnalyzeWireTopology` chỉ chạy trong `RebuildWireRoutes` / nhả chuột; lọc AABB + tách ngang–đứng + `crossSin < 0.34` + `Terminal NetRoot` trên cả 2 nền | Chế độ `Curved` bỏ qua topology (giữ hợp đồng hiện hành) |
| **BH-06** | Vẽ/hover dây `Curved` đang chọn | Tái dùng cache `StreamGeometry` + `CubicBezierSpan` theo `RouteVersion` | Dây nháp WPF dùng draft dash pen cache (parity Avalonia) |
| **BH-07** | `FormattedTextCache` khi số đo V/A/Hz/timer biến thiên | LRU/clock eviction giữ `1024` entries nóng; `cacheable = false` cho chuỗi động; không `.Clear()` flush-all trừ đổi DPI/ngôn ngữ/theme | `0` `new RotateTransform` trong cả 20 tệp `ComponentRenderer*.cs` |
| **BH-08** | Mạch đứng yên ở chế độ Simulation (Avalonia) | RAF ngừng re-schedule khi `needsRedraw == false`; tái dùng delegate, không cấp phát closure per-frame | Đánh thức lại RAF qua `NotifySimulationTickCompleted` / `UserInteracted` / đổi chế độ |
| **BH-09** | Vẽ lưới chấm ở zoom `1.0`, `1920×1080` (Avalonia) | `1` draw call qua tile brush / cached geometry; ngưỡng ẩn `0.42`, minor `12 px` khớp WPF | `_hitZones` chỉ lưu thiết bị trong viewport + `100 px` đệm (`DEV-12`) |
| **BH-10** | Mở editor PLC (Avalonia `BindPlc`) | Đúng `1` lần `RebuildNetworksUi()` + lazy tab ẩn; PLC monitor `10 Hz` (divider `/2`) parity WPF | Bấm chip tiếp điểm đang active (`:2842`) không push undo |
| **BH-11** | Lần đầu chạm kiểu `PlcLadderEditorControl` (mở PLC Ladder / kéo PLC ra bàn vẽ) | Không crash `.cctor()`; mọi brush tĩnh khởi tạo an toàn bất kể thứ tự tệp `partial` | `EditorBrushCache` lazy-init (`??=`), chỉ gọi từ UI thread STA của WPF |

---

## 4. Hợp đồng API & Danh sách tệp được phép sửa (`API Contracts & File Allowlist`)

### 4.1. Chữ ký API hiện có được bảo toàn (No Breaking Changes)

- `CircuitSerializer.SerializeToJsonString(..., bool includeTimestamp = true)` (`CircuitSerializer.cs:106`)
- `ComponentRenderer.FormatText(...)`, `CreateSolid(string)`, `CreatePen(string, double)`, `DrawComponent(...)`
- `WireRouter.RouteAllWires(...)`, `AnalyzeWireTopology(...)`, `BuildWireGeometry(...)`
- `PlcLadderEditorControl.RefreshOnlineMonitoring()`, `PlcLadderView.BindPlc(...)`, `RebuildNetworksUi()`
- `AvaloniaWiringCanvas.NotifySimulationTickCompleted()` (`:325-338`)

### 4.2. Phương thức / overload mới & mở rộng

- **Mới (public, WPF):** `WiringCanvasControl.NotifySimulationTickCompleted()` — parity phương thức cùng tên trên `AvaloniaWiringCanvas`, khử `InvalidateVisual()` vô điều kiện tại `MainWindow.xaml.cs:149`.
- **Mở rộng (overload / internal, giữ nguyên chữ ký public cũ):** `FormatText(..., bool cacheable = true)` hoặc helper nội bộ tương đương cho `FormattedTextCache` (không làm gãy caller/reflection cũ).
- **Mới (private, WPF):** Helper cache/freeze transform xoay dùng chung trong `ComponentRenderer.cs` cho 8 điểm partial.
- **Xóa (private, `B2-cleanup`):** Các hàm private Legacy chết (`RenderNetworksLegacy`, `BuildElementVisual`, `NavigateHorizontal`, `NavigateVertical`, `UpdateSelectionVisualsInPlace`, `SelectAndScrollNode`, `_nodeSelectionBorders`, `_emptySlotBorders`, 3 điểm chết `IsDoubleClickEvent`).

### 4.3. Danh sách tệp được phép sửa / tạo mới (`File Allowlist` — `21` đường dẫn duy nhất, **`0` tệp Android**, **`0` tệp `.cs` Core**)

> **Thứ tự thực thi:** **`B1 → B3 → B4 → B2 → B2-cleanup → B5 → G5-fix`** *(mỗi batch build + test xanh, kiểm toán độc lập và chạy `G5-smoke-lite` trước khi sang batch kế tiếp).*

| Batch | Tệp | Tầng | Mới/Sửa | Lý do |
|---|---|---|---|---|
| **B1** (`F1/F2/F3`) | `WiringSim/UI/Controls/PlcLadderEditorControl.Tables.cs` | Tầng 2 — WPF | Sửa | Gọn hóa diff ở `tbAddr` (`BuildTagDataRow:554-577`), tránh `UpdateMemConfigPreviews()` dư khi Tab không đổi giá trị. |
| **B1** (`F1/F2/F3`) | `WiringSim/UI/Controls/PlcLadderEditorControl.Advanced.cs` | Tầng 2 — WPF | Sửa | Đồng bộ chuẩn diff cho `BuildForceDataRow` / `OnStopOutputModeChanged`. |
| **B3** (`P2/P1`) | `WiringSim/UI/Controls/WiringCanvasControl.cs` | Tầng 2 — WPF | Sửa | Thêm `NotifySimulationTickCompleted()` hash-check và cache `CubicBezierSpan` theo `RouteVersion`. |
| **B3** (`P2/P1`) | `WiringSim/UI/MainWindow.xaml.cs` | Tầng 2 — WPF | Sửa | Thay `WiringCanvas.InvalidateVisual()` vô điều kiện (`:149`) bằng `WiringCanvas.NotifySimulationTickCompleted()`. *(Không sửa ở `B1`.)* |
| **B3** (`P2/P1`) | `WiringSim/UI/Helpers/WireRouter.cs` | Tầng 2 — WPF | Sửa | Tối ưu `AnalyzeWireTopology` (`:284-478`, AABB + tách ngang–đứng) + đồng bộ `crossSin < 0.34` và `NetRoot`. |
| **B3** (`P2/P1`) | `WiringSim.Avalonia/Controls/AvaloniaWiringCanvas.cs` | Tầng 3 — Avalonia | Sửa | Khử LINQ `Take(2).ToArray()` trong pinch (`:1430`) và closure `FlushPendingDragMove(gen)` (`:1613,:1615`). |
| **B3** (`P2/P1`) | `WiringSim.Avalonia/Helpers/WireRouter.cs` | Tầng 3 — Avalonia | Sửa | Đồng bộ tối ưu `AnalyzeWireTopology` (`:285-486`, AABB + tách ngang–đứng) và giảm cấp phát tạm trong `RouteDirtyWires`. |
| **B4** (`P3/P4`) | `WiringSim/UI/Controls/WiringCanvasControl.cs` | Tầng 2 — WPF | Sửa | Cache `DraftDashPen` (`:2323-2328`) và `Typeface` (`:2351,2355`). |
| **B4** (`P3/P4`) | `WiringSim/UI/Controls/ComponentRenderer.cs` | Tầng 2 — WPF | Sửa | LRU/clock `1024` entries cho `FormattedTextCache` (`:107,562-591`) + `cacheable = false` + `DashedPenCache` + helper transform xoay + khử nối chuỗi `DrawAuxPairColumn:478`. |
| **B4** (`P3/P4`) | `WiringSim/UI/Controls/ComponentRenderer.Loads.cs` | Tầng 2 — WPF | Sửa | Thay 2 điểm `new RotateTransform` (`:295,:303`). |
| **B4** (`P3/P4`) | `WiringSim/UI/Controls/ComponentRenderer.Meters.cs` | Tầng 2 — WPF | Sửa | Thay 1 điểm `new RotateTransform` (`:322`). |
| **B4** (`P3/P4`) | `WiringSim/UI/Controls/ComponentRenderer.Relays.cs` | Tầng 2 — WPF | Sửa | Thay 1 điểm `new RotateTransform` (`:605`). |
| **B4** (`P3/P4`) | `WiringSim/UI/Controls/ComponentRenderer.Sensors.cs` | Tầng 2 — WPF | Sửa | Thay 1 điểm `new RotateTransform` (`:619`). |
| **B4** (`P3/P4`) | `WiringSim/UI/Controls/ComponentRenderer.Switches.cs` | Tầng 2 — WPF | Sửa | Thay 3 điểm `new RotateTransform` (`:346,:863,:932`). |
| **B4** (`P3/P4`) | `WiringSim.Avalonia/Controls/ComponentRenderer.cs` | Tầng 3 — Avalonia | Sửa | Đồng bộ LRU/clock `1024` entries + `cacheable = false` (`:106,540-574`) và khử nối chuỗi `DrawAuxPairColumn:478`. |
| **B2** (`F4/F5/F7`) | `WiringSim/UI/Controls/PlcLadderEditorControl.GraphCanvas.cs` | Tầng 2 — WPF | Sửa | Chuyển `OpenInPlaceContactSwitcher` & `_closingBranchSource` sang overlay tại chỗ, giảm cấp phát brush trong `UpdateGraphSelectionInPlace()`. |
| **B2** (`F4/F5/F7`) | `WiringSim/UI/Controls/PlcLadderEditorControl.Tables.cs` | Tầng 2 — WPF | Sửa | Refactor 3 điểm gọi `SelectAndScrollNode` (`:1387,:1420,:1441`) sang Graph mode; khử cấp phát chuỗi khóa & `GetSystemAndClockTags()` trong `RefreshTagLiveValuesInPlace()` (`:328-359`). |
| **B2** (`F4/F5/F7`) | `WiringSim.Avalonia/Views/PlcLadderView.axaml.cs` | Tầng 3 — Avalonia | Sửa | Khử gọi trùng `RebuildNetworksUi()` trong `BindPlc()` (`:349-350`), lazy-build tab ẩn, thêm diff cho chip tiếp điểm (`:2842`). |
| **B2** (`F4/F5/F7`) | `WiringSim.Avalonia/Views/MainView.axaml.cs` | Tầng 3 — Avalonia | Sửa | Thêm divider `/2` (`10 Hz`) cho `PlcLadderOverlayView.RefreshLiveState()` (`:491`). |
| **B2-cleanup** (`F4`) | `WiringSim/UI/Controls/PlcLadderEditorControl.xaml.cs` | Tầng 2 — WPF | Sửa | Xóa khối Legacy chết (`RenderNetworksLegacy`, `BuildElementVisual`, `NavigateHorizontal`, `NavigateVertical`, `UpdateSelectionVisualsInPlace`, `SelectAndScrollNode`, `_nodeSelectionBorders`, `_emptySlotBorders`, 3 điểm chết `IsDoubleClickEvent`). |
| **B2-cleanup** (`F4`) | `WiringSim/UI/Controls/PlcLadderEditorControl.GraphCanvas.cs` | Tầng 2 — WPF | Sửa (giới hạn 2 dòng) | Gỡ đúng 2 lời gọi `.Clear()` của `_nodeSelectionBorders` (`L506`) / `_emptySlotBorders` (`L508`) trong `RenderNetworksGraph()` khi xóa 2 dict Legacy theo §4.2. |
| **B5** (`P5/P9`) | `WiringSim.Avalonia/Controls/AvaloniaWiringCanvas.cs` | Tầng 3 — Avalonia | Sửa | **P5:** dừng re-schedule RAF khi mạch tĩnh (`:359-366`), đánh thức từ `NotifySimulationTickCompleted` (`:325-338`), tái dùng delegate (`:351`). **P9:** tile brush `1` draw call cho `DrawGrid` (`:1069-1099`) + đồng bộ ngưỡng `0.42` / `12 px`. |
| **B5** (`P5/P9`) | `WiringSim/UI/Controls/WiringCanvasControl.cs` | Tầng 2 — WPF | Sửa (CHỈ comment) | Ghi chú `DEV-12` (`_hitZones` viewport +100px đệm) tại `OnRender`; **KHÔNG** đổi logic (`WPF_COMMENT_ONLY_GATE`: mọi `+` là comment `//`/`///`, `0` dòng `-`). |
| **G5-fix** (`P0`) | `WiringSim/UI/Controls/PlcLadderEditorControl.Tables.cs` | Tầng 2 — WPF | Sửa | Lazy-init `EditorBrushCache` (`??=`) + comment STA để miễn nhiễm thứ tự `.cctor()` giữa các tệp `partial` (crash P0 phát hiện tại G5 Smoke). |
| **Tests** | `WiringSim.Tests/UiStabilizationTests.cs` | Kiểm thử — xUnit | Mới | Bộ test hồi quy, parity tĩnh & hiệu năng **`S50..S59`** (`10` `[Fact]`). |
| **SDD** | `specs/FEAT-004-UI-Performance-Stabilization.md` | Tài liệu SDD | Sửa | Đặc tả này. |
| **SDD** | `specs/00_PROJECT_INVARIANTS.md` | Tài liệu SDD | Sửa *(sau merge)* | Ratchet mốc nền **`141 → 151/151`**. |

*(Ghi nhận: `WiringSim.Core/Models/Serialization/CircuitSerializer.cs` đã **LOẠI** khỏi Allowlist `v1.1` theo `G2.4` và `[VERIFY-15](a)`.)*

---

## 5. Ma trận kiểm thử bắt buộc (`S50..S59` — `10` `[Fact]`, dự phóng `151/151`)

> **Quy tắc đếm chuẩn (`00_PROJECT_INVARIANTS.md:70`):** `141 + 10 = 151/151 Passed` (`0 Failed`, `0 Skipped`).

| Mã | Tên `[Fact]` dự kiến | Mục phủ | Tiêu chí kiểm chứng |
|---|---|---|---|
| **S50** | `S50_UndoDedup_SavedAtExcluded_AndNoSpuriousUndo` | `F1, F2, F3` | `CircuitHistoryManager.RecordSnapshot` (`includeTimestamp: false`) khử trùng 100% khi gọi liên tiếp; `SaveToFile` vẫn giữ `SavedAt`; diff check hoạt động ở `ApplyMemConfigFromPopup` & bảng Tags/Watch/Force. |
| **S51** | `S51_UiParity_GraphOverlayInPlace_AndLegacyRemoved` | `F4` | Đọc tĩnh xác nhận `OpenInPlaceContactSwitcher` / `_closingBranchSource` không gọi `RenderNetworks()`; `IsDoubleClickEvent` chỉ còn đúng 6 điểm Graph; Legacy chết đã xóa sạch sau `B2-cleanup`. |
| **S52** | `S52_UiParity_BindPlcNoDuplicateRebuild_AndMonitor10Hz` | `F5, F7` | Đọc tĩnh xác nhận `BindPlc()` không gọi trùng `RebuildNetworksUi()`; cả WPF `MainWindow` và Avalonia `MainView` đều có divider `/2` (`10 Hz`) cho PLC monitor. |
| **S53** | `S53_UiParity_StaticCircuitNoUnconditionalInvalidate` | `P2, P9` | Đọc tĩnh xác nhận `MainWindow.xaml.cs` không gọi `WiringCanvas.InvalidateVisual()` vô điều kiện; `AvaloniaWiringCanvas.DrawGrid` dùng tile brush (`1` draw call) và đồng bộ ngưỡng ẩn lưới `0.42` / `12 px` với WPF. |
| **S54** | `S54_WireRouter_AnalyzeWireTopology_AabbPrunedAndParity` | `P1, P2` | Xác nhận cả 2 `WireRouter.cs` có lọc AABB / tách ngang–đứng (giảm số cặp kiểm tra dư thừa), đồng bộ `crossSin < 0.34` và `Terminal NetRoot` giữa WPF và Avalonia. |
| **S55** | `S55_ComponentRenderer_NoRotateTransformAlloc_AndDraftPenCached` | `P3, P4` | Đọc tĩnh xác nhận `0` `new RotateTransform` trong cả 20 tệp `ComponentRenderer*.cs`; `DrawDraftPolylinePreview` (WPF) dùng draft dash pen cached; `DrawShortCircuitMarker` cache `Typeface`. |
| **S56** | `S56_ComponentRenderer_NoFlushAllCache_AndZeroAllocStaticHit` | `P4` | Kiểm tra nhánh tĩnh/cache-hit của `ComponentRenderer` không kích hoạt flush-all và không nối chuỗi `"#55" + colorHex[1..]` mỗi frame trong `DrawAuxPairColumn`. |
| **S57** | `S57_FormattedTextCache_LruEviction_PreservesHotLabels` | `P4` | Xác nhận `FormattedTextCache` dùng LRU/clock eviction (`1024` entries nóng) + hỗ trợ `cacheable = false` cho giá trị động, không gọi `.Clear()` toàn bộ khi vượt ngưỡng. |
| **S58** | `S58_AvaloniaAnimationLoop_StopsWhenIdle_AndReusesDelegate` | `P5` | Đọc tĩnh xác nhận `AvaloniaWiringCanvas.OnAnimationFrame` ngừng `ScheduleNextAnimationFrame()` khi `needsRedraw == false` và không cấp phát lambda closure `_ => OnAnimationFrame(gen)` mỗi frame. |
| **S59** | `S59_PlcEditorStaticInitOrder_BrushCacheLazyInit` | `BH-11` (`P0`) | Đọc tĩnh xác nhận `EditorBrushCache` khai báo nullable không initializer, `CreateBrush` dùng `EditorBrushCache ??= new(` trước mọi truy cập, khóa counts brush tĩnh (`GraphCanvas=13`, `Tables=2`) và có comment giả định STA. |

---

## 6. Danh sách điểm cần xác nhận (`[VERIFY-14..21]` — đã chốt tại `G1`)

| Mã | Phương án chốt | Lý do kỹ thuật ngắn | Ràng buộc bắt buộc khi triển khai |
|---|---|---|---|
| **`[VERIFY-14]`** | **Phương án `(B)`:** Cụm A + Cụm B **không chạm Android** | `F1/F2/F3/F5` chỉ cần dọn nhẹ; `P5/P9` là 2 nút thắt lớn trên Mobile. | Tuyệt đối **`0` tệp** trong `WiringSim.Android/` và `App.axaml.cs`. |
| **`[VERIFY-15]`** | **Phương án `(a)`:** Giữ nguyên `includeTimestamp` | Dedup undo đã chính xác 100%, không rủi ro tương thích ngược `.json` cũ. | Loại `CircuitSerializer.cs` khỏi Allowlist; khóa bằng `S50`. |
| **`[VERIFY-16]`** | Overlay in-place + giữ `IsDoubleClickEvent` 6 điểm Graph + tách **`B2-cleanup`** | Giảm rebuild và cô lập rủi ro diff ~1.700 dòng Legacy. | Refactor 3 điểm `SelectAndScrollNode` (`Tables.cs:1387,1420,1441`) trước khi xóa Legacy. |
| **`[VERIFY-17]`** | **LRU/clock `1024` entries** + `cacheable = false` + thay **8 điểm `new RotateTransform`** WPF | Loại bỏ spike `.Clear()` ở 2048 entries và cấp phát transform mỗi frame trên WPF. | Đồng bộ WPF & Avalonia; giữ `0` `new RotateTransform` ở cả 20 tệp `ComponentRenderer*.cs`. |
| **`[VERIFY-18]`** | Giữ `TopLevel.RequestAnimationFrame`, **ngừng re-schedule khi mạch tĩnh** + tái dùng delegate | Chặn vòng RAF nền 60–120 Hz & closure GC Gen0; không phụ thuộc `IRenderTimer`. | Đánh thức qua `NotifySimulationTickCompleted` / `UserInteracted` / đổi chế độ. |
| **`[VERIFY-19]`** | **Không phá tiền lệ `0` tệp Android** (`FEAT-002/003`) | `MainActivity.cs` đã có `Egl/Vulkan/Software`, `PreferredRefreshRate`, `SetFrameRate` API 30+. | Đánh dấu `P6` đạt cấu hình nền; không thêm `ISurfaceHolderCallback`. |
| **`[VERIFY-20]`** | **Phương án `(a)`:** Chấp nhận `_hitZones` theo viewport (`+100 px`); `DrawGrid` tile brush `1` draw call | Giảm đột biến ~`5.184` draw call xuống `1` draw call mà không động hit-test. | Đồng bộ ngưỡng ẩn lưới `0.42` / minor `12 px` với WPF. |
| **`[VERIFY-21]`** | **`S50..S59` (`10` `[Fact]`, `151/151`)** · Thứ tự **`B1 → B3 → B4 → B2 → B2-cleanup → B5 → G5-fix`** | Bám chuẩn ratchet `00_PROJECT_INVARIANTS.md:70`; tách test headless vs đo thiết bị thật + `G5-smoke-lite`. | Giữ `S30 = S49 = 0 B`, `0 Error / 0 C# Warning`, không sửa `AdvanceForScan` hay 4 khóa `Str.Plc.*`. |

---

## 7. Ma trận truy vết (`REQ → BH → S`)

| REQ | Mô tả ngắn | BH | S |
|---|---|---|---|
| **REQ-01** | `F1/F2/F3` diff-commit & dedup `SavedAt` | `BH-01`, `BH-02` | `S50` |
| **REQ-02** | `F4` overlay in-place & dọn Legacy (`B2-cleanup`) | `BH-03`, `BH-04` | `S51` |
| **REQ-03** | `F5/F7` khử rebuild trùng `BindPlc` & monitor `10 Hz` | `BH-10` | `S52` |
| **REQ-04** | `P2/P9` không redraw vô điều kiện mạch tĩnh & `DrawGrid` tile brush | `BH-05`, `BH-09` | `S53` |
| **REQ-05** | `P1/P2` tối ưu `AnalyzeWireTopology` & parity `crossSin`/`NetRoot` | `BH-05` | `S54` |
| **REQ-06** | `P3/P4` zero-alloc renderer, bỏ 8 `RotateTransform` & LRU `FormattedTextCache` | `BH-06`, `BH-07` | `S55`, `S56`, `S57` |
| **REQ-07** | `P5` dừng RAF khi mạch tĩnh & tái dùng delegate | `BH-08` | `S58` |
| **REQ-08** | An toàn thứ tự khởi tạo `static` tầng UI (chống crash `.cctor()` trên `partial class`) | `BH-11` | `S59` |

---

## 8. Ngân sách hiệu năng & Cấp phát bộ nhớ (Performance & Allocation Budget)

> Tách rõ **kiểm chứng tự động headless (`net8.0`)** với **đo thực nghiệm trên thiết bị thật** *(không đưa số đo GPU vào xUnit)*.

| Đường nóng | Ngân sách / Mục tiêu | Phương pháp kiểm chứng |
|---|---|---|
| `AdvanceForScan` & Drag-Close (`S30`, `S49`) | **`0 B`** (bất biến tuyệt đối) | xUnit hồi quy `G3` (`141/141`) |
| Avalonia `DrawGrid` @ `1920×1080`, zoom `1.0` | **`1` draw call** (giảm từ ~`5.184`) | Đọc tĩnh `S53` |
| Avalonia RAF khi mạch tĩnh (Simulation) | **`0` frame re-schedule/giây**, `0` closure per-frame | Đọc tĩnh `S58` + đo thiết bị thật |
| WPF `MainWindow` khi mạch tĩnh (Simulation) | **`0` `InvalidateVisual` vô điều kiện** mỗi tick `50 ms` | Đọc tĩnh `S53` + đo thiết bị thật |
| `ComponentRenderer` (`20/20` tệp) | **`0` `new RotateTransform`**, **`0` flush-all `FormattedTextCache`** | Đọc tĩnh `S55`, `S56`, `S57` |
| `AnalyzeWireTopology` (`60` dây) | Giảm bậc quét cặp bằng AABB + tách ngang–đứng *(đo ms baseline khi triển khai `B3`)* | Kiểm chứng logic `S54` + đo tay `G4` |
| Frame-time thực tế trên mạch `50+` linh kiện | **`≤ 8.33 ms` (`120 FPS`)** trên Lenovo LOQ 15APH8 (WPF) & Xiaomi 17 / RedMagic 9 (Android) | Đo thực nghiệm ngoài xUnit |

---

## 9. Sổ lệch chuẩn có kiểm soát (`DEV-xx` — Deviations Register)

> Kế thừa nguyên vẹn **`DEV-01..DEV-11`** từ `FEAT-001` (`DEV-01..08`), `FEAT-002` (`DEV-09`), `FEAT-003` (`DEV-10..11`). `FEAT-004 v1.1` bổ sung **`DEV-12..DEV-14`**:

| Mã | Lệch chuẩn / Đánh đổi có chủ đích | Lý do kỹ thuật | Phạm vi & Kiểm chứng |
|---|---|---|---|
| **DEV-12** | `_hitZones` chỉ lưu thiết bị trong viewport + `100 px` đệm | Chấp nhận đánh đổi của culling AABB (`[VERIFY-20](a)`); người dùng chỉ thao tác trong viewport. | `B5` (ghi comment tại cả 2 canvas) |
| **DEV-13** | Giữ trường `"SavedAt"` trong snapshot undo ở hằng `DateTime.UnixEpoch` | Bảo toàn tương thích ngược `.json` cũ (`[VERIFY-15](a)`) thay vì `[JsonIgnore]` hay hash riêng. | `S50` (không sửa `CircuitSerializer.cs`) |
| **DEV-14** | `S50..S58` kiểm thử tĩnh/logic headless trên `net8.0` | Mở rộng mô hình `DEV-11` (`FEAT-003`): không dựng cửa sổ UI/GPU trong xUnit; mục tiêu `≤ 8.33 ms @ 120 FPS` đo riêng trên thiết bị thật. | `UiStabilizationTests.cs` |

---

## 10. Khối ký chốt chủ dự án, Cổng kiểm duyệt & Changelog

### 10.1. Khóa bất biến phải bảo toàn

- `WiringSim.Core/Resources/Strings.vi.json` & `Strings.en.json` (`1.007` dòng): `:475` (`Str.Plc.OpenBranch`), `:476` (`Str.Plc.CloseBranch`), `:506` (`Str.Plc.ErrOpenBranchNoOutput`), `:507` (`Str.Plc.ErrEmptyParallel`).
- `AdvanceForScan`: `1` định nghĩa (`PlcScanScheduler.cs:41`) + `1` điểm gọi (`PlcCompilerAndRuntime.cs:1400`).
- `PlcBranchAndLayoutTests.cs`: bảo toàn nguyên vẹn `12` `[Fact]` (`S47..S49` tại `:480, :531, :618`).
- `S30 = S49 TotalAlloc = 0 B`.

### 10.2. Cổng kiểm duyệt (`G1..G5`)

- [x] **G1** — Chủ dự án chốt `[VERIFY-14..21]` (`2026-12-18`, phương án `(B)`, `0` tệp Android, tách `B2-cleanup`, dự phóng `150/150`).
- [x] **G2** — Kiểm chứng mã nguồn, `Single-Active-FEAT` & Allowlist (`2026-12-18`, `FEAT004_G2_G3_Report.md`: loại `CircuitSerializer.cs`, bỏ `MainWindow.xaml.cs` khỏi `B1`, xác nhận `DEV-11`).
- [x] **G3** — Kiểm chứng hồi quy & va chạm tên (`2026-12-18`: `0 Error / 0 C# Warning`, `141/141 Passed`, `0` va chạm `S50..S58`).
- [x] **G4** — Chủ dự án (Đặng Đình Nam) ký `APPROVED`, khóa cứng Allowlist §4.3 → **chỉ sau bước này mới sửa `.cs`/`.xaml`/`.axaml`**.
- [x] **G5** — PASS trọn bộ 7 mục trên PC (Lenovo LOQ 15APH8, WPF) & Android (xác nhận bởi Chủ dự án Đặng Đình Nam ngày 2026-12-22; đóng `WARN-P0-1` sau `G5-fix` `fba0da4`; không bịa số đo ms rời ngoài headless `S30/S54`).

### 10.3. Changelog

- **`v1.0` (`2026-12-18`):** Khởi tạo từ `FEAT004_Survey_Step0_v2.md`; G1 chốt `[VERIFY-14..21]`.
- **`v1.1` (`2026-12-18`):** Dựng lại đúng khung 10 mục `specs/TEMPLATE_FEATURE_SPEC.md v1.1`; bổ sung `BH-01..BH-10`, API Contracts `§4.1/§4.2`, Ma trận truy vết `REQ → BH → S`, Ngân sách hiệu năng `§8`, Sổ lệch chuẩn `DEV-12..DEV-14` (kế thừa `DEV-01..DEV-11`); cập nhật 6 tọa độ `G2` + neo `[VERIFY-18]`; **loại `CircuitSerializer.cs`**, bỏ `MainWindow.xaml.cs` khỏi `B1` (giữ ở `B3`), chốt `21` đường dẫn duy nhất / `0` tệp Android; tích `[x] G1, G2, G3`.
- **`v1.2` (`2026-12-22`):** Mở rộng Allowlist `B2-cleanup` trong `§4.3` thêm `WiringSim/UI/Controls/PlcLadderEditorControl.GraphCanvas.cs` (giới hạn đúng 2 dòng xóa `.Clear()` tại `L506` và `L508` của `_nodeSelectionBorders`/`_emptySlotBorders` trong `RenderNetworksGraph()`); tổng số đường dẫn duy nhất vẫn giữ nguyên `21` (`0` tệp Android); giữ nguyên tên `S51`, `BH-03`/`BH-04`, `N1–N4` và mọi khóa bất biến; Chủ dự án ký lại G4.
- **`v1.3` (`2026-12-22`):** Mở rộng Allowlist `B5` trong `§4.3` thêm `WiringSim/UI/Controls/WiringCanvasControl.cs` giới hạn **comment-only** để đóng `DEV-12` tại cả 2 canvas (`WPF_COMMENT_ONLY_GATE`); tổng số đường dẫn duy nhất vẫn giữ nguyên `21` (`0` tệp Android); giữ nguyên `S53`/`S58`, `BH-08`/`BH-09`, `N1–N4` và mọi khóa bất biến; Chủ dự án ký lại G4.
- **`v1.4` (`2026-12-22`):** Mở batch vá P0 **`G5-fix`** (Allowlist 2 tệp đã có sẵn: `PlcLadderEditorControl.Tables.cs`, `UiStabilizationTests.cs`) sau crash `.cctor()` (`NullReferenceException` tại `CreateBrush`) phát hiện ở G5 Smoke; thêm `BH-11` / `REQ-08` / `S59` (`S59_PlcEditorStaticInitOrder_BrushCacheLazyInit`); nâng mốc dự phóng `150 → 151/151` (`10` `[Fact]`); bổ sung cổng `[ ] G5` và quy tắc `G5-smoke-lite`; giữ nguyên `21` đường dẫn duy nhất (`0` tệp Android) và mọi khóa bất biến; Chủ dự án ký lại G4.
- **`v1.5` (`2026-12-22`):** Đóng **`FEAT-004`** (`APPROVED → IMPLEMENTED`), tích `[x] G5` (PASS trọn bộ 7 mục PC + Android), chốt mốc nền **`151/151` Passed** (`0 Failed`, `0 Skipped`; `0 Error / 0 C# Warning`, giữ `2` cảnh báo đóng gói Android `XA0141`; `S30 = S49 = 0 B`, số đo `G5-fix`: `S30 TotalAlloc = 0 B | 0,0091 ms/scan`), ratchet `specs/00_PROJECT_INVARIANTS.md` từ `v1.4 → v1.5`, và ghi danh mục `WARN`/`INFO` bàn giao sang `FEAT-005` (i18n English-first) và `FEAT-006` (3D Lab DirectX 11 / HelixToolkit.Wpf.SharpDX + Điện–Khí nén).
  - **Chuỗi commit Spec:** `28dd06a` (`v1.1`), `07d6691` (`v1.2`), `971751c` (`v1.3`), `1fbe49d` (`v1.4`).
  - **Chuỗi commit Code/Tests:** `cd4cf47` (`B1`, `142/142`), `8a2f7d0` (`B3`, `143/143`), `43ec3ac` (`B4`, `146/146`), `089af40` (`B2`, `147/147`), `8a31eb0` (`B2-cleanup`, `148/148`), `d6c7e68` (`B5`, `150/150`), `fba0da4` (`G5-fix`, `151/151`).

### 10.4. Danh mục `WARN` / `INFO` bàn giao (`FEAT-005` i18n · `FEAT-006` 3D Lab)

**Bàn giao `FEAT-005` — I18N English-First:**
- `INFO-B2-2` (trước là `WARN-B2-2`) — `PlcLadderView.RefreshLocalizedTexts` rà `_tagsTabDirty` khi đổi ngôn ngữ lúc tab Tags ẩn. **G5 Smoke mục 6 PASS (không tái hiện) ⇒ hạ cấp xuống INFO**; giữ hạng mục hardening trong `FEAT-005`.

**Bàn giao `FEAT-006` — 3D Lab (DirectX 11 / HelixToolkit.Wpf.SharpDX) + Điện–Khí nén:**
- `WARN-DashedPen` — 2 điểm cấp phát `Pen` nét đứt ngoài Allowlist `B4` (`ComponentRenderer.Contactor.cs:127`, `ComponentRenderer.Sources.cs:256`) chuyển sang `CreateDashedPen`.
- `WARN-AvaloniaCacheableFalse` — Avalonia chưa có điểm gọi `cacheable: false`; bổ sung đối xứng khi mở rộng renderer.
- `INFO-1` — `PartRotationCache` 2048 ô (bước 0.5°) với ≥3 động cơ quay ở tọa độ rời rạc: miss tăng nhẹ, không flush-all.
- `INFO-B2c-2` — `StartInlineEdit` / `CancelInlineEdit` / `_inlineEditNode` còn sót sau `B2-cleanup` (0 warning, đã vô hại).
- `INFO-B2c-5` — `S51` / `S59` khóa cứng 5 tệp partial `PlcLadderEditorControl*.cs` + 8 ký hiệu Legacy; thêm partial mới phải cập nhật counts cùng commit.
- `INFO-STATIC-1` — giữ kiểm tra tĩnh thứ tự khởi tạo `static` khi thêm lớp partial dùng cache tĩnh.
- `INFO-G5fix-2` — giả định UI thread STA cho `EditorBrushCache` lazy-init; nếu phát sinh truy cập off-thread thì chuyển sang nested static holder (CLR bảo đảm lazy thread-safe).

**Housekeeping ngoài phạm vi FEAT:** `WARN-BuildEnv` đã đóng cho `B5`; phần còn lại là cài workload `wasm-tools-net10` cho SDK 11 hoặc pin SDK 10.0.405 — xử lý như chore môi trường, không tính vào Allowlist FEAT.

---

### Biên bản ký chốt Cổng `G4` (`N1–N4` & Ánh xạ test `N2`)

> **Tuyên bố ký chốt:** "Tôi ký chốt Cổng G4 ngày 2026-12-18: chuyển `specs/FEAT-004-UI-Performance-Stabilization.md` v1.1 sang `APPROVED`, khóa cứng Allowlist §4.3 (21 đường dẫn duy nhất, 0 tệp Android), chấp nhận ghi chú N1–N4 (áp dụng N4 theo overload 6 tham số `bool cacheable` không default để tránh `CS0121`) và ánh xạ test theo batch N2."
> — **Người ký:** Đặng Đình Nam · **Ngày:** `2026-12-18`

- **`N1` (bút lục §4.1 báo cáo `G2+G3`):** Bảng §4.1 liệt kê 22 đường dẫn duy nhất (19 tệp code/UI + 2 SDD đã tồn tại, 1 tệp test mới `WiringSim.Tests/UiStabilizationTests.cs`); sau khi loại `CircuitSerializer.cs` ở `v1.1` còn **21 đường dẫn duy nhất** (`18` code/UI + `2` SDD + `1` test mới), **`0` tệp Android**.
- **`N2` (ánh xạ test `S50..S58` theo từng batch — giữ xanh sau mỗi batch):**
  - `B1`: `+S50` → `142/142`
  - `B3`: `+S54` → `143/143` *(kèm tự kiểm `MainWindow.xaml.cs:149` → `NotifySimulationTickCompleted()`)*
  - `B4`: `+S55, S56, S57` → `146/146`
  - `B2`: `+S52` → `147/147`
  - `B2-cleanup`: `+S51` → `148/148` *(kiểm cả overlay tại chỗ `B2` lẫn dọn Legacy)*
  - `B5`: `+S53, S58` → `150/150`
  - `G5-fix`: `+S59` → `151/151` *(vá P0 `.cctor()` lazy-init `EditorBrushCache` + quét tổng quát static-init)*
- **`N3` (Sổ lệch chuẩn):** Giữ nguyên `DEV-12` (`_hitZones` viewport + 100 px), `DEV-13` (`SavedAt` epoch trong undo snapshot), `DEV-14` (`S50..S58` kiểm thử tĩnh/logic headless `net8.0`); không thêm `DEV-15`. Các sửa parity (`crossSin < 0.34` + `NetRoot`, đồng bộ ngưỡng lưới `0.40 → 0.42` / `14 → 12 px`) theo dõi qua `BH-05`/`BH-09` và `S54`/`S53`.
- **`N4` (ràng buộc `FormatText` ở `B4` — tránh `CS0121`):** Giữ nguyên overload 5 tham số hiện có trên cả WPF (`WiringSim/UI/Controls/ComponentRenderer.cs:562`) và Avalonia (`WiringSim.Avalonia/Controls/ComponentRenderer.cs:540`), đồng thời thêm đối xứng overload 6 tham số **`bool cacheable` (không đặt giá trị mặc định)** để tránh lỗi biên dịch `CS0121` tại mọi điểm gọi 5 tham số.

### Phụ lục ký chốt lại Cổng `G4` — Spec `v1.2` (`2026-12-22`)

> **Tuyên bố ký chốt:** "Tôi ký chốt spec `specs/FEAT-004-UI-Performance-Stabilization.md` v1.2 (G4 lại) ngày 2026-12-22: mở rộng Allowlist `B2-cleanup` thêm `WiringSim/UI/Controls/PlcLadderEditorControl.GraphCanvas.cs` giới hạn đúng 2 dòng `.Clear()` cho `_nodeSelectionBorders`/`_emptySlotBorders`; giữ nguyên 21 đường dẫn duy nhất / 0 tệp Android, tên `S51`, `BH-03`/`BH-04` và mọi khóa bất biến."
> — **Người ký:** Đặng Đình Nam · **Ngày:** `2026-12-22`

### Phụ lục ký chốt lại Cổng `G4` — Spec `v1.3` (`2026-12-22`)

> **Tuyên bố ký chốt:** "Tôi ký chốt spec `specs/FEAT-004-UI-Performance-Stabilization.md` v1.3 (G4 lại) ngày 2026-12-22: mở rộng Allowlist `B5` thêm `WiringSim/UI/Controls/WiringCanvasControl.cs` giới hạn comment-only đóng `DEV-12`; giữ nguyên 21 đường dẫn duy nhất / 0 tệp Android, tên `S53`/`S58`, `BH-08`/`BH-09` và mọi khóa bất biến."
> — **Người ký:** Đặng Đình Nam · **Ngày:** `2026-12-22`

### Phụ lục ký chốt lại Cổng `G4` — Spec `v1.4` (`2026-12-22`)

> **Tuyên bố ký chốt:** "Tôi ký chốt spec `specs/FEAT-004-UI-Performance-Stabilization.md` v1.4 (G4 lại) ngày 2026-12-22: mở batch vá P0 `G5-fix` (2 tệp đã có trong Allowlist §4.3), thêm `BH-11` / `REQ-08` / `S59` (`S59_PlcEditorStaticInitOrder_BrushCacheLazyInit`), nâng mốc dự phóng `150 → 151/151` (`10` `[Fact]`); giữ nguyên 21 đường dẫn duy nhất / 0 tệp Android và mọi khóa bất biến."
> — **Người ký:** Đặng Đình Nam · **Ngày:** `2026-12-22`

### Biên bản ký đóng `FEAT-004` — Spec `v1.5` (`IMPLEMENTED`, `2026-12-22`)

> **Tuyên bố ký đóng:** "Tôi xác nhận PASS trọn bộ 7 mục G5 Smoke trên PC (Lenovo LOQ 15APH8, WPF) & Android sau `G5-fix` (`fba0da4`), đóng `WARN-P0-1`, chuyển `specs/FEAT-004-UI-Performance-Stabilization.md` từ `v1.4 APPROVED` sang `v1.5 IMPLEMENTED` và nâng mốc nền `specs/00_PROJECT_INVARIANTS.md` từ `v1.4` (`141/141`) lên `v1.5` (`151/151` Passed, `0 Failed`, `0 Skipped`, `0 Error / 0 C# Warning`, `S30 = S49 = 0 B`, giữ nguyên `0` tệp Android, `0` tệp Core `.cs`, `AdvanceForScan` và 4 khóa `Str.Plc.*`)."
> — **Người ký:** Đặng Đình Nam · **Ngày:** `2026-12-22`
