# FEAT-006 — UI Restyle (Warm Drafting Light + Warm Dark) & Dọn 7 Nợ Renderer 2D

> **Canary UTF-8:** `» ← %DB`

- **Phiên bản đặc tả (Spec Version):** `v1.3`
- **Trạng thái (Status):** `IMPLEMENTED` *(Đã PASS Cổng `G5` `8/8` ngày `2026-12-24` trên PC WPF & Android `Pixel 4a (5G)` API 34 Debug/Release; hoàn tất chuỗi commit `R0..R4` tại `d20348b`, **`164/164`** Unit Tests Passed, `S30 = S49 = 0 B`; `00_PROJECT_INVARIANTS.md` ratchet `v1.8 → v1.9`; ngoại lệ `DEV-16` kết thúc hiệu lực → quy tắc mặc định quay về **`0` tệp Android**)*
- **Ưu tiên (Priority):** `P1`
- **Mốc nền đầu vào (`HEAD`):** `c9c5365` (`main...origin/main [ahead 0]`, **`158/158`** Unit Tests Passed, `00_PROJECT_INVARIANTS.md v1.7`, `FEAT-005 v1.3 IMPLEMENTED`)
- **Mốc mã nguồn hoàn tất (`R0..R4`):** `d20348b` (`main...origin/main [ahead 7]`, **`164/164`** Passed, `S30 = S49 = 0 B`, `Evidence v6.7` `9/9 PASS`, `G5` `8/8 PASS`)
- **Mốc nền sau FEAT-006:** **`164/164`** Unit Tests Passed (`158 + 6 [Fact]` trong `WiringSim.Tests/ThemeAndRendererTests.cs`, lộ trình `R0: 158/158 → R1: 160/160 → R2: 160/160 → R3: 162/162 → R4: 164/164`, `S67..S72`; `0 Failed`, `0 Skipped`; `0 Error / 0 C# Warning` (giữ `2 XA0141`); `S30 = S49 = 0 B`)
- **Phạm vi nền tảng:** `WiringSim.Core` (Services — 0 sửa JSON i18n), `WiringSim` (WPF), `WiringSim.Avalonia` (Cross-Platform/Mobile), `WiringSim.Android` (**ngoại lệ có kiểm soát `DEV-16`, `≤ 5` tệp, chỉ áp dụng riêng cho `FEAT-006` — ĐÃ KẾT THÚC HIỆU LỰC sau đóng `FEAT-006`**), `WiringSim.Tests` (xUnit), và gốc repo (`global.json` tại `R0`).
- **Tham chiếu bắt buộc:**
  - [TEMPLATE_FEATURE_SPEC.md](./TEMPLATE_FEATURE_SPEC.md) (`v1.1`, 10 mục)
  - [00_PROJECT_INVARIANTS.md](./00_PROJECT_INVARIANTS.md) (`v1.7` → `R0` nâng lên `v1.8` (phạm vi hẹp §1/§5.1, KHÔNG ratchet) → đóng `FEAT-006` ratchet lên `v1.9`, `158 → 164/164`)
  - [FEAT-004-UI-Performance-Stabilization.md](./FEAT-004-UI-Performance-Stabilization.md) (`v1.5 IMPLEMENTED`, §10.4 bàn giao 7 nợ renderer 2D)
  - [FEAT-005-I18N-English-First.md](./FEAT-005-I18N-English-First.md) (`v1.3 IMPLEMENTED`, nền persistence `AppSettingsService` & khóa `S60..S66`)
  - `D:\APPS\FEAT006_Survey_Step0.md` (Báo cáo khảo sát Bước 0 chỉ đọc)
  - `D:\APPS\FEAT006_Survey_Addendum_Android_Net10.md` (Phụ lục khảo sát Android Theme Sync & `.NET 8 → .NET 10`)
  - `D:\APPS\FEAT006_G2_G3_Report.md` (Báo cáo kiểm chứng Cổng `G2`/`G3` chỉ đọc — PASS `56/56` tệp hiện hữu, `158/158`, `S30 = S49 = 0 B`, `0` va chạm `S67..S72`)
  - `D:\APPS\FEAT006_R4_Evidence_v6.7.md` (`SHA256 = 0DDB368A3621BA7893F24D047C210C043E9C03F830EB14EB4EB54F6C17DE2603`, `9/9 PASS`, `164/164`, `S30 = S49 = 0 B`)
  - `D:\APPS\FEAT006_G5_Full_Report.md` (Biên bản nghiệm thu Cổng `G5` đầy đủ — `8/8 PASS`, PC WPF & Android `Pixel 4a (5G)` API 34 Debug/Release)
- **Ngày tạo / cập nhật:** `2026-12-23` / `2026-12-24` (`v1.3`)

---

## 1. Mục tiêu & Phạm vi (Scope)

### 1.1. Bài toán & Giá trị mang lại

1. **Chuẩn hóa thẩm mỹ & tương phản WCAG 2.1 AA cho cả 2 chế độ Sáng/Tối:** Bộ màu hiện hành sử dụng nền xám-xanh lạnh (`#0B0F17`, `#111827`, `#F1F5F9`) và có tới **11 cặp màu FAIL WCAG 2.1 AA** (như `#FDE047` `1.26:1`, `#FCA5A5` `1.81:1`, `#2DD4BF` `1.86:1` trên nền sáng; `TextMuted` `3.27:1` và `ButtonBorder` `1.71:1` trên nền tối). `FEAT-006` thiết lập bản sắc thị giác kỹ thuật thống nhất giữa **Warm Drafting Light** (giấy vẽ kỹ thuật ấm — mặc định cài mới `Light = 1`, `[VERIFY-30] = (B)`) và **Warm Dark** (biến thể trầm cùng tông ấm Warm Charcoal/Stone-Dark bám **10 mã hex neo bắt buộc của Chủ dự án**).
2. **Đạt Parity 100% kiến trúc Theme giữa WPF ↔ Avalonia ↔ Android:** Hợp nhất bảng màu tại 1 nguồn chân lý duy nhất `WiringSim.Core/Services/ThemeTokenCatalog.cs` (`36` `SolidColorBrush` + `12` hex `CanvasThemeColors` (+ `IsDark`) + `22` trường hex `LadderThemePalette`), bổ sung `ThemeDictionaries` cho `WiringSim.Avalonia/App.axaml`, đồng bộ persistence `Theme` dùng chung qua `AppSettingsService` (không phá `S61`), khắc phục `SchematicView.RefreshTheme()`, và đồng bộ Android window/system-bar luminance (`DEV-16`).
3. **Dọn dứt điểm toàn bộ 7 nợ renderer 2D bàn giao từ `FEAT-004 §10.4`:** `WARN-DashedPen`, `WARN-AvaloniaCacheableFalse`, `INFO-1`, `INFO-B2c-2`, `INFO-B2c-5`, `INFO-STATIC-1`, và `INFO-G5fix-2`.
4. **Hợp nhất nền tảng `.NET 10` & đóng `WARN-BuildEnv` (`DEV-17`):** Chuyển `4` dự án `net8.0`/`net8.0-windows` trong `WiringSim.sln` sang `net10.0`/`net10.0-windows` đồng bộ với `WiringSim.Android` (`net10.0-android`) và ghim `global.json` (`10.0.405`, `rollForward: latestPatch`) để chấm dứt lỗi `MonoAOTCompiler.Task` trên bản Release Android.

### 1.2. Kiến trúc 5 Batch tuần tự (`R0 → R1 → R2 → R3 → R4`)

| Batch | Phạm vi cốt lõi | Cổng đầu ra bắt buộc |
|---|---|---|
| **`R0`** *(Hạ tầng `.NET 10`, `DEV-17`)* | Tạo `global.json` (`10.0.405` / `latestPatch`), nâng `4` `.csproj` sang `net10.0`/`net10.0-windows`, sửa ngoại lệ đúng 2 dòng TFM của `S54` (`UiStabilizationTests.cs:1113,1184`), nâng `00_PROJECT_INVARIANTS.md` lên `v1.8` (§1 & §5.1, **KHÔNG ratchet mốc nền**). | `0 Error / 0 C# Warning` (giữ `2 XA0141`), **`158/158` Passed**, `S30 = S49 = 0 B`, **Release Android PASS** (hết lỗi `MonoAOTCompiler.Task`), `0` thay đổi UI/theme. |
| **`R1`** *(Token + Theme Core + Android `DEV-16`)* | Tạo `ThemeTokenCatalog.cs` (`36 + 12 + 22` token cho Warm Drafting Light & Warm Dark); mở rộng `AppSettingsService` persistence `Theme` qua `ExtensionData` (mặc định cài mới `Light = 1`, không migration theme của người dùng cũ); cập nhật `ThemeLight.xaml`, `ThemeDark.xaml`, `App.axaml` `ThemeDictionaries`, `ThemeManager` 2 nền; đồng bộ Android (`DEV-16`, `≤ 5` tệp); tạo `ThemeAndRendererTests.cs` (`+S67, S68`). | **`160/160` Passed**, `S67` xác nhận **100% WCAG 2.1 AA PASS** trên cả 2 theme, `G5-smoke-lite` (`R1`). |
| **`R2`** *(Restyle WPF)* | Chuyển toàn bộ UI Chrome, Banners, ContextMenu, Canvas, Schematic, PLC Ladder Editor (giữ nguyên `5` partial & `13+2+0` static brush) và Dialogs WPF sang token động 2 nền; nối `BtnTogglePlcTheme` lưu settings & dùng khóa `Str.Plc.AvTheme*`. | **`160/160` Passed**, `G5-smoke-lite` (`R2`). |
| **`R3`** *(Restyle Avalonia)* | Chuyển `MainView`, `PlcLadderView`, `SchematicView` (`.axaml` + `.cs`), `AvaloniaWiringCanvas`, `AvaloniaSchematicCanvas`, `ComponentRenderer.cs`, `SchematicRenderer.cs` sang `{DynamicResource}` & `ThemeTokenCatalog`; hoàn thiện `SchematicView.RefreshTheme()`; bổ sung `+S69, S72`. | **`162/162` Passed**, `G5-smoke-lite` (`R3` trên thiết bị Android thật — `<800dp` + `SafeArea`). |
| **`R4`** *(7 nợ renderer + kiểm toán cấp phát & theme live + Tests)* | Đóng trọn bộ 7 nợ (`WARN-DashedPen` `2` điểm WPF, `WARN-AvaloniaCacheableFalse` `8` điểm Avalonia + dọn `digitColor[1..]`, `INFO-1` `MaxPartRotationCacheEntries 2048 → 4096`, `INFO-B2c-2` xóa `_inlineEditNode`/`StartInlineEdit`/`CancelInlineEdit`, `INFO-B2c-5`, `INFO-STATIC-1`, `INFO-G5fix-2`), kiểm toán & khử cấp phát `WithAlpha`/border pens trên cả WPF lẫn Avalonia `ComponentRenderer.cs` (`BH-10/11`), chuẩn hóa `BH-14` (`WARN-R2-1` `Tables.cs`) và `BH-15` (`INFO-R2-4b` `GraphCanvas.cs`); bổ sung `+S70, S71`. | **`164/164` Passed**, `S30 = S49 = 0 B`, `G5-smoke-lite` (`R4`) → sẵn sàng Cổng `G5` đầy đủ. |

### 1.3. Hai ngoại lệ kiến trúc có kiểm soát & Danh mục Yêu cầu (`REQ-01..REQ-08`)

- **Ngoại lệ `DEV-16` (Android Theme Sync):** Cho phép chạm tối đa **`≤ 5` tệp** trong `WiringSim.Android/` tại Batch `R1` (`values/styles.xml`, `values-v28/styles.xml`, `values-night/styles.xml`, `values-night-v28/styles.xml`, `MainActivity.cs`) để đồng bộ màu nền & độ sáng icon thanh hệ thống với Warm Drafting Light / Warm Dark. **Chỉ áp dụng riêng cho `FEAT-006`; sau khi đóng `FEAT-006`, quy tắc mặc định quay lại `0` tệp Android.**
- **Ngoại lệ `DEV-17` (Nâng `.NET 8 → .NET 10` tại `R0`):** Cho phép nâng 4 `.csproj` sang `net10.0`/`net10.0-windows`, tạo `global.json`, và sửa đúng **2 dòng cơ khí** khóa chuỗi TFM của `S54` (`UiStabilizationTests.cs:1113, 1184`) mà **tuyệt đối không suy yếu bất kỳ assertion nào của `S54`**.

- **`REQ-01` (Hạ tầng `.NET 10` & `global.json`, `DEV-17`):** Ghim SDK `10.0.405` (`latestPatch`), nâng toàn bộ dự án trong `WiringSim.sln` lên `.NET 10`, đóng `WARN-BuildEnv`, thông mạch build Release Android `0 Error / 0 C# Warning`.
- **`REQ-02` (Persistence `Theme` & Mặc định Warm Drafting Light):** Mặc định cài mới là `Light = 1` trên cả WPF, Avalonia và Android; người dùng đã lưu `Theme` trước đó được tôn trọng tuyệt đối (**không migration theme**); đọc/ghi hợp nhất qua `AppSettingsService` (`ExtensionData["Theme"]`, bảo toàn `S61`); mọi nút chuyển theme ở cả 2 nền đều lưu bền vững và đồng bộ tức thời.
- **`REQ-03` (Hệ Token 2 Nền Chuẩn WCAG 2.1 AA):** `ThemeTokenCatalog.cs` (Core) làm nguồn chân lý duy nhất cho `36` `SolidColorBrush` (`25` khóa cũ + `11` khóa mới) + `12` hex `CanvasThemeColors` (+ `IsDark`) + `22` trường hex `LadderThemePalette` cho **Warm Drafting Light** và **Warm Dark** (bám 10 hex neo bắt buộc của Chủ dự án, loại bỏ hoàn toàn hex xám-xanh lạnh cũ); mọi cặp đạt 100% WCAG 2.1 AA kiểm toán cơ học bởi `S67`.
- **`REQ-04` (Đồng bộ Android `DEV-16` & Hỗ trợ `System`):** Đồng bộ cold-start `MainActivity.OnCreate`, hỗ trợ chế độ `System` (`2`) và `OnConfigurationChanged` (do Activity có `ConfigChanges.UiMode`), điều khiển `AppearanceLightStatusBars`/`AppearanceLightNavigationBars` qua `WindowCompat` tương thích API 35+, hủy đăng ký `ThemeChanged` ở `OnDestroy`.
- **`REQ-05` (Restyle WPF Toàn Diện):** Chuyển toàn bộ WPF UI Chrome, Banners (`BannerInfo`/`BannerDanger`), ContextMenu, Canvas, Schematic, PLC Ladder Editor (giữ nguyên `5` partial & `13+2+0` static brush) và Dialogs sang token động; giữ nguyên màu vỏ phần cứng/LED/dây pha IEC.
- **`REQ-06` (Restyle Avalonia Toàn Diện & Parity `SchematicView`):** Bổ sung `ThemeDictionaries` (`36` khóa đối xứng 1:1 WPF) trong `App.axaml`; chuyển toàn bộ chrome/HUD/overlays/drawers trên `MainView`, `PlcLadderView`, `SchematicView` và 4 control canvas/renderer sang token động; hoàn thiện `SchematicView.RefreshTheme()` cập nhật đủ drawer/palette/HUD; đảm bảo hiển thị chuẩn trên Phone `<800dp` + `SafeAreaService`.
- **`REQ-07` (Dọn 7 Nợ Renderer 2D từ `FEAT-004 §10.4`):** Đóng `WARN-DashedPen` (`2` điểm WPF), `WARN-AvaloniaCacheableFalse` (`8` điểm Avalonia + dọn `digitColor[1..]`), `INFO-1` (`PartRotationCache 2048 → 4096`), `INFO-B2c-2` (gỡ `_inlineEditNode`/`StartInlineEdit`/`CancelInlineEdit`), `INFO-B2c-5`, `INFO-STATIC-1`, và `INFO-G5fix-2` (bảo toàn `S51`/`S59`).
- **`REQ-08` (Bộ Kiểm Thử Hồi Quy `S67..S72` & Không Đụng i18n):** Bổ sung `6` `[Fact]` (`S67..S72` → **`164/164`**), `0` sửa `Strings.en.json`/`Strings.vi.json` (`[VERIFY-31] = (A)`), bảo toàn toàn bộ khóa bất biến hiện hành.

> **10 Mã Hex Neo Bắt Buộc Của Chủ Dự Án Cho Warm Dark:**
> `AppBg = #171513`, `TitleBar = #12100E`, `Toolbar = #1B1815`, `Surface = #1D1A17`, `SubtleSurface = #181613`, `Card = #25211D`, `TextPrimary = #EDE8DF`, `TextMuted = #9F968B`, `ButtonBg = #28231F`, `ButtonBorder = #7A7167`. Toàn bộ bảng hex đầy đủ `36 + 12 + 22` cho cả Warm Drafting Light & Warm Dark kèm tỷ lệ tương phản WCAG 2.1 tính chính xác được khóa tại **Phụ lục A**.

---

## 2. Những gì KHÔNG làm (Out of Scope)

1. **`WiringSim.Android/Resources/drawable/ic_launcher.xml` (CẤM CHẠM):** Giữ nguyên biểu tượng ứng dụng tĩnh; không chuyển đổi sang adaptive icon hay đổi màu brand icon.
2. **Màu vỏ phần cứng / LED / ốc vít của `18` tệp partial `ComponentRenderer.*.cs` và `WiringSim/UI/Dialogs/VfdKeypadDialog.cs` (`[VERIFY-35] = (A)`):** Không token hóa màu kim loại, nhựa vỏ MCB/MCCB/Contactor/Relay/Motor/Sensor/Meter/Switch, màu LED vật lý hay bảng phím màng VFD. Chỉ chạm 2 tệp WPF (`Contactor.cs`, `Sources.cs`) cho `WARN-DashedPen` và 3 tệp Avalonia (`Loads.cs`, `Meters.cs`, `Relays.cs`) cho `WARN-AvaloniaCacheableFalse` ở `R4`.
3. **`WiringSim.Core/Resources/Strings.en.json` & `Strings.vi.json` (`0` thay đổi toàn `FEAT-006`, `[VERIFY-31] = (A)`):** Không sửa bất kỳ chuỗi hiện có nào và không thêm khóa i18n mới; giữ nguyên `1.098` dòng, `4/4` khóa bất biến `Str.Plc.*` và `44/44` khóa mồ côi.
4. **Không chạm các tính năng tương lai (`FEAT-007..009`) và `WiringSim.SnapshotRunner/`:** `FEAT-007..009` chưa tồn tại; thư mục `WiringSim.SnapshotRunner/` là tệp untracked ngoài `WiringSim.sln` (nếu cần sử dụng lại sau khi nâng `.NET 10` sẽ nâng riêng ngoài Git).
5. **Không sửa mã lõi mô phỏng điện/PLC & không xóa/suy yếu `158` test nền:** Không đụng `PlcScanScheduler.cs`, `PlcCompilerAndRuntime.cs`, `CircuitSerializer.cs`; ngoại lệ duy nhất là đúng 2 dòng TFM của `S54` ở `R0` (`DEV-17`).
6. **Nhóm `3` vấn đề layout/UX tách riêng sau khi đóng `FEAT-006` (KHÔNG xử lý trong `R4`, KHÔNG tạo tệp mới trong `specs/` lúc này):**
   - **`INFO-R2-PRESET-OVERLAP`:** `KM1/KM2/KM3` đè nhau trong mạch mẫu số 6 trên cả PC lẫn Mobile.
   - **`INFO-R3-STATUSBAR-OVERLAP`:** `StatusPillBorder` đè `2` nút cạnh `Redo` ở Android landscape.
   - **`UX-MOBILE-LONGPRESS`:** Cử chỉ ấn giữ chỉnh thuộc tính thiết bị trên mobile.
   - *Lưu ý đặt tên khi mở spec riêng sau khi `FEAT-006` chuyển `IMPLEMENTED`:* cần chọn tên tệp không đụng cổng Single-Active-FEAT glob `FEAT-*` (nếu dự án có kiểm tra này).

