# FEAT-005 — Chuyển Đổi Mặc Định Tiếng Anh (English-First) & Chuẩn Hóa Thuật Ngữ Kỹ Thuật (I18N)

> **Canary UTF-8:** `» ← %DB`

- **Phiên bản đặc tả (Spec Version):** `v1.3`
- **Trạng thái (Status):** `IMPLEMENTED` *(Ngày đóng: `2026-12-22` — G4 gốc `v1.1` & G4 re-sign `v1.2` bởi Chủ dự án Đặng Đình Nam; hoàn tất `I1 → I2 → I2b → I3 → I4`, PASS trọn bộ `8/8` mục Cổng `G5` đầy đủ trên PC WPF + Android `25113PN0EG` Debug + Release tại `D:\APPS\FEAT005_G5_Full_Report.md`, đạt mốc **`158/158`** Passed và ratchet `00_PROJECT_INVARIANTS.md` lên **`v1.7`**)*
- **Ưu tiên (Priority):** `P1`
- **Mốc nền đầu vào (`HEAD`):** `5f52ccd` (`151/151`, `00_PROJECT_INVARIANTS.md v1.5`)
- **Mốc nền đạt sau FEAT-005:** **`158/158`** Unit Tests Passed (`151 + 7 [Fact]` trong `WiringSim.Tests/LocalizationTests.cs`, lộ trình `I2: 154/154 → I2b: 155/155 → I3: 157/157 → I4: 158/158`, `S60..S66`; `0 Failed`, `0 Skipped`; `0 Error / 0 C# Warning`; `S30 = S49 = 0 B`; `HEAD` mã nguồn `4ae0a16`)
- **Phạm vi nền tảng:** `WiringSim.Core` (Services + Resources JSON), `WiringSim` (WPF), `WiringSim.Avalonia` (Cross-Platform/Mobile), `WiringSim.Tests` (xUnit). **`0` tệp `WiringSim.Android/` bị sửa** *(bảo toàn tiền lệ 5 FEAT liên tiếp)*.
- **Tham chiếu bắt buộc:**
  - [TEMPLATE_FEATURE_SPEC.md](./TEMPLATE_FEATURE_SPEC.md) (`v1.1`, 10 mục)
  - [00_PROJECT_INVARIANTS.md](./00_PROJECT_INVARIANTS.md) (`v1.5` → `I1` nâng lên `v1.6` giữ baseline `151/151` → đóng `FEAT-005` nâng lên **`v1.7`** ratchet **`151 → 158/158`**)
  - [FEAT-004-UI-Performance-Stabilization.md](./FEAT-004-UI-Performance-Stabilization.md) (`v1.5 IMPLEMENTED`, §10.4 bàn giao `INFO-B2-2` — đã đóng tại `I3`)
  - `D:\APPS\FEAT005_Survey_Step0.md` (Báo cáo khảo sát Bước 0 chỉ đọc)
  - `D:\APPS\FEAT005_G5_Full_Report.md` (Biên bản Cổng `G5` đầy đủ `8/8 PASS` trên PC WPF + Android `25113PN0EG` Debug + Release)
- **Ngày tạo / cập nhật:** `2026-12-22`

---

## 1. Mục tiêu & Phạm vi (Scope)

### 1.1. Bài toán & Giá trị mang lại
WiringSim chuẩn bị mở rộng người dùng quốc tế và chuẩn hóa giáo trình tự động hóa công nghiệp (PLC S7-1200 / IEC 61131-3 / TIA Portal, Điện công nghiệp – VFD, và nền tảng cho Khí nén). Hiện tại ứng dụng còn 4 nút thắt i18n nghiêm trọng:
1. Mặc định và fallback lõi (`LocalizationManager.cs`) cùng cài đặt WPF đều hardcode `"vi"`, còn Avalonia (`App.axaml.cs:20`) hardcode `SetLanguage("vi")` mà **không có persistence cài đặt** giữa các phiên chạy.
2. `LocalizationManager.Format` (`L55`) đang lệ thuộc `CultureInfo.CurrentCulture` hệ thống, khiến chuỗi số kỹ thuật (`0.25 A`, `12.5 MB`, `50.0 Hz`) có nguy cơ đổi dấu thập phân bất ngờ theo vùng OS.
3. Còn **`97` điểm nợ `DEV-09`** viết cứng chuỗi ternary `isVi ?` / `CurrentLanguage == "vi" ?` rải trên 4 tệp Avalonia, cộng 2 `Watermark` `.axaml` tiếng Việt cứng (`PlcLadderView.axaml:302,313`), mục bàn giao `INFO-B2-2` (`_tagsTabDirty`), và rò đăng ký sự kiện `LanguageChanged` ở `SchematicView`.
4. Bản dịch `Strings.vi.json` còn pha trộn không nhất quán giữa tiếng Việt dịch cứng và thuật ngữ kỹ thuật quốc tế (`Biên dịch`/`Compile`, `Rơ-le`/`Relay`, `Công tắc tơ`/`Contactor`, `Bộ định thời`/`Timer`, `Khối dữ liệu`/`DB`), trong khi `00_PROJECT_INVARIANTS.md v1.5` đang khóa 4 khóa `Str.Plc.*` theo số dòng cố định (`:475/:476/:506/:507`, `1007` dòng) cản trở bổ sung khóa mới.

### 1.2. Hạng mục trong phạm vi (In Scope — `REQ-01..REQ-07`)

- **`REQ-01` — Mặc định & Fallback English-First tường minh (`F3`):**
  Chuyển toàn bộ điểm mặc định, chuẩn hóa mã ngôn ngữ và fallback cấp 2 trong `WiringSim.Core/Services/LocalizationManager.cs` (`L20, L22, L23, L33, L46, L60`) sang `"en"`. Chuỗi tra cứu khi thiếu khóa: từ điển hiện hành → từ điển `"en"` → `$"[{key}]"`.
- **`REQ-02` — Persistence cài đặt hợp nhất trong Core (`F2 / C2`):**
  Tạo **1 writer/reader duy nhất** trong `WiringSim.Core/Services/AppSettingsService.cs` đọc/ghi `LocalApplicationData/WiringSim/wiringsim.settings.json` dùng chung cho cả WPF và Avalonia (Desktop + Android sandbox, **`0` tệp `WiringSim.Android/`**). Dùng `[JsonExtensionData]` hai chiều để bảo toàn mọi khóa mở rộng (kể cả khóa đặc thù WPF như `Theme`, `UpdateFeedUrl`, `SkippedUpdateVersion`). `WiringSim/UI/Services/AppSettingsStore` trở thành wrapper mỏng ủy quyền I/O cho Core (giữ tương thích ngược MSIX/legacy fallback và chuẩn hóa `UpdateFeedUrl`).
- **`REQ-03` — Migration một lần `vi → en` (`DEV-15`) & Banner parity 2 nền (`[VERIFY-22]`, `[VERIFY-26]`):**
  Áp dụng trường `LanguageSchemaVersion = 2`:
  - **Cài mới** (chưa có tệp `wiringsim.settings.json`): khởi tạo `Language = "en"`, `LanguageSchemaVersion = 2`, **KHÔNG hiện banner**.
  - **Nâng cấp từ tệp settings `< 2`** (hoặc thiếu trường `LanguageSchemaVersion`): di trú **1 lần** sang `Language = "en"`, nâng `LanguageSchemaVersion = 2`, lưu ngay và hiển thị banner không chặn có nút chuyển nhanh `"Tiếng Việt"` + nút đóng `✕`.
  - **Các lần mở sau** (`LanguageSchemaVersion >= 2`): tôn trọng tuyệt đối lựa chọn người dùng (`"vi"` hoặc `"en"`), không hiện lại banner.
  - **Parity 2 nền:** WPF dùng `GuideBanner` (`MainWindow.xaml:389-416`, bổ sung nút hành động `"Tiếng Việt"` chỉ hiện khi là banner migration); Avalonia bổ sung Info Banner riêng đặt trên `HudLayerGrid` hiển thị mọi kích thước màn hình kể cả Phone `<800dp`, tôn trọng `SafeAreaService.Insets`, có nút `"Tiếng Việt"` + nút đóng `✕`. Các khóa JSON mới cho banner được **append ở cuối** `Strings.en.json` và `Strings.vi.json`.
- **`REQ-04` — Tách biệt văn hóa số với ngôn ngữ UI & Đối xứng parse số (`C3` / `[VERIFY-24] = (B)` / `K1 — C8a`):**
  `LocalizationManager.Format` (`L55`) dùng **`CultureInfo.InvariantCulture`** để mọi giá trị số trong chuỗi định dạng (`0.25 A`, `12.5 MB`, `50.0 Hz`) hiển thị dấu thập phân `.` thống nhất trên mọi vùng OS. **Cấm tuyệt đối** gán `CultureInfo.CurrentCulture`, `CultureInfo.DefaultThreadCurrentCulture`, `CultureInfo.DefaultThreadCurrentUICulture` khi đổi ngôn ngữ. Đồng thời bảo đảm đối xứng đầu vào (`C8a`): mọi điểm parse số liệu đầu vào UI phải đi qua helper dual-accept (chấp nhận cả `.` và `,`) hoặc `CultureInfo.InvariantCulture` theo quyết định `[VERIFY-29]`.
- **`REQ-05` — Chuẩn hóa thuật ngữ bản `vi` theo Glossary Annex (`[VERIFY-25]`, `[VERIFY-27]`):**
  Chuẩn hóa các chuỗi trong `Strings.vi.json` theo **Phụ lục A (Glossary Annex)** (PLC IEC 61131-3/TIA, Điện–VFD, hạt giống Khí nén) và hoàn thiện tiếng Anh kỹ thuật trong `Strings.en.json`. Bắt buộc: **giữ nguyên tên khóa cũ**, **1 dòng/key**, **UTF-8 không BOM**, **bảo toàn nguyên văn 4 khóa bất biến `Str.Plc.*`** cả `vi` và `en`, **giữ nguyên `44` khóa mồ côi** (Phụ lục B), mọi khóa mới **append ở cuối tệp**.
- **`REQ-06` — Đóng dứt điểm 100% nợ `DEV-09`, 2 `Watermark` `.axaml`, `INFO-B2-2` & rò sự kiện `SchematicView` (`[VERIFY-28]`):**
  Loại bỏ toàn bộ **`97` điểm** ternary inline `isVi ?` / `CurrentLanguage == "vi" ?` trên 4 tệp Avalonia (`MainView.axaml.cs` `56`, `PlcLadderView.axaml.cs` `28`, `SchematicView.axaml.cs` `12`, `AvaloniaWiringCanvas.cs` `1`) bằng `LocalizationManager.Get/Format(...)`; chuyển chuỗi mặc định trong 3 tệp `.axaml` sang tiếng Anh và localize 2 `Watermark` (`PlcLadderView.axaml:302,313`); đóng **`INFO-B2-2`** (`_tagsTabDirty = true` / rebuild khi tab Tags hiển thị trong `PlcLadderView.RefreshLocalizedTexts`); và hủy đăng ký `LanguageChanged` (+ `ThemeChanged`, `SafeAreaService.InsetsChanged`) trong `SchematicView.OnDetachedFromVisualTree`.
- **`REQ-07` — Nâng cấp Hiến pháp `00_PROJECT_INVARIANTS.md` (`v1.6` tại `I1`, `v1.7` khi đóng) & Bộ kiểm thử `S60..S65` theo batch (`K3`):**
  - Tại **`I1` (docs-only, chạy trước mọi batch code)**: nâng `00_PROJECT_INVARIANTS.md v1.5 → v1.6` — chuyển quy tắc khóa 4 khóa `Str.Plc.*` từ số dòng cố định (`:475/:476/:506/:507`, `1007` dòng) sang khóa **key/value**; chính thức hóa cổng **`G5` đầy đủ + tuyến kiểm toán 5 bước + `G5-smoke-lite`** theo `INFO-RATCHET-1`; **baseline giữ nguyên `151/151`**.
  - Rải `WiringSim.Tests/LocalizationTests.cs` (`6 [Fact]`, `S60..S65`) theo từng batch: **`I2`** tạo với **`+S61, S62, S65`** (**`154/154`**) → **`I3`** bổ sung **`+S60, S64`** (**`156/156`**) → **`I4`** bổ sung **`+S63`** (**`157/157`**) & đối soát `D:\APPS\FEAT005_Evidence_v5.ps1`.
  - Khi **đóng `FEAT-005`**: nâng `00_PROJECT_INVARIANTS.md` từ `v1.6 → v1.7`, ratchet mốc nền **`151 → 157/157`** (hoặc **`158/158`** nếu `[VERIFY-29] = (A)`).

---

## 2. Những gì KHÔNG làm (Out of Scope)

