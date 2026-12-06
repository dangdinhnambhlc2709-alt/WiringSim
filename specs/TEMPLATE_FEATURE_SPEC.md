# FEAT-XXX — <Tên Ngắn Gọn Của Tính Năng>

- **Phiên bản đặc tả (Spec Version):** `v1.1`
- **Trạng thái (Status):** `DRAFT` | `IN_REVIEW` | `APPROVED` | `IMPLEMENTED`
- **Ưu tiên (Priority):** `P0` | `P1` | `P2`
- **Phạm vi nền tảng:** `WiringSim.Core` / `WiringSim (WPF)` / `WiringSim.Avalonia` / `WiringSim.Android`
- **Tham chiếu bắt buộc:** [00_PROJECT_INVARIANTS.md](./00_PROJECT_INVARIANTS.md)
- **Ngày tạo / cập nhật:** `YYYY-MM-DD`

---

## 1. Mục tiêu & Phạm vi (Scope)

- Mô tả ngắn gọn bài toán cần giải quyết và giá trị mang lại cho người dùng / độ trung thực mô phỏng.
- Liệt kê rõ từng hạng mục **nằm trong phạm vi (In Scope)** gắn mã định danh (`REQ-01`, `REQ-02`...) để truy vết sang bảng hành vi (§3) và ma trận kiểm thử (§5).

---

## 2. Những gì KHÔNG làm (Out of Scope)

- Liệt kê tường minh những tính năng, giao diện, tối ưu hóa hoặc cải tiến liên quan nhưng **chưa thực hiện trong đặc tả này** để tránh phình phạm vi (scope creep).
- Ghi rõ các tầng/module không được phép động tới và khẳng định không sửa/xóa bộ kiểm thử hồi quy hiện hành.

---

## 3. Bảng hành vi chi tiết & Trường hợp biên (Behavior & Edge Cases)

Trình bày quy tắc thực thi chính xác cho từng yêu cầu dưới dạng bảng điều kiện vào → hành vi mong đợi → trường hợp biên:

| Mã | Ngữ cảnh / Điều kiện vào | Hành vi mong đợi (Expected Behavior) | Trường hợp biên & Ngoại lệ (Edge Cases) |
|---|---|---|---|
| `BH-01` | ... | ... | ... |
| `BH-02` | ... | ... | ... |

---

## 4. Hợp đồng API & Danh sách tệp được phép sửa (API Contracts & File Allowlist)

### 4.1. Chữ ký API hiện có được bảo toàn (Existing Contracts — No Breaking Changes)

Liệt kê chính xác tên lớp, namespace và chữ ký hiện có trong mã nguồn thật bắt buộc giữ nguyên tương thích ngược.

### 4.2. Kiểu dữ liệu, Enum, Phương thức & Mã chẩn đoán mới / mở rộng

Mô tả chính xác chữ ký C# dự kiến (`namespace`, `class`/`struct`/`record`/`enum`, tham số, kiểu trả về, giá trị mặc định JSON). Đảm bảo mọi giá trị enum mới chỉ thêm ở cuối và mọi đường nóng tuân thủ Zero-GC.

### 4.3. Danh sách tệp được phép sửa / tạo mới (`File Allowlist`)

> **Kỷ luật SDD:** Chỉ được phép tạo mới hoặc chỉnh sửa các tệp trong danh sách đã khóa sau cổng G2 (áp dụng quy tắc tuần tự một FEAT tại một thời điểm trên vùng Allowlist chồng lấn theo `00_PROJECT_INVARIANTS.md §5`).

| Thao tác | Đường dẫn tương đối từ gốc dự án | Điều kiện kích hoạt | Mục đích thay đổi |
|---|---|---|---|
| `CREATE` | `WiringSim.Core/...` | Bắt buộc | ... |
| `MODIFY` | `WiringSim.Core/...` | Bắt buộc / Có điều kiện (Cổng G2) | ... |
| `CREATE` | `WiringSim.Tests/...` | Bắt buộc | Bộ Unit Tests mới cho tính năng (không sửa/xóa test cũ) |

---

## 5. Ma trận kiểm thử bắt buộc (Test Matrix)