---

## 3. Bảng hành vi chi tiết & Trường hợp biên (Behavior & Edge Cases — `BH-01..BH-15`)

| Mã | Ngữ cảnh / Điều kiện vào | Hành vi mong đợi (Expected Behavior) | Trường hợp biên & Ngoại lệ (Edge Cases) |
|---|---|---|---|
| **`BH-01`** | Đọc/ghi cấu hình `Theme` (`0 = Dark`, `1 = Light`, `2 = System`) qua `AppSettingsService` trên cả WPF & Avalonia (Desktop + Android) | Cài mới (chưa có tệp `wiringsim.settings.json` hoặc tệp không có khóa `"Theme"`): trả mặc định **`1` (Warm Drafting Light)** (`[VERIFY-30] = (B)`). Tệp đã có `"Theme"` (`0`, `1`, `2`): tôn trọng tuyệt đối giá trị người dùng đã lưu (**không migration theme**). Lưu qua `SaveThemePreference(int themeCode, string? settingsPath = null)` ghi `"Theme"` dưới dạng số nguyên trong `AppSettingsData.ExtensionData`, bảo toàn `Language`, `LanguageSchemaVersion`, `UpdateFeedUrl` và mọi khóa mở rộng khác. | Giá trị `"Theme"` ngoài miền `{0, 1, 2}` hoặc tệp JSON hỏng → rơi an toàn về mặc định `1` (Light) không ném ngoại lệ; `ExtensionData["Theme"].GetInt32()` luôn tồn tại đúng như `S61` yêu cầu. |
| **`BH-02`** | Cold start ứng dụng trên Android (`MainActivity.OnCreate`, trước `base.OnCreate`) | Đọc ngay `Theme` đã lưu qua `AppSettingsService.LoadAndMigrate()` + `GetThemePreference(..., defaultCode: 1)` trước khi `base.OnCreate` dựng Avalonia; tính hiệu lực Sáng/Tối (giải mã cả `System = 2` qua `Resources.Configuration.UiMode & UiMode.NightMask`), áp dụng tức thời `Window.SetBackgroundDrawable(...)` (`#EFECE6` Light / `#171513` Warm Dark) và `AppearanceLightStatusBars` / `AppearanceLightNavigationBars` qua `WindowCompat.GetInsetsController`. | **Known Limitation (Phase 0 Starting Window):** Cửa sổ chờ tĩnh do Android OS vẽ trước khi tiến trình vào `OnCreate` chỉ đọc từ `values/styles.xml` (`#EFECE6`) và `values-night/styles.xml` (`#171513`) theo cài đặt OS. Khi cài đặt theme trong app khác cài đặt OS (vd. OS Dark nhưng app lưu Light), có thể chênh nền `≤ 1` nhịp ngắn trước khi `OnCreate` đồng bộ lại. |
| **`BH-03`** | Người dùng chọn chế độ `System` (`2`) trên Windows WPF hoặc Android, sau đó đổi Dark/Light ở mức Hệ điều hành khi app đang chạy | **WPF:** `SystemEvents.UserPreferenceChanged` (đã có trong `ThemeManager`) tự gọi `ApplyTheme(AppThemePreference.System)`. **Android:** `MainActivity` override `OnConfigurationChanged(Configuration newConfig)` (vì `[Activity]` đã khai báo `ConfigChanges.UiMode`), kiểm tra nếu preference hiện tại là `System` thì gọi lại `ThemeManager` & cập nhật Window background + system-bar icon luminance tức thời mà không recreate Activity. | Trên Avalonia Desktop (không phải Android), `System` rơi về kiểm tra `Application.Current.PlatformSettings.GetColorValues().ThemeVariant` (fallback an toàn `Light` nếu null). |
| **`BH-04`** | Người dùng chuyển theme từ bất kỳ bề mặt UI nào: `SettingsDialog` (WPF), `BtnTogglePlcTheme` (WPF `PlcLadderEditorControl`), `BtnMenuTheme` (`MainView` Avalonia), `BtnThemeToggle` (`PlcLadderView` Avalonia) | Mọi điểm toggle đều gọi `AppSettingsService.SaveThemePreference(...)`, cập nhật `ThemeManager` toàn cục, đồng bộ `_settings.Theme` trên `MainWindow` (WPF), cập nhật DWM/Window/SystemBar, và làm mới tức thời toàn bộ cửa sổ/view đang mở (Canvas, Schematic, PLC Ladder, Dialogs). `UpdatePlcThemeButtonLabel()` tại `GraphCanvas.cs:463–467` đọc nhãn từ `LocalizationManager.Get("Str.Plc.AvThemeLight" / "Str.Plc.AvThemeDark")` thay vì chuỗi cứng. | Tắt và mở lại ứng dụng trên cả WPF lẫn Avalonia/Android giữ nguyên 100% theme vừa chọn từ bất kỳ điểm toggle nào (kể cả khi toggle bên trong cửa sổ PLC Ladder). |
| **`BH-05`** | Đánh giá độ tương phản WCAG 2.1 AA trên toàn bộ bảng màu **Warm Drafting Light** và **Warm Dark** | Mọi cặp chữ thường trên nền (`TextPrimary`, `TextSecondary`, `TextMuted`, `Accent*` trên `Surface`/`Card`/`AppBg`/`Toolbar`/`Button`/`Menu`/`Input`/`Canvas`/`Ladder`) đạt **`≥ 4.5 : 1`**; mọi cặp chữ trắng `#FFFFFF` trên `*FillBrush` đạt **`≥ 4.5 : 1`**; mọi cặp viền/thành phần đồ họa điều khiển (`ButtonBorder` trên `Surface`/`Card`/`ButtonBg`, `MenuBorder`) đạt **`≥ 3.0 : 1`**. | Ước tính `≥ 3.1 : 1` chỉ áp dụng cho thành phần đồ họa (viền/nút), **tuyệt đối không áp dụng cho văn bản** (`TextMuted` phải `≥ 4.5 : 1`). `S67` là cổng kiểm toán toán học chính xác trong `R1`: bất kỳ cặp nào FAIL bắt buộc tinh chỉnh hex ngay trong `R1` trước khi commit. |
| **`BH-06`** | Đổi theme Sáng ↔ Tối trên Avalonia khi `SchematicView` đang mở hoặc mở sau khi đổi theme | `SchematicView.RefreshTheme()` không chỉ gọi `SchematicCanvas.InvalidateVisual()` mà cập nhật đầy đủ giao diện `IecDrawer`, `NetlistDrawer`, `QuickLinkPanel`, `BuildIecPalette()` và các HUD pills theo `{DynamicResource}` / `ThemeTokenCatalog` (không còn nút/drawer kẹt nền `#151D2B`/`#1E293B` khi ở Warm Drafting Light). | Giữ nguyên `ThemeManager.ThemeChanged -= RefreshTheme;` trong `OnDetachedFromVisualTree` (bảo toàn `S64`), không tích tụ subscriber trùng khi đóng/mở nhiều lần. |
| **`BH-07`** | Hiển thị các banner thông báo & cảnh báo (`GuideBanner`, `LanguageMigrationBanner`, `ShortCircuitBanner`, `FaultBanner`) trên cả 2 nền và 2 theme | Dùng token động `BannerInfoBgBrush` / `BannerInfoFgBrush` cho banner thông tin/migration và `BannerDangerBgBrush` / `BannerDangerFgBrush` cho banner ngắn mạch/cháy linh kiện trên cả WPF và Avalonia. | Chữ và nút hành động trên banner đạt tương phản `≥ 7.8 : 1` ở cả Warm Drafting Light lẫn Warm Dark; Avalonia vẫn hiển thị đầy đủ trên Phone `<800dp` + tôn trọng `SafeAreaService.Insets`. |
| **`BH-08`** | Vẽ linh kiện điện công nghiệp, dây dẫn 3 pha và bàn phím biến tần dưới cả 2 theme | Toàn bộ màu vỏ phần cứng, ốc vít đồng, thanh DIN, LED trạng thái, kim đồng hồ Analog trên 18 tệp partial `ComponentRenderer.*.cs`, `VfdKeypadDialog.cs` và bảng nhận diện 5 màu dây pha IEC (Đỏ L1 / Vàng L2 / Lam L3 / Đen-Xám N / Lục PE) giữ nguyên bản sắc công nghiệp bất biến; chỉ điều chỉnh nền/lưới/bóng đổ/viền chọn/vòng nút giao & độ rõ dây N/L2 trên nền Warm Drafting Light `#F4F1EA`. | Không sinh bất kỳ màu vỏ vô lý nào (vd. động cơ hoặc contactor bị nhuộm màu giấy kem/vàng). |
| **`BH-09`** | **`INFO-1`** — Xoay chi tiết động cơ/kim đồng hồ trên WPF (ký hiệu `MaxPartRotationCacheEntries`, tham khảo sau `R2`/`R3`: `ComponentRenderer.cs:157`) khi có `≥ 3` động cơ quay đồng thời | Nâng `MaxPartRotationCacheEntries` từ `2048 → 4096` (giữ nguyên bước lượng tử `0.5°`, `720` góc/động cơ → chứa đủ `5` động cơ ở tọa độ rời rạc không thrash Clock eviction). | Không gọi `.Clear()` flush-all (`S56`); chỉ tốn thêm ~`64 KB` RAM tĩnh; giữ nguyên độ mượt `0.5°`. |
| **`BH-10`** | **`WARN-DashedPen` + Kiểm toán cấp phát `BorderPen`/`WithAlpha` (`INFO-R2-4c` / `INFO-R3-4`)** — Vẽ thanh liên động cơ khí Contactor, đường báo mất pha nguồn 3 pha (WPF) và đường vẽ `SelectedBorderPen`/`HoveredBorderPen`/`BurnedBorderPen`, `GetBorderStatePen`, `WithAlpha` trên **cả WPF lẫn Avalonia** `ComponentRenderer.cs` | (1) Thay 2 điểm cấp phát `new Pen(...) { DashStyle = ... }` tại `WiringSim/UI/Controls/ComponentRenderer.Contactor.cs:127` và `ComponentRenderer.Sources.cs:256` sang `CreateDashedPen(...)` đã đóng băng trong `DashedPenCache` (đối xứng Avalonia `Contactor.cs:130` & `Sources.cs:259`).<br>(2) Kiểm toán cấp phát trên cả WPF (`ComponentRenderer.cs:192–211`) lẫn Avalonia (`ComponentRenderer.cs:134–153`): đối chiếu thực tế xác nhận `CreatePen`, `SelectedBorderPen`/`HoveredBorderPen`/`BurnedBorderPen` và `GetBorderStatePen` đều đã đi qua `PenCache` (struct `PenKey`, **`0` cấp phát `Pen`/`IPen` mỗi frame**); riêng `WithAlpha(string hex, string alphaHex)` (`WPF L196–202`, `Avalonia L138–144`) hiện cấp phát 2–3 `string` mới (`TrimStart` + nội suy `$"..."`) mỗi lần gọi từ `DrawWireJunctionDot`/`DrawTerminal` (`WPF L541,617,619`; `Avalonia L484,560,562`) → sửa tối thiểu ngay trong `R4` (cache hóa `WithAlpha` qua `Dictionary<HexPairKey, string>` hoặc bảng tương đương) để triệt tiêu cấp phát chuỗi mỗi frame. | `0` `new Pen` mới, `0` `DashStyles.` trực tiếp trên toàn bộ `ComponentRenderer*.cs`; `0` cấp phát `Pen`/`IPen` hoặc `string` lặp mỗi frame ở `GetBorderStatePen`/`SelectedBorderPen`/`HoveredBorderPen`/`BurnedBorderPen`/`WithAlpha` trên cả 2 nền, khóa bằng `S70`. |
| **`BH-11`** | **`WARN-AvaloniaCacheableFalse` + Parity kiểm toán `ComponentRenderer.cs` (`INFO-R3-4`)** — Vẽ chuỗi số đo & đếm thời gian thay đổi liên tục trên Avalonia (`Loads`, `Meters`, `Relays`) và đường cache `CreatePen`/`WithAlpha` trên Avalonia `ComponentRenderer.cs` | Truyền đối số thứ 6 `cacheable: false` vào `FormatText(...)` tại đúng **8 điểm đối xứng 1:1 với WPF**: `ComponentRenderer.Loads.cs:429` (`1`), `ComponentRenderer.Meters.cs:87,145,245,246` (`4`), `ComponentRenderer.Relays.cs:349,454,632` (`3`). Đồng thời bỏ nối chuỗi `"#33" + digitColor[1..]` mỗi frame ở `Avalonia/ComponentRenderer.Meters.cs:83` (đồng bộ WPF) và đồng bộ cache `WithAlpha` trên `WiringSim.Avalonia/Controls/ComponentRenderer.cs` đối xứng WPF (`BH-10`). | Giữ nguyên chữ ký overload 5 và 6 tham số (`bool cacheable` không default theo `S57`); nhãn tĩnh (`DrawPinLabel`, `DrawComponentNameTag`) tiếp tục dùng đường cacheable mặc định. |
| **`BH-12`** | **`INFO-B2c-2`** — Dọn mã chết inline-edit Legacy trên WPF `PlcLadderEditorControl*.cs` (định vị theo ký hiệu `_inlineEditNode`, `StartInlineEdit`, `CancelInlineEdit`) | Xóa hoàn toàn trường `_inlineEditNode`, phương thức `StartInlineEdit`, `CancelInlineEdit` và toàn bộ 10 lời gọi thừa rải trên 4 partial (số dòng tham khảo sau `R2`/`R3`: `xaml.cs:51,213,268,520,534,1046,1191-1193,1283,1456-1466`, `Advanced.cs:73`, `GraphCanvas.cs:2914`, `Tables.cs:1635`). Rút gọn `xaml.cs:268` thành `if (!AnyPopupOpen())`. | Nhấn `Enter`/`F2`/`Esc` trên Ladder Editor hoạt động qua `OpenQuickEditForSelectedGraphTarget()` và `CloseAllPopups()`, không bao giờ treo biến chết chặn `UpdateOnlineOverlayInPlace()`. |
| **`BH-13`** | **`INFO-STATIC-1` & `INFO-G5fix-2` & `INFO-B2c-5`** — An toàn thứ tự khởi tạo `.cctor()` & biên UI thread STA | Không khai báo `static readonly` field brush/pen gọi helper cache ở tệp partial khác mà thiếu lazy-init; **bảo toàn nguyên văn** khai báo `private static Dictionary<string, SolidColorBrush>? EditorBrushCache;`, `EditorBrushCache ??= new(`, comment `STA`/`Lazy-init`, đúng **`5` tệp partial `PlcLadderEditorControl*.cs`** và đúng **`13 + 2 + 0` static brush fields** (`[VERIFY-34] = (A)`). Khẳng định tĩnh `0` lời gọi `CreateBrush` từ `Task.Run`/`ThreadPool`. | Bảo toàn **100% `S51` & `S59`** không chỉnh sửa; `S71` mở rộng bảo vệ `.cctor()` cho mọi `partial class` tầng UI trên cả WPF và Avalonia. |
| **`BH-14`** | **`WARN-R2-1`** — Hiển thị chữ giá trị live cột Tags (`TRUE` / muted) trên WPF `PlcLadderEditorControl.Tables.cs` dưới cả Warm Drafting Light lẫn Warm Dark | **Hiện trạng đã quét:** `PlcLadderEditorControl.Tables.cs:279–280` giữ nguyên `2` static field `TagLiveTrueBrush` / `TagLiveMutedBrush` (bảo toàn `S59 2/2`); thân `RefreshTagLiveValuesInPlace()` tại `L338–339` hiện đã rẽ nhánh theo `ThemeManager.IsEffectiveDark` sang `tokens["AccentGreenBrush"]` / `tokens["TextSecondaryBrush"]` qua `CreateBrush(...)`. **Trong `R4`:** tách/chuẩn hóa helper chọn cặp màu live theo theme (hoặc giữ cơ chế tra `EditorBrushCache`, tuyệt đối không thêm field `static SolidColorBrush = CreateBrush(` mới) và khóa bằng `S71`. | Trên Warm Dark, giá trị live cột Tags hiển thị sáng rõ (`AccentGreenBrush` `#58C88E` / `TextSecondaryBrush` `#C2B9AD`, đạt WCAG AA), không rơi về màu Light tĩnh `#157A4B`/`#4E4942`; giữ nguyên `S59 = 2/2` trong `Tables.cs`. |
| **`BH-15`** | **`INFO-R2-4b`** — Màu chữ đỏ trên `4` mục menu Delete (và rà soát `4` điểm `#EF4444` còn lại) trong WPF `PlcLadderEditorControl.GraphCanvas.cs` | Bỏ `CreateBrush("#EF4444")` tại **`4` menu Delete** (`BuildStubContextMenu` `L1203`, `BuildNetworkContextMenu` `L3416`, `BuildWireContextMenu` `L3450`, `BuildGraphNodeContextMenu` `L3519`) chuyển sang `DangerRedBrush` từ `ThemeTokenCatalog.GetChromeTokens(ThemeManager.IsEffectiveDark)` qua `CreateBrush(...)` cache, không thêm static field (bảo toàn `S59 13/13`); **giữ nguyên chuỗi văn bản `"Xóa nhánh rỗng"` / `"Xóa dây nối này"` theo `C2`** (`0` sửa i18n JSON). | **Ghi chú `4` dòng `#EF4444` còn lại trong `GraphCanvas.cs` để chốt rõ phạm vi trong `R4`:** `L1404` & `L1411` (`ForbiddenBadge` viền & ký hiệu `"⊘"` khi drag-close) và `L1750` & `L2074` (nhãn địa chỉ chưa định nghĩa `isUndef ? "#EF4444" : pal.AddrTeal` cho `<???>`) — quyết định chuyển đồng bộ sang `DangerRedBrush` theo theme (đạt WCAG AA trên cả nền sáng `#FCFBF8` lẫn nền tối `#191613`) hay giữ nguyên nếu coi là màu cảnh báo/ngữ nghĩa đặc thù. |

---

## 4. Hợp đồng API & Danh sách tệp được phép sửa (API Contracts & File Allowlist)

### 4.1. Chữ ký API & Khóa kiểm thử hiện có được bảo toàn (No Breaking Changes)