1. **`WiringSim.Android/` (`0` tệp):** Không thêm, sửa hay xóa bất kỳ tệp nào trong `WiringSim.Android/` (không dùng `ISharedPreferences` riêng; Android dùng chung đường dẫn `LocalApplicationData` qua `WiringSim.Core`).
2. **Tệp ngoài Allowlist (`F4` — ghi nhận `INFO`):**
   - **`INFO-F5-1`:** `WiringSim.SnapshotRunner/Program.cs:83,190` (thư mục untracked ngoài luồng build chính) — **KHÔNG** nằm trong Allowlist.
   - **`INFO-F5-2`:** `WiringSim/App.xaml.cs:115,516,664,827` (các lời gọi `SetLanguage("vi")` trong `--verify` self-test runner) — **KHÔNG** nằm trong Allowlist; giữ nguyên không đụng tới trong `FEAT-005`.
3. **Không xóa `44` khóa mồ côi (`[VERIFY-27]`):** Giữ nguyên toàn bộ `44` khóa chưa tham chiếu trực tiếp (Phụ lục B) để tránh diff nhiễu và tránh phá vỡ công cụ/plugin ngoài.
4. **Không sửa/xóa/skip bộ kiểm thử hồi quy nền (`151/151`):** Bảo toàn nguyên vẹn `151` test nền (`S30 = S49 = 0 B`, `AdvanceForScan` `1+1`, `PlcBranchAndLayoutTests` `12 [Fact]`), không sửa mã mô phỏng điện/PLC (`PlcScanScheduler.cs`, `PlcCompilerAndRuntime.cs`, `CircuitSerializer.cs`).
5. **Không mở rộng thêm ngôn ngữ thứ 3** (chỉ duy trì cặp `en` / `vi` chuẩn hóa) và **không động vào** phạm vi của các FEAT kế tiếp theo lộ trình `C6` (`FEAT-006` UI Restyle + 7 mục nợ renderer 2D, `FEAT-007` 3D Lab PoC PC-only WPF, `FEAT-008` Điện–Khí nén 2D, `FEAT-009` `LessonEngine` & `v2.0`).

---

## 3. Bảng hành vi chi tiết & Trường hợp biên (Behavior & Edge Cases)

| Mã | Ngữ cảnh / Điều kiện vào | Hành vi mong đợi (Expected Behavior) | Trường hợp biên & Ngoại lệ (Edge Cases) |
|---|---|---|---|
| **`BH-01`** | Khởi động tĩnh `LocalizationManager` chưa gọi `SetLanguage`, hoặc gọi `SetLanguage(code)` với `code` lạ / `null` / `""` / `"fr"` / `"EN"` | `CurrentLanguage == "en"`, `_activeDict == _dictionaries["en"]`. Chuẩn hóa không phân biệt hoa thường: chỉ `"vi"` (case-insensitive) ánh xạ sang `"vi"`; mọi giá trị khác (kể cả `null`, whitespace, mã lạ) rơi về `"en"`. `GetDictionary(code)` dùng cùng quy tắc chuẩn hóa về `"en"`. | `SetLanguage("VI")` → `"vi"`; `SetLanguage("en-US")` → `"en"`; `SetLanguage(null!)` không ném ngoại lệ và trả `"en"`. |
| **`BH-02`** | Gọi `LocalizationManager.Get(key)` khi đang ở `"vi"` hoặc `"en"` | Thứ tự tra cứu: (1) `_activeDict[key]` → (2) `_dictionaries["en"][key]` (fallback cấp 2 luôn là `"en"`, không còn `"vi"`) → (3) `$"[{key}]"`. | Khi khóa chỉ có trong `"en"` (thiếu ở `"vi"`), trả bản `"en"`; khi thiếu ở cả hai, trả nguyên `"[KeyId]"`. |
| **`BH-03`** | Gọi `LocalizationManager.Format(key, args)` với tham số số (`double`, `float`, `decimal`) hoặc nhập số liệu đầu vào UI (`0.5`, `12.5`) trên máy có OS culture dùng dấu phẩy (vd. `vi-VN`, `de-DE`, `fr-FR`) và đổi ngôn ngữ `en ↔ vi` | `Format` luôn dùng **`CultureInfo.InvariantCulture`** → kết quả luôn dùng dấu chấm `.` (vd. `0.25 A`, `12.5 MB`, `50.0 Hz`) bất kể `CurrentLanguage` là `"en"` hay `"vi"` và bất kể OS culture. `SetLanguage()` **không bao giờ** thay đổi `CultureInfo.CurrentCulture`, `DefaultThreadCurrentCulture`, `DefaultThreadCurrentUICulture`. Về đối xứng đầu vào (`K1 — C8a`): mọi điểm parse số liệu đầu vào UI phải đi qua helper dual-accept (chấp nhận cả `.` và `,`) hoặc `CultureInfo.InvariantCulture` theo `[VERIFY-29]`. | `Thread.CurrentThread.CurrentCulture` trước và sau `SetLanguage("vi")` / `SetLanguage("en")` giữ nguyên tuyệt đối (reference/value equal). Không tồn tại lệnh `TryParse(` trần thiếu `IFormatProvider` trên đường nhập liệu UI. |
| **`BH-04`** | Đọc/ghi `wiringsim.settings.json` qua `AppSettingsService` (Core) & `AppSettingsStore` (WPF wrapper) | Đường dẫn chuẩn duy nhất: `LocalApplicationData/WiringSim/wiringsim.settings.json` (có overload truyền đường dẫn tùy chọn cho Unit Test cô lập, không chạm `%LocalAppData%` thật). `[JsonExtensionData]` bảo toàn 100% khóa mở rộng hai chiều khi Avalonia đọc rồi lưu tệp đã có khóa WPF (`Theme`, `UpdateFeedUrl`, `SkippedUpdateVersion`) hoặc ngược lại. | Nếu tệp JSON hỏng cú pháp / không đọc được / thư mục chưa tồn tại → không crash, trả mặc định an toàn (`Language = "en"`, `LanguageSchemaVersion = 2`, `MigratedToEnglishDefault = false`). WPF vẫn giữ cơ chế đọc legacy `BaseDirectory\wiringsim.settings.json` khi không chạy MSIX và chuẩn hóa `UpdateFeedUrl`. |
| **`BH-05`** | Khởi động lần đầu (cài mới — chưa có tệp settings) vs nâng cấp từ tệp settings cũ (`LanguageSchemaVersion < 2` hoặc thiếu trường) vs các lần mở sau (`LanguageSchemaVersion >= 2`) | - **Cài mới (chưa có tệp):** `Language = "en"`, `LanguageSchemaVersion = 2`, `ShowLanguageMigrationBanner = false` (**không hiện banner**).<br>- **Nâng cấp (có tệp cũ `< 2`, vd. `{"Language":"vi"}`):** di trú 1 lần `Language = "en"`, `LanguageSchemaVersion = 2`, lưu ngay xuống đĩa, trả `ShowLanguageMigrationBanner = true`.<br>- **Các lần mở sau (`LanguageSchemaVersion >= 2`):** giữ nguyên `Language` đã lưu (`"vi"` hoặc `"en"`), `ShowLanguageMigrationBanner = false`. | Nếu tệp cũ `< 2` vốn đã đặt `"Language": "en"` thì vẫn nâng `LanguageSchemaVersion = 2` và lưu lại nhưng **không** cần hiện banner thông báo chuyển từ tiếng Việt (`ShowLanguageMigrationBanner = false`). Nếu người dùng đã chuyển lại `"vi"` ở phiên trước (`LanguageSchemaVersion == 2`), lần sau mở app vẫn giữ `"vi"`. |
| **`BH-06`** | Hiển thị & tương tác Banner thông báo migration một lần trên WPF (`GuideBanner`) và Avalonia (`HudLayerGrid` Info Banner) | Chỉ hiện khi `ShowLanguageMigrationBanner == true`. Không chặn thao tác canvas (non-blocking), có nội dung tiếng Anh/song ngữ dễ hiểu + nút chuyển nhanh **`"Tiếng Việt"`** + nút đóng **`✕`**. Khi bấm `"Tiếng Việt"`: gọi `SetLanguage("vi")`, lưu `Language = "vi"` & `LanguageSchemaVersion = 2`, đóng banner ngay. Khi bấm `✕`: đóng banner ngay. | **Avalonia `<800dp` (Phone):** banner đặt trên `HudLayerGrid` (không phụ thuộc `TxtStatusMessage`), hiển thị đầy đủ trên mọi chiều rộng màn hình và tôn trọng `SafeAreaService.Insets`. **WPF:** khi người dùng mở mạch mẫu nạp `GuideBanner` bình thường, nút `"Tiếng Việt"` phải ẩn đi để không lẫn với hướng dẫn mạch mẫu. |
| **`BH-07`** | Đổi ngôn ngữ runtime từ UI (`SettingsDialog` WPF hoặc `BtnMenuLang` Avalonia) | WPF `SettingsDialog` hiển thị thứ tự `[0] English`, `[1] Tiếng Việt (Vietnamese)`, fallback index `0` (`"en"`). Avalonia `OnToggleLanguageClick` gọi `SetLanguage(next)` và lưu ngay xuống `AppSettingsService` với `LanguageSchemaVersion = 2`. Mọi nhãn UI trên cả 2 nền cập nhật tức thì qua `LanguageApplying` / `LanguageChanged`. | Mở lại app trên Avalonia (Desktop/Android) hoặc WPF đều giữ đúng ngôn ngữ người dùng vừa chọn. |
| **`BH-08`** | Tính toàn vẹn & đồng nhất 2 tệp tài nguyên `Strings.en.json` và `Strings.vi.json` | UTF-8 **không BOM**, `0` khóa trùng, 1 dòng/key, tập khóa khớp 1:1 giữa `en` và `vi`, mọi placeholder `{0}`, `{1}`, `{0:0.0}` khớp hoàn toàn số lượng & chỉ số giữa cặp `en`/`vi`, không có giá trị rỗng, giữ nguyên 4 khóa bất biến `Str.Plc.*` theo key/value, giữ nguyên `44` khóa mồ côi, mọi khóa mới append ở cuối tệp. | Chuẩn hóa bản `vi` theo Phụ lục A (Glossary Annex) tuyệt đối không thay đổi tên khóa và không sửa nguyên văn 4 khóa `Str.Plc.*`. |
| **`BH-09`** | Đóng `DEV-09`, 2 `Watermark` `.axaml`, `INFO-B2-2` và vòng đời sự kiện trên Avalonia | Toàn bộ `97` ternary inline `isVi ?` / `CurrentLanguage == "vi" ?` trên 4 tệp Avalonia giảm về **`0`**. 2 `Watermark` tại `PlcLadderView.axaml:302,313` (`TxtNewTagName`, `TxtNewTagComment`) đổi theo ngôn ngữ trong `RefreshLocalizedTexts()`. `PlcLadderView.RefreshLocalizedTexts()` cập nhật `_tagsTabDirty = true` (hoặc gọi `RebuildTagsUi()` nếu `TabTagsPanel.IsVisible`) để đóng `INFO-B2-2`. `SchematicView` hủy đăng ký `LocalizationManager.LanguageChanged`, `ThemeManager.ThemeChanged`, `SafeAreaService.InsetsChanged` trong `OnDetachedFromVisualTree` (và đăng ký lại an toàn trong `OnAttachedToVisualTree`). | Gọi `SetLanguage("en")` ↔ `SetLanguage("vi")` khi tab Tags đang ẩn rồi mở tab Tags không giữ nhãn/watermark cũ và không ném ngoại lệ khi `_plc == null`. Mở/đóng `SchematicView` nhiều lần không tích tụ subscriber trùng. |
| **`BH-10`** | Khóa bất biến theo key/value trong `00_PROJECT_INVARIANTS.md v1.6` và quy trình `G5` / `G5-smoke-lite` | `00_PROJECT_INVARIANTS.md v1.6` kiểm chứng 4 khóa `Str.Plc.*` theo cặp `(key, value)` (bỏ ràng buộc cứng số dòng `:475/:476/:506/:507` và tổng `1007` dòng) để việc append khóa mới ở cuối tệp không phá khóa bất biến; chuẩn hóa cổng `G5` đầy đủ + tuyến kiểm toán 5 bước + `G5-smoke-lite` sau mỗi batch UI. | `S48` (`PlcBranchAndLayoutTests.cs`) và `S63` (`LocalizationTests.cs`) đều xác minh bằng `JsonDocument` theo key/value; không bị gãy khi tổng số dòng vượt `1007`. |
| **`BH-11`** | Nhập liệu số trên UI (`MemConfig` byte/watchdog tại `Tables.cs:1051,1054,1057`, `Zoom %` tại `Tables.cs:1648,1667`) trên máy có bất kỳ `CurrentCulture` nào (`.`, `,`) | Chấp nhận cả `.` và `,` làm dấu thập phân qua helper `NumericParse.TryParseDouble` / `NumericParse.TryParseInt`, hoàn toàn độc lập với `CultureInfo.CurrentCulture` của máy. | `"12.5"`, `"12,5"`, `"0.5"`, `"0,5"` parse đúng; chuỗi trộn cả hai dấu hoặc dư dấu thập phân (vd. `"12.5,6"`) bị từ chối (`false`); chuỗi rỗng / khoảng trắng / không phải số trả `false` (không ném ngoại lệ). |