Mọi mục dưới đây phải có Unit Test tự động tương ứng đạt **100% Passed**, đồng thời giữ xanh **100% mốc nền kiểm thử hiện hành** quy định tại [00_PROJECT_INVARIANTS.md §5](./00_PROJECT_INVARIANTS.md) và biên dịch toàn Solution đạt **0 Error, 0 C# Warning**:

| Mã Test | Nhóm | Kịch bản đầu vào (Given / When) | Kết quả kỳ vọng (Then) |
|---|---|---|---|
| `S01` | ... | ... | ... |
| `S02` | ... | ... | ... |

---

## 6. Danh sách điểm cần xác nhận trước khi code (`[VERIFY]`)

> **Bắt buộc:** Mọi mục gắn nhãn `[VERIFY]` phải được chủ dự án chốt phương án (Cổng `G1`) và đối chiếu mã nguồn/test (Cổng `G2`, `G3`) trước khi chuyển trạng thái đặc tả sang `APPROVED`.

- **`[VERIFY-01]` <Chủ đề cần chốt>:**
  - *Bối cảnh / Hiện trạng mã nguồn:* ...
  - *Phương án A (Đề xuất):* ...
  - *Phương án B:* ...
  - *Quyết định đã chốt:* `[ ] Chưa chốt`

---

## 7. Ma trận truy vết (`REQ → BH → S`)

Đảm bảo không bỏ sót yêu cầu (100% `REQ` có `BH` và ít nhất 1 test `S` kiểm chứng):

| Mã Yêu cầu (`REQ`) | Các hành vi (`BH`) | Các kịch bản kiểm thử (`S`) |
|---|---|---|
| `REQ-01` | `BH-01`, `BH-02` | `S01`, `S02` |

---

## 8. Ngân sách hiệu năng & Cấp phát bộ nhớ (Performance & Allocation Budget)

Xác định rõ ngưỡng định lượng cho các đường nóng bị tác động bởi tính năng (đối chiếu [00_PROJECT_INVARIANTS.md §4](./00_PROJECT_INVARIANTS.md)):

| Đường nóng (Hot Path) | Ngân sách cấp phát (Allocation Budget) | Ngân sách thời gian / FPS | Cách đo kiểm chứng |
|---|---|---|---|
| Vòng quét PLC (`CollectLiveOverlay = false`) | `0 B / scan` (sau warm-up) | `< 1 ms / scan` (mạch chuẩn) | `GC.GetAllocatedBytesForCurrentThread()` trong test |
| Vẽ Canvas / Kéo thả (nếu có UI) | Không dựng lại Visual Tree | `60–120 FPS` | Không gọi `RenderNetworks()` / `RebuildNetworksUi()` khi move |

---

## 9. Sổ lệch chuẩn có kiểm soát (`DEV-xx` — Deviations Register)

Ghi nhận tường minh mọi sai khác có chủ đích so với chuẩn phần cứng gốc hoặc quy ước mặc định (kèm lý do và phạm vi ảnh hưởng):

| Mã | Nội dung lệch chuẩn | Lý do kỹ thuật / Tương thích ngược | Phạm vi & Kế hoạch về sau |
|---|---|---|---|
| `DEV-01` | ... | ... | ... |

---

## 10. Khối ký chốt chủ dự án, Cổng kiểm duyệt & Changelog

### 10.1. Bảng ký chốt `[VERIFY]`

| Mã | Phương án chốt | Người chốt | Ngày chốt | Ghi chú |
|---|---|---|---|---|
| `[VERIFY-01]` | `Chưa chốt` | — | — | — |

### 10.2. Cổng kiểm duyệt bắt buộc trước khi lập trình (`G1..G4`)

- `[ ] G1` — Chủ dự án đã chốt toàn bộ mục `[VERIFY]`.
- `[ ] G2` — Đã chạy grep/kiểm chứng mã nguồn thật cho mọi tệp Allowlist có điều kiện và chữ ký tương thích ngược.
- `[ ] G3` — Đã rà soát toàn bộ bộ test hồi quy hiện hành (theo `00_PROJECT_INVARIANTS.md §5`) để đảm bảo không có xung đột ẩn.
- `[ ] G4` — `File Allowlist` chính thức đã khóa; trạng thái đặc tả chuyển sang `APPROVED`.

### 10.3. Changelog

- **`v1.1` (`YYYY-MM-DD`):** ...
- **`v1.0` (`YYYY-MM-DD`):** Khởi tạo đặc tả ban đầu.