- `WiringSim.Core.Services.AppSettingsData` (`Language`, `LanguageSchemaVersion`, `[JsonExtensionData] ExtensionData`) và các phương thức hiện có của `AppSettingsService` (`LoadAndMigrate`, `Save`, `SaveLanguagePreference`, `NormalizeLanguage`) — **tuyệt đối KHÔNG thêm property typed `Theme` trên `AppSettingsData`** để bảo toàn `S61` (`ExtensionData!["Theme"].GetInt32()`).
- `WiringSim.UI.Services.AppThemePreference` (`Dark = 0`, `Light = 1`, `System = 2`), `UserSettingsModel`, `CanvasThemeColors` (13 thành phần hiện có), `ThemeManager` (`Initialize`, `ApplyTheme`, `ApplyWindowDwmDarkMode`, `CanvasColors`, `IsEffectiveDark`, `ThemeChanged`) và `AppSettingsStore`.
- `WiringSim.Avalonia.Services.ThemeManager` (`IsEffectiveDark`, `CanvasColors`, `ThemeChanged`, `ApplyTheme(bool)`, `ToggleTheme()`) — mở rộng overload `ApplyTheme(int preferenceCode, bool persist = false)`, `CurrentPreference`, và hook nền tảng `public static Func<bool>? SystemDarkThemeResolver { get; set; }` (`AvaloniaThemeManager.cs:40`, cho phép nền tảng chủ như Android `MainActivity` cung cấp trạng thái OS Night Mode chính xác), giữ nguyên overload cũ.
- `ComponentRenderer.FormatText(...)` trên cả WPF và Avalonia: giữ nguyên cả overload 5 tham số lẫn overload 6 tham số **`bool cacheable` (không default)** (`S57`).
- `ComponentRenderer.CreateDashedPen(string hex, double thickness, bool isDot = false)` trên cả WPF và Avalonia (`S55`).
- `PlcLadderEditorControl`: giữ nguyên **đúng `5` tệp partial**, khai báo `private static Dictionary<string, SolidColorBrush>? EditorBrushCache;`, thân `CreateBrush` dùng `EditorBrushCache ??= new(`, comment `STA` + `Lazy-init`, và **đúng `13` (`GraphCanvas.cs`) + `2` (`Tables.cs`) + `0` (3 tệp còn lại)** field static brush khớp regex `S59`.
- `WiringSim/UI/Controls/PlcLadderEditorControl.GraphCanvas.cs:463–467` (`UpdatePlcThemeButtonLabel`): nối `BtnTogglePlcTheme.Content` sang khóa i18n sẵn có `LocalizationManager.Get(ThemeManager.IsEffectiveDark ? "Str.Plc.AvThemeLight" : "Str.Plc.AvThemeDark")` (`[VERIFY-31] = (A)`).

### 4.2. Kiểu dữ liệu & Phương thức mới / mở rộng

#### 4.2.1. Mở rộng `WiringSim.Core/Services/AppSettingsService.cs`

```csharp
namespace WiringSim.Core.Services;

public static class AppSettingsService
{
    public const int ThemeDark = 0;
    public const int ThemeLight = 1;
    public const int ThemeSystem = 2;
    public const int DefaultThemePreference = ThemeLight; // Warm Drafting Light ([VERIFY-30] = (B))

    public static int NormalizeThemePreference(int themeCode);

    /// <summary>
    /// Đọc khóa "Theme" (int 0/1/2) từ ExtensionData của AppSettingsData;
    /// trả defaultCode (mặc định 1 = Warm Drafting Light) nếu vắng mặt hoặc ngoài miền hợp lệ.
    /// </summary>
    public static int GetThemePreference(AppSettingsData data, int defaultCode = DefaultThemePreference);

    /// <summary>
    /// Lưu khóa "Theme" (int 0/1/2) vào ExtensionData trong settingsPath (mặc định wiringsim.settings.json),
    /// bảo toàn nguyên vẹn Language, LanguageSchemaVersion và mọi khóa mở rộng khác (tương thích 100% S61).
    /// </summary>
    public static void SaveThemePreference(int themeCode, string? settingsPath = null);
}
```

#### 4.2.2. Nguồn chân lý bảng màu `WiringSim.Core/Services/ThemeTokenCatalog.cs` (Tầng 1 — Core, pure-string, `0` phụ thuộc UI)

```csharp
namespace WiringSim.Core.Services;

public sealed record CanvasColorPalette(
    bool IsDark,
    string CanvasBgHex,
    string GridDotHex,
    string MajorGridDotHex,
    string BodyTopHex,
    string BodyBottomHex,
    string InsetPanelHex,
    string BorderDefaultHex,
    string NameTagBgHex,
    string NameTagTextHex,
    string SubTextHex,
    string TooltipBgHex,
    string TooltipTextHex);

public sealed record LadderThemePalette(
    bool IsLight,
    string OuterBg,
    string ToolbarHeaderBg,
    string ToolbarBorder,
    string FooterBg,
    string CardHeaderBg,
    string CardHeaderFg,
    string CommentBg,
    string CommentBorder,
    string CanvasBg,
    string CanvasBorder,
    string WireOffline,
    string WireOnlineTrue,
    string WireOnlineFalse,
    string BoxFill,
    string BoxHeaderFill,
    string BoxBorderOffline,
    string BoxText,
    string PinLabelText,
    string ParamStub,
    string AddrTeal,
    string LiteralBlue,
    string LiveBadgeBg)
{
    public string SymbolFg => BoxText;
    public string LiveBadgeFg => BoxText;
    public string SelectionBlue => LiteralBlue;
}

public static class ThemeTokenCatalog
{
    public static IReadOnlyDictionary<string, string> LightChromeTokens { get; } // 36 SolidColorBrush keys
    public static IReadOnlyDictionary<string, string> DarkChromeTokens { get; }  // 36 SolidColorBrush keys
    public static CanvasColorPalette LightCanvas { get; }
    public static CanvasColorPalette DarkCanvas { get; }
    public static LadderThemePalette LightLadder { get; }
    public static LadderThemePalette DarkLadder { get; }

    public static IReadOnlyDictionary<string, string> GetChromeTokens(bool isDark);
    public static CanvasColorPalette GetCanvasPalette(bool isDark);
    public static LadderThemePalette GetLadderPalette(bool isDark);
}
```

### 4.3. Danh sách tệp được phép sửa / tạo mới (`File Allowlist` theo 5 Batch `R0..R4`)

> **Kỷ luật SDD:** Thứ tự thực thi bắt buộc **`R0 → R1 → R2 → R3 → R4`**. Cấm chạm bất kỳ tệp nào ngoài danh sách dưới đây. Cấm chạm `Strings.en.json`, `Strings.vi.json`, `ic_launcher.xml`, `VfdKeypadDialog.cs` và `13` partial `ComponentRenderer.*.cs` ngoài danh sách `R4`.

#### Batch `R0` — Hạ tầng `.NET 8 → .NET 10` & `global.json` (`DEV-17` — `7` tệp)

| # | Thao tác | Đường dẫn tương đối từ gốc dự án | Tầng | Mục đích & Giới hạn bắt buộc |
|---:|---|---|---|---|
| 1 | `CREATE` | `global.json` | Root | Nội dung bắt buộc: `{"sdk":{"version":"10.0.405","rollForward":"latestPatch"}}` (**KHÔNG dùng `"disable"`**). |
| 2 | `MODIFY` | `WiringSim.Core/WiringSim.Core.csproj` | Core | Đổi `<TargetFramework>net8.0</TargetFramework>` → `net10.0`. |
| 3 | `MODIFY` | `WiringSim/WiringSim.csproj` | WPF | Đổi `<TargetFramework>net8.0-windows</TargetFramework>` → `net10.0-windows`. |
| 4 | `MODIFY` | `WiringSim.Avalonia/WiringSim.Avalonia.csproj` | Avalonia | Đổi `<TargetFramework>net8.0</TargetFramework>` → `net10.0`. |
| 5 | `MODIFY` | `WiringSim.Tests/WiringSim.Tests.csproj` | Tests | Đổi `<TargetFramework>net8.0</TargetFramework>` → `net10.0`. *(Lưu ý: `WiringSim.Android.csproj` đã ở `net10.0-android`, không cần sửa.)* |
| 6 | `MODIFY` | `WiringSim.Tests/UiStabilizationTests.cs` | Tests | **Ngoại lệ §5.1 (`DEV-17`) — đúng 2 dòng cơ khí của `S54`:** `L1113` (`"net8.0-windows"`/`"net8.0"` → `"net10.0-windows"`/`"net10.0"`) và `L1184` (`"8.0."` → `"10.0."`). **Cấm sửa/suy yếu bất kỳ assertion nào của `S54` hoặc 157 test còn lại.** |
| 7 | `MODIFY` | `specs/00_PROJECT_INVARIANTS.md` | SDD | **Docs-only phạm vi hẹp:** CHỈ sửa (a) bảng `Target Framework` §1 (`net8.0`/`net8.0-windows` → `net10.0`/`net10.0-windows`) và (b) ghi nhận ngoại lệ `DEV-17` tại §5.1 + Changelog. Nâng phiên bản `v1.7 → v1.8`; **TUYỆT ĐỐI KHÔNG ratchet mốc nền ở `R0` (giữ nguyên `158/158`).** |

- **Cổng hồi quy bắt buộc của `R0`:** Build toàn Solution `0 Error / 0 C# Warning` (giữ `2 XA0141`), **Full `158/158` Passed**, `S30 = S49 = 0 B`, **build Release Android (`-c Release`) PASS** (chấm dứt lỗi `MonoAOTCompiler.Task`), **`0` thay đổi UI/theme**. **Quy tắc STOP-AND-REPORT:** Nếu phát sinh bất kỳ test nào khác ngoài `S54` vỡ do chuyển TFM → **DỪNG NGAY VÀ BÁO CÁO**, không tự ý sửa test.

#### Batch `R1` — Token Core + Theme Persistence + ResourceDictionaries + Android Sync (`DEV-16`) (`15` tệp)

| # | Thao tác | Đường dẫn tương đối từ gốc dự án | Tầng | Mục đích thay đổi |
|---:|---|---|---|---|
| 8 | `CREATE` | `WiringSim.Core/Services/ThemeTokenCatalog.cs` | Core | Nguồn chân lý `36` Chrome/Semantic tokens + `12` Canvas hex + `22` Ladder hex cho Warm Drafting Light & Warm Dark. |
| 9 | `MODIFY` | `WiringSim.Core/Services/AppSettingsService.cs` | Core | Bổ sung `GetThemePreference` (mặc định `1` Light) & `SaveThemePreference` trên `ExtensionData["Theme"]` (bảo toàn `S61`). |
| 10 | `MODIFY` | `WiringSim/Themes/ThemeLight.xaml` | WPF | Cập nhật `25` khóa cũ sang Warm Drafting Light + thêm `11` khóa mới (`36` khóa). |
| 11 | `MODIFY` | `WiringSim/Themes/ThemeDark.xaml` | WPF | Cập nhật `25` khóa cũ sang Warm Dark (10 hex neo Chủ dự án + Warm Charcoal) + thêm `11` khóa mới (`36` khóa đối xứng 1:1). |
| 12 | `MODIFY` | `WiringSim/UI/Services/ThemeAndLocalizationManagers.cs` | WPF | Đổi mặc định `UserSettingsModel.Theme` (`L23`) sang `AppThemePreference.Light` & `ThemeManager` khởi tạo Light; đọc `CanvasThemeColors` từ `ThemeTokenCatalog`; trong `AppSettingsStore.LoadWithMigration` gán tường minh `loaded.Theme = (AppThemePreference)WiringSim.Core.Services.AppSettingsService.GetThemePreference(coreResult.Settings);` và giữ 1 writer duy nhất qua `AppSettingsService`. |
| 13 | `MODIFY` | `WiringSim.Avalonia/App.axaml` | Avalonia | Bổ sung `ResourceDictionary.ThemeDictionaries` (`Light` + `Dark`) đủ `36` khóa đối xứng `1:1` với WPF; đổi `RequestedThemeVariant="Light"`. |
| 14 | `MODIFY` | `WiringSim.Avalonia/App.axaml.cs` | Avalonia | Gỡ hardcode `ApplyTheme(useDark: true)`; nạp `Theme` từ `AppSettingsService.GetThemePreference(settingsResult.Settings, defaultCode: 1)`. |
| 15 | `MODIFY` | `WiringSim.Avalonia/Services/AvaloniaThemeManager.cs` | Avalonia | Đọc `CanvasThemeColors` từ `ThemeTokenCatalog`; hỗ trợ `CurrentPreference` (`Dark/Light/System`); hỗ trợ lưu qua `AppSettingsService.SaveThemePreference`. |
| 16 | `CREATE` | `WiringSim.Tests/ThemeAndRendererTests.cs` | Tests | Tạo bộ test với **`+S67, S68`** (**`160/160` Passed**). |
| 17 | `MODIFY` | `WiringSim.Android/Resources/values/styles.xml` | Android (`DEV-16`) | Đổi nền mặc định Warm Drafting Light `#EFECE6`, dùng parent `Theme.AppCompat.DayNight.NoActionBar` + `android:windowLightStatusBar = true` (API 23+ an toàn với `minSdk = 24`; **KHÔNG đặt `windowLightNavigationBar`** vì đòi API 27+). |
| 18 | `MODIFY` | `WiringSim.Android/Resources/values-v28/styles.xml` | Android (`DEV-16`) | Đồng bộ Warm Drafting Light `#EFECE6`, parent `Theme.AppCompat.DayNight.NoActionBar`, `shortEdges` + `windowLightStatusBar = true` + `windowLightNavigationBar = true`. |
| 19 | `CREATE` | `WiringSim.Android/Resources/values-night/styles.xml` | Android (`DEV-16`) | Biến thể Warm Dark `#171513`, parent `Theme.AppCompat.DayNight.NoActionBar`, `windowLightStatusBar = false` (không đặt `windowLightNavigationBar`). |
| 20 | `CREATE` | `WiringSim.Android/Resources/values-night-v28/styles.xml` | Android (`DEV-16`) | Biến thể Warm Dark `#171513`, parent `Theme.AppCompat.DayNight.NoActionBar`, `shortEdges` + `windowLightStatusBar = false` + `windowLightNavigationBar = false` cho API 28+. |
| 21 | `MODIFY` | `WiringSim.Android/MainActivity.cs` | Android (`DEV-16`) | Cold-start đọc `Theme` trước `base.OnCreate`, đặt `Window` background & `WindowCompat` `AppearanceLightStatusBars`/`AppearanceLightNavigationBars` (**không gọi `SetStatusBarColor`/`SetNavigationBarColor` deprecated API 35+**), override `OnConfigurationChanged`, đăng ký/hủy `ThemeManager.ThemeChanged` trong `OnCreate`/`OnDestroy`. |
| 61 | `MODIFY` | `WiringSim/App.xaml` | WPF | Đổi `L8` từ `Themes/ThemeDark.xaml` sang `Themes/ThemeLight.xaml` để khớp mặc định Warm Drafting Light và tránh chớp nền tối lúc WPF khởi động (đã xác minh tại G2). |

#### Batch `R2` — Restyle WPF (`22` tệp duy nhất, không lặp `ThemeLight/Dark.xaml`)

| # | Thao tác | Đường dẫn tương đối từ gốc dự án | Mục đích thay đổi |
|---:|---|---|---|
| 22 | `MODIFY` | `WiringSim/Themes/SharedControls.xaml` | Tinh chỉnh hover/focus/border/checked theo Warm Drafting Light & Warm Dark bằng `{DynamicResource}`. |
| 23 | `MODIFY` | `WiringSim/UI/MainWindow.xaml` | Thay hex cứng `GuideBanner`, `ShortCircuitBanner`, `TipsHeader` (`#F59E0B`), nút Schematic/PLC bằng `{DynamicResource}`. |
| 24 | `MODIFY` | `WiringSim/UI/MainWindow.xaml.cs` | Đồng bộ `_settings.Theme` khi `ThemeManager.ThemeChanged` phát từ `PlcLadderEditorControl` và đảm bảo đồng nhất giữa `SettingsDialog` & `BtnTogglePlcTheme`. |
| 25 | `MODIFY` | `WiringSim/UI/Controls/WiringCanvasControl.cs` | Đồng bộ lưới chấm, vòng nút giao, chọn vùng, dây nháp theo `CanvasThemeColors` Warm Drafting Light & Warm Dark. |
| 26 | `MODIFY` | `WiringSim/UI/Controls/ComponentRenderer.cs` | Đọc bóng đổ, viền chọn/hover/cháy, vòng nút giao, màu chân terminal từ `CanvasThemeColors` (giữ an toàn thứ tự `.cctor()`). |
| 27 | `MODIFY` | `WiringSim/UI/Controls/SchematicCanvasControl.cs` | Đồng bộ màu nền, nét nháp, vòng cảnh báo và context menu theo 2 nền mới. |
| 28 | `MODIFY` | `WiringSim/UI/Controls/SchematicRenderer.cs` | Đồng bộ `inkHex`/`mutedHex`/`activeHex`/`hover` của ký hiệu IEC trên Warm Drafting Light & Warm Dark. |
| 29 | `MODIFY` | `WiringSim/UI/Controls/PlcLadderEditorControl.xaml` | Thay toàn bộ hex cứng (`#2DD4BF`, `#F59E0B`, `#009999`, `#10B981`, `#38BDF8`...) bằng `{DynamicResource}`. |
| 30 | `MODIFY` | `WiringSim/UI/Controls/PlcLadderEditorControl.xaml.cs` | Dùng token động cho `CpuStatePill`, `OnlinePill`, `FavoritesToolbarBorder`, autocomplete badges (`#2DD4BF` → token). |
| 31 | `MODIFY` | `WiringSim/UI/Controls/PlcLadderEditorControl.GraphCanvas.cs` | Đọc `GetTiaPalette()` từ Core `ThemeTokenCatalog`; nối `OnTogglePlcThemeClick` lưu qua `AppSettingsService.SaveThemePreference` và `UpdatePlcThemeButtonLabel` (`L463–467`) dùng `Str.Plc.AvThemeLight`/`AvThemeDark`; **giữ nguyên 13 static brush fields (`S59`)**. |
| 32 | `MODIFY` | `WiringSim/UI/Controls/PlcLadderEditorControl.Tables.cs` | Sửa lỗi tương phản Light Mode (`#2DD4BF` `L400/844`, `#FCA5A5`/`#FDE047` `L1315`, `#22C55E`/`#94A3B8`); **giữ nguyên `EditorBrushCache` & 2 static brush fields (`S59`)**. |
| 33 | `MODIFY` | `WiringSim/UI/Controls/PlcLadderEditorControl.DataBlocks.cs` | Thay hex cứng badge/border/live text bằng token động theo theme. |
| 34 | `MODIFY` | `WiringSim/UI/Controls/PlcLadderEditorControl.Advanced.cs` | Thay hex cứng Watch/Force/Diagnostics (`#38BDF8`, `#22C55E`, `#EF4444`, `#F59E0B`, `#94A3B8`) bằng token động đạt WCAG AA. |
| 35 | `MODIFY` | `WiringSim/UI/Helpers/ContextMenuBuilder.cs` | Thay hex cứng (`#38BDF8`, `#2DD4BF`, `#22C55E`, `#EF4444`, `#F97316`) bằng token động đạt WCAG AA trên nền menu sáng & tối. |
| 36 | `MODIFY` | `WiringSim/UI/Dialogs/SchematicWindow.xaml` | Thay `NetlistBanner` `#1E293B`, badge `#0284C7`, nút xóa `#EF4444` bằng `{DynamicResource}`. |
| 37 | `MODIFY` | `WiringSim/UI/Dialogs/SchematicWindow.xaml.cs` | Dùng token động cho trạng thái Netlist Passed/Empty/Failed & issue badges. |
| 38 | `MODIFY` | `WiringSim/UI/Dialogs/PlcLadderWindow.xaml` | Thay `#009999` badge bằng `{DynamicResource AccentPlcFillBrush}`. |
| 39 | `MODIFY` | `WiringSim/UI/Dialogs/PlcDataBlockDialog.xaml` | Thay `#0F766E`, `#2DD4BF`, `#EF4444` bằng `{DynamicResource}`. |
| 40 | `MODIFY` | `WiringSim/UI/Dialogs/PlcCallOptionsDialog.xaml` | Thay `#009999`, `#0F766E`, `#2DD4BF`, `#99F6E4` bằng `{DynamicResource}`. |
| 41 | `MODIFY` | `WiringSim/UI/Dialogs/PlcCalculateDialog.xaml` | Thay `#2DD4BF` bằng `{DynamicResource AccentPlcTealBrush}`. |
| 42 | `MODIFY` | `WiringSim/UI/Dialogs/PlcCalculateDialog.xaml.cs` | Thay `#38BDF8`, `#22C55E`, `#EF4444` bằng token động theo theme. |
| 43 | `MODIFY` | `WiringSim/UI/Dialogs/PlcDefineTagDialog.xaml` | Thay `#2563EB`, `#EF4444` bằng `{DynamicResource}`. |