---

## 4. Hợp đồng API & Danh sách tệp được phép sửa (API Contracts & File Allowlist)

### 4.1. Chữ ký API hiện có được bảo toàn (Existing Contracts — No Breaking Changes)

Mọi API công khai sau bắt buộc giữ nguyên chữ ký và ngữ nghĩa tương thích ngược:
- `WiringSim.Core.Services.LocalizationManager`:
  - `public static string CurrentLanguage { get; private set; }` *(đổi giá trị khởi tạo mặc định `"vi"` → `"en"`)*
  - `public static event Action<string>? LanguageApplying;`
  - `public static event Action? LanguageChanged;`
  - `public static void SetLanguage(string langCode)`
  - `public static string Get(string key)`
  - `public static string Format(string key, params object[] args)`
  - `public static IReadOnlyDictionary<string, string> GetDictionary(string langCode)`
- `WiringSim.UI.Services.LocalizationManager` (WPF adapter trong `ThemeAndLocalizationManagers.cs:240-305`):
  - `Initialize()`, `CurrentLanguage`, `LanguageChanged`, `SetLanguage(string)`, `Get(string)`, `Format(string, params object[])`, `CreateResourceDictionary(string)`
- `WiringSim.UI.Services.UserSettingsModel` & `WiringSim.UI.Services.AppSettingsStore`:
  - Giữ nguyên các thuộc tính hiện có `Theme`, `Language`, `UpdateFeedUrl`, `SkippedUpdateVersion` và các thành viên tĩnh `AppDataDirectory`, `SettingsPath`, `LogsDirectory`, `Load()`, `Save(UserSettingsModel)`.
- `WiringSim.Avalonia.Services.TextSanitizer.Clean(string? text)` — không thay đổi.
- `WiringSim.Core`: không phá vỡ bất kỳ chữ ký PLC/Simulation/Serializer nào (`PlcScanScheduler.AdvanceForScan`, `PlcProgramCompiler.Compile`, `PlcRuntimeEngine.ExecuteScanCycle`, `CircuitSerializer`).

### 4.2. Kiểu dữ liệu, Thuộc tính & Phương thức mới / mở rộng

#### 4.2.1. Persistence hợp nhất trong `WiringSim.Core/Services/AppSettingsService.cs` (Tầng 1 — Core)

```csharp
namespace WiringSim.Core.Services;

public sealed class AppSettingsData
{
    public const int CurrentLanguageSchemaVersion = 2;

    public string Language { get; set; } = "en";
    public int LanguageSchemaVersion { get; set; } = CurrentLanguageSchemaVersion;

    /// <summary>
    /// Bảo toàn 100% các trường đặc thù nền tảng (vd. Theme, UpdateFeedUrl, SkippedUpdateVersion của WPF)
    /// khi đọc/ghi qua lại giữa WPF và Avalonia.
    /// </summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed record AppSettingsLoadResult(
    AppSettingsData Settings,
    bool FileExisted,
    bool MigratedToEnglishDefault);

public static class AppSettingsService
{
    public static string DefaultAppDataDirectory { get; }
    public static string DefaultSettingsPath { get; }

    /// <summary>
    /// Đọc settings từ settingsPath (mặc định LocalApplicationData/WiringSim/wiringsim.settings.json),
    /// thực hiện di trú một lần vi -> en nếu tệp tồn tại với LanguageSchemaVersion &lt; 2,
    /// và tự lưu lại khi có di trú. Không ném ngoại lệ ra UI khi tệp hỏng.
    /// </summary>
    public static AppSettingsLoadResult LoadAndMigrate(
        string? settingsPath = null,
        string? legacyFallbackPath = null);

    /// <summary>
    /// Ghi hợp nhất vào settingsPath (tạo thư mục nếu chưa có, UTF-8 không BOM, WriteIndented = true),
    /// bảo toàn nguyên vẹn ExtensionData.
    /// </summary>
    public static void Save(AppSettingsData settings, string? settingsPath = null);

    /// <summary>
    /// Tiện ích lưu nhanh thay đổi ngôn ngữ cho UI (đặt LanguageSchemaVersion = 2, giữ nguyên mọi khóa khác trong tệp).
    /// </summary>
    public static void SaveLanguagePreference(string langCode, string? settingsPath = null);
}
```

#### 4.2.2. Wrapper mỏng phía WPF trong `WiringSim/UI/Services/ThemeAndLocalizationManagers.cs`

- Mở rộng `UserSettingsModel` (tương thích ngược JSON cũ):
  - Đổi mặc định `public string Language { get; set; } = "en";`
  - Thêm `public int LanguageSchemaVersion { get; set; } = WiringSim.Core.Services.AppSettingsData.CurrentLanguageSchemaVersion;`
  - Thêm `[JsonExtensionData] public Dictionary<string, JsonElement>? ExtensionData { get; set; }` *(bảo toàn hai chiều các trường mở rộng mới nếu Avalonia/phiên bản sau thêm vào)*
- `AppSettingsStore`:
  - Giữ nguyên `Load()` (trả `UserSettingsModel`) và bổ sung `LoadWithMigration(out bool migratedToEnglishDefault)` (hoặc `LastLoadMigratedToEnglishDefault` đọc sau `Load()`), ủy quyền đọc/di trú/ghi tệp trực tiếp qua `WiringSim.Core.Services.AppSettingsService` (`legacyFallbackPath` chỉ truyền khi `!UpdateService.IsRunningAsUwpOrMsix()`).
  - Giữ nguyên chuẩn hóa `UpdateFeedUrl` khi trống hoặc chứa `"wiringsim/wiringsim"`.
  - `Save(UserSettingsModel settings)` chuyển đổi sang `AppSettingsData` (đưa `Theme`, `UpdateFeedUrl`, `SkippedUpdateVersion` + mọi `ExtensionData` khác vào cùng payload) và gọi **1 writer duy nhất** `AppSettingsService.Save(...)`.

#### 4.2.3. Thay đổi trong `WiringSim.Core/Services/LocalizationManager.cs` (`F3` & `C3`)

- `L20`: `_activeDict = _dictionaries["en"];`
- `L22`: `public static string CurrentLanguage { get; private set; } = "en";`
- `L33` (`SetLanguage`): `string normalized = string.Equals(langCode, "vi", StringComparison.OrdinalIgnoreCase) ? "vi" : "en";`
- `L46` (`Get`): fallback cấp 2 tra `_dictionaries["en"].TryGetValue(key, out string? fallback)` rồi mới trả `$"[{key}]"`.
- `L55` (`Format`): `return string.Format(CultureInfo.InvariantCulture, pattern, args);`
- `L60` (`GetDictionary`): `string normalized = string.Equals(langCode, "vi", StringComparison.OrdinalIgnoreCase) ? "vi" : "en";`

#### 4.2.4. Khóa JSON mới (append ở cuối `Strings.en.json` & `Strings.vi.json`)

- **Batch `I2` (Banner migration một lần — tối thiểu 2 khóa đối xứng `en`/`vi`):**
  - `"Str.I18n.MigratedBanner"`: thông báo mặc định đã chuyển sang tiếng Anh (có thể chuyển lại Tiếng Việt bất cứ lúc nào).
  - `"Str.I18n.SwitchToVietnameseBtn"`: `"Tiếng Việt"` (nhãn nút 1 chạm trên cả WPF `GuideBanner` và Avalonia Info Banner).
- **Batch `I3` (Đóng `97` điểm `DEV-09` + 2 `Watermark` `.axaml`):**
  - Tái sử dụng tối đa các khóa `Str.*` hiện có trong `Strings.*.json` nếu khớp ngữ nghĩa.
  - Chỉ bổ sung các khóa `Str.Av.*` / `Str.Plc.*` / `Str.Sch.*` thực sự còn thiếu vào **cuối tệp** `Strings.en.json` và `Strings.vi.json` (đối xứng 1:1, 1 dòng/key, UTF-8 không BOM).

#### 4.2.5. Helper parse số dual-accept trong `WiringSim.Core/Services/NumericParse.cs` (Vi mạch `I2b` — `[VERIFY-29] = (A)`)

```csharp
namespace WiringSim.Core.Services;

public static class NumericParse
{
    public static bool TryParseDouble(string s, out double v);
    public static bool TryParseInt(string s, out int v);
}
```

- `TryParseDouble`: chấp nhận `.` hoặc `,` làm dấu thập phân duy nhất (parse bằng `CultureInfo.InvariantCulture`), từ chối chuỗi trộn dấu/nhiều dấu thập phân (vd. `"12.5,6"`), trả `false` cho chuỗi rỗng/không phải số.
- `TryParseInt`: parse số nguyên với `NumberStyles.Integer` và `CultureInfo.InvariantCulture`, trả `false` cho chuỗi rỗng/không phải số nguyên.

### 4.3. Danh sách tệp được phép sửa / tạo mới (`File Allowlist` — `21` đường dẫn duy nhất, **`0` tệp Android**)

> **Kỷ luật SDD (`C4 / F1` + Amendment `v1.2`):**
> - Thứ tự thực thi bắt buộc: **`I1 → I2 → I2b → I3 → I4`** (`I3` được phép tách thành **`I3a`** — Glossary & JSON + **`I3b`** — Avalonia UI `DEV-09`/`INFO-B2-2`/`SchematicView` nếu diff lớn).
> - **`I1` (docs-only) chạy ĐẦU TIÊN** trước khi chạm bất kỳ dòng mã nguồn hay tệp JSON nào.
> - Sau mỗi batch có thay đổi UI (**`I2`**, **`I2b`**, **`I3` / `I3b`**) bắt buộc chạy **`G5-smoke-lite`** sau khi build + xUnit xanh.
> - **Ngoài Allowlist (`F4`):** `WiringSim.SnapshotRunner/Program.cs` (`INFO-F5-1`) và `WiringSim/App.xaml.cs` (`INFO-F5-2`) — **CẤM sửa**.
> - **Ghi chú `culture-immune` (ngoài Allowlist `I2b`):** `WiringSim/UI/Controls/PlcLadderEditorControl.GraphCanvas.cs:3264` (`%DBn`), `WiringSim/UI/Controls/PlcLadderEditorControl.xaml.cs:1407,1415,1907,1908` (`ExtraInput:/ExtraOutput:`), và `WiringSim/UI/Services/UpdateService.cs:141-143` (semver) chỉ parse chỉ số/chuỗi nội bộ không nhận dấu thập phân từ người dùng nên giữ ngoài Allowlist.