#### Batch `R3` — Restyle Avalonia (`7` Views + `4` Controls + Tests = `12` tệp)

| # | Thao tác | Đường dẫn tương đối từ gốc dự án | Mục đích thay đổi |
|---:|---|---|---|
| 44 | `MODIFY` | `WiringSim.Avalonia/Views/MainView.axaml` | Chuyển toàn bộ hex chrome/HUD/drawer/banner/modal sang `{DynamicResource}` từ `App.axaml` `ThemeDictionaries` (giữ `SafeArea` & `<800dp`). |
| 45 | `MODIFY` | `WiringSim.Avalonia/Views/MainView.axaml.cs` | Rút gọn `ApplyUiChromeTheme()` đọc từ `ThemeTokenCatalog`; nối `OnToggleThemeClick` lưu qua `AppSettingsService.SaveThemePreference`. |
| 46 | `MODIFY` | `WiringSim.Avalonia/Views/PlcLadderView.axaml` | Chuyển toàn bộ hex chrome/tab/overlay sang `{DynamicResource}`; **tuyệt đối giữ nguyên trật tự thuộc tính `TxtNewTagName`/`TxtNewTagComment` (`S64`) và mọi `x:Name`/`Tag` (`S40`/`CrossPlatformSyncTests`)**. |
| 47 | `MODIFY` | `WiringSim.Avalonia/Views/PlcLadderView.axaml.cs` | Hợp nhất `GetPalette()` đọc từ Core `ThemeTokenCatalog`; nối `OnToggleThemeClick` lưu qua `AppSettingsService.SaveThemePreference`. |
| 48 | `MODIFY` | `WiringSim.Avalonia/Views/PlcLadderView.DataBlocks.cs` | Chuyển hex cứng DB cards/badges/live values sang token từ `ThemeTokenCatalog`. |
| 49 | `MODIFY` | `WiringSim.Avalonia/Views/SchematicView.axaml` | Chuyển `31` hex chrome/HUD/drawer sang `{DynamicResource}`. |
| 50 | `MODIFY` | `WiringSim.Avalonia/Views/SchematicView.axaml.cs` | Hoàn thiện `RefreshTheme()` cập nhật đủ `IecDrawer`, `NetlistDrawer`, `QuickLinkPanel`, `BuildIecPalette()`, HUD; **giữ nguyên `ThemeManager.ThemeChanged -= RefreshTheme;` trong `OnDetachedFromVisualTree` (`S64`)**. |
| 51 | `MODIFY` | `WiringSim.Avalonia/Controls/AvaloniaWiringCanvas.cs` | Đồng bộ nền/lưới/vòng junction/draft với `CanvasThemeColors` (**giữ nguyên `GridBrushCache`, `TileMode.Tile`, ngưỡng `0.42`/`12.0` và comment `DEV-12` của `S53`**). |
| 52 | `MODIFY` | `WiringSim.Avalonia/Controls/AvaloniaSchematicCanvas.cs` | Đồng bộ nền/glow/selection với `CanvasThemeColors`. |
| 53 | `MODIFY` | `WiringSim.Avalonia/Controls/ComponentRenderer.cs` | Đồng bộ 1:1 với WPF `ComponentRenderer.cs` (shadow/selection/hover/junction ring/terminal). |
| 54 | `MODIFY` | `WiringSim.Avalonia/Controls/SchematicRenderer.cs` | Đồng bộ 1:1 với WPF `SchematicRenderer.cs` (IEC ink/muted/active/hover trên 2 nền mới). |
| *(16)* | `MODIFY` | `WiringSim.Tests/ThemeAndRendererTests.cs` | Bổ sung **`+S69, S72`** (**`162/162` Passed**). |

#### Batch `R4` — Dọn 7 Nợ Renderer 2D, Kiểm Toán Cấp Phát & Tests (**Allowlist `R4` = đúng `12` tệp**: `10` tệp cũ + `WiringSim.Avalonia/Controls/ComponentRenderer.cs` + `WiringSim.Tests/ThemeAndRendererTests.cs`; `5` tệp mới ngoài `R2/R3`)

> **Mốc nhánh & Quy ước định vị (`v1.2`):** `R3 = 09cb7ea [ahead 5]` → commit amendment `v1.2 = [ahead 6]` → commit `R4 = [ahead 7]`. Giữ nguyên **`13` partial `ComponentRenderer.*.cs` khác (`7` WPF + `6` Avalonia)** không chạm. Mọi điểm sửa được **định vị theo TÊN KÝ HIỆU** (số dòng thực tế tham khảo hiện tại sau `R2`/`R3`: `MaxPartRotationCacheEntries` tại WPF `ComponentRenderer.cs:157`, `CancelInlineEdit` tại `GraphCanvas.cs:2914` và `Tables.cs:1635`, `WithAlpha`/`GetBorderStatePen` tại WPF `ComponentRenderer.cs:196–211` & Avalonia `ComponentRenderer.cs:138–153`, `RefreshTagLiveValuesInPlace` tại `Tables.cs:338–339`, `4` menu Delete `#EF4444` tại `GraphCanvas.cs:1203,3416,3450,3519`).

| # | Thao tác | Đường dẫn tương đối từ gốc dự án | Mục đích thay đổi |
|---:|---|---|---|
| 55 | `MODIFY` | `WiringSim/UI/Controls/ComponentRenderer.Contactor.cs` | Đóng **`WARN-DashedPen`** (`DrawContactor`, `L127` → `CreateDashedPen(...)`). |
| 56 | `MODIFY` | `WiringSim/UI/Controls/ComponentRenderer.Sources.cs` | Đóng **`WARN-DashedPen`** (`DrawAc3PhaseSource`, `L256` → `CreateDashedPen(...)`). |
| *(26)* | `MODIFY` | `WiringSim/UI/Controls/ComponentRenderer.cs` | Đóng **`INFO-1`** (`MaxPartRotationCacheEntries` tại `L157`: `2048 → 4096`) + **`BH-10` (`INFO-R2-4c`)**: xác nhận `SelectedBorderPen`/`HoveredBorderPen`/`BurnedBorderPen`/`GetBorderStatePen` qua `PenCache` và khử cấp phát chuỗi lặp mỗi frame của `WithAlpha` (`L196–202`). |
| *(53)* | `MODIFY` | `WiringSim.Avalonia/Controls/ComponentRenderer.cs` | **`BH-10/11` (`INFO-R3-4` — bổ sung `v1.2`):** kiểm toán `SelectedBorderPen`/`HoveredBorderPen`/`BurnedBorderPen`/`GetBorderStatePen` qua `PenCache` và khử cấp phát chuỗi lặp mỗi frame của `WithAlpha` (`L138–144`) đối xứng WPF. |
| 57 | `MODIFY` | `WiringSim.Avalonia/Controls/ComponentRenderer.Loads.cs` | Đóng **`WARN-AvaloniaCacheableFalse`** (`L429`: thêm `cacheable: false`). |
| 58 | `MODIFY` | `WiringSim.Avalonia/Controls/ComponentRenderer.Meters.cs` | Đóng **`WARN-AvaloniaCacheableFalse`** (`L87, 145, 245, 246`: `4` điểm `cacheable: false`) + dọn nối chuỗi `digitColor[1..]` ở `L83`. |
| 59 | `MODIFY` | `WiringSim.Avalonia/Controls/ComponentRenderer.Relays.cs` | Đóng **`WARN-AvaloniaCacheableFalse`** (`L349, 454, 632`: `3` điểm `cacheable: false`). |
| *(30, 31, 32, 34)* | `MODIFY` | `WiringSim/UI/Controls/PlcLadderEditorControl.xaml.cs`, `GraphCanvas.cs`, `Tables.cs`, `Advanced.cs` | Đóng **`INFO-B2c-2`** (gỡ sạch `_inlineEditNode`, `StartInlineEdit`, `CancelInlineEdit` — tham khảo `GraphCanvas.cs:2914`, `Tables.cs:1635`, `xaml.cs`, `Advanced.cs:73`); chuẩn hóa **`BH-14` (`WARN-R2-1`)** tại `Tables.cs:279–280, 338–339` (`RefreshTagLiveValuesInPlace`, bảo toàn `S59 2/2`); thực hiện **`BH-15` (`INFO-R2-4b`)** tại `GraphCanvas.cs:1203,3416,3450,3519` (`DangerRedBrush` qua `CreateBrush` cache, bảo toàn `S59 13/13` và chuỗi văn bản theo `C2`, rà soát `1404,1411,1750,2074`); xác nhận **`INFO-G5fix-2`** & **`INFO-B2c-5`** (bảo toàn 100% `S51`/`S59`). |
| *(16)* | `MODIFY` | `WiringSim.Tests/ThemeAndRendererTests.cs` | Bổ sung **`+S70, S71`** (**`164/164` Passed**). |

- **Khóa i18n (C2):** `Strings.en.json` / `Strings.vi.json` — **(KHÔNG kích hoạt vì `[VERIFY-31]=(A)`; CẤM sửa `Strings.*.json` trong `FEAT-006`).**

#### Tệp SDD (`specs/`)

| # | Thao tác | Đường dẫn tương đối từ gốc dự án | Mục đích thay đổi |
|---:|---|---|---|
| 60 | `CREATE` / `MODIFY` | `specs/FEAT-006-UI-Restyle-And-Renderer-Debts.md` | Đặc tả này (`v1.0 IN_REVIEW` → `v1.1 APPROVED` → `v1.2 AMENDMENT DRAFT` → `v1.3 IMPLEMENTED`). |
| *(7)* | `MODIFY` | `specs/00_PROJECT_INVARIANTS.md` | Tại `R0`: nâng `v1.7 → v1.8` phạm vi hẹp §1/§5.1 (**KHÔNG ratchet**, giữ `158/158`). Khi **đóng `FEAT-006`**: nâng `v1.8 → v1.9` ratchet **`158 → 164/164`**. |

*(Tổng số đường dẫn duy nhất chính thức toàn `FEAT-006`: **`61` tệp** — trong đó Allowlist `R4` = đúng **`12` tệp** vì `WiringSim.Avalonia/Controls/ComponentRenderer.cs` tái sử dụng `#53` từ `R3`; Android `DEV-16` = **`5` tệp**, i18n JSON = **`0` tệp**.)*

---

## 5. Ma trận kiểm thử bắt buộc (Test Matrix — `S67..S72`, `6 [Fact]` rải theo Batch)

> **Quy tắc bất biến kiểm thử (`00_PROJECT_INVARIANTS.md §5`):**
> - **Tuyệt đối `0` sửa/xóa/skip `158` test nền** — ngoại lệ duy nhất đã phê duyệt là **`DEV-17`** (đúng 2 dòng chuỗi TFM `L1113` & `L1184` của `S54` tại `R0`, không suy yếu bất kỳ assertion nào).
> - Lộ trình xanh đơn điệu sau mỗi batch: **`R0`: `158/158`** → **`R1`: `160/160` (`+S67, S68`)** → **`R2`: `160/160`** → **`R3`: `162/162` (`+S69, S72`)** → **`R4`: `164/164` (`+S70, S71`)**.
> - Mọi batch phải đạt biên dịch toàn Solution **`0 Error / 0 C# Warning`** (giữ `2 XA0141`) và bảo toàn **`S30 = S49 = 0 B`**, `AdvanceForScan` (`1+1`), `PlcBranchAndLayoutTests` (`12 [Fact]`), `4/4` khóa `Str.Plc.*`.

| Mã Test | Batch | Tên `[Fact]` chính xác trong `WiringSim.Tests/ThemeAndRendererTests.cs` | Nhóm | Kịch bản đầu vào (Given / When) | Kết quả kỳ vọng (Then) |
|---|---|---|---|---|---|
| **`S67`** | **`R1`** (`160/160`) | `S67_ThemeTokens_CoreCatalog_WcagAaContrast_BothThemes` | Token & WCAG 2.1 AA | Đọc toàn bộ `LightChromeTokens`, `DarkChromeTokens` (`36` khóa), `LightCanvas`/`DarkCanvas`, `LightLadder`/`DarkLadder` từ `ThemeTokenCatalog`; tính chính xác độ chói tương đối & tỷ lệ tương phản WCAG 2.1 cho toàn bộ ma trận cặp chữ/nền, `#FFFFFF`/`*FillBrush`, viền nút/nền nghỉ chính; kiểm 10 hex neo Warm Dark của Chủ dự án. | Cả 2 bộ có đúng `36` khóa đối xứng `1:1`, `0` hex sai cú pháp, khớp nguyên văn `10/10` hex neo Warm Dark; **100% cặp chữ (kể cả `TextMuted` trên `Surface`/`Card`/`AppBg`) đạt `≥ 4.5 : 1`**; **100% cặp `#FFFFFF`/`*FillBrush` đạt `≥ 4.5 : 1`**; **100% cặp viền điều khiển (`ButtonBorder` trên các nền nghỉ chính `Surface`/`Card`/`ButtonBg`/`CanvasBg`, `BoxBorderOffline` trên `CanvasBg`/`BoxFill`, `MenuBorder` trên `Surface`) đạt `≥ 3.0 : 1`** *(không áp đặt kiểm viền trên trạng thái hover thoáng qua)*. |
| **`S68`** | **`R1`** (`160/160`) | `S68_ThemePersistence_AppSettingsService_ThemeRoundTrip_PreservesS61` | Persistence & Default Light (`BH-01`) | Dùng tệp JSON tạm cô lập chạy 5 tình huống: (1) cài mới chưa có tệp; (2) tệp có sẵn `"Theme": 0` (Dark); (3) lưu `SaveThemePreference(1)` (Light), `SaveThemePreference(0)` (Dark), `SaveThemePreference(2)` (System); (4) giá trị `"Theme": 99` ngoài miền; (5) tệp có `Language="vi"`, `UpdateFeedUrl` + gọi `SaveThemePreference`. | (1) Mặc định cài mới `GetThemePreference == 1` (**Warm Drafting Light**); (2) tôn trọng `0` không bị ép di trú sang `1`; (3) round-trip chính xác `1`/`0`/`2`, **`ExtensionData!["Theme"].GetInt32()` luôn tồn tại** (tương thích `S61`); (4) rơi an toàn về `1`; (5) bảo toàn nguyên vẹn `Language`, `LanguageSchemaVersion`, `UpdateFeedUrl`, UTF-8 không BOM. |
| **`S69`** | **`R3`** (`162/162`) | `S69_ThemeParity_WpfAndAvalonia_ResourceKeys_AndZeroHardcodedChromeHex` | Parity 2 nền & Chrome sạch | Parse XML `WiringSim/Themes/ThemeLight.xaml`, `ThemeDark.xaml` và `WiringSim.Avalonia/App.axaml` (`ThemeDictionaries` Light/Dark); đối chiếu `1:1` với `ThemeTokenCatalog`; quét các tệp UI Chrome/Editor xác nhận không còn các hex lỗi WCAG cũ (`#2DD4BF`, `#FDE047`, `#FCA5A5`) dùng làm foreground chữ thường; kiểm `GraphCanvas.cs` nối `Str.Plc.AvThemeLight`/`AvThemeDark`. | Tập `36` khóa `x:Key` khớp **100% 1:1** giữa `ThemeTokenCatalog ↔ WPF XAML ↔ Avalonia AXAML` cho cả 2 theme (khớp từng mã hex); `CanvasThemeColors` & `LadderThemePalette` trên cả 2 nền dẫn xuất từ `ThemeTokenCatalog`; `0` foreground lỗi WCAG trên UI Chrome. |
| **`S70`** | **`R4`** (`164/164`) | `S70_RendererDebts_DashedPen_CacheableFalse_PartRotationCache_BorderPenZeroAlloc` | Nợ hiệu năng renderer & 0-alloc border/alpha (`BH-09..11`) | Quét tĩnh mã nguồn đã lọc comment/string của `ComponentRenderer.Contactor.cs`, `Sources.cs`, `ComponentRenderer.cs` (WPF) và `ComponentRenderer.cs`, `ComponentRenderer.Loads.cs`, `Meters.cs`, `Relays.cs` (Avalonia). | (1) `WARN-DashedPen`: `0` `new Pen` / `DashStyles.` trong WPF `Contactor.cs` & `Sources.cs`, cả 2 gọi `CreateDashedPen(`; (2) `WARN-AvaloniaCacheableFalse`: Avalonia có đúng **`1`** (`Loads`) + **`4`** (`Meters`) + **`3`** (`Relays`) = **`8`** điểm `cacheable: false` đối xứng WPF, và `0` `digitColor[1..]` trong `Avalonia/Meters.cs`; (3) `INFO-1`: `MaxPartRotationCacheEntries = 4096` tại WPF `ComponentRenderer.cs`; (4) `INFO-R2-4c`/`INFO-R3-4`: trên cả WPF lẫn Avalonia `ComponentRenderer.cs`, `SelectedBorderPen`/`HoveredBorderPen`/`BurnedBorderPen` & `GetBorderStatePen` đi qua `CreatePen`/`PenCache` và `WithAlpha` đi qua cache không cấp phát chuỗi lặp mỗi frame. |
| **`S71`** | **`R4`** (`164/164`) | `S71_RendererDebts_DeadInlineEditRemoved_StaticInitGuard_ThemeAwareLiveBrushes` | Nợ ổn định renderer & theme-aware live/delete brushes (`BH-12..15`) | Quét tĩnh 5 partial `PlcLadderEditorControl*.cs` và toàn bộ `partial class` tầng UI trong `WiringSim/` & `WiringSim.Avalonia/`. | (1) `INFO-B2c-2`: `0` định nghĩa/tham chiếu `StartInlineEdit`, `CancelInlineEdit`, `_inlineEditNode` trên toàn bộ `PlcLadderEditorControl*.cs`; (2) `INFO-B2c-5`: xác nhận đúng `5` tệp partial WPF; (3) `INFO-STATIC-1`: `0` field `static` gọi helper cache nằm ở tệp partial khác mà cache đó không lazy-init; (4) `INFO-G5fix-2`: `0` lời gọi `CreateBrush(` bên trong `Task.Run` / `ThreadPool.QueueUserWorkItem`; (5) `BH-14` (`WARN-R2-1`): `Tables.cs` chọn brush live cột Tags theo theme (`AccentGreenBrush`/`TextSecondaryBrush`) qua `EditorBrushCache` không tăng static field (`S59 2/2`); (6) `BH-15` (`INFO-R2-4b`): `GraphCanvas.cs` bỏ `CreateBrush("#EF4444")` tại `4` menu Delete sang `DangerRedBrush` qua `CreateBrush` cache, giữ `S59 13/13` và chuỗi văn bản theo `C2`. |
| **`S72`** | **`R3`** (`162/162`) | `S72_AvaloniaStartupAndViews_ThemeLoadedFromSettings_AndRefreshedOnSwitch` | Avalonia & Android Parity (`BH-02..04, 06`) | Quét tĩnh `WiringSim.Avalonia/App.axaml.cs`, `MainView.axaml.cs`, `PlcLadderView.axaml.cs`, `SchematicView.axaml.cs`, `WiringSim.Android/MainActivity.cs` và 4 tệp Android `styles.xml`. | (1) `App.axaml.cs` không còn `ApplyTheme(useDark: true)`, đọc qua `AppSettingsService.GetThemePreference`; (2) `MainView` & `PlcLadderView` gọi `SaveThemePreference` khi đổi theme; (3) `SchematicView.RefreshTheme()` gọi `BuildIecPalette()` và cập nhật chrome/drawer (không chỉ `InvalidateVisual()`); (4) `MainActivity.cs` có `OnConfigurationChanged`, `AppearanceLightStatusBars`, hủy đăng ký `ThemeManager.ThemeChanged -=` ở `OnDestroy`, không gọi `SetStatusBarColor`/`SetNavigationBarColor`; `values/styles.xml` dùng `#EFECE6` & `values-night/styles.xml` dùng `#171513`. |