| # | Batch | Thao tác | Đường dẫn tương đối từ gốc dự án | Tầng | Mục đích thay đổi |
|---|---|---|---|---|---|
| 1 | **`I1`** *(docs-only, trước)* / **Đóng `FEAT-005`** | `MODIFY` | `specs/00_PROJECT_INVARIANTS.md` | SDD | **`I1` (`v1.5 → v1.6`):** chuyển khóa 4 `Str.Plc.*` từ số dòng sang **key/value**, bỏ khóa `1007` dòng; chính thức hóa cổng **`G5` đầy đủ + tuyến kiểm toán 5 bước + `G5-smoke-lite`** (`INFO-RATCHET-1`); **baseline giữ nguyên `151/151`**. **Đóng `FEAT-005` (`v1.6 → v1.7`):** ratchet **`151 → 157/157`** (hoặc `158/158` nếu `[VERIFY-29] = (A)`). |
| 2 | **`I1` / `I4`** | `CREATE` / `MODIFY` | `specs/FEAT-005-I18N-English-First.md` | SDD | Đặc tả này (`v1.0 IN_REVIEW` → `APPROVED` → `IMPLEMENTED`). |
| 3 | **`I2`** | `MODIFY` | `WiringSim.Core/Services/LocalizationManager.cs` | Core | Đổi mặc định/normalize/fallback cấp 2 sang `"en"` (`L20,22,33,46,60`); `Format` (`L55`) dùng `CultureInfo.InvariantCulture`; tuyệt đối không gán `CurrentCulture`/`DefaultThreadCurrentCulture`/`DefaultThreadCurrentUICulture`. |
| 4 | **`I2`** | `CREATE` | `WiringSim.Core/Services/AppSettingsService.cs` | Core | 1 writer/reader JSON duy nhất (`LocalApplicationData/WiringSim/wiringsim.settings.json`), `[JsonExtensionData]` hai chiều, di trú 1 lần `LanguageSchemaVersion < 2 → 2` (`0` tệp Android). |
| 5 | **`I2`** | `MODIFY` | `WiringSim/UI/Services/ThemeAndLocalizationManagers.cs` | WPF | `UserSettingsModel.Language = "en"`, thêm `LanguageSchemaVersion` + `[JsonExtensionData]`; chuyển `AppSettingsStore` sang wrapper mỏng ủy quyền I/O cho Core `AppSettingsService`. |
| 6 | **`I2`** | `MODIFY` | `WiringSim/UI/MainWindow.xaml` | WPF | Bổ sung nút 1 chạm `"Tiếng Việt"` (mặc định `Collapsed`) trên `GuideBanner` (`L389-416`). |
| 7 | **`I2`** | `MODIFY` | `WiringSim/UI/MainWindow.xaml.cs` | WPF | Nạp settings + kiểm tra cờ di trú 1 lần, hiển thị `GuideBanner` migration (chỉ khi nâng cấp `< 2`, không hiện khi cài mới), xử lý nút `"Tiếng Việt"` và ẩn nút này khi hiện hướng dẫn mạch mẫu thường. |
| 8 | **`I2`** | `MODIFY` | `WiringSim/UI/Dialogs/SettingsAndUpdateDialogs.cs` | WPF | Đưa `English` lên `[0]`, `Tiếng Việt (Vietnamese)` xuống `[1]`, fallback index về `"en"` (`L70-71,167`). |
| 9 | **`I2`** | `MODIFY` | `WiringSim.Avalonia/App.axaml.cs` | Avalonia | Gỡ hardcode `SetLanguage("vi")` (`L20`), gọi `AppSettingsService.LoadAndMigrate()`, áp dụng ngôn ngữ và truyền cờ banner migration vào `MainView`. |
| 10 | **`I2`** + **`I3`** | `MODIFY` | `WiringSim.Avalonia/Views/MainView.axaml` | Avalonia | **`I2`:** thêm Info Banner riêng trên `HudLayerGrid` hiển thị mọi kích thước kể cả `<800dp`, tôn trọng `SafeAreaService.Insets`, có nút `"Tiếng Việt"` + đóng `✕`. **`I3`:** đổi text mặc định `.axaml` sang tiếng Anh. |
| 11 | **`I2`** + **`I3`** | `MODIFY` | `WiringSim.Avalonia/Views/MainView.axaml.cs` | Avalonia | **`I2`:** lưu ngôn ngữ qua `AppSettingsService` trong `OnToggleLanguageClick` (`L677-681`), hiển thị/xử lý Info Banner migration 1 lần. **`I3`:** đóng toàn bộ **`56`** điểm `DEV-09`. |
| 12 | **`I2`** + **`I3`** | `MODIFY` | `WiringSim.Core/Resources/Strings.en.json` | Core (Resources) | **`I2`:** append khóa banner mới ở cuối tệp. **`I3` (`I3a`):** polish tiếng Anh kỹ thuật & append khóa `DEV-09`/Watermark ở cuối tệp; giữ nguyên tên khóa cũ, 1 dòng/key, UTF-8 không BOM, nguyên văn 4 khóa `Str.Plc.*`, giữ `44` khóa mồ côi. |
| 13 | **`I2`** + **`I3`** | `MODIFY` | `WiringSim.Core/Resources/Strings.vi.json` | Core (Resources) | **`I2`:** append khóa banner mới đối xứng cuối tệp. **`I3` (`I3a`):** chuẩn hóa bản `vi` theo Phụ lục A Glossary & append khóa `DEV-09`/Watermark ở cuối tệp; giữ nguyên tên khóa cũ, 1 dòng/key, UTF-8 không BOM, nguyên văn 4 khóa `Str.Plc.*`, giữ `44` khóa mồ côi. |
| 14 | **`I3`** (`I3b`) | `MODIFY` | `WiringSim.Avalonia/Views/PlcLadderView.axaml` | Avalonia | Đổi text mặc định `.axaml` sang tiếng Anh; chuẩn bị 2 `Watermark` (`L302, L313`) đồng bộ ngôn ngữ. |
| 15 | **`I3`** (`I3b`) | `MODIFY` | `WiringSim.Avalonia/Views/PlcLadderView.axaml.cs` | Avalonia | Đóng toàn bộ **`28`** điểm `DEV-09`; đóng **`INFO-B2-2`** (`_tagsTabDirty = true` / rebuild khi `TabTagsPanel.IsVisible`) và cập nhật 2 `Watermark` trong `RefreshLocalizedTexts()`. |
| 16 | **`I3`** (`I3b`) | `MODIFY` | `WiringSim.Avalonia/Views/SchematicView.axaml` | Avalonia | Đổi text mặc định `.axaml` sang tiếng Anh. |
| 17 | **`I3`** (`I3b`) | `MODIFY` | `WiringSim.Avalonia/Views/SchematicView.axaml.cs` | Avalonia | Đóng toàn bộ **`12`** điểm `DEV-09`; hủy đăng ký `LocalizationManager.LanguageChanged` (+ `ThemeChanged`, `SafeAreaService.InsetsChanged`) trong `OnDetachedFromVisualTree` (và đăng ký lại an toàn khi attach). |
| 18 | **`I3`** (`I3b`) | `MODIFY` | `WiringSim.Avalonia/Controls/AvaloniaWiringCanvas.cs` | Avalonia | Đóng **`1`** điểm `DEV-09` (`L1349`: `"Rẽ nhánh T"` / `"T-Branch"` → `LocalizationManager.Get(...)`). |
| 19 | **`I2b`** *(v1.2)* | `CREATE` | `WiringSim.Core/Services/NumericParse.cs` | Core | Helper dual-accept `NumericParse.TryParseDouble` / `NumericParse.TryParseInt` chấp nhận `.` và `,` độc lập `CurrentCulture` (`[VERIFY-29] = (A)`). |
| 20 | **`I2b`** *(v1.2)* | `MODIFY` | `WiringSim/UI/Controls/PlcLadderEditorControl.Tables.cs` | WPF | Route đúng **5 điểm nhập liệu UI**: `L1051/1054/1057` (`MemConfig` byte/watchdog) và `L1648/1667` (`Zoom %`) sang `NumericParse.TryParse*`. |
| 21 | **`I2` + `I2b` + `I3` + `I4`** *(K3 + v1.2)* | `CREATE` / `MODIFY` | `WiringSim.Tests/LocalizationTests.cs` | Tests (xUnit) | **`I2`** tạo với **`+S61, S62, S65`** (`154/154`); **`I2b`** bổ sung **`+S66`** (`155/155`, giữ nguyên 3 test `I2`); **`I3`** bổ sung **`+S60, S64`** (`157/157`); **`I4`** bổ sung **`+S63`** (**`158/158`** Passed). |

---

## 5. Ma trận kiểm thử bắt buộc (Test Matrix — `S60..S66`, `7 [Fact]` rải theo batch `K3 + v1.2`)

> **Quy tắc đếm chuẩn (`00_PROJECT_INVARIANTS.md §5`) & Lộ trình xanh theo từng batch (`K3 + v1.2`):**
> - `I1` (docs-only, `00_PROJECT_INVARIANTS.md v1.6`): **baseline giữ nguyên `151/151`** *(đã hoàn tất `21c3820`)*.
> - `I2`: tạo `WiringSim.Tests/LocalizationTests.cs` với **`+S61, S62, S65`** → mốc trung gian **`154/154` Passed** *(đã hoàn tất `cb4b69f`)*.
> - `I2b` *(v1.2 — `[VERIFY-29] = (A)`)*: bổ sung **`+S66`** → mốc trung gian **`155/155` Passed**.
> - `I3`: bổ sung **`+S60, S64`** → mốc trung gian **`157/157` Passed**.
> - `I4`: bổ sung **`+S63`** → mốc đạt **`158/158` Passed**.
> - Đóng `FEAT-005`: nâng `00_PROJECT_INVARIANTS.md` lên **`v1.7`** (ratchet **`151 → 158/158`**).
> - Biên dịch toàn Solution **`0 Error / 0 C# Warning`** (giữ `2` cảnh báo đóng gói Android `XA0141` đã biết). Không sửa/xóa/skip bất kỳ test nào trong `151` test nền.

| Mã | Batch (`K3 + v1.2`) | Tên `[Fact]` chính xác trong `WiringSim.Tests/LocalizationTests.cs` | Nhóm | Kịch bản đầu vào (Given / When) | Kết quả kỳ vọng (Then) |
|---|---|---|---|---|---|
| **`S60`** | **`I3`** (`157/157`) | `S60_I18n_KeyParity_EnVi_Placeholders_AndUtf8NoBom` | Tài nguyên JSON | Đọc raw bytes & parse bằng `Utf8JsonReader` hai tệp `Strings.en.json` và `Strings.vi.json`. | Cả 2 tệp là UTF-8 **không BOM**; **`0` khóa trùng**; tập khóa khớp **1:1** (`en \ vi = 0`, `vi \ en = 0`); không có giá trị rỗng; mọi placeholder `{0}`, `{1}`, `{0:0.0}` khớp 100% giữa `en` và `vi`; vẫn bảo toàn đủ `44` khóa mồ côi (`[VERIFY-27]`). |
| **`S61`** | **`I2`** (`154/154`) | `S61_I18n_OneTimeMigration_DefaultEn_ThenRespectsUserChoice` | Persistence & Migration (`DEV-15`) | Dùng tệp JSON tạm cô lập (không chạm `%LocalAppData%` thật) chạy 4 tình huống: (1) cài mới chưa có tệp; (2) tệp cũ `{"Language":"vi","Theme":1,"UpdateFeedUrl":"https://x"}` không có `LanguageSchemaVersion`; (3) mở lại lần 2 sau khi đã di trú; (4) người dùng chọn lại `"vi"` lưu bằng `SaveLanguagePreference("vi")` rồi mở lại lần 3. | (1) `Language == "en"`, `Version == 2`, `MigratedToEnglishDefault == false`; (2) di trú sang `"en"`, `Version == 2`, `MigratedToEnglishDefault == true`, bảo toàn nguyên vẹn `Theme` & `UpdateFeedUrl` qua `[JsonExtensionData]`; (3) giữ `"en"`, `MigratedToEnglishDefault == false`; (4) giữ `"vi"`, `Version == 2`, `MigratedToEnglishDefault == false`, vẫn bảo toàn `Theme` & `UpdateFeedUrl`. |
| **`S62`** | **`I2`** (`154/154`) | `S62_I18n_NumericCultureInvariant_UnderLanguageSwitch` | Culture số (`C3`) | Đặt `Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("vi-VN")` (hoặc `"de-DE"` dùng dấu phẩy `,`), gọi `SetLanguage("vi")` rồi `SetLanguage("en")`, gọi `LocalizationManager.Format(...)` với số thực (vd. `0.25`, `12.5`), và quét tĩnh mã nguồn `*.cs`. | Chuỗi định dạng luôn chứa dấu chấm `.` (`0.25`, `12.5`) nhờ `CultureInfo.InvariantCulture`; `Thread.CurrentThread.CurrentCulture` không bị thay đổi sau `SetLanguage`; quét tĩnh xác nhận **`0`** lệnh gán `CurrentCulture`, `DefaultThreadCurrentCulture`, `DefaultThreadCurrentUICulture` trên toàn repo. *(Kiểm tĩnh 5 điểm parse UI `Tables.cs` do `S66` đảm nhiệm tại `I2b`.)* |
| **`S63`** | **`I4`** (`158/158`) | `S63_I18n_InvariantKeysLocked_ByKeyValue_NotLineNumbers` | Khóa bất biến (`I1`) | Parse `Strings.en.json` & `Strings.vi.json` bằng `JsonDocument` và đọc `specs/00_PROJECT_INVARIANTS.md`. | 4 khóa `Str.Plc.OpenBranch`, `Str.Plc.CloseBranch`, `Str.Plc.ErrOpenBranchNoOutput`, `Str.Plc.ErrEmptyParallel` khớp nguyên văn cả `vi` và `en` theo **key/value** (độc lập với số dòng và cho phép tổng số dòng `> 1007`); `00_PROJECT_INVARIANTS.md` ở phiên bản `>= v1.6` và đã bỏ khóa cứng theo số dòng. |
| **`S64`** | **`I3`** (`157/157`) | `S64_I18n_Dev09Closure_ZeroInlineIsViStrings_Remain` | Đóng `DEV-09` + `INFO-B2-2` | Quét tĩnh 4 tệp Avalonia (`MainView.axaml.cs`, `PlcLadderView.axaml.cs`, `SchematicView.axaml.cs`, `AvaloniaWiringCanvas.cs`), `PlcLadderView.axaml` và `SchematicView.axaml.cs`. | **`0`** biểu thức inline `isVi ?` / `CurrentLanguage == "vi" ?` (trừ dòng toggle `"en" : "vi"`); `PlcLadderView.RefreshLocalizedTexts` có đánh dấu `_tagsTabDirty` & cập nhật 2 `Watermark` (`TxtNewTagName`, `TxtNewTagComment`); `SchematicView.axaml.cs` có `LocalizationManager.LanguageChanged -= RefreshLocalizedTexts` trong `OnDetachedFromVisualTree`. |
| **`S65`** | **`I2`** (`154/154`) | `S65_I18n_DefaultEnglish_Fallback_MissingKey_En_Then_KeyId` | Mặc định & Fallback (`F3`) | Kiểm tra mã nguồn khởi tạo mặc định `"en"` của `LocalizationManager`, gọi `SetLanguage("unknown")` / `SetLanguage("")` / `SetLanguage(null!)`, gọi `GetDictionary("unknown")`, kiểm tra `Get("Str.NonExistent.Key.S65")` và xác minh luồng fallback cấp 2 sang `_dictionaries["en"]`. | Mọi mã lạ/null đều chuẩn hóa về `"en"`; `GetDictionary("unknown")` trả từ điển `"en"`; khóa không tồn tại trả `"[Str.NonExistent.Key.S65]"`; luồng fallback cấp 2 trong `LocalizationManager.cs` tham chiếu `_dictionaries["en"]` (không còn `_dictionaries["vi"]`). *(Khôi phục `SetLanguage("en")` trong `finally` để không rò trạng thái sang test khác.)* |
| **`S66`** | **`I2b`** (`155/155`) | `S66_I18n_NumericParse_DualAccept_DotComma_OnUiInputs` | Đối xứng parse UI (`K1/C8a`, `v1.2`) | (1) Kiểm tĩnh tệp `WiringSim/UI/Controls/PlcLadderEditorControl.Tables.cs` tại 5 điểm nhập liệu UI (`MemConfig` byte/watchdog & `Zoom %`); (2) kiểm chức năng `NumericParse.TryParseDouble` & `NumericParse.TryParseInt` dưới nhiều `CurrentCulture` (`vi-VN`, `en-US`). | (1) Cả 5 điểm UI trong `Tables.cs` đều gọi `NumericParse.TryParse*`, **không còn `int.TryParse(...)` / `double.TryParse(...)` trần**; (2) parse đúng `"12.5"`, `"12,5"`, `"0.5"`, `"0,5"` (ra `12.5` / `0.5`); từ chối `"12.5,6"` (`false`); trả `false` cho chuỗi rỗng, khoảng trắng hoặc không phải số. |

---

## 6. Danh sách điểm cần xác nhận trước khi code (`[VERIFY-22..29]`)

> Toàn bộ `[VERIFY-22..28]` đã được chốt phương án bởi Lớp 1 (Qwen Web) và Chủ dự án; **`[VERIFY-29]`** (`K2 — C8b`) bổ sung nhánh quyết định có điều kiện sẽ chốt ngay sau bước kiểm kê read-only ở đầu Batch `I2`.

- **`[VERIFY-22]` Chính sách di trú một lần `vi → en` & thông báo người dùng cũ:**
  - *Bối cảnh:* Tệp `wiringsim.settings.json` cũ của WPF vốn mặc định ghi `"Language": "vi"` ngay cả khi người dùng chỉ đổi Theme/URL; Avalonia chưa có persistence.
  - *Phương án đã chốt:* **`(A)` + ghi nhận `DEV-15`** — Cài mới mặc định `"en"` (`LanguageSchemaVersion = 2`, **không** hiện banner). Nâng cấp từ settings `< 2` tự di trú **1 lần** sang `"en"`, nâng `LanguageSchemaVersion = 2`, hiện banner không chặn có nút `"Tiếng Việt"`. Các lần sau tôn trọng tuyệt đối lựa chọn người dùng. Không ghi `DEV-16`.
- **`[VERIFY-23]` Kiến trúc persistence hợp nhất (`F2 / C2`) với `0` tệp Android:**
  - *Bối cảnh:* WPF có `AppSettingsStore` nhưng Avalonia chưa có; Android bị ràng buộc tiền lệ `0` tệp `WiringSim.Android/`.
  - *Phương án đã chốt:* **`(A)`** — 1 writer/reader duy nhất trong Core (`WiringSim.Core/Services/AppSettingsService.cs`) đọc/ghi `LocalApplicationData/WiringSim/wiringsim.settings.json` dùng `[JsonExtensionData]` hai chiều; WPF `AppSettingsStore` làm wrapper mỏng (`0` tệp `WiringSim.Android/`).
- **`[VERIFY-24]` Xử lý `CultureInfo` trong `LocalizationManager.Format` (`L55`) & tách văn hóa số (`C3`):**
  - *Bối cảnh:* `LocalizationManager.cs:55` dùng `CultureInfo.CurrentCulture`; 6 điểm đọc `CurrentUICulture` còn lại chỉ phục vụ text shaping.
  - *Phương án đã chốt:* **`(B)` (`InvariantCulture`)** — Đổi `LocalizationManager.Format` (`L55`) sang **`CultureInfo.InvariantCulture`** để hiển thị dấu `.` thống nhất (`0.25 A`, `12.5 MB`, `50.0 Hz`) trên mọi vùng OS; **cấm tuyệt đối** gán `CurrentCulture`, `DefaultThreadCurrentCulture`, `DefaultThreadCurrentUICulture` khi đổi ngôn ngữ.
- **`[VERIFY-25]` Phạm vi chuẩn hóa thuật ngữ bản `vi` theo Glossary Annex:**
  - *Bối cảnh:* `Strings.vi.json` (`1005` khóa) đang trộn lẫn thuật ngữ Việt/Anh không thống nhất.
  - *Phương án đã chốt:* **`(A)`** — Chuẩn hóa bản `vi` theo Phụ lục A (PLC IEC 61131-3/TIA, Điện–VFD, hạt giống Khí nén) trong `I3` (`I3a`), giữ nguyên tên khóa, 1 dòng/key, bảo toàn nguyên văn 4 khóa bất biến `Str.Plc.*`.
- **`[VERIFY-26]` Bề mặt hiển thị banner migration trên 2 nền (đặc biệt Phone `<800dp`):**
  - *Bối cảnh:* Avalonia ẩn `TxtStatusMessage` khi `width < 800dp` (`MainView.axaml.cs:149`); WPF đã có `GuideBanner`.
  - *Phương án đã chốt:* **`(A)`** — Parity 2 nền trong `I2`: WPF dùng `GuideBanner` (thêm nút `"Tiếng Việt"`) + Avalonia bổ sung Info Banner riêng đặt trên `HudLayerGrid` hiển thị mọi kích thước kể cả `<800dp`, tôn trọng `SafeAreaService.Insets`; khóa banner mới append cuối `Strings.*.json`.
- **`[VERIFY-27]` Xử lý `44` khóa mồ côi trong `Strings.en.json` & `Strings.vi.json`:**
  - *Bối cảnh:* Có `44` khóa không xuất hiện literal trong mã nguồn (không bị 2 điểm ghép khóa động chạm tới).
  - *Phương án đã chốt:* **`(A)`** — Giữ nguyên đủ `44` khóa mồ côi trong `FEAT-005` (liệt kê đầy đủ tại Phụ lục B), không xóa hàng loạt.
- **`[VERIFY-28]` Đóng `DEV-09` & phạm vi ngoài Allowlist (`F4`):**
  - *Bối cảnh:* Có `97` điểm ternary inline trên 4 tệp Avalonia + 2 `Watermark` `.axaml` + `INFO-B2-2` + `SchematicView` detach; ngoài ra có `SetLanguage("vi")` trong `SnapshotRunner` và `App.xaml.cs` (`--verify`).
  - *Phương án đã chốt:* **`(A)` + `F4`** — Đóng 100% `97` điểm `DEV-09`, 2 `Watermark` `.axaml:302,313`, `INFO-B2-2` (`_tagsTabDirty`), và unsubscribe `SchematicView` trong `I3`. Giữ `WiringSim.SnapshotRunner/Program.cs:83,190` (`INFO-F5-1`) và `WiringSim/App.xaml.cs:115,516,664,827` (`INFO-F5-2`) **ngoài Allowlist**.
- **`[VERIFY-29]` Phạm vi chuẩn hóa parse số liệu đầu vào UI (`K2 — C8b`):**
  - *Bối cảnh:* Khi `LocalizationManager.Format` dùng `CultureInfo.InvariantCulture` (`C3`) hiển thị dấu `.` thống nhất, cần kiểm kê các điểm parse số đầu vào UI (`TryParse(` trần thiếu provider trên MemConfig, VFD keypad, bảng thông số...) để bảo đảm đối xứng `C8a`.
  - *Phương án `(A)` (khuyến nghị nếu kiểm kê read-only đầu `I2` ≤ `3` tệp ngoài Allowlist):* Bổ sung helper Core `NumericParse` (dual-accept: chấp nhận cả `.` và `,`) + route các điểm parse từ kiểm kê read-only của `I2`; lập amendment `v1.2` mở tối đa **`+3` tệp** Allowlist và thêm test **`S66`** → mốc đạt **`158/158`**.
  - *Phương án `(B)` (nếu kiểm kê > `3` tệp ngoài Allowlist):* Hoãn chuẩn hóa các điểm parse ngoài Allowlist sang `FEAT-006` kèm ghi nhận **`WARN-PARSE-1`**.
  - *Trạng thái chốt:* **ĐÃ CHỐT NHÁNH `(A)`** (`2026-12-22`, sau kiểm kê `C-I2-1` trong `D:\APPS\FEAT005_I2_Report.md`: chỉ `1` tệp đường nhập liệu UI `PlcLadderEditorControl.Tables.cs` có 5 điểm `L1051/1054/1057` + `L1648/1667`; mở vi mạch **`I2b`** trong amendment `v1.2`: `NumericParse.cs`, `Tables.cs`, `LocalizationTests.cs` + `S66` → **`158/158`**; các điểm `GraphCanvas.cs:3264`, `xaml.cs:1407,1415,1907,1908`, `UpdateService.cs:141-143` được ghi nhận `culture-immune` ngoài Allowlist).

---

## 7. Ma trận truy vết (`REQ → BH → S`)

| Mã Yêu cầu (`REQ`) | Mô tả tóm tắt | Hành vi (`BH`) | Kiểm thử (`S`) | Batch |
|---|---|---|---|---|
| **`REQ-01`** | Mặc định & fallback English-First tường minh (`F3`) | `BH-01`, `BH-02` | `S65` | `I2` |
| **`REQ-02`** | Persistence hợp nhất `AppSettingsService` + `[JsonExtensionData]` + WPF wrapper (`F2 / C2`) | `BH-04`, `BH-07` | `S61` | `I2` |
| **`REQ-03`** | Di trú 1 lần `vi → en` (`DEV-15`, `LanguageSchemaVersion = 2`) & Banner parity 2 nền (`<800dp` + `SafeArea`) | `BH-05`, `BH-06`, `BH-07` | `S61`, `S60` | `I2` |
| **`REQ-04`** | Tách biệt Culture số (`InvariantCulture` ở `L55`, cấm gán `CurrentCulture*` — `C3`) & đối xứng parse số (`K1/C8a`, `[VERIFY-29]=(A)`) | `BH-03`, `BH-11` | `S62`, `S66` | `I2`, `I2b` |
| **`REQ-05`** | Chuẩn hóa bản `vi` theo Glossary Annex, giữ 4 khóa `Str.Plc.*` & `44` khóa mồ côi | `BH-08` | `S60`, `S63` | `I3` (`I3a`), `I4` |
| **`REQ-06`** | Đóng 100% `97` điểm `DEV-09` + 2 `Watermark` + `INFO-B2-2` + `SchematicView` unsubscribe | `BH-09` | `S64` | `I3` (`I3b`) |
| **`REQ-07`** | `00_PROJECT_INVARIANTS.md` (`I1 = v1.6` giữ `151/151`; đóng `= v1.7` ratchet `158/158`) & test rải batch `S60..S66` (`K3 + v1.2`) | `BH-10` | `S60..S66` | `I1` (`v1.6`), `I2` (`+S61,S62,S65`), `I2b` (`+S66`), `I3` (`+S60,S64`), `I4` (`+S63`, `v1.7`) |