---

## 6. Danh sách điểm đã chốt tại Cổng `G1` (`[VERIFY-30..35]`)

> Toàn bộ 6 mục `[VERIFY-30..35]` đã được Chủ dự án và Lớp 1 ký chốt ngày **`2026-12-23`**.

- **`[VERIFY-30]` Mặc định theme khi cài mới & tông màu Dark Mode:**
  - *Phương án đã chốt:* **`(B)` — Warm Drafting Light (`Light = 1`) mặc định cho cài mới** trên WPF, Avalonia và Android.
  - *Điều kiện kèm:* Không migration theme đối với người dùng đã có tệp cài đặt (tôn trọng tuyệt đối giá trị `"Theme"` cũ). Dark Mode là biến thể **Warm Dark** trầm cùng họ tông ấm, khóa cứng 10 hex neo của Chủ dự án (`AppBg #171513`, `TitleBar #12100E`, `Toolbar #1B1815`, `Surface #1D1A17`, `SubtleSurface #181613`, `Card #25211D`, `TextPrimary #EDE8DF`, `TextMuted #9F968B`, `ButtonBg #28231F`, `ButtonBorder #7A7167`). Cho phép ngoại lệ Android `DEV-16` (`≤ 5` tệp) riêng trong `FEAT-006`.
- **`[VERIFY-31]` Tên hiển thị theme trong UI & khóa i18n:**
  - *Phương án đã chốt:* **`(A)` — Giữ nguyên các khóa i18n hiện có**, **`0` thay đổi `Strings.en.json` & `Strings.vi.json`** trong toàn `FEAT-006`.
  - *Điều kiện kèm:* Chuyển chuỗi cứng tại `PlcLadderEditorControl.GraphCanvas.cs:463–467` (`UpdatePlcThemeButtonLabel`) sang dùng khóa sẵn có `Str.Plc.AvThemeLight` / `Str.Plc.AvThemeDark`.
- **`[VERIFY-32]` Lưu `Theme` trong `AppSettingsService` bảo toàn `S61`:**
  - *Phương án đã chốt:* **`(A)` — Giữ `"Theme"` (`int 0/1/2`) trong `AppSettingsData.ExtensionData`**, bổ sung 2 helper `GetThemePreference(AppSettingsData, defaultCode = 1)` và `SaveThemePreference(int, string?)`; mọi điểm toggle trên WPF & Avalonia đều gọi lưu ngay.
- **`[VERIFY-33]` Xử lý `INFO-1` (`PartRotationCache 2048` ô trong WPF `ComponentRenderer.cs:157`):**
  - *Phương án đã chốt:* **`(A)` — Nâng `MaxPartRotationCacheEntries` từ `2048 → 4096`**, giữ nguyên độ phân giải bước `0.5°` (chứa đủ `5` động cơ quay độc lập, ~`+64 KB` RAM tĩnh).
- **`[VERIFY-34]` Xử lý `INFO-G5fix-2` (STA), `INFO-B2c-5` (`S59` `13+2+0`) & `INFO-STATIC-1`:**
  - *Phương án đã chốt:* **`(A)` — Giữ nguyên khai báo `EditorBrushCache` & cấu trúc `5` partial / `13+2+0` static brush fields** để bảo toàn nguyên vẹn `S51`/`S59`; bổ sung `S71` kiểm tĩnh `0` truy cập off-thread (`Task.Run`/`ThreadPool`) vào `CreateBrush` và quét an toàn `.cctor()` cho mọi `partial class` UI.
- **`[VERIFY-35]` Phạm vi chỉnh sửa `ComponentRenderer.*.cs` & `VfdKeypadDialog.cs`:**
  - *Phương án đã chốt:* **`(A)` — Chỉ restyle UI Chrome, Editors, Canvas và Schematic Ink**; giữ nguyên màu vỏ phần cứng/LED/ốc vít trên `18` partial `ComponentRenderer.*.cs` và `VfdKeypadDialog.cs` (chỉ chạm `Contactor.cs`/`Sources.cs` WPF và `Loads.cs`/`Meters.cs`/`Relays.cs` Avalonia ở `R4` để đóng nợ hiệu năng).

---

## 7. Ma trận truy vết (`REQ → BH → S`)

Đảm bảo **100% `REQ-01..08`** và **100% `BH-01..15`** đều có kiểm chứng tương ứng:

| Mã Yêu cầu (`REQ`) | Mô tả tóm tắt | Hành vi (`BH`) | Kiểm thử (`S`) / Cổng | Batch |
|---|---|---|---|---|
| **`REQ-01`** | Hạ tầng `.NET 8 → .NET 10`, `global.json` (`latestPatch`), đóng `WARN-BuildEnv` (`DEV-17`) | *(Nền tảng build/TFM toàn giải pháp)* | Full `158/158` (`S54` + `S30/S49=0 B`) + Release Android PASS | `R0` |
| **`REQ-02`** | Persistence `Theme` (`0/1/2`) qua `ExtensionData`, mặc định cài mới `Light = 1`, đồng bộ mọi nút toggle | `BH-01`, `BH-04` | `S68`, `S72` (+ `S61` bảo toàn) | `R1`, `R2`, `R3` |
| **`REQ-03`** | Nguồn chân lý `ThemeTokenCatalog` (`36+12+22`), Warm Drafting Light + Warm Dark (10 hex neo), WCAG 2.1 AA | `BH-05`, `BH-07` | `S67`, `S69` | `R1`, `R2`, `R3` |
| **`REQ-04`** | Android Theme Sync (`DEV-16`, `≤ 5` tệp): cold-start, `System`, `OnConfigurationChanged`, `WindowCompat` | `BH-02`, `BH-03` | `S72` + `G5-smoke-lite` / `G5` Android | `R1` |
| **`REQ-05`** | Restyle WPF toàn diện (Chrome, Banners, ContextMenu, Canvas, Schematic, PLC, Dialogs), giữ màu phần cứng | `BH-04`, `BH-05`, `BH-07`, `BH-08`, `BH-14`, `BH-15` | `S69`, `S71` (+ `S51`/`S59` bảo toàn) + `G5-smoke-lite` | `R2`, `R4` |
| **`REQ-06`** | Restyle Avalonia toàn diện (`ThemeDictionaries`, Views, Controls, `SchematicView.RefreshTheme()`, `<800dp`) | `BH-04`, `BH-05`, `BH-06`, `BH-07`, `BH-08` | `S69`, `S72` (+ `S40`/`S53`/`S64` bảo toàn) + `G5-smoke-lite` | `R3` |
| **`REQ-07`** | Dọn trọn bộ 7 nợ renderer 2D bàn giao từ `FEAT-004 §10.4` + kiểm toán cấp phát `ComponentRenderer.cs` 2 nền & `BH-14`/`BH-15` | `BH-09`, `BH-10`, `BH-11`, `BH-12`, `BH-13`, `BH-14`, `BH-15` | `S70`, `S71` (+ `S51`/`S55`/`S56`/`S57`/`S59` bảo toàn) | `R4` |
| **`REQ-08`** | Bộ test mới `S67..S72` (`164/164`), `0` sửa `Strings.*.json`, bảo toàn mọi khóa bất biến | `BH-01..BH-15` | `S67..S72` + `S60..S66` + `S30`/`S49` | `R1`, `R3`, `R4` |

---

## 8. Ngân sách hiệu năng & Cấp phát bộ nhớ (Performance & Allocation Budget)

| Đường nóng / Chỉ số | Ngân sách bắt buộc | Phương pháp kiểm chứng |
|---|---|---|
| **Vòng quét PLC & Drag-Close (`S30`, `S49`)** | **`TotalAlloc = 0 B`** (bất biến tuyệt đối) | xUnit hồi quy tự động sau mọi batch `R0..R4` |
| **Static brush fields (`PlcLadderEditorControl*.cs`)** | **`0` field mới** khớp regex `S59` (giữ nguyên `13 + 2 + 0`) | Kiểm tĩnh `S59` + `S71` |
| **`PartRotationCache` (`INFO-1`, `2048 → 4096`)** | **`+~64 KB` RAM tĩnh tối đa** (`0` flush-all `.Clear()`, giữ bước `0.5°`) | Kiểm tĩnh `S56`, `S70` |
| **Vẽ linh kiện (`WARN-DashedPen` & `WARN-AvaloniaCacheableFalse`)** | **`0` `new Pen`** cho nét đứt Contactor/Sources WPF; **`0` ô nhiễm `FormattedTextCache`** cho 8 chuỗi số động Avalonia; `0` nối chuỗi `digitColor[1..]` ở Avalonia `Meters.cs:83` | Kiểm tĩnh `S55`, `S57`, `S70` |
| **Độ trễ chuyển đổi Theme (`Light ↔ Dark`)** | **`< 50 ms`** (áp dụng tức thời, không dựng lại cửa sổ, không cấp phát closure/brush lặp mỗi frame) | Đo/xác minh thực nghiệm `G5-smoke-lite` & `G5` |
| **Tốc độ khung hình vẽ Canvas (`50+` linh kiện)** | **`≤ 8.33 ms / frame` (`120 FPS`)**, giữ nguyên `AvaloniaWiringCanvas.DrawGrid` `1` draw call (`TileMode.Tile`) & RAF dừng khi mạch tĩnh | Kiểm tĩnh `S53`, `S58` + đo thiết bị thật tại `G5` |

---

## 9. Sổ lệch chuẩn có kiểm soát (`DEV-xx` — Deviations Register)

> Kế thừa nguyên vẹn **`DEV-01..DEV-15`** từ `FEAT-001` (`DEV-01..08`), `FEAT-002` (`DEV-09` — **ĐÃ ĐÓNG hoàn toàn `97 → 0` tại `FEAT-005`**), `FEAT-003` (`DEV-10..11`), `FEAT-004` (`DEV-12..14`), và `FEAT-005` (`DEV-15`). `FEAT-006 v1.0` bổ sung **`DEV-16`**, **`DEV-17`** và các ghi nhận theo dõi **`INFO-TFM-1`**, **`WARN-BuildEnv` (đóng)**, **`INFO-I4-1`**:

| Mã | Nội dung lệch chuẩn / Ghi nhận kỹ thuật | Lý do kỹ thuật & Phạm vi | Kế hoạch đóng / theo dõi |
|---|---|---|---|
| **`DEV-09`** | *(Kế thừa từ `FEAT-002`)* Chuỗi ternary inline `isVi ?` trên Avalonia. | **ĐÃ ĐÓNG (`97 → 0`) tại `FEAT-005` (`b13919a`)**, khóa bằng `S64`. | Đóng vĩnh viễn. |
| **`DEV-16`** | **Mở ngoại lệ chạm `≤ 5` tệp `WiringSim.Android/`** (`styles.xml`, `values-v28/styles.xml`, `values-night/styles.xml`, `values-night-v28/styles.xml`, `MainActivity.cs`; cấm `ic_launcher.xml`). | Mặc định cài mới chuyển sang **Warm Drafting Light** (`[VERIFY-30] = (B)`): cần đồng bộ màu nền `Window`, tài nguyên `values`/`values-night` và độ sáng icon thanh hệ thống (`AppearanceLightStatusBars`/`NavigationBars`) + `OnConfigurationChanged` để tránh chớp nền `#0B0F17` cũ và tránh icon trắng chìm trên nền sáng. | **Chỉ áp dụng riêng cho `FEAT-006`.** Sau khi đóng `FEAT-006`, quy tắc mặc định quay trở lại **`0` tệp Android**. |
| **`DEV-17`** | **Batch `R0`: nâng 4 `.csproj` từ `net8.0`/`net8.0-windows` → `net10.0`/`net10.0-windows` + tạo `global.json` + sửa đúng 2 dòng cơ khí TFM của `S54`** (`UiStabilizationTests.cs:1113, 1184`). | Hợp nhất toàn giải pháp về `.NET 10` đồng bộ với `WiringSim.Android` (`net10.0-android`) và chấm dứt lỗi `MonoAOTCompiler.Task` bản Release Android. `S54` trước đó hardcode chuỗi `"net8.0"`/`"net8.0-windows"` và `"8.0."`, bắt buộc cập nhật đúng 2 dòng (cấm suy yếu bất kỳ assertion nào). | Thực thi độc lập tại `R0` với cổng `158/158` + Release Android PASS; ghi nhận tại `00_PROJECT_INVARIANTS.md §5.1`. |
| **`INFO-TFM-1`** | `S54` (`UiStabilizationTests.cs:1113, 1184`) vẫn dùng chuỗi TFM cố định (`net10.0*` sau `R0`) thay vì tự dò glob thư mục `bin/<Config>/net*/`. | Giữ thay đổi tại `R0` tối thiểu tuyệt đối (đúng 2 dòng cơ khí theo `DEV-17`). | Chore tương lai (ngoài `FEAT-006`): chuyển `LoadWireRouterAnalyzeMethod` sang glob TFM-agnostic khi có đợt bảo trì test. |
| **`WARN-BuildEnv`** | *(Kế thừa từ `FEAT-004 §10.4`)* SDK `11.0.101` không có workload Android / gây lỗi `NETSDK1147` & `MonoAOTCompiler.Task` khi build ngoài temp `global.json`. | Đóng dứt điểm bằng `global.json` (`10.0.405`, `rollForward: latestPatch`) tại gốc repo ở Batch `R0`. | **ĐÓNG tại `R0`.** |
| **`INFO-I4-1`** | *(Bàn giao từ `FEAT-005`)* Script Evidence bên ngoài repo cần cập nhật đường dẫn nhị phân sang `bin/Debug/net10.0*` sau `R0` và sửa lỗi tự tham chiếu nhãn `Report:` trong script. | Script Evidence nằm ngoài thư mục Git repo (`D:\APPS\`). | Chủ dự án / Lớp 1 cập nhật sang **Evidence v6** trước khi chạy kiểm toán `R0..R4`. |

---

## 10. Khối ký chốt chủ dự án, Cổng kiểm duyệt (`G1..G5`), `G5-smoke-lite` & Changelog

### 10.1. Bảng ký chốt `[VERIFY-30..35]` (Cổng `G1`)

| Mã | Phương án chốt | Người chốt | Ngày chốt | Ghi chú |
|---|---|---|---|---|
| **`[VERIFY-30]`** | **`(B)` Warm Drafting Light (`1`) mặc định + Warm Dark (10 hex neo) + `DEV-16`** | Chủ dự án & Lớp 1 | `2026-12-23` | Không migration theme của người dùng đã lưu. |
| **`[VERIFY-31]`** | **`(A)` Giữ nguyên khóa i18n (`0` sửa `Strings.*.json`)** | Chủ dự án & Lớp 1 | `2026-12-23` | Nối `UpdatePlcThemeButtonLabel` (`GraphCanvas.cs:463–467`) sang `Str.Plc.AvTheme*`. |
| **`[VERIFY-32]`** | **`(A)` Lưu `"Theme"` trong `ExtensionData` qua helper `AppSettingsService`** | Chủ dự án & Lớp 1 | `2026-12-23` | Bảo toàn 100% `S61`. |
| **`[VERIFY-33]`** | **`(A)` Nâng `MaxPartRotationCacheEntries` `2048 → 4096` (bước `0.5°`)** | Chủ dự án & Lớp 1 | `2026-12-23` | Đóng `INFO-1`. |
| **`[VERIFY-34]`** | **`(A)` Giữ `EditorBrushCache` & `5` partial / `13+2+0` + thêm `S71`** | Chủ dự án & Lớp 1 | `2026-12-23` | Đóng `INFO-G5fix-2`, `INFO-B2c-5`, `INFO-STATIC-1`; bảo toàn `S51`/`S59`. |
| **`[VERIFY-35]`** | **`(A)` Không restyle vỏ phần cứng 18 partial `ComponentRenderer` & `VfdKeypadDialog`** | Chủ dự án & Lớp 1 | `2026-12-23` | Chỉ chạm 5 tệp renderer ở `R4` cho 2 nợ hiệu năng. |

### 10.2. Kế hoạch `G5-smoke-lite` bắt buộc sau từng batch (`R0..R4`)

| Batch | Kịch bản kiểm tra khói nhanh (`G5-smoke-lite`) | Tiêu chí PASS |
|---|---|---|
| **`R0`** | 1. `dotnet build WiringSim.sln -m:1` (không dùng temp `global.json`) và `dotnet build WiringSim.Android/WiringSim.Android.csproj -c Release`.<br>2. `dotnet test WiringSim.Tests/WiringSim.Tests.csproj` (đủ `158/158` + `S30 = S49 = 0 B`).<br>3. Khởi chạy nhanh WPF `WiringSim.exe` xác nhận không lỗi runtime `.NET 10`. | `0 Error / 0 C# Warning` (giữ `2 XA0141`); Release Android PASS (hết `MonoAOTCompiler.Task`); `158/158` Passed; `0` khác biệt UI. |
| **`R1`** | 1. **WPF:** Xóa thử settings tạm → mở app thấy Warm Drafting Light; vào `SettingsDialog` chuyển `Light → Dark → System → Light`, tắt/mở lại app.<br>2. **Android thật (Avalonia — `INFO-R3-6`):** Repo không có project host Avalonia Desktop riêng; mọi kiểm tra trực quan Avalonia chạy trên thiết bị Android thật. Xóa data/cài mới → cold-start thấy Warm Drafting Light (`#EFECE6`), kiểm icon status/nav bar tối dễ đọc trên nền sáng; bật Warm Dark (`#171513`), tắt/mở lại; thử đổi Dark/Light ở mức OS Android khi chọn `System`. | `0` crash `.cctor()`/`ResourceReferenceKeyNotFound`; nhớ đúng theme trên cả 2 nền; `wiringsim.settings.json` giữ nguyên `Language`/`UpdateFeedUrl`; Android không crash API 35+ và icon bar đổi đúng độ sáng. |
| **`R2`** | Mở đồng thời `MainWindow` (kiểm `GuideBanner`, `ShortCircuitBanner`, `ContextMenu`, `WiringCanvas` với dây L1/L2/L3/N/PE + mạch 3 pha), `SchematicWindow` (chạy Netlist Check), `PlcLadderWindow` (duyệt đủ 6 tab: Ladder, Tags, DataBlocks, Watch, Force, Diagnostics + mở 4 dialog PLC). Đổi **Warm Drafting Light ↔ Warm Dark** `3` vòng liên tiếp ngay khi cả 3 cửa sổ đang mở; thử `BtnTogglePlcTheme` rồi mở `SettingsDialog`. | `0` crash; `0` chữ chìm màu trên Warm Drafting Light (đặc biệt địa chỉ `%I/%Q/%M`, dòng Diagnostics, ContextMenu, Tips); `BtnTogglePlcTheme` hiển thị đúng khóa i18n, đồng bộ ngược về `SettingsDialog` và lưu bền vững. |
| **`R3`** | Chạy Avalonia trực tiếp trên **thiết bị Android thật** (`INFO-R3-6` — repo không có project host Avalonia Desktop riêng; bỏ giả định viewport Desktop `1180×680` / `390×844`): kiểm `MainView` (HUD pills, `PaletteDrawer`, `MainMenuDrawer`, `WireSettingsCard`, `PresetsCard`, `VfdOverlay`, `FaultBanner`, `LanguageMigrationBanner`), `SchematicView` (mở `IecDrawer` + chạy `NetlistDrawer`), `PlcLadderView` (Ladder, Tags, DataBlocks, Diagnostics, `DbEditorOverlay`, `NodeEditorOverlay`). Đổi Light ↔ Dark từ cả `MainView` & `PlcLadderView`, tắt/mở lại app. | `0` crash; `0` panel/drawer/HUD bị kẹt nền xanh tối `#0F172A`/`#111827` khi ở Warm Drafting Light (đặc biệt `SchematicView` drawers & `MainView` pills); `<800dp` & `SafeAreaService` không tràn/cắt; khởi động lại giữ nguyên theme. |
| **`R4`** | 1. Nạp mạch gồm **Contactor + Nguồn 3 pha (tắt 1 pha kiểm `lostPen` nét chấm) + Motor Linear Track + Đồng hồ số/Analog/CT + Relay nhiệt + Timer H3CR/AH3-3** trên cả **WPF & thiết bị Android thật** (Avalonia), chạy Simulate `30s`, đổi Light ↔ Dark giữa lúc đang chạy.<br>2. Trong WPF `PlcLadderEditorControl`: (a) bật Warm Dark + Online Monitoring và kiểm **chữ live cột Tags** (`WARN-R2-1` / `BH-14`) đạt tương phản sáng rõ; (b) mở `4` context menu Delete trong `GraphCanvas` xác nhận màu đỏ theo `DangerRedBrush` (`BH-15`); (c) nhấn **`Enter`/`F2`/`Esc`** trên tiếp điểm/cuộn dây/hộp lệnh khi đang Online Monitoring (`INFO-B2c-2`).<br>3. Trên Android thật: **đổi theme Light ↔ Dark ngay khi `SchematicView` đang mở** (`INFO-R3-2`), kiểm cập nhật tức thời `IecDrawer`/`NetlistDrawer`/`QuickLinkPanel`/HUD. | `0` crash, `0` lỗi vẽ nét đứt/chấm (`lostPen`), số đo động cập nhật mượt không nháy nhãn tĩnh, chữ live cột Tags trên Warm Dark dễ đọc, Online Monitoring không bị kẹt khi nhấn `Enter`/`F2`/`Esc`, `SchematicView` đổi theme đồng bộ tức thời. |

### 10.3. Ma trận nghiệm thu Cổng `G5` đầy đủ khi đóng `FEAT-006` (`8` mục trên PC WPF + Android Debug & Release)

> **Quy định thiết bị Android nghiệm thu (`v1.2`):** Repo không có project host Avalonia Desktop riêng (`INFO-R3-6`), do đó mọi kiểm tra trực quan Avalonia trong Cổng `G5` chạy trên **thiết bị Android thật**. Nếu thiết bị mục tiêu `25113PN0EG` chưa sẵn sàng, **chấp nhận thay bằng `Pixel 4a 5G` (`0B301JECB11228`)** kèm ghi rõ tên/serial thiết bị trong biên bản nghiệm thu `G5`.

| # | Hạng mục nghiệm thu Cổng `G5` đầy đủ | Nền tảng kiểm chứng |
|---:|---|---|
| **1** | **Mặc định cài mới Warm Drafting Light (`1`):** Cài sạch (chưa có `wiringsim.settings.json`) khởi động trực tiếp vào Warm Drafting Light trên cả PC WPF & Android (Debug + Release). | PC WPF + Android |
| **2** | **Persistence & Tôn trọng cài đặt cũ (không migration theme):** Tệp settings cũ có `"Theme": 0` (Dark) vẫn giữ Warm Dark; đổi theme từ mọi điểm (`SettingsDialog`, `BtnTogglePlcTheme`, `MainView`, `PlcLadderView`) lưu bền vững qua khởi động lại, giữ nguyên `Language`/`UpdateFeedUrl`. | PC WPF + Android |
| **3** | **Android Cold-Start, `System` & System Bar Icon Luminance (`DEV-16`):** Nền window khởi động khớp theme, vuốt hiện thanh hệ thống có icon tối trên nền sáng / icon sáng trên nền tối, đổi Dark/Light ở mức OS Android khi chọn `System` tự đồng bộ không crash, hiển thị chuẩn `<800dp` + `SafeArea`. | Android (Debug + Release) |
| **4** | **Kiểm tra trực quan WCAG 2.1 AA 2 nền (Spot-Check):** Warm Drafting Light & Warm Dark (10 hex neo) đọc rõ ràng mọi chữ mờ (`TextMuted`), viền nút (`ButtonBorder`), bảng Tags/Watch/Force/Diagnostics, ContextMenu, Banners và Dialogs — không sót hex xám-xanh lạnh cũ hay chữ chìm. | PC WPF + Android |
| **5** | **Parity `SchematicView` & `SchematicWindow`:** Chuyển Light ↔ Dark cập nhật trọn vẹn `IecDrawer`, `NetlistDrawer`, `QuickLinkPanel`, `IecPalette`, HUD và nét IEC ink trên cả 2 nền. | PC WPF + Android |
| **6** | **Bất biến màu phần cứng & i18n:** Màu vỏ/LED/ốc vít trên 18 linh kiện vật lý, 5 màu dây pha IEC, `VfdKeypadDialog`, `ic_launcher.xml` và toàn bộ chuỗi `en`/`vi` (`0` thay đổi JSON) giữ nguyên bản sắc. | PC WPF + Android |
| **7** | **Toàn vẹn 7 nợ renderer & `0` crash runtime:** Chạy mạch tổng hợp Contactor/3-Phase Phase-Loss/Linear Track/Meters/Timers/Relays + Online Monitoring + đổi theme liên tục trên cả WPF & Android Debug/Release — **`0` crash**. | PC WPF + Android |
| **8** | **Hiệu năng & Cổng kỹ thuật toàn Solution (`.NET 10`):** Build `SDK 10.0.405` qua `global.json` đạt **`0 Error / 0 C# Warning`** (giữ `2 XA0141`), Release Android PASS, **`164/164` Unit Tests Passed**, **`S30 = S49 = 0 B`**, đổi theme `< 50 ms`, pan/zoom/sim mượt `60–120 FPS` (`≤ 8.33 ms`). | PC WPF + Android + xUnit |

### 10.4. Cổng kiểm duyệt bắt buộc (`G1..G5`)

- `[x] G1` — Chủ dự án & Lớp 1 đã chốt toàn bộ `[VERIFY-30..35]`, 10 hex neo Warm Dark, 5 batch `R0..R4` và ngoại lệ `DEV-16`/`DEV-17` (`2026-12-23`).
- `[x] G2` — Đã kiểm chứng mã nguồn thật cho toàn bộ `File Allowlist` `R0..R4` (`56/56` tệp hiện hữu tồn tại, `5/5` tệp `CREATE` chưa tồn tại, `12/12` dòng `BH-09..BH-11` khớp, `Avalonia 11.3.23` `PlatformSettings` khả dụng, đính chính dòng thứ 2 của `S54` sang `L1184`, chốt đưa `WiringSim/App.xaml` vào `R1` thành `61` tệp duy nhất — `2026-12-23`, `D:\APPS\FEAT006_G2_G3_Report.md`).
- `[x] G3` — Đã kiểm chứng hồi quy nền **`158/158` Passed** (`0 Failed`, `0 Skipped`), **`S30 = S49 = 0 B`** (`S30 TotalAlloc=0 B | 0,0102 ms/scan`), **`0` va chạm tên `S67..S72`**, và khóa toàn bộ tripwire test nhạy cảm (`Phụ lục E`) (`2026-12-23`, `D:\APPS\FEAT006_G2_G3_Report.md`).
- `[x] G4` *(v1.1)* — Đã ký chốt **`APPROVED`** ngày `2026-12-23` (Lớp 1 phê chuẩn tại `FEAT006_G4_Layer1_Verdict_R0_Prompt.md`, đã nạp nguyên văn `C1 + C2` và ghi nhận ràng buộc `C3–C6`); khóa cứng `File Allowlist` §4.3 (`61` đường dẫn duy nhất) → đã hoàn thành `R0 → R1 → R2 → R3` (`09cb7ea [ahead 5]`, `162/162` Passed).
- `[x] G4 (v1.2)` — Đã ký lại **`APPROVED`** ngày `2026-12-24` cho bản sửa đổi **`v1.2`** (mở rộng Allowlist `R4` lên đúng `12` tệp bổ sung `WiringSim.Avalonia/Controls/ComponentRenderer.cs`, mở rộng `BH-10/11`, bổ sung `BH-14`/`BH-15`, chốt tên/phạm vi `S70`/`S71`, cập nhật `G5-smoke-lite R4` & quy định thiết bị Android) trước khi triển khai `R4`.
- `[x] G5` — **ĐÃ PASS `8/8` mục Cổng `G5` đầy đủ ngày `2026-12-24`** trên PC Windows WPF (`WiringSim.exe`) & Android thật **`Pixel 4a (5G)`** (`0B301JECB11228`, Android 14 / API 34, `Debug Signed PID 29160` & `Release Signed PID 29515`, `APP_CRASH_LINES = 0`; *ghi rõ giới hạn chưa kiểm phần cứng API 35+ do thiếu thiết bị `25113PN0EG`*) — biên bản tại `D:\APPS\FEAT006_G5_Full_Report.md`. **Ngoại lệ `DEV-16` (`≤ 5` tệp Android) chính thức kết thúc hiệu lực — quy tắc mặc định quay về `0` tệp Android cho các đặc tả kế tiếp.** Đã đóng `v1.3 IMPLEMENTED` và ratchet `00_PROJECT_INVARIANTS.md` lên `v1.9` (`158 → 164/164`).

#### Hạng mục bàn giao tách riêng sau khi đóng `FEAT-006` (`3` vấn đề ngoài phạm vi `R4`)

1. **`INFO-R2-PRESET-OVERLAP`:** `KM1/KM2/KM3` đè nhau trong mạch mẫu số 6 trên cả PC lẫn Mobile.
2. **`INFO-R3-STATUSBAR-OVERLAP`:** `StatusPillBorder` đè `2` nút cạnh `Redo` ở Android landscape.
3. **`UX-MOBILE-LONGPRESS`:** Cử chỉ ấn giữ chỉnh thuộc tính thiết bị trên mobile.

> **Lưu ý SDD:** Không tạo tệp spec mới trong `specs/` lúc này. Sau khi `FEAT-006` chuyển `v1.3 IMPLEMENTED` và mở spec riêng cho 3 hạng mục trên, cần chọn tên tệp không đụng cổng Single-Active-FEAT glob `FEAT-*` (nếu dự án có kiểm tra này).

### 10.5. Khối ký chốt Cổng `G4`

> **Lịch sử ký chốt `v1.1` (`APPROVED` — giữ nguyên):** *"Tôi ký chốt Cổng G4 cho `specs/FEAT-006-UI-Restyle-And-Renderer-Debts.md` `v1.1` (`APPROVED`), khóa cứng Allowlist §4.3 (`R0..R4`, `61` đường dẫn duy nhất bao gồm `WiringSim/App.xaml`), chấp nhận ngoại lệ `DEV-16` (Android `≤ 5` tệp riêng cho FEAT-006) & `DEV-17` (`R0` `.NET 10` + 2 dòng TFM `S54` `L1113/L1184`), điều kiện `C1 + C2`, ràng buộc `C3–C6`, và lộ trình kiểm thử `158 → 160 → 162 → 164/164`."*
> — **Người ký:** Đặng Đình Nam (Chủ dự án) & Qwen Web (Lớp 1, đạt có điều kiện `C1+C2`) · **Ngày:** `2026-12-23`

> **Khối ký lại Cổng `G4` cho bản sửa đổi `v1.2` — `[x] G4 (v1.2 — APPROVED)`:**
> *"Tôi ký lại Cổng G4 cho `specs/FEAT-006-UI-Restyle-And-Renderer-Debts.md` `v1.2` (Amendment trước `R4`), phê duyệt mở rộng Allowlist `R4` lên đúng `12` tệp (bổ sung `WiringSim.Avalonia/Controls/ComponentRenderer.cs`, giữ nguyên `13` partial `ComponentRenderer.*.cs` khác), mở rộng `BH-10/11` (`WithAlpha`/border pens 2 nền), bổ sung `BH-14` (`WARN-R2-1`) & `BH-15` (`INFO-R2-4b`), tên/phạm vi `S70`/`S71` (`162 → 164`), kế hoạch `G5-smoke-lite R4` & quy định thiết bị Android `G5`, cho phép triển khai Batch `R4` (`[ahead 7]`)."*
> — **Trạng thái:** `[x] G4 (v1.2 — APPROVED)` · **Người ký:** Đặng Đình Nam (Chủ dự án) · **Ngày:** `2026-12-24`

### 10.6. Changelog

- **`v1.3` (`2026-12-24`, `IMPLEMENTED`):** Hoàn tất toàn bộ `5` batch `R0..R4`, PASS `9/9` cổng cơ học `Evidence v6.7`, PASS `8/8` Cổng `G5` đầy đủ và đóng đặc tả `FEAT-006`:
  - **Chuỗi commit đầy đủ (`7` commit trên `main` từ mốc nền `c9c5365`):**
    - `10fda1c` (`docs(sdd)`: approve `v1.1` spec)
    - `e0c1d2c` (`R0`: `.NET 10` / `global.json` / `DEV-17` / `Invariants v1.8`, `158/158`)
    - `73ab5bc` (`R1`: `ThemeTokenCatalog` / `AppSettingsService` / Android `DEV-16` / `+S67, S68`, `160/160`)
    - `ed7bd31` (`R2`: WPF full restyle, `160/160`)
    - `09cb7ea` (`R3`: Avalonia full restyle / `SchematicView.RefreshTheme` / `+S69, S72`, `162/162`)
    - `a353715` (`docs(sdd)`: approve `v1.2` amendment, `G4` re-signed, `R4 = 12` files)
    - `d20348b` (`R4`: close 7 renderer debts / `WithAlpha` cache / `BH-14/15` / `+S70, S71`, `164/164`)
  - **Bằng chứng cơ học & Cổng `G5`:**
    - `D:\APPS\FEAT006_R4_Evidence_v6.7.md` (`SHA256 = 0DDB368A3621BA7893F24D047C210C043E9C03F830EB14EB4EB54F6C17DE2603`): **`9/9 PASS`**, `164/164 Passed` (`net10.0`), `S30 = S49 = 0 B` (`0,0102 ms/scan`), `56/56` cặp WCAG 2.1 AA PASS. *(Bản `v6.6` `SHA256 = A4B246DB7B0D8FA9D325CBF01273241E7FDAB528EE1839EA8DCB7CF5C827C635` lưu lịch sử âm tính giả tại `L1027` do tìm `BuildNetworkContextMenu` thay vì tên thực `BuildGraphNetworkContextMenu`.)*
    - `D:\APPS\FEAT006_G5_Full_Report.md`: **`8/8 PASS`** trên PC Windows WPF & Android thật `Pixel 4a (5G)` (`0B301JECB11228`, API 34, `Debug PID 29160` & `Release PID 29515`, `APP_CRASH_LINES = 0`; ghi nhận rõ giới hạn chưa kiểm phần cứng API 35+ do thiếu `25113PN0EG`).
  - **Đồng bộ tài liệu & Ratchet Invariants:**
    - Bổ sung hợp đồng API thực tế `public static Func<bool>? SystemDarkThemeResolver { get; set; }` trên `WiringSim.Avalonia.Services.ThemeManager` (§4.1); đồng bộ tham chiếu dòng (`GraphCanvas.cs:463–467` `UpdatePlcThemeButtonLabel`, WPF `ComponentRenderer.cs:157`); đồng bộ Phụ lục A.3 `LightLadder.BoxBorderOffline` (`#7D766B`, `4.34:1` / `3.55:1`).
    - Kết thúc hiệu lực ngoại lệ `DEV-16` (`≤ 5` tệp Android) → quay về quy tắc mặc định **`0` tệp Android**.
    - Ratchet [00_PROJECT_INVARIANTS.md](./00_PROJECT_INVARIANTS.md) **`v1.8 → v1.9`** (**`158 → 164/164`**).
- **`v1.2` (`2026-12-24`, `APPROVED — đã ký lại G4 trước khi chạy R4`):** Bản sửa đổi tài liệu sau `R3` (`09cb7ea [ahead 5]`, `162/162` Passed) chuẩn bị trước khi triển khai `R4` (`[ahead 7]`):
  - **§4.3 (`R4`):** Mở rộng Allowlist `R4` lên đúng **`12` tệp** (bổ sung `WiringSim.Avalonia/Controls/ComponentRenderer.cs` tái sử dụng `#53` từ `R3`; giữ nguyên tổng `61` đường dẫn duy nhất toàn `FEAT-006` và giữ nguyên `13` partial `ComponentRenderer.*.cs` khác: `7` WPF + `6` Avalonia); cập nhật mốc nhánh `R3 = 09cb7ea [ahead 5]`, amendment `v1.2 = [ahead 6]`, `R4 = [ahead 7]`; định vị theo tên ký hiệu kèm số dòng tham khảo thực tế sau `R2`/`R3` (`MaxPartRotationCacheEntries` WPF `ComponentRenderer.cs:157`, `CancelInlineEdit` `GraphCanvas.cs:2914` & `Tables.cs:1635`).
  - **§3 (`BH-10/11`, `BH-14`, `BH-15`):** Mở rộng kiểm toán cấp phát cho `SelectedBorderPen`/`HoveredBorderPen`/`BurnedBorderPen`, `GetBorderStatePen` (đã qua `PenCache`, `0` alloc `Pen`/`IPen`) và `WithAlpha` (hiện tạo chuỗi mỗi frame → sửa cache hóa trong `R4`) trên cả WPF lẫn Avalonia `ComponentRenderer.cs` (`INFO-R2-4c`/`INFO-R3-4`); bổ sung `BH-14` (`WARN-R2-1`: ghi đúng hiện trạng `Tables.cs:279–280` & `L338–339`, chuẩn hóa chọn brush theo theme bảo toàn `S59 2/2`) và `BH-15` (`INFO-R2-4b`: chuyển `4` menu Delete `#EF4444` tại `GraphCanvas.cs:1203,3416,3450,3519` sang `DangerRedBrush` qua `CreateBrush` cache, giữ `S59 13/13` và chuỗi văn bản theo `C2`, đồng thời ghi chú `4` dòng `#EF4444` còn lại `1404,1411,1750,2074`).
  - **§5 (`S70`, `S71`):** Cập nhật tên/phạm vi 2 `[Fact]` mới (`162 → 164`): `S70_RendererDebts_DashedPen_CacheableFalse_PartRotationCache_BorderPenZeroAlloc` và `S71_RendererDebts_DeadInlineEditRemoved_StaticInitGuard_ThemeAwareLiveBrushes`.
  - **§2 & §10.4:** Ghi nhận nhóm `3` vấn đề tách riêng sau khi đóng `FEAT-006` (`INFO-R2-PRESET-OVERLAP`, `INFO-R3-STATUSBAR-OVERLAP`, `UX-MOBILE-LONGPRESS`), không tạo file mới trong `specs/` lúc này và lưu ý quy tắc đặt tên tránh đụng glob `FEAT-*`.
  - **§10.2 & §10.3:** Bỏ giả định Avalonia Desktop viewport (`INFO-R3-6`, mọi kiểm tra trực quan Avalonia chạy trên Android thật); bổ sung checklist `G5-smoke-lite R4` (`WARN-R2-1`, `lostPen`, `Enter`/`F2`/`Esc` Online Monitoring, đổi theme khi `SchematicView` đang mở `INFO-R3-2`); cho phép thay `25113PN0EG` bằng `Pixel 4a 5G` (`0B301JECB11228`) có ghi biên bản tại `G5`.
  - **Mục tiêu khi đóng `FEAT-006` (sau PASS `G5`):** Nâng spec lên **`v1.3 IMPLEMENTED`**, ratchet `00_PROJECT_INVARIANTS.md` **`v1.8 → v1.9` (`158 → 164`)**, đồng bộ Phụ lục A.3 (`LightLadder.BoxBorderOffline` `#7D766B`) và hợp đồng API `SystemDarkThemeResolver` trên `WiringSim.Avalonia.Services.ThemeManager`.

- **`v1.1` (`2026-12-23`, ký `G4` → `APPROVED`):** Nạp nguyên văn điều kiện `C1 + C2`, ghi nhận ràng buộc `C3–C6` và ký chốt Cổng `G4` (`IN_REVIEW → APPROVED`):
  - **`C1`:** Tách rạch ròi 2 nhịp phiên bản `00_PROJECT_INVARIANTS.md`: `R0` nâng `v1.7 → v1.8` (phạm vi hẹp §1/§5.1, **KHÔNG ratchet**, giữ `158/158`); khi đóng `FEAT-006` nâng `v1.8 → v1.9` ratchet **`158 → 164/164`**.
  - **`C2`:** Khóa cứng `Strings.en.json` / `Strings.vi.json` dưới bảng §4.3 `R4` (**KHÔNG kích hoạt vì `[VERIFY-31]=(A)`; CẤM sửa `Strings.*.json` trong `FEAT-006`**).
  - **`C3–C6`:** **`C3`** cho phép nâng phiên bản `Microsoft.NET.Test.Sdk`/`xunit` trong `WiringSim.Tests.csproj` (đã nằm trong Allowlist `R0`) nếu phát sinh lỗi tương thích `net10.0`; **`C4`** dừng ngay lập tức nếu `S30` hoặc `S49` khác `0 B` sau nâng `.NET 10`; **`C5`** khẳng định `DEV-16` (`≤ 5` tệp Android) chỉ áp dụng duy nhất 1 lần cho `FEAT-006` rồi quay lại `0` tệp Android; **`C6`** bắt buộc kiểm tra không chớp nền tối lúc WPF khởi động sau khi đổi `WiringSim/App.xaml:8` sang `Themes/ThemeLight.xaml`.
  - Đồng thời bảo toàn toàn bộ 5 điều chỉnh từ `G2/G3` (`D:\APPS\FEAT006_G2_G3_Report.md`): chốt `WiringSim/App.xaml` vào `R1` (`61` tệp), ghi tường minh `loaded.Theme = (AppThemePreference)AppSettingsService.GetThemePreference(...)` tại `ThemeAndLocalizationManagers.cs`, đính chính `S54` sang `L1184`, chuẩn hóa `BoxBorderOffline` Warm Dark `#7A7167` (`3.76:1` / `3.30:1`) + phạm vi kiểm viền nghỉ chính của `S67`, bỏ `windowLightNavigationBar` khỏi `values/styles.xml` & `values-night/styles.xml` và chốt parent `Theme.AppCompat.DayNight.NoActionBar`.
- **`v1.0` (`2026-12-23`):** Khởi tạo đặc tả chính thức `FEAT-006` (`IN_REVIEW`) theo đúng 10 mục `TEMPLATE_FEATURE_SPEC.md v1.1` + Phụ lục `A..E`, tổng hợp từ `FEAT006_Survey_Step0.md`, `FEAT006_Survey_Addendum_Android_Net10.md` và Phán quyết Cổng `G1` Lớp 1 (`[VERIFY-30..35]`, 10 hex neo Warm Dark, `R0..R4`, `DEV-16`, `DEV-17`).

---

## Phụ lục A — Bảng Token Đầy Đủ 2 Nền & Kiểm Toán Tương Phản WCAG 2.1 AA

> **Quy tắc kiểm toán:** Toàn bộ tỷ lệ tương phản dưới đây được tính chính xác theo công thức độ chói tương đối WCAG 2.1 (`L = 0.2126 R + 0.7152 G + 0.0722 B`, `CR = (L1 + 0.05) / (L2 + 0.05)`). **10 mã hex neo bắt buộc của Chủ dự án cho Warm Dark** được đánh dấu `★`. **`S67` trong Batch `R1` là cổng kiểm toán cuối cùng** — nếu bất kỳ cặp bổ sung nào `< 4.5 : 1` (chữ) hoặc `< 3.0 : 1` (viền/nút) bắt buộc hiệu chỉnh hex ngay trong `R1` trước commit.

### A.1. Bảng `36` `SolidColorBrush` UI Chrome & Semantic Tokens (`25` khóa cũ + `11` khóa mới)

| # | Tên Token chuẩn (`x:Key`) | Warm Drafting Light | Warm Dark *(★ = neo Chủ dự án)* | Tương phản Light *(chính xác)* | Tương phản Warm Dark *(chính xác)* | Ghi chú |
|---:|---|---|---|---|---|---|
| 1 | `AppBgBrush` | `#EFECE6` | **`#171513` ★** | — *(nền đá ấm)* | — *(than chì ấm)* | Khóa cũ |
| 2 | `TitleBarBgBrush` | `#E5E0D7` | **`#12100E` ★** | — | — | Khóa cũ |
| 3 | `ToolbarBgBrush` | `#F5F2EB` | **`#1B1815` ★** | — | — | Khóa cũ |
| 4 | `SurfaceBgBrush` | `#FAF8F4` | **`#1D1A17` ★** | — *(giấy drafting ấm)* | — *(bề mặt trầm ấm)* | Khóa cũ |
| 5 | `SubtleSurfaceBrush` | `#F2EFE9` | **`#181613` ★** | — | — | Khóa cũ |
| 6 | `CardBgBrush` | `#FCFBF8` | **`#25211D` ★** | — | — | Khóa cũ |
| 7 | `CardHoverBrush` | `#E7EEF5` | `#2F2A25` | — | — | Khóa cũ |
| 8 | `BorderSubtleBrush` | `#D4CEC3` | `#36302A` | — *(viền trang trí)* | — *(viền trang trí)* | Khóa cũ |
| 9 | `DividerBrush` | `#DCD6CB` | `#302B26` | — | — | Khóa cũ |
| 10 | `TextPrimaryBrush` | `#1C1917` | **`#EDE8DF` ★** | `16.49:1` (`Surface`) / `16.90:1` (`Card`) / `14.83:1` (`AppBg`) | `14.19:1` (`Surface`) / `13.10:1` (`Card`) / `14.92:1` (`AppBg`) | Khóa cũ — **PASS** |
| 11 | `TextSecondaryBrush` | `#4E4942` | `#C2B9AD` | `8.40:1` (`Surface`) / `8.61:1` (`Card`) / `7.56:1` (`AppBg`) | `8.94:1` (`Surface`) / `8.25:1` (`Card`) / `9.40:1` (`AppBg`) | Khóa cũ — **PASS** |
| 12 | `TextMutedBrush` | `#635D55` | **`#9F968B` ★** | `6.13:1` (`Surface`) / `6.29:1` (`Card`) / `5.52:1` (`AppBg`) | `5.95:1` (`Surface`) / `5.49:1` (`Card`) / `6.25:1` (`AppBg`) | Khóa cũ — **PASS (`≥4.5`)** |
| 13 | `MenuBgBrush` | `#FAF8F4` | `#211D19` | `16.49:1` (`TextPrimary`) | `13.72:1` (`TextPrimary`) | Khóa cũ |
| 14 | `MenuHoverBrush` | `#E4EDF7` | `#322C26` | — | — | Khóa cũ |
| 15 | `MenuBorderBrush` | `#1D5FA8` | `#6DAEE8` | `6.08:1` (`≥3.0`) | `7.32:1` (`≥3.0`) | Khóa cũ — **PASS** |
| 16 | `InputBgBrush` | `#FFFFFF` | `#151310` | `17.64:1` (`TextPrimary`) | `15.20:1` (`TextPrimary`) | Khóa cũ |
| 17 | `ButtonBgBrush` | `#FCFBF8` | **`#28231F` ★** | `16.90:1` (`TextPrimary`) | `12.74:1` (`TextPrimary`) | Khóa cũ |
| 18 | `ButtonHoverBrush` | `#ECE7DE` | `#342E28` | — | — | Khóa cũ |
| 19 | `ButtonPressedBrush` | `#DFD9CE` | `#1A1714` | — | — | Khóa cũ |
| 20 | `ButtonBorderBrush` | `#8A8378` | **`#7A7167` ★** | `3.54:1` (`Surface`) / `3.62:1` (`Card`/`Btn`) | `3.62:1` (`Surface`) / `3.34:1` (`Card`) / `3.25:1` (`Btn`) | Khóa cũ — **PASS (`≥3.0`)** |
| 21 | `AccentBlueBrush` | `#1D5FA8` | `#6DAEE8` | `6.08:1` (`Surface`) | `7.32:1` (`Surface`) / `6.75:1` (`Card`) | Khóa cũ — **PASS** |
| 22 | `AccentCyanBrush` | `#0E6B74` | `#58C2C8` | `5.87:1` (`Surface`) | `8.22:1` (`Surface`) / `7.58:1` (`Card`) | Khóa cũ — **PASS** |
| 23 | `AccentGreenBrush` | `#157A4B` | `#58C88E` | `5.05:1` (`Surface`) | `8.30:1` (`Surface`) / `7.66:1` (`Card`) | Khóa cũ — **PASS** |
| 24 | `DangerRedBrush` | `#C02626` | `#EE7B7B` | `5.58:1` (`Surface`) | `6.40:1` (`Surface`) / `5.90:1` (`Card`) | Khóa cũ — **PASS** |
| 25 | `ScrollThumbBrush` | `#A39C90` | `#5A524A` | — | — | Khóa cũ |
| 26 | `AccentWarningBrush` *(Mới)* | `#9A4E05` | `#E6AC4E` | `5.71:1` (`Surface`) | `8.56:1` (`Surface`) / `7.90:1` (`Card`) | Thay `#F59E0B`/`#FDE047` |
| 27 | `AccentPlcTealBrush` *(Mới)* | `#0B6E6E` | `#52C4BA` | `5.71:1` (`Surface`) | `8.22:1` (`Surface`) / `7.58:1` (`Card`) | Thay `#2DD4BF`/`#009999` |
| 28 | `AccentPrimaryFillBrush` *(Mới)* | `#1D5FA8` | `#245D99` | `6.45:1` (`#FFF` trên Fill) | `6.77:1` (`#FFF` trên Fill) | Nền pill/nút active |
| 29 | `AccentSuccessFillBrush` *(Mới)* | `#157A4B` | `#1B754B` | `5.36:1` (`#FFF` trên Fill) | `5.69:1` (`#FFF` trên Fill) | Nền Simulate/ONLINE |
| 30 | `AccentDangerFillBrush` *(Mới)* | `#C02626` | `#B83232` | `5.92:1` (`#FFF` trên Fill) | `5.93:1` (`#FFF` trên Fill) | Nền Fault/STOP/Delete |
| 31 | `AccentWarningFillBrush` *(Mới)* | `#9A4E05` | `#94560E` | `6.06:1` (`#FFF` trên Fill) | `5.84:1` (`#FFF` trên Fill) | Nền Warning/Pending |
| 32 | `AccentPlcFillBrush` *(Mới)* | `#0B6E6E` | `#0E6B6B` | `6.05:1` (`#FFF` trên Fill) | `6.30:1` (`#FFF` trên Fill) | Nền badge PLC/DB |
| 33 | `BannerInfoBgBrush` *(Mới)* | `#E6EFF8` | `#1F2933` | — | — | Nền `GuideBanner` / Migration |
| 34 | `BannerInfoFgBrush` *(Mới)* | `#153E6B` | `#DCE9F7` | `9.35:1` (`BannerInfoBg`) | `11.97:1` (`BannerInfoBg`) | Chữ banner thông tin |
| 35 | `BannerDangerBgBrush` *(Mới)* | `#FBEAE9` | `#3A1F1D` | — | — | Nền `ShortCircuit` / `FaultBanner` |
| 36 | `BannerDangerFgBrush` *(Mới)* | `#8C1D1D` | `#FBDAD8` | `7.82:1` (`BannerDangerBg`) | `11.57:1` (`BannerDangerBg`) | Chữ banner cảnh báo |

### A.2. Bảng `12` Hex `CanvasThemeColors` (+ `IsDark`)

| # | Trường `CanvasThemeColors` | Warm Drafting Light (`IsDark=false`) | Warm Dark (`IsDark=true`) | Tương phản kiểm chứng |
|---:|---|---|---|---|
| 1 | `CanvasBgHex` | `#F4F1EA` | `#161411` | Nền giấy vẽ kỹ thuật ấm / than chì ấm |
| 2 | `GridDotHex` | `#D5CFC4` | `#2B2621` | Chấm lưới minor dịu mắt |
| 3 | `MajorGridDotHex` | `#B0A89B` | `#423B34` | Chấm lưới major định vị |
| 4 | `BodyTopHex` | `#FCFBF8` | `#2A2520` | Đỉnh thân khối generic |
| 5 | `BodyBottomHex` | `#E6E0D5` | `#1F1B17` | Đáy gradient thân khối |
| 6 | `InsetPanelHex` | `#24201C` | `#12100E` | Khe tối màn hình/nhãn |
| 7 | `BorderDefaultHex` | `#7D766B` | `#5A524A` | Viền khối linh kiện |
| 8 | `NameTagBgHex` | `#F2FAF8F4` | `#E61B1815` | Nền nhãn tên thiết bị |
| 9 | `NameTagTextHex` | `#1C1917` | `#EDE8DF` | `16.49:1` (Light) / `14.48:1` (Dark) — **PASS** |
| 10 | `SubTextHex` | `#4E4942` | `#C2B9AD` | `6.79:1` (`BodyBottom` Light) / `8.83:1` (`BodyBottom` Dark) — **PASS** |
| 11 | `TooltipBgHex` | `#F51C1917` | `#F512100E` | Nền tooltip nổi bật |
| 12 | `TooltipTextHex` | `#FAF8F4` | `#EDE8DF` | `16.49:1` (Light) / `15.56:1` (Dark) — **PASS** |

### A.3. Bảng `22` Trường Hex `LadderThemePalette` (+ `IsLight`, hợp nhất WPF `TiaPalette` & Avalonia `MobileTiaPalette`)

| # | Trường `LadderThemePalette` | Warm Drafting Light (`IsLight=true`) | Warm Dark (`IsLight=false`) | Tương phản trên nền tương ứng |
|---:|---|---|---|---|
| 1 | `OuterBg` *(PageBg)* | `#EFECE6` | `#171513` | — |
| 2 | `ToolbarHeaderBg` | `#F5F2EB` | `#1B1815` | — |
| 3 | `ToolbarBorder` | `#D4CEC3` | `#36302A` | — |
| 4 | `FooterBg` | `#E5E0D7` | `#12100E` | — |
| 5 | `CardHeaderBg` | `#E4DFD5` | `#24201C` | — |
| 6 | `CardHeaderFg` | `#1C1917` | `#EDE8DF` | `13.17:1` / `13.25:1` — **PASS** |
| 7 | `CommentBg` | `#FCFBF8` | `#1D1A17` | — |
| 8 | `CommentBorder` | `#D4CEC3` | `#3B352F` | — |
| 9 | `CanvasBg` | `#FCFBF8` | `#191613` | — |
| 10 | `CanvasBorder` | `#C9C2B6` | `#3B352F` | — |
| 11 | `WireOffline` | `#1C1917` | `#D6CFC5` | `16.90:1` / `11.66:1` — **PASS** |
| 12 | `WireOnlineTrue` | `#157A4B` | `#58C88E` | `5.18:1` / `8.64:1` — **PASS** |
| 13 | `WireOnlineFalse` | `#1D5FA8` | `#6DAEE8` | `6.24:1` / `7.61:1` — **PASS** |
| 14 | `BoxFill` | `#EAE4DA` | `#26221E` | — |
| 15 | `BoxHeaderFill` | `#DDD6C9` | `#302B26` | — |
| 16 | `BoxBorderOffline` | `#7D766B` | **`#7A7167` ★** | `4.34:1` (`CanvasBg`) & `3.55:1` (`BoxFill`) / `3.76:1` (`CanvasBg` Dark) & `3.30:1` (`BoxFill` Dark) — **PASS (`≥3.0`)** |
| 17 | `BoxText` *(+ `SymbolFg`, `LiveBadgeFg`)* | `#1C1917` | `#EDE8DF` | `13.83:1` (`BoxFill` Light) / `12.94:1` (`BoxFill` Dark) — **PASS** |
| 18 | `PinLabelText` | `#4E4942` | `#C2B9AD` | `8.61:1` / `9.05:1` — **PASS** |
| 19 | `ParamStub` | `#9A4E05` | `#E6AC4E` | `5.86:1` / `8.90:1` — **PASS** |
| 20 | `AddrTeal` | `#0B6E6E` | `#52C4BA` | `5.85:1` / `8.55:1` — **PASS** |
| 21 | `LiteralBlue` *(+ `SelectionBlue`)* | `#1D5FA8` | `#6DAEE8` | `6.24:1` / `7.61:1` — **PASS** |
| 22 | `LiveBadgeBg` | `#DDD6C9` | `#332D27` | `12.11:1` (`BoxText`) / `11.14:1` (`BoxText`) — **PASS** |

---

## Phụ lục B — Phạm Vi Android (`DEV-16`) & Quy Chuẩn API 35+

1. **Giới hạn tuyệt đối `≤ 5` tệp trong `WiringSim.Android/` (chỉ cho `FEAT-006`; cấm `ic_launcher.xml`):**
   - **Parent chốt thống nhất trên cả 4 tệp `styles.xml`:** **`Theme.AppCompat.DayNight.NoActionBar`** (đồng bộ chuẩn AndroidX DayNight giữa nhánh `values/` và `values-night/`).
   - `Resources/values/styles.xml`: đổi nền `#0B0F17 → #EFECE6` (Warm Drafting Light), parent `Theme.AppCompat.DayNight.NoActionBar`, đặt `android:windowLightStatusBar = true` (API 23+ an toàn với `minSdk = 24`; **KHÔNG đặt `android:windowLightNavigationBar`** vì đòi API 27+).
   - `Resources/values-v28/styles.xml`: nền `#EFECE6`, parent `Theme.AppCompat.DayNight.NoActionBar`, giữ `android:windowLayoutInDisplayCutoutMode = shortEdges`, đặt `android:windowLightStatusBar = true` & `android:windowLightNavigationBar = true`.
   - `Resources/values-night/styles.xml` *(CREATE)*: nền Warm Dark `#171513`, parent `Theme.AppCompat.DayNight.NoActionBar`, đặt `android:windowLightStatusBar = false` (**KHÔNG đặt `android:windowLightNavigationBar`**).
   - `Resources/values-night-v28/styles.xml` *(CREATE)*: nền Warm Dark `#171513`, parent `Theme.AppCompat.DayNight.NoActionBar`, `android:windowLayoutInDisplayCutoutMode = shortEdges`, đặt `android:windowLightStatusBar = false` & `android:windowLightNavigationBar = false`.
   - `MainActivity.cs`:
     - **Cold Start (trước `base.OnCreate`):** Đọc `AppSettingsService.LoadAndMigrate()` → `GetThemePreference(..., defaultCode: 1)` → giải mã `useDark` (nếu `System = 2`, kiểm tra `(Resources?.Configuration?.UiMode & UiMode.NightMask) == UiMode.NightYes`) → gọi `ApplyAndroidWindowTheme(useDark)` đặt `Window.SetBackgroundDrawable(new ColorDrawable(Color.ParseColor(useDark ? "#171513" : "#EFECE6")))`.
     - **System Bar Luminance (tương thích API 35+ — `0` C# Warning):** Dùng `WindowCompat.SetDecorFitsSystemWindows(Window, false)` và `var controller = WindowCompat.GetInsetsController(Window, Window.DecorView)` đặt `controller.AppearanceLightStatusBars = !useDark;` và `controller.AppearanceLightNavigationBars = !useDark;`. **CẤM gọi `Window.SetStatusBarColor(...)` và `Window.SetNavigationBarColor(...)`** vì đã deprecated trên Android 15 / API 35+ và sẽ sinh cảnh báo biên dịch `CA1422` vi phạm kỷ luật `0 C# Warning`.
     - **Re-sync khi OS đổi Dark/Light (`BH-03`):** Override `public override void OnConfigurationChanged(Configuration newConfig)` kiểm tra `ThemeManager.CurrentPreference == AppSettingsService.ThemeSystem` để gọi `ThemeManager.ApplyTheme(...)` + `ApplyAndroidWindowTheme(...)`.
     - **Vòng đời sạch:** Đăng ký `ThemeManager.ThemeChanged += OnAvaloniaThemeChanged;` trong `OnCreate` và bắt buộc **hủy đăng ký `ThemeManager.ThemeChanged -= OnAvaloniaThemeChanged;`** trong `OnDestroy()`.

---

## Phụ lục C — Checklist Triển Khai & Kiểm Định Batch `R0` (`DEV-17`)

- [ ] **1. `global.json` tại gốc repo:** Đúng nội dung `{"sdk":{"version":"10.0.405","rollForward":"latestPatch"}}` (UTF-8 không BOM; **KHÔNG dùng `"disable"`**).
- [ ] **2. Nâng đúng `4` `.csproj` trong `WiringSim.sln`:** `WiringSim.Core` (`net10.0`), `WiringSim` (`net10.0-windows`), `WiringSim.Avalonia` (`net10.0`), `WiringSim.Tests` (`net10.0`). Giữ nguyên `WiringSim.Android.csproj` (`net10.0-android`). Không động `WiringSim.SnapshotRunner/`.
- [ ] **3. Sửa đúng `2` dòng cơ khí trong `WiringSim.Tests/UiStabilizationTests.cs`:**
  - `L1113`: `string tfm = isWpf ? "net10.0-windows" : "net10.0";`
  - `L1184`: `string majorMinorPrefix = "10.0.";`
  - Xác nhận `git diff WiringSim.Tests/` chỉ có đúng 2 dòng này, `0` thay đổi assertion.
- [ ] **4. Cập nhật phạm vi hẹp `specs/00_PROJECT_INVARIANTS.md`:** Chỉ cập nhật cột `Target Framework` §1 (`net8.0* → net10.0*`) và ghi nhận `DEV-17` ở §5.1 + Changelog. Nâng phiên bản Invariants `v1.7 → v1.8`. **KHÔNG nâng mốc nền (giữ nguyên `158/158`).**
- [ ] **5. Cổng build & test `R0` (chạy trực tiếp bằng `global.json` của repo, không dùng temp `global.json`):**
  - `dotnet --version` = `10.0.405`.
  - `dotnet build WiringSim.sln -m:1`: **`0 Error / 0 C# Warning`** (giữ `2 XA0141`).
  - `dotnet build WiringSim.Android/WiringSim.Android.csproj -c Release`: **PASS** (hết lỗi `MonoAOTCompiler.Task`, đóng `WARN-BuildEnv`).
  - `dotnet test WiringSim.Tests/WiringSim.Tests.csproj`: **`158/158` Passed (`0 Failed`, `0 Skipped`)**, `S30 = S49 = 0 B`, `S54` chạy thật trên cả Avalonia + WPF `net10.0*`.
  - Nếu có bất kỳ test nào khác ngoài `S54` vỡ do TFM → **STOP-AND-REPORT ngay lập tức**.
- [ ] **6. `0` thay đổi UI/theme trong `R0`:** Xác nhận `git status` chỉ có đúng `7` tệp thuộc `R0`.

---

## Phụ lục D — Bản Đồ Chuyển Đổi Hex → Token & Danh Sách KHÔNG Token Hóa

### D.1. Bản đồ ánh xạ nhóm hex cứng cũ → Token chuẩn 2 nền

| Nhóm hex cứng hiện hành (trải trên WPF & Avalonia) | Bề mặt / Vai trò | Token chuẩn thay thế (`ThemeTokenCatalog` / `{DynamicResource}`) |
|---|---|---|
| `#0B0F17`, `#090D14`, `#F1F5F9`, `#ECEFF4`, `#F3F4F6` | Nền cửa sổ / TitleBar / Footer | `AppBgBrush`, `TitleBarBgBrush` |
| `#111827`, `#0F172A`, `#151D2B`, `#F8FAFC`, `#FFFFFF` | Bề mặt panel / Toolbar / Card / Drawer | `ToolbarBgBrush`, `SurfaceBgBrush`, `SubtleSurfaceBrush`, `CardBgBrush`, `MenuBgBrush`, `InputBgBrush` |
| `#1E293B`, `#273449`, `#283548`, `#334155`, `#CBD5E1`, `#94A3B8` | Viền card / nút / phân cách | `BorderSubtleBrush`, `DividerBrush`, `ButtonBorderBrush`, `ButtonBgBrush` |
| `#F1F5F9`, `#E2E8F0`, `#CBD5E1`, `#94A3B8`, `#64748B`, `#475569`, `#0F172A` | Hệ chữ chính / phụ / mờ | `TextPrimaryBrush`, `TextSecondaryBrush`, `TextMutedBrush` |
| `#38BDF8`, `#0284C7`, `#2563EB`, `#60A5FA` | Nhấn xanh lam / Info / Active | `AccentBlueBrush`, `AccentCyanBrush`, `AccentPrimaryFillBrush` |
| `#2DD4BF`, `#009999`, `#0F766E`, `#008080` | Nhãn địa chỉ PLC / DB / TIA Teal | `AccentPlcTealBrush` (chữ/icon), `AccentPlcFillBrush` (nền pill) |
| `#22C55E`, `#10B981`, `#4ADE80`, `#15803D`, `#059669` | Trạng thái `TRUE` / `ONLINE` / `Simulate` / `Passed` | `AccentGreenBrush` (chữ/icon), `AccentSuccessFillBrush` (nền pill) |
| `#F59E0B`, `#FBBF24`, `#FDE047`, `#D97706`, `#B45309` | Cảnh báo / Tips / Pending / Warning | `AccentWarningBrush` (chữ/icon), `AccentWarningFillBrush` (nền pill) |
| `#EF4444`, `#DC2626`, `#F87171`, `#FCA5A5`, `#E11D48` | Lỗi / Ngắn mạch / Xóa / `STOP` | `DangerRedBrush` (chữ/icon), `AccentDangerFillBrush` (nền pill) |
| `#E6172554`/`#E0F2FE`, `#F27F1D1D`/`#FEF2F2` | `GuideBanner`, `LanguageMigrationBanner`, `ShortCircuitBanner`, `FaultBanner` | `BannerInfoBgBrush` / `BannerInfoFgBrush`, `BannerDangerBgBrush` / `BannerDangerFgBrush` |
| `TiaPalette` (`GraphCanvas.cs:426`) & `MobileTiaPalette` (`PlcLadderView.axaml.cs:220`) | Toàn bộ đồ thị Ladder, hộp lệnh, chân tham số | `ThemeTokenCatalog.GetLadderPalette(isDark)` (`LadderThemePalette`) |
| `SchematicRenderer.cs` (`inkHex`, `mutedHex`, `activeHex`, `hover`) | Ký hiệu IEC 60617 & nhãn đo | Dẫn xuất từ `ThemeTokenCatalog` / `CanvasThemeColors` |

### D.2. Danh sách TUYỆT ĐỐI KHÔNG token hóa

1. **`18` tệp partial vẽ thiết bị vật lý `ComponentRenderer.*.cs`** (`Automation`, `Breakers`, `Contactor`, `Loads`, `Meters`, `Relays`, `Sensors`, `Sources`, `Switches` trên cả WPF & Avalonia — `3.438` hex vỏ nhôm/nhựa, ốc vít đồng, LED vật lý, mặt số Analog, thanh DIN).
2. **`WiringSim/UI/Dialogs/VfdKeypadDialog.cs`** (`31` hex mô phỏng bàn phím màng & LED 7-đoạn biến tần vật lý).
3. **`3` tệp Core Metadata Catalogs:** `WiringSim.Core/Models/ComponentRegistry.cs` (`42` hex), `PlcInstructionCatalog.cs` (`165` hex), `SchematicComponentLinkHelper.cs` (`40` hex) — giữ nguyên mã màu phân loại danh mục; tầng UI chỉ bảo đảm chữ đặt trên badge đạt tương phản.
4. **`WiringSim.Android/Resources/drawable/ic_launcher.xml`** — brand icon tĩnh, cấm chạm.
5. **5 màu dây pha chuẩn công nghiệp IEC** (Đỏ L1 / Vàng-Hổ phách L2 / Lam L3 / Đen-Xám N / Lục PE) — giữ đúng mã màu quy ước kỹ thuật điện.

---

## Phụ lục E — Bản Đồ Test Nhạy Cảm (`158/158`) & Quy Tắc Cấm Phá Tripwire

> Mọi lượt chỉnh sửa ở `R0..R4` bắt buộc tuân thủ từng quy tắc cấm dưới đây để giữ xanh tuyệt đối toàn bộ bộ test nền:

| Test nền | Tệp test | Điểm kiểm tra nhạy cảm | Quy tắc CẤM / BẮT BUỘC trong `FEAT-006` |
|---|---|---|---|
| **`S40`** | `PlcDataBlockEditorTests.cs:730-810` | Kiểm `x:Name` (`RbTabDataBlocks`, `BtnTabDataBlocks`, `DbEditorOverlay`, `DbFieldEditorOverlay`), `ApplySafeAreaInsets` đủ 4 cạnh, tồn tại `OnThemeChanged(` trên cả 2 nền. | **BẮT BUỘC** giữ nguyên mọi `x:Name`, giữ nguyên `ApplySafeAreaInsets` 4 cạnh và giữ nguyên tên phương thức `OnThemeChanged(`. |
| **`S51`** | `UiStabilizationTests.cs:295-330` | `Assert.Equal(5, ladderPartialFiles.Length);` + `0` xuất hiện 8 ký hiệu Legacy + `0 RenderNetworks()` trong overlay in-place. | **CẤM** thêm tệp partial thứ 6 cho `PlcLadderEditorControl*.cs`. |
| **`S53`** | `UiStabilizationTests.cs:430-490` | Kiểm `AvaloniaWiringCanvas.DrawGrid` dùng `GridBrushCache` + `TileMode.Tile` + ngưỡng `0.42`/`12.0` + comment nguyên văn `// _hitZones chỉ lưu thiết bị trong viewport +100px đệm (DEV-12, [VERIFY-20](a))`. | **BẮT BUỘC** giữ nguyên cấu trúc `GridBrushCache`, ngưỡng `0.42`/`12.0` và comment `DEV-12` nguyên văn ở cả WPF & Avalonia canvas. |
| **`S54`** | `UiStabilizationTests.cs:1113,1184` | Nạp `WiringSim.Avalonia.dll` & `WiringSim.dll` theo đường dẫn `bin/<Config>/<tfm>/`. | **NGOẠI LỆ DUY NHẤT `DEV-17` ở `R0`:** chỉ đổi đúng 2 dòng `L1113` & `L1184` sang `net10.0*` / `10.0.`, cấm thay đổi bất kỳ assertion nào. |
| **`S55`** | `UiStabilizationTests.cs:605-665` | Đúng `10 + 10` tệp `ComponentRenderer*.cs`, `0` `RotateTransform`, đúng `8` `GetCachedRotateTransform(`, `DashedPenCache`, `CreateDashedPen`, `DraftDashPenCache`. | **CẤM** thêm/xóa tệp `ComponentRenderer*.cs`, **CẤM** thêm `RotateTransform` hay bỏ `p.Freeze()`. |
| **`S56` & `S57`** | `UiStabilizationTests.cs:670-775` | Đúng `1` lần `FormattedTextCache.Clear()`, `MaxFormattedTextCacheEntries = 1024`, chữ ký 5 & 6 tham số `FormatText` (`bool cacheable` không default), đúng `1 + 4 + 3 = 8` điểm `cacheable: false` trên WPF. | **CẤM** thêm giá trị mặc định cho `bool cacheable`, **CẤM** đổi `MaxFormattedTextCacheEntries = 1024`, **CẤM** gọi `.Clear()` ngoài `ClearFormattedTextCache()`. |
| **`S59`** | `UiStabilizationTests.cs:831-931` | Đúng `5` tệp partial `PlcLadderEditorControl*.cs`; khai báo nguyên văn `private static Dictionary<string, SolidColorBrush>? EditorBrushCache;`; thân `CreateBrush` dùng `EditorBrushCache ??= new(`; **đếm đúng `13` (`GraphCanvas.cs`) + `2` (`Tables.cs`) + `0` (3 tệp còn lại)** field `static [readonly] SolidColorBrush ... = CreateBrush(`; comment liền trên chứa `"STA"` và `"Lazy-init"`. | **CẤM** thêm/bớt bất kỳ field `static SolidColorBrush = CreateBrush(` nào trên cả 5 tệp partial; **CẤM** đổi khai báo `EditorBrushCache` hay xóa comment `STA`/`Lazy-init`. |
| **`S60`, `S63`** | `LocalizationTests.cs:76-131,475-528` | Kiểm đối xứng `Strings.en/vi.json`, UTF-8 không BOM, `44` khóa mồ côi, `4/4` khóa `Str.Plc.*` theo key/value. | **CẤM** sửa `Strings.en.json` và `Strings.vi.json` (`[VERIFY-31] = (A)`). |
| **`S61`** | `LocalizationTests.cs:190-265` | `Assert.Equal(1, upgraded.Settings.ExtensionData!["Theme"].GetInt32());` sau `LoadAndMigrate` và `SaveLanguagePreference`. | **CẤM** khai báo property typed `Theme` trên `AppSettingsData`; bắt buộc giữ `"Theme"` trong `ExtensionData`. |
| **`S64`** | `LocalizationTests.cs:135-186` | Kiểm chuỗi nguyên văn `x:Name="TxtNewTagName" Width="135" Watermark="Tag name (e.g. TIME 1)"` và `x:Name="TxtNewTagComment" Width="150" Watermark="Comment..."` trong `PlcLadderView.axaml`; kiểm `ThemeManager.ThemeChanged -= RefreshTheme;` trong `SchematicView.OnDetachedFromVisualTree`; kiểm `0` ternary `isVi ?`. | **CẤM** chèn bất kỳ thuộc tính nào xen giữa `x:Name` và `Watermark` của `TxtNewTagName`/`TxtNewTagComment` (đặt thuộc tính mới trước `x:Name` hoặc sau `Watermark`, hoặc dùng `<Style>`); **BẮT BUỘC** giữ nguyên dòng `ThemeManager.ThemeChanged -= RefreshTheme;` trong `OnDetachedFromVisualTree`. |
| **`CrossPlatformSyncTests`** | `CrossPlatformSyncTests.cs:352-405` | Kiểm danh sách `x:Name` (`BtnUndo`, `BtnThemeToggle`...) và 28 thuộc tính `Tag` lệnh trong `PlcLadderView.axaml`. | **BẮT BUỘC** giữ nguyên toàn bộ `x:Name` và `Tag` khi restyle `PlcLadderView.axaml`. |