---

## 8. Ngân sách hiệu năng & Cấp phát bộ nhớ (Performance & Allocation Budget)

| Đường nóng (Hot Path) | Ngân sách cấp phát (Allocation Budget) | Ngân sách thời gian / FPS | Cách đo kiểm chứng |
|---|---|---|---|
| Vòng quét PLC (`S30`) & Drag-Close (`S49`) | **`0 B`** *(bất biến tuyệt đối)* | `< 1 ms / scan` | xUnit hồi quy nền (`151/151`, không chạm mã PLC) |
| `TextSanitizer.Clean` (Avalonia renderer) | **`0 B`** trên fast-path ASCII / English / Tiếng Việt chuẩn (`<= 0x22FF`) | `60–120 FPS` | Giữ nguyên fast-path hiện có; không thay đổi `TextSanitizer.cs` |
| `AppSettingsService` (File I/O JSON) | **`0` I/O** trong vòng mô phỏng / `OnRender` / `PointerMoved` | Chỉ chạy 1 lần lúc khởi động và khi người dùng chủ động bấm đổi ngôn ngữ/cài đặt | Kiểm chứng mã nguồn + `S61` |
| `NumericParse` (`TryParseDouble` / `TryParseInt`, `I2b`) | Nằm trên đường nhập liệu UI (không nằm trong hot-path render/scan) ⇒ **không ảnh hưởng `S30 = 0 B`** | Chỉ gọi khi người dùng commit giá trị `MemConfig` / chọn `Zoom %` | `S66` + `S30 = 0 B` |
| Đổi ngôn ngữ runtime (`SetLanguage`) | Cập nhật từ điển tại chỗ, xóa `FormattedTextCache` 1 lần, đánh dấu `_tagsTabDirty`/`_dataBlocksTabDirty` lazy | `< 50 ms` phản hồi UI, `0` crash `.cctor()`/runtime | `S64`, `S65` + **`G5-smoke-lite`** bắt buộc sau mỗi batch UI (`I2`, `I2b`, `I3`) |

---

## 9. Sổ lệch chuẩn có kiểm soát (`DEV-xx` — Deviations Register)

> Kế thừa nguyên vẹn **`DEV-01..DEV-14`** từ `FEAT-001` (`DEV-01..08`), `FEAT-002` (`DEV-09`), `FEAT-003` (`DEV-10..11`), `FEAT-004` (`DEV-12..14`).
> - **`DEV-09` (từ `FEAT-002`):** Sẽ được **ĐÓNG HOÀN TOÀN (`97 → 0`)** khi hoàn tất Batch `I3` và khóa hồi quy bởi `S64`.
> - **`FEAT-005` bổ sung duy nhất `DEV-15`** *(không ghi `DEV-16`)*:

| Mã | Nội dung lệch chuẩn | Lý do kỹ thuật / Tương thích ngược | Phạm vi & Kế hoạch về sau |
|---|---|---|---|
| **`DEV-15`** | **Di trú một lần `vi → en` cho người dùng cũ (`LanguageSchemaVersion = 2`):** Khi nâng cấp từ tệp `wiringsim.settings.json` có `LanguageSchemaVersion < 2` (hoặc thiếu trường này), ứng dụng tự động chuyển ngôn ngữ về `"en"` đúng **1 lần**, ghi `LanguageSchemaVersion = 2`, và hiển thị banner không chặn kèm nút `"Tiếng Việt"`. Cài mới không hiện banner; các lần khởi động tiếp theo (`>= 2`) tôn trọng tuyệt đối lựa chọn người dùng. | Tệp cài đặt WPF trước `FEAT-005` ghi mặc định `"Language": "vi"` bất kể người dùng có chủ động chọn tiếng Việt hay chỉ đổi Theme/URL; vì vậy không thể phân biệt ý định người dùng nếu giữ nguyên `"vi"`. Di trú 1 lần kết hợp banner 1 chạm quay lại `"Tiếng Việt"` bảo đảm chiến lược English-First đồng thời giảm thiểu bất ngờ cho người dùng cũ. | Áp dụng đồng nhất WPF (`GuideBanner`) & Avalonia (`HudLayerGrid` Info Banner, kể cả `<800dp`) qua `AppSettingsService` (`I2`); khóa hồi quy bằng `S61`. |

---

## 10. Khối ký chốt chủ dự án, Cổng kiểm duyệt, Bàn giao lộ trình (`C6`) & Changelog

### 10.1. Bảng ký chốt `[VERIFY-22..29]`

| Mã | Phương án chốt (G1 / G4) | Nguồn chốt | Ngày chốt | Ghi chú |
|---|---|---|---|---|
| **`[VERIFY-22]`** | **`(A)`** — Di trú 1 lần `vi → en`, `LanguageSchemaVersion = 2`, banner chỉ hiện khi nâng cấp `< 2` (`DEV-15`) | Lớp 1 (Qwen Web) / Đặng Đình Nam | `2026-12-22` | Không ghi `DEV-16` |
| **`[VERIFY-23]`** | **`(A)`** — 1 writer Core `AppSettingsService` + `[JsonExtensionData]` + WPF wrapper (`0` tệp Android) | Lớp 1 (Qwen Web) / Đặng Đình Nam | `2026-12-22` | `F2 / C2` |
| **`[VERIFY-24]`** | **`(B)`** — `CultureInfo.InvariantCulture` tại `LocalizationManager.Format` (`L55`); cấm gán `CurrentCulture*` | Lớp 1 (Qwen Web) / Đặng Đình Nam | `2026-12-22` | `C3` + `K1/C8a` (dấu `.` thống nhất) |
| **`[VERIFY-25]`** | **`(A)`** — Chuẩn hóa bản `vi` theo Phụ lục A Glossary (giữ key, 1 dòng/key, bảo toàn 4 `Str.Plc.*`) | Lớp 1 (Qwen Web) / Đặng Đình Nam | `2026-12-22` | `I3` (`I3a`) |
| **`[VERIFY-26]`** | **`(A)`** — Banner parity 2 nền (`GuideBanner` WPF + Info Banner Avalonia `HudLayerGrid` mọi kích thước `<800dp` + `SafeArea`) | Lớp 1 (Qwen Web) / Đặng Đình Nam | `2026-12-22` | Khóa mới append cuối `Strings.*.json` |
| **`[VERIFY-27]`** | **`(A)`** — Giữ nguyên đủ `44` khóa mồ côi (Phụ lục B) | Lớp 1 (Qwen Web) / Đặng Đình Nam | `2026-12-22` | Không xóa hàng loạt |
| **`[VERIFY-28]`** | **`(A)`** — Đóng 100% `97` điểm `DEV-09` + 2 `Watermark` + `INFO-B2-2` + `SchematicView` unsubscribe; giữ `INFO-F5-1/2` ngoài Allowlist | Lớp 1 (Qwen Web) / Đặng Đình Nam | `2026-12-22` | `F4` |
| **`[VERIFY-29]`** | **`(A)` ĐÃ CHỐT (`v1.2`, vi mạch `I2b`):** Core `NumericParse.cs` + route 5 điểm UI `Tables.cs` (`L1051/1054/1057`, `L1648/1667`) + `S66` → **`158/158`** | Lớp 1 (Qwen Web) / Đặng Đình Nam | `2026-12-22` | `GraphCanvas.cs:3264`, `xaml.cs:1407,1415,1907,1908`, `UpdateService.cs:141-143` là `culture-immune` ngoài Allowlist |

### 10.2. Khóa bất biến bắt buộc bảo toàn

- **Bộ kiểm thử nền & lộ trình ratchet (`K3 + v1.2`):** **`151/151` Unit Tests Passed** (`0 Failed`, `0 Skipped`) — không sửa/xóa/skip test cũ; `I1` (`00_PROJECT_INVARIANTS.md v1.6`) **giữ nguyên baseline `151/151`**; `I2` = **`154/154`** (`+S61, S62, S65`); **`I2b` = `155/155`** (`+S66`); **`I3` = `157/157`** (`+S60, S64`); **`I4` = `158/158`** (`+S63`); đóng `FEAT-005` nâng `00_PROJECT_INVARIANTS.md` lên **`v1.7`** (ratchet **`151 → 158/158`**).
- **Hiệu năng lõi:** **`S30 = S49 TotalAlloc = 0 B`**.
- **`AdvanceForScan`:** giữ nguyên **`1` định nghĩa** (`WiringSim.Core/Models/Plc/PlcScanScheduler.cs:41`) + **`1` điểm gọi** (`WiringSim.Core/Models/Plc/PlcCompilerAndRuntime.cs:1400`).
- **`PlcBranchAndLayoutTests.cs`:** bảo toàn nguyên vẹn **`12 [Fact]`** (`S47..S49` tại `:480, :531, :618`).
- **4 khóa bất biến `Str.Plc.*` (khóa theo key/value từ `I1` trở đi, bảo toàn nguyên văn cả `vi` và `en`):**
  - `"Str.Plc.OpenBranch"` = `"Mở nhánh »"` (`vi`) / `"Open Branch »"` (`en`)
  - `"Str.Plc.CloseBranch"` = `"Đóng nhánh"` (`vi`) / `"Close Branch"` (`en`)
  - `"Str.Plc.ErrOpenBranchNoOutput"` = `"Network {0}: Nhánh hở — thiếu cuộn hút đầu ra hoặc khối hàm thực thi ở cuối nhánh!"` (`vi`) / `"Network {0}: Open branch — missing output coil or execution block at branch end!"` (`en`)
  - `"Str.Plc.ErrEmptyParallel"` = `"Network {0}: Nhánh rẽ song song đang bị để trống!"` (`vi`) / `"Network {0}: Parallel branch contains an empty rung!"` (`en`)
- **`WiringSim.Android/`:** **`0` tệp** bị sửa/thêm/xóa.
- **Biên dịch toàn Solution:** **`0 Error / 0 C# Warning`** (giữ `2` cảnh báo đóng gói Android `XA0141` đã biết).
- **Kiểm tra khói UI (`G5-smoke-lite`):** Bắt buộc chạy sau mỗi batch UI (**`I2`**, **`I3` / `I3b`**).

### 10.3. Cổng kiểm duyệt bắt buộc (`G1..G5` & `INFO-RATCHET-1`)

- [x] **`G1`** — Đã chốt đủ `[VERIFY-22..28]` + `[VERIFY-29]` (`K2`), `C1–C6`, `F1–F8`, `DEV-15`, thứ tự `I1 → I2 → I3 → I4` và ma trận `S60..S65` (`2026-12-22`).
- [x] **`G2`** — Kiểm chứng mã nguồn thật & Allowlist (`2026-12-22`, Phụ lục K4 `D:\APPS\FEAT005_Spec_Report.md`: `Test-Path` đủ `19` đường dẫn duy nhất — `17` tệp tồn tại + `2` tệp mới `AppSettingsService.cs`, `LocalizationTests.cs` chưa tồn tại; `0` tệp Android; `INFO-F5-1/2` ngoài Allowlist).
- [x] **`G3`** — Kiểm chứng hồi quy nền & va chạm tên (`2026-12-22`, Phụ lục K4 `D:\APPS\FEAT005_Spec_Report.md`: `0` va chạm tên `S60..S65` & `LocalizationTests`; `dotnet build WiringSim.sln -m:1` đạt `0 Error / 0 C# Warning`, giữ `2` cảnh báo Android `XA0141`; `dotnet test WiringSim.sln --no-build -m:1` đạt **`151/151` Passed**; đối soát `D:\APPS\FEAT005_Evidence_v5.ps1` `SHA256: 55FBEA4DF0505211A59CEEEF39D85A18E9465C2EF948B14B03CC760FB3289AD1`).
- [x] **`G4`** — Chủ dự án Đặng Đình Nam ký chốt **`APPROVED`** ngày `2026-12-22` (`v1.1`), và **ký lại Cổng G4 ngày `2026-12-22` cho amendment `v1.2`** (mở vi mạch `I2b`: `NumericParse.cs`, `PlcLadderEditorControl.Tables.cs`, `LocalizationTests.cs` + `S66`; khóa cứng Allowlist §4.3 `21` đường dẫn duy nhất / `0` tệp Android) → **sẵn sàng commit docs `v1.2` và mở vi mạch `I2b`**.
- [x] **`G5`** — **PASS `8/8` mục** (`2026-12-22`, xác nhận & ký duyệt bởi Chủ dự án **Đặng Đình Nam**, biên bản chi tiết tại `D:\APPS\FEAT005_G5_Full_Report.md` trên PC WPF + Android `25113PN0EG` Debug + Release):
  1. Hoàn tất kiểm tra cơ học `Evidence v5.1..v5.4` khóa `SHA256` (`git diff`, Allowlist, JSON parity/UTF-8 no BOM, `DEV-09 = 0`, `CultureInfo` write `= 0`, `4/4 Str.Plc.*` key/value, `0` tệp Android).
  2. Build toàn Solution (`SDK 10.0.405`) `0 Error / 0 C# Warning` (giữ `2 XA0141`) + `dotnet test` **`158/158 Passed`** (`0 Failed`, `0 Skipped`), bảo toàn **`S30 = S49 = 0 B`**.
  3. Hoàn tất `G5-smoke-lite` sau mỗi batch UI (`I2`, `I2b`, `I3`).
  4. PASS trọn bộ kiểm thử tương tác thực tế PC (WPF) & Android `25113PN0EG` (Debug + Release): cài mới không banner, nâng cấp `< 2` hiện banner 1 lần + bấm `"Tiếng Việt"` + mở lại giữ `"vi"`, Phone `<800dp` thấy banner tôn trọng `SafeArea`, đổi ngôn ngữ tab Tags/DB/Schematic không sót nhãn/watermark, và đối xứng số `K1/C8a` (hiển thị dấu `.` thống nhất trên máy `vi-VN` cả WPF lẫn Android; nhập `0.5`/`12.5` vào MemConfig & VFD keypad nhận đúng).
  5. Ký đóng `FEAT-005` (`v1.2 APPROVED → v1.3 IMPLEMENTED`) và nâng `00_PROJECT_INVARIANTS.md` từ `v1.6 → v1.7` (ratchet **`151 → 158/158`**).

### 10.4. Ghi nhận ngoài Allowlist (`F4`) & Lộ trình bàn giao (`C6`)

**Ghi nhận ngoài Allowlist `FEAT-005` (`F4`):**
- **`INFO-F5-1`:** `WiringSim.SnapshotRunner/Program.cs:83,190` (untracked) gọi `SetLanguage("vi")` — giữ nguyên ngoài Allowlist.
- **`INFO-F5-2`:** `WiringSim/App.xaml.cs:115,516,664,827` (`--verify` self-test runner) gọi `SetLanguage("vi")` — giữ nguyên ngoài Allowlist.

**Lộ trình bàn giao chính thức (`C6`):**
- **`FEAT-006` — UI Restyle & Renderer 2D Hardening:** Thiết kế lại giao diện với chủ đề **`Warm Drafting Light` mặc định** + **`Dark Mode` trầm tùy chọn**, **tự dựng asset** (icon/minh họa không phụ thuộc bản quyền ngoài), và **tiếp nhận 7 mục nợ renderer 2D** bàn giao từ `FEAT-004 §10.4`:
  1. `WARN-DashedPen` (`ComponentRenderer.Contactor.cs:127`, `ComponentRenderer.Sources.cs:256` → `CreateDashedPen`)
  2. `WARN-AvaloniaCacheableFalse` (bổ sung điểm gọi `cacheable: false` đối xứng trên Avalonia)
  3. `INFO-1` (`PartRotationCache` 2048 ô khi ≥3 động cơ quay đồng thời)
  4. `INFO-B2c-2` (`StartInlineEdit` / `CancelInlineEdit` / `_inlineEditNode` còn sót sau `B2-cleanup`)
  5. `INFO-B2c-5` (đồng bộ counts 5 tệp partial `PlcLadderEditorControl*.cs` trong `S51`/`S59` nếu thêm partial mới)
  6. `INFO-STATIC-1` (kiểm tra tĩnh thứ tự khởi tạo `static` trên `partial class`)
  7. `INFO-G5fix-2` (giả định UI thread STA của `EditorBrushCache`)
  8. `INFO-I4-1` (ghi nhận kiểm toán `I4` bàn giao cùng sổ theo dõi sang `FEAT-006`)
- **`FEAT-007` — `3D Lab PoC` (PC-only WPF):** Nguyên mẫu phòng thí nghiệm đi dây/tủ điện 3D trên nền WPF PC.
- **`FEAT-008` — Điện–Khí nén 2D:** Mở rộng linh kiện & mô phỏng Điện–Khí nén 2D (tái sử dụng hạt giống thuật ngữ Khí nén đã chuẩn bị ở Phụ lục A.3).
- **`FEAT-009` — `LessonEngine` & `v2.0`:** Hệ thống bài học tương tác, chấm điểm tự động và phát hành mốc `v2.0`.

### 10.5. Changelog

- **`v1.3` (`2026-12-22`):** Đóng **`FEAT-005`** (`v1.2 APPROVED → v1.3 IMPLEMENTED`), tích `[x] G5` (`8/8 PASS` trên PC WPF + Android `25113PN0EG` Debug + Release, dẫn chiếu `D:\APPS\FEAT005_G5_Full_Report.md`, xác nhận bởi Đặng Đình Nam), và nâng `specs/00_PROJECT_INVARIANTS.md` từ `v1.6 → v1.7` (ratchet **`151 → 158/158`**):
  - **Chuỗi đặt test thực dụng đã duyệt** *(thay thế câu chữ cũ hàng 19 §4.3)*: **`I2 (+S61, S62, S65 → 154/154) → I2b (+S66 → 155/155) → I3 (+S60, S64 → 157/157) → I4 (+S63 → 158/158)`** (tổng `7 [Fact]`, `0 [Theory]` trong `WiringSim.Tests/LocalizationTests.cs`).
  - **Chuỗi commit đầy đủ:** `9a0a780` (G4 `v1.1`) → `21c3820` (`I1`, `Invariants v1.6`) → `cb4b69f` (`I2`, `154/154`) → `bff851e` (`v1.2` amendment) → `7e985c6` (`I2b`, `155/155`) → `b13919a` (`I3`, `157/157`, đóng `DEV-09` `97 → 0` & `INFO-B2-2`) → `4ae0a16` (`I4`, `158/158`).
  - **Closing statement:** Đóng hoàn toàn `FEAT-005` (`0` tệp Android, giữ nguyên `DEV-15`, đóng `DEV-09` `97 → 0`, bảo toàn `S30 = S49 = 0 B`, `AdvanceForScan` `1+1`, `PlcBranchAndLayoutTests` `12 [Fact]`, `4/4 Str.Plc.*` key/value, `0 Error / 0 C# Warning` + `2 XA0141`); bàn giao sổ `WARN/INFO` (`WARN-DashedPen`, `WARN-AvaloniaCacheableFalse`, `INFO-1`, `INFO-B2c-2`, `INFO-B2c-5`, `INFO-STATIC-1`, `INFO-G5fix-2`, `INFO-I4-1`) sang **`FEAT-006`**.
- **`v1.2` (`2026-12-22`):** Amendment `v1.1 → v1.2` (ký lại Cổng G4 bởi Đặng Đình Nam sau khi commit `I2` `cb4b69f`, `154/154` Passed) để chốt **`[VERIFY-29] = (A)`** và mở vi mạch **`I2b`**:
  - Bổ sung **`BH-11`** (§3), hợp đồng **`WiringSim.Core/Services/NumericParse.cs`** (`TryParseDouble`, `TryParseInt` — §4.2.5), và hàng **`I2b`** trong Allowlist §4.3 (`21` đường dẫn duy nhất, `0` tệp Android): `NumericParse.cs` (Core, Mới), `PlcLadderEditorControl.Tables.cs` (WPF, Sửa — route đúng 5 điểm UI `L1051/1054/1057` MemConfig & `L1648/1667` Zoom `%`), `LocalizationTests.cs` (Tests, thêm `1 [Fact] S66`, giữ nguyên 3 test `I2`).
  - Ghi nhận `culture-immune` ngoài Allowlist: `GraphCanvas.cs:3264` (`%DBn`), `xaml.cs:1407,1415,1907,1908` (`ExtraInput:/ExtraOutput:`), `UpdateService.cs:141-143` (semver).
  - Bổ sung **`S66_I18n_NumericParse_DualAccept_DotComma_OnUiInputs`** (§5), cập nhật truy vết `REQ-04 ↔ BH-03, BH-11 ↔ S62, S66` (§7), ngân sách §8 (`NumericParse` nằm trên đường nhập liệu UI, không ảnh hưởng `S30 = 0 B`), giữ nguyên duy nhất `DEV-15` (không thêm `DEV-16`), và chốt lộ trình milestone **`I2 = 154/154 → I2b = 155/155 → I3 = 157/157 (+S60, S64) → I4 = 158/158 (+S63)`** (ratchet Hiến pháp `v1.7` khi đóng `FEAT-005`).
- **`v1.1` (`2026-12-22`):** Nâng trạng thái `IN_REVIEW → APPROVED` sau khi nhúng đủ **`K1–K5`** và hoàn tất kiểm chứng G2/G3 (Phụ lục K4 `D:\APPS\FEAT005_Spec_Report.md`):
  - **`K1 (C8a)`:** Bổ sung đối xứng parse số đầu vào UI (helper dual-accept `.` / `,` hoặc `InvariantCulture` theo `[VERIFY-29]`) vào `REQ-04`, `BH-03`, `S62` (kèm assert tĩnh `0` `TryParse(` trần không provider trên đường nhập liệu UI) và `§10.3 G5` (kiểm hiển thị dấu `.` trên `vi-VN` WPF & Android, nhập `0.5`/`12.5` vào MemConfig & VFD keypad).
  - **`K2`:** Thêm `[VERIFY-29]` (`§6`, `§10.1`) định nghĩa nhánh `(A)` (≤ 3 tệp ngoài Allowlist → Core `NumericParse` + amendment `v1.2` tối đa +3 tệp + `S66` → `158/158`) và `(B)` (> 3 tệp → hoãn `FEAT-006` + `WARN-PARSE-1`), chốt ngay sau kiểm kê read-only ở đầu `I2`.
  - **`K3`:** Rải test theo batch (`I2: +S61, S62, S65 → 154/154`; `I3: +S60, S64 → 156/156`; `I4: +S63 → 157/157`) và tách rõ phiên bản Hiến pháp (`I1 = v1.6` giữ nguyên baseline `151/151`; đóng `FEAT-005 = v1.7` ratchet `151 → 157/157`, hoặc `158/158` nếu `[VERIFY-29] = (A)`).
  - **`K4–K5`:** Tích `[x] G2`, `[x] G3`, `[x] G4` và ghi nhận biên bản ký chốt Cổng G4 của Chủ dự án Đặng Đình Nam.
- **`v1.0` (`2026-12-22`):** Soạn thảo đặc tả `IN_REVIEW` đầy đủ 10 mục theo `TEMPLATE_FEATURE_SPEC.md v1.1` từ `FEAT005_Survey_Step0.md` và bộ quyết định `C1–C6`, `F1–F8`, `[VERIFY-22..28]`, `DEV-15`, thứ tự 4 batch `I1 → I2 → I3 → I4`, ma trận `S60..S65` (`151 + 6 = 157/157`), kèm Phụ lục A (Glossary Annex) và Phụ lục B (`44` khóa mồ côi).

### Biên bản ký chốt Cổng `G4` (`v1.1 APPROVED`)

> **Tuyên bố ký chốt:** "Tôi ký chốt Cổng G4 ngày 2026-12-22: chuyển `specs/FEAT-005-I18N-English-First.md` từ `v1.0 IN_REVIEW` sang **`v1.1 APPROVED`** sau khi nhúng đủ `K1–K5` (đối xứng parse số `C8a`, `[VERIFY-29]` cho `C8b`, rải test `I2: 154/154 → I3: 156/156 → I4: 157/157`, tách rõ `00_PROJECT_INVARIANTS.md` `I1 = v1.6` giữ `151/151` và đóng `FEAT-005 = v1.7` ratchet `157/157` hoặc `158/158`) và hoàn tất kiểm chứng G2/G3 (`19` đường dẫn Allowlist, `0` tệp Android, `0` va chạm tên `S60..S65`, `0 Error / 0 C# Warning`, `151/151` Passed). Khóa cứng Allowlist §4.3 — sẵn sàng commit spec `v1.1` và mở Batch `I1`."
> — **Người ký:** Đặng Đình Nam · **Ngày:** `2026-12-22`

### Phụ lục ký chốt lại Cổng `G4` — Spec `v1.2 APPROVED` (Vi mạch `I2b`, `[VERIFY-29] = (A)`)

> **Tuyên bố ký chốt lại:** "Tôi ký lại Cổng G4 ngày 2026-12-22 cho amendment `specs/FEAT-005-I18N-English-First.md` **`v1.2 APPROVED`** (sau commit `I2` `cb4b69f`, `154/154` Passed): chốt **`[VERIFY-29] = (A)`**, mở vi mạch **`I2b`** gồm 3 tệp (`WiringSim.Core/Services/NumericParse.cs`, `WiringSim/UI/Controls/PlcLadderEditorControl.Tables.cs` đúng 5 điểm UI `L1051/1054/1057` & `L1648/1667`, `WiringSim.Tests/LocalizationTests.cs` thêm `S66`), ghi nhận `GraphCanvas.cs:3264`, `xaml.cs:1407,1415,1907,1908`, `UpdateService.cs:141-143` là `culture-immune` ngoài Allowlist; không thêm `DEV-16`; khóa mốc `I2 = 154/154 → I2b = 155/155 → I3 = 157/157 → I4 = 158/158` (`0` tệp Android, `S30 = S49 = 0 B`). Sẵn sàng commit docs `v1.2` và mở vi mạch `I2b`."
> — **Người ký:** Đặng Đình Nam · **Ngày:** `2026-12-22`

### Biên bản ký đóng `FEAT-005` — Spec `v1.3` (`IMPLEMENTED`, `2026-12-22`)

> **Tuyên bố ký đóng:** "Tôi xác nhận PASS trọn bộ `8/8` mục Cổng `G5` đầy đủ trên PC (WPF) & Android `25113PN0EG` (Debug + Release, biên bản `D:\APPS\FEAT005_G5_Full_Report.md`) sau chuỗi commit `9a0a780 → 21c3820 → cb4b69f → bff851e → 7e985c6 → b13919a → 4ae0a16`; chuyển `specs/FEAT-005-I18N-English-First.md` từ `v1.2 APPROVED` sang **`v1.3 IMPLEMENTED`**; nâng mốc nền `specs/00_PROJECT_INVARIANTS.md` từ `v1.6` (`151/151`) lên **`v1.7`** (**`158/158`** Passed, `0 Failed`, `0 Skipped`, `0 Error / 0 C# Warning`, `2 XA0141`, `S30 = S49 = 0 B`, `0` tệp Android, `DEV-15`, đóng `DEV-09` `97 → 0` & `INFO-B2-2`, `4/4 Str.Plc.*` key/value); và bàn giao sổ `WARN/INFO` (`WARN-DashedPen`, `WARN-AvaloniaCacheableFalse`, `INFO-1`, `INFO-B2c-2`, `INFO-B2c-5`, `INFO-STATIC-1`, `INFO-G5fix-2`, `INFO-I4-1`) sang **`FEAT-006`**."
> — **Người ký:** Đặng Đình Nam · **Ngày:** `2026-12-22`

---

## Phụ lục A — Glossary Annex (Chuẩn Hóa Thuật Ngữ Kỹ Thuật Bản `vi`)

> **Quy tắc áp dụng tại Batch `I3` (`I3a`):**
> 1. **Giữ nguyên tên khóa JSON**, giữ định dạng **1 dòng/key**, **UTF-8 không BOM**, **đối xứng 1:1** giữa `Strings.en.json` và `Strings.vi.json`.
> 2. **Bảo toàn nguyên văn 4 khóa bất biến `Str.Plc.*`** (`Str.Plc.OpenBranch`, `Str.Plc.CloseBranch`, `Str.Plc.ErrOpenBranchNoOutput`, `Str.Plc.ErrEmptyParallel`) ở cả hai tệp.
> 3. Trong bản `vi`, **giữ nguyên thuật ngữ tiếng Anh công nghiệp chuẩn** (cột *Thuật ngữ chuẩn giữ nguyên*) và giữ ngữ pháp Việt tự nhiên cho phần giải thích/hành động; không dịch máy cứng nhắc.

### A.1. Nhóm PLC — IEC 61131-3 / Siemens TIA Portal

| Thuật ngữ chuẩn giữ nguyên trong bản `vi` | Cách dịch cũ cần thay thế / thống nhất | Ghi chú áp dụng |
|---|---|---|
| `PLC`, `Ladder` / `LAD`, `Network` | `Mạng lệnh`, `Bậc thang` | Dùng `Network` cho từng nhánh ngang Ladder (`Network 1`, `Thêm Network`). |
| `OB1`, `OB100`, `FC`, `FB`, `DB`, `Data Block`, `%DB` | `Khối dữ liệu` đứng lẻ không có `DB` | Có thể ghi `Data Block (%DB)` hoặc `DB` ngắn gọn trên tab/nút. |
| `Tag`, `PLC Tags`, `Tag Table` | `Bảng ký hiệu biến`, `Thẻ biến` | Dùng `PLC Tags` / `Tag Table` / `Thêm Tag`. |
| `Watch Table`, `Force Table` | `Bảng theo dõi`, `Bảng ép giá trị` | Dùng `Watch Table`, `Force Table` (hoặc kèm chú thích ngắn trong tooltip). |
| `Compile`, `Download`, `Online` / `ONLINE`, `RUN` / `STOP` | `Biên dịch`, `Nạp PLC` (nhãn nút ngắn) | Trên nút/toolbar dùng `Compile`, `Download`, `Online`, `RUN`/`STOP`; trong thông báo lỗi dài có thể viết `Compile thành công`, `Không thể Download vào PLC...`. |
| `RLO`, `FirstScan`, `Clock Memory`, `System Memory` | Dịch rời từng chữ | Giữ nguyên định danh chuẩn S7-1200. |
| `Timer`, `TON`, `TOF`, `TP`, `TONR`, `Counter`, `CTU`, `CTD`, `CTUD` | `Bộ định thời`, `Bộ đếm` | Dùng `Timer (TON/TOF/TP/TONR)`, `Counter (CTU/CTD/CTUD)`. |
| `RS`, `SR`, `R_TRIG`, `F_TRIG`, `PT`, `ET`, `PV`, `CV`, `NORM_X`, `SCALE_X`, `Empty box` | Dịch nghĩa các chân/lệnh | Giữ nguyên ký hiệu IEC 61131-3 / TIA Portal. |
| `DI`, `DQ`, `AI`, `AQ`, `PNP`, `NPN` | `Đầu vào số`, `Đầu ra số` trên nhãn ngắn | Giữ `DI`/`DQ`/`AI`/`PNP`/`NPN` trên nhãn chân và thông số. |
| `Bool`, `Byte`, `Word`, `DWord`, `Int`, `DInt`, `Real`, `Time` | Không Việt hóa kiểu dữ liệu | Giữ nguyên chữ hoa/thường chuẩn TIA. |

### A.2. Nhóm Điện Công Nghiệp – VFD

| Thuật ngữ chuẩn giữ nguyên trong bản `vi` | Cách dịch cũ cần thay thế / thống nhất | Ghi chú áp dụng |
|---|---|---|
| `AC`, `DC`, `L1 / L2 / L3 / N / PE` | Không Việt hóa | Ký hiệu nguồn & dây pha chuẩn IEC. |
| `MCB`, `MCCB`, `RCBO`, `RCD` | `Át-tô-mát` (tránh pha tạp trên nhãn thiết bị) | Có thể ghi `MCB (Aptomat tép)` trong mô tả phụ nếu cần dễ hiểu cho học viên, nhãn chính dùng `MCB` / `MCCB` / `RCBO`. |
| `Contactor` | `Công tắc tơ` (đang trộn 2 cách gọi) | Thống nhất dùng **`Contactor`** toàn app. |
| `Relay` | `Rơ-le` (hoặc `Rơ le`) | Thống nhất dùng **`Relay`** (`Relay trung gian`, `Relay nhiệt`, `Relay thời gian`). |
| `NO`, `NC`, `COM`, `DPDT`, `4PDT` | Không dịch | Ký hiệu tiếp điểm chuẩn. |
| `E-Stop`, `Trip`, `Test Trip`, `Reset` | `Dừng khẩn` / `Nhảy bảo vệ` trên nhãn ngắn | Nhãn nút/badge giữ `E-Stop`, `Trip`, `Test Trip`, `Reset`. |
| `VFD` / `Inverter`, `Keypad`, `FWD`, `REV`, `STOP`, `RST` | `Biến tần` đứng một mình không kèm `VFD` | Dùng `VFD (Biến tần)` ở tiêu đề thiết bị, giữ `Keypad`, `FWD`, `REV`, `STOP`, `RST` trên mặt máy. |
| `Hz`, `V`, `A`, `kW`, `RPM`, `Netlist`, `IEC 60617` | Không Việt hóa đơn vị/chuẩn | Kèm định dạng dấu `.` thống nhất theo `InvariantCulture` (`C3`). |

### A.3. Nhóm Hạt Giống Khí Nén (Chuẩn Bị Cho `FEAT-008`)

| Thuật ngữ chuẩn giữ nguyên trong bản `vi` | Phạm vi hiện tại / Tương lai | Ghi chú áp dụng |
|---|---|---|
| `Reed Switch` (`SMC D-A93`) | Đã có `Str.Comp.ReedCyl.Title` (`L138`) | Chuẩn hóa tên thiết bị có `Reed Switch` (`Cảm biến từ xi-lanh / Reed Switch (SMC D-A93)`). |
| `Solenoid Valve` (`5/2`, `3/2`) | Hạt giống cho `FEAT-008` | Giữ nguyên cụm `Solenoid Valve 5/2`, `Solenoid Valve 3/2`. |
| `Double-Acting Cylinder`, `Single-Acting Cylinder` | Hạt giống cho `FEAT-008` | Dùng song hành thuật ngữ chuẩn (`Xi-lanh tác động kép (Double-Acting Cylinder)`). |
| `FRL`, `Bar`, `MPa`, `Flow Control`, `Exhaust` (`3/5`), `Port P/A/B/R/S` | Hạt giống cho `FEAT-008` | Khóa chuẩn ký hiệu cổng và đơn vị áp suất ngay từ `FEAT-005`. |

---

## Phụ lục B — Danh Mục `44` Khóa Mồ Côi Giữ Nguyên (`[VERIFY-27]`)

> Xác minh tại Bước 0 (`D:\APPS\FEAT005_Survey_Step0.md §Mục 4`): `44` khóa dưới đây không có tham chiếu literal trong mã nguồn `.cs`/`.xaml`/`.axaml`, và **không** nằm trong phạm vi 2 điểm ghép khóa động duy nhất của repo (`VfdKeypadDialog.cs:608` `$"Str.Vfd.P0{_selectedParamIndex}"` và `PlcInstructionCatalog.cs:289` `$"Str.Plc.Cat{groupIndex}"`). Theo quyết định `[VERIFY-27] = (A)`, toàn bộ `44` khóa này được **giữ nguyên** (đối xứng 1:1 giữa `Strings.en.json` và `Strings.vi.json`) trong `FEAT-005`.

1. **Nhóm Wire (`5` khóa):**
   - `Str.Wire.Red`
   - `Str.Wire.Yellow`
   - `Str.Wire.Blue`
   - `Str.Wire.Black`
   - `Str.Wire.Green`
2. **Nhóm Visual / Update / VFD (`8` khóa):**
   - `Str.Vis.ObjectDetected`
   - `Str.Vis.NoObject`
   - `Str.Vis.EStopLocked`
   - `Str.Vis.FuseBlown`
   - `Str.Update.DownloadBtn`
   - `Str.Update.DirectDownloadBtn`
   - `Str.Update.DownloadSuccess`
   - `Str.Vfd.SavedMsg`
3. **Nhóm PLC Legacy (`31` khóa):**
   - `Str.Plc.AddNetwork`
   - `Str.Plc.DelNode`
   - `Str.Plc.OnlineMonitor`
   - `Str.Plc.GrpBit`
   - `Str.Plc.GrpTimer`
   - `Str.Plc.GrpCounter`
   - `Str.Plc.GrpCompare`
   - `Str.Plc.GrpMath`
   - `Str.Plc.PropBarHint`
   - `Str.Plc.TagName`
   - `Str.Plc.TagAddr`
   - `Str.Plc.TagType`
   - `Str.Plc.EmptyBoxBtn`
   - `Str.Plc.InsertInputBtn`
   - `Str.Plc.CompactBtn`
   - `Str.Plc.ClickAssignDbTip`
   - `Str.Plc.FavoritesLabel`
   - `Str.Plc.SysClkBtn`
   - `Str.Plc.UndefinedTagTip`
   - `Str.Plc.CtxInlineEdit`
   - `Str.Plc.CtxDefineTag`
   - `Str.Plc.CtxChangeCallType`
   - `Str.Plc.CtxInsertInputPin`
   - `Str.Plc.CtxRemoveInputPin`
   - `Str.Plc.CtxCut`
   - `Str.Plc.CtxCopy`
   - `Str.Plc.CtxPaste`
   - `Str.Plc.CtxRenameNet`
   - `Str.Plc.CtxRenameNetPrompt`
   - `Str.Plc.CtxInsertOutPin`
   - `Str.Plc.CtxRemoveOutPin`
