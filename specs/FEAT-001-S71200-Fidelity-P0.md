# FEAT-001 — Nâng Cấp Độ Trung Thực Lõi Siemens S7-1200 (P0 Fidelity)

- **Phiên bản đặc tả (Spec Version):** `v1.3` *(đã chốt `[VERIFY-01]`..`[VERIFY-11]`, đăng ký §4.2.E, §4.2.F `API-F1`..`API-F7`, `DEV-01`..`DEV-08` và hiệu chỉnh audit G3 §8.2 — Chủ dự án xác nhận ngày `2026-12-06`)*
- **Trạng thái (Status):** `IMPLEMENTED` *(hoàn tất Đợt 1 B1–B3, Đợt 2 B4–B6 & ổn định `v1.3` ngày `2026-12-06`; 10/10 lượt chạy liên tiếp 122/122 xUnit cases Passed; 0 Error / 0 C# Warning; `S30 TotalAlloc = 0 B`)*
- **Ưu tiên (Priority):** `P0`
- **Phạm vi nền tảng:** `WiringSim.Core`, `WiringSim.Tests` *(thuần tầng lõi & kiểm thử; chưa chỉnh sửa UI)*
- **Tham chiếu bắt buộc:** [00_PROJECT_INVARIANTS.md](./00_PROJECT_INVARIANTS.md) (`v1.2`)
- **Ngày tạo / cập nhật:** `2026-12-06`

---

## 1. Mục tiêu & Phạm vi (Scope)

Nâng cấp lõi biên dịch và thực thi PLC trong `WiringSim.Core` đạt độ trung thực chuẩn phần cứng **Siemens S7-1200 (TIA Portal)** ở mức **P0**, đảm bảo tính xác định (deterministic), Zero-GC trên đường nóng vòng quét và đồng nhất bit-exact giữa Windows (WPF) và Mobile/Android (Avalonia):

- **`REQ-01` — Ảnh quá trình (`PII` / `PIQ`) & Truy cập ngoại vi tức thời (`:P`):**
  - Chuẩn hóa vòng quét 4 pha tách biệt rõ vùng đệm ảnh quá trình đầu vào (`PII` — `_imageI`) và đầu ra (`PIQ` — `_imageQ`) khỏi phần cứng vật lý (`PhysicalDi`, `PhysicalAi`, `PhysicalDq`).
  - Chuẩn hóa ngữ nghĩa hậu tố `:P` cho cả bit (`%I0.0:P`, `%Q0.0:P`) và byte/word/dword (`%IB0:P`, `%IW64:P`, `%QB0:P`, `%QW0:P`), bao gồm hỗ trợ cú pháp Slice TIA Portal (`.%X`/`.%B`/`.%W` song song `.x`/`.b`/`.w`), cấm đọc `%Q...:P`, cấm ghi `%I...:P`, và ưu tiên tuyệt đối Force Table.
- **`REQ-02` — Ngữ nghĩa `EN` / `ENO` chuẩn S7-1200:**
  - Khi `EN = 0`: khối lệnh không thực thi, **tuyệt đối giữ nguyên giá trị `OUT` cũ**, đặt `ENO = 0` và không phát sinh lỗi.
  - Khi `EN = 1` nhưng xảy ra lỗi thực thi (chia `0` trong `DIV`/`MOD`, tràn số học kiểu dữ liệu, biểu thức `CALCULATE` lỗi, hoặc truy cập DB sai/ngoài biên/offset vào Optimized DB): đặt `ENO = 0`, **giữ nguyên `OUT` cũ** (theo `[VERIFY-01]` Phương án A), ghi `LastErrorCode` tương ứng và không dừng CPU.
- **`REQ-03` — IEC Timer (`TP`, `TON`, `TOF`, `TONR`) cập nhật theo lượt gọi (`on-call`) & Đồng hồ ảo xác định một điểm tăng (`PlcScanScheduler`):**
  - Bổ sung bộ lập lịch thời gian ảo xác định `PlcScanScheduler` đơn vị `long VirtualTimeMs` (1 ms — đã chốt qua cổng G3), tuân thủ **Hợp đồng đồng hồ một điểm tăng (P1)**.
  - Chuẩn hóa cập nhật trạng thái Timer `on-call` theo mốc thời gian ảo (`StartVirtualTimeMs` / `AccumulatedMs` / `LastEvaluatedTimeMs`): không trôi thời gian khi khối bị bỏ qua bởi `JMP`/`FC`/`FB`, không cộng gấp đôi khi gọi lặp trong cùng một vòng quét; `TP` reset `ET = 0` ngay tại lượt gọi hết xung nếu `IN == false` (theo `[VERIFY-03]` Phương án A); `TON` giữ tương thích 100% test cũ ở sườn lên đầu tiên (theo `[VERIFY-02]` Phương án A).
- **`REQ-04` — IEC Counter (`CTU`, `CTD`, `CTUD`) chuẩn S7-1200:**
  - Đếm chính xác theo sườn lên của `CU` / `CD`, không đếm lặp khi giữ mức `1`.
  - Ưu tiên tuyệt đối của `R` (`CV := 0`) và `LD` (`CV := PV`) so với `CU`/`CD`; trên `CTUD`, `R` ưu tiên hơn `LD` khi cả hai cùng bằng `1` (theo `[VERIFY-04]` Phương án A); `CU` và `CD` cùng sườn lên triệt tiêu nhau (`CV` không đổi).
  - Chặn ngưỡng (saturation/clamping) nghiêm ngặt theo miền kiểu dữ liệu (`SInt`, `USInt`, `Int`, `UInt`, `DInt`, `UDInt`) — không wrap-around.
- **`REQ-05` — Optimized DB mặc định, Lưu trữ Zero-GC (P1b) & Mã chẩn đoán biên dịch (`E-DB-001..003`, `E-CPU-001`, `E-OP-001`):**
  - Bổ sung mô hình Data Block (`PlcDataBlock`, `PlcDbField`, `PlcDataBlockKind`) trên `PlcProgramModel` với mặc định `IsOptimized = true` cho DB tạo mới, giữ `Non-optimized` tương thích ngược cho DB legacy chưa khai báo trong `DataBlocks` (theo `[VERIFY-05]` Phương án A).
  - Cấp phát slot phẳng Zero-GC (`PlcValue[]`) cho Optimized Global DB theo **Hợp đồng P1b** (`[VERIFY-09]` Phương án A), hỗ trợ `Retain` & `InitialValue` khi chuyển `STOP → RUN` (`[VERIFY-10]` Phương án A).
  - Mở rộng `PlcDiagnostic` thêm tham số mặc định ở cuối `string? Code = null` (`PlcDiagnosticCodes`: `E-DB-001`, `E-DB-002`, `E-DB-003`, `E-CPU-001`, `E-OP-001`).

---

## 2. Những gì KHÔNG làm (Out of Scope)

- **KHÔNG** chỉnh sửa bất kỳ tệp giao diện nào trong `WiringSim` (WPF), `WiringSim.Avalonia` (Mobile/Desktop) hay `WiringSim.Android`.
- **KHÔNG** triển khai các OB ngắt tuần hoàn/phần cứng/lỗi (`OB30`, `OB40`, `OB80`, `OB121`, `OB122`) — chỉ giữ phạm vi `OB1`, `OB100`, `FC`, `FB` kết hợp `PlcScanScheduler`.
- **KHÔNG** thay đổi bố cục 2D (`LadderGraphLayoutEngine`) hay dịch vụ mở/đóng nhánh (`LadderGraphEditorService`, `LadderBranchCloseService`).
- **KHÔNG** phá vỡ định dạng `.json` Schema v1/v2 hiện có hay chữ ký API công khai hiện hành.
- **KHÔNG** sửa đổi, vô hiệu hóa (`Skip`) hoặc xóa bất kỳ bài kiểm thử nào trong mốc nền kiểm thử hiện hành (`00_PROJECT_INVARIANTS.md §5`).

---

## 3. Bảng hành vi chi tiết & Trường hợp biên (`BH-01`..`BH-28`)

### 3.1. Process Image (`PII` / `PIQ`) & Truy cập ngoại vi tức thời (`:P`)

| Mã | Ngữ cảnh / Điều kiện vào | Hành vi mong đợi (Expected Behavior) | Trường hợp biên & Ngoại lệ (Edge Cases) |
|---|---|---|---|
| `BH-01` | Pha 1 đầu vòng quét (`OB1`) | Sao chép toàn bộ `PhysicalDi[0..13]` và `PhysicalAi[0..1]` (tôn trọng Force Table nếu bật) vào `PII` (`_imageI`). Trong suốt Pha 2, mọi lệnh đọc `%I` thường chỉ đọc từ `PII`. | Nếu `PhysicalDi` thay đổi giữa Pha 2, đọc `%I0.0` vẫn trả snapshot đầu vòng quét cho tới vòng quét tiếp theo. |
| `BH-02` | Đọc ngoại vi tức thời `%I0.0:P`, `%IB0:P`, `%IW64:P` trong Pha 2 | Đọc trực tiếp từ `PhysicalDi` / `PhysicalAi` (vẫn ưu tiên Force Table). Không làm biến đổi snapshot `PII` (`_imageI`) của các lệnh đọc `%I` thường. | Địa chỉ `:P` ngoài dải phần cứng (`%I10.0:P`, `%IW100:P`) trả `false`/`0` và ghi lỗi truy cập ngoại vi (`LastErrorCode = 0x8206`). |
| `BH-03` | Ghi thường vào `%Q0.0`, `%QB0`, `%QW0` trong Pha 2 | Chỉ cập nhật vào `PIQ` (`_imageQ`). `PhysicalDq` chỉ cập nhật ở Pha 3. Đọc lại `%Q0.0` ở Network sau trong cùng vòng quét đọc ngay giá trị mới từ `PIQ`. | Nhiều cuộn dây cùng ghi `%Q0.0` trong 1 vòng quét: lệnh cuối cùng thắng tại Pha 3. |
| `BH-04` | Ghi tức thời `%Q0.0:P`, `%QB0:P`, `%QW0:P` trong Pha 2 | Cập nhật đồng thời cả `PIQ` (`_imageQ`) lẫn `PhysicalDq` ngay trong Pha 2 (theo `[VERIFY-06]` Phương án A), tôn trọng Force Q và chỉ xả đúng dải bit/byte của lệnh. | Không xả sớm các bit/byte `PIQ` không liên quan; Pha 3 không ghi đè ngược giá trị cũ lên chân vừa ghi `:P`. |
| `BH-05` | Đọc `%Q...:P` hoặc ghi `%I...:P` / `%I...` | Từ chối tại biên dịch với mã `E-OP-001` (`IsReadable = false` cho `%Q...:P`, `IsWritable = false` cho `%I...`). Tại runtime bỏ qua an toàn. | Áp dụng cho cả địa chỉ tuyệt đối, ký hiệu Tag (`"MOTOR":P`) và truy cập Slice. |

### 3.2. Ngữ nghĩa `EN` / `ENO` chuẩn S7-1200

| Mã | Ngữ cảnh / Điều kiện vào | Hành vi mong đợi (Expected Behavior) | Trường hợp biên & Ngoại lệ (Edge Cases) |
|---|---|---|---|
| `BH-06` | `EN = 0` trên mọi khối hàm (`ADD`, `SUB`, `MUL`, `DIV`, `MOD`, `MOVE`, `CONVERT`, `CALCULATE`, `MIN`, `MAX`, `LIMIT`, `INC`, `DEC`, `SEL`, `MUX`, `SHL`/`SHR`/`ROL`/`ROR`, `AND`/`OR`/`XOR`, `CMP`...) | Không thực thi phép toán, **tuyệt đối không ghi đè `OUT`**, đặt `ENO = 0` và không thay đổi `LastErrorCode`. | Khối so sánh (`==`, `<>`, `<`, `<=`, `>`, `>=`, `IN_RANGE`, `OUT_RANGE`) luôn cho `ENO = 0` khi `EN = 0` bất chấp điều kiện đúng. |
| `BH-07` | `EN = 1` và chia cho `0` (`DIV` với `b == 0`; `MOD` với `Truncate(b) == 0`) | Đặt `ENO = 0`, **giữ nguyên `OUT` cũ** (theo `[VERIFY-01]` Phương án A), ghi `LastErrorCode = 0x8201` (không bật `DiagStatusUpdate` hệ thống, không dừng CPU). | Áp dụng đồng nhất cho mọi kiểu `SInt`, `Int`, `DInt`, `USInt`, `UInt`, `UDInt`, `Real`, `LReal`. |
| `BH-08` | `EN = 1` và tràn số học / `NaN` / `Infinity` (`ADD`/`SUB`/`MUL`/`INC`/`DEC`/`CONVERT`/`CALCULATE`/`EXPT`) | Đặt `ENO = 0`, **giữ nguyên `OUT` cũ** (theo `[VERIFY-01]` Phương án A), ghi `LastErrorCode = 0x8203`, không dừng CPU. | Bao gồm cả tràn biên âm (`-32768 - 1` hoặc `DEC` tại `MinBound` / `NEG` tại `Int.MinValue`). |
| `BH-09` | `EN = 1` và truy cập DB không hợp lệ tại runtime (offset vào Optimized DB, vượt biên kích thước DB, hoặc tên trường Optimized DB không tồn tại) | Đặt `ENO = 0`, **không ghi đè `OUT`**, ghi `LastErrorCode = 0x8205`, không dừng CPU; chỉ log chẩn đoán khi mã lỗi mới phát sinh (Zero-GC). | Các nhánh song song độc lập khác trong cùng Network vẫn thực thi bình thường. |

### 3.3. IEC Timer (`TP`, `TON`, `TOF`, `TONR`) on-call & `PlcScanScheduler`

| Mã | Ngữ cảnh / Điều kiện vào | Hành vi mong đợi (Expected Behavior) | Trường hợp biên & Ngoại lệ (Edge Cases) |
|---|---|---|---|
| `BH-10` | Bộ lập lịch `PlcScanScheduler` | Duy trì đồng hồ ảo đơn điệu `long VirtualTimeMs` (1 ms — chốt tại `[VERIFY-07]` + G3) và `long ScanCount`. Hỗ trợ `ExecuteSingleScan(runtime, program, deltaMs)` và `StepFixedCycles(runtime, program, elapsedRealSeconds)` với `FixedCycleMs = 50`. | Hai phiên chạy độc lập cùng đầu vào cho kết quả bit-exact 100%, hoàn toàn không phụ thuộc `DateTime.Now` hay jitter OS. |
| `BH-11` | Cập nhật Timer `on-call` theo `VirtualTimeMs` | Khi Timer được gọi ở thời điểm `nowMs`, thời gian trôi qua được tính theo chênh lệch mốc `nowMs - StartVirtualTimeMs` (hoặc `AccumulatedMs + (nowMs - LastEvaluatedTimeMs)` với `TONR`), không cộng mù quáng `+= dt`. | Bị bỏ qua `N` vòng quét (do `JMP`/không gọi `FC`/`FB`) rồi gọi lại → `ET` cập nhật đúng theo tổng thời gian ảo đã trôi qua. Gọi lặp 2 lần tại cùng `nowMs` → `ET` không bị cộng đôi. |
| `BH-12` | `TON` (On-Delay) | `IN = 0` → `Q = 0, ET = 0`. Sườn lên `IN: 0 -> 1` tại `(nowMs, deltaMs)` chốt `StartVirtualTimeMs = nowMs - deltaMs` (theo `[VERIFY-02]` Phương án A), các lượt gọi sau tính `elapsedMs = nowMs - StartVirtualTimeMs`; khi `elapsedMs >= ptMs` thì `Q = 1, ET = ptMs`. | Nếu `PT` đổi động nhỏ hơn `ET` hiện tại khi `IN = 1` → kẹp `ET = ptMs` và bật `Q = 1` ngay. |
| `BH-13` | `TOF` (Off-Delay) | `IN = 1` → `Q = 1, ET = 0`. Sườn xuống `IN: 1 -> 0` tại `nowMs`: nếu `ptMs <= 0` → `Q = 0, ET = 0`; nếu `ptMs > 0` → chốt `StartVirtualTimeMs = nowMs`, giữ `Q = 1, ET = 0` ở vòng sườn xuống, các lượt gọi sau tính `elapsedMs = nowMs - StartVirtualTimeMs`; đạt `ptMs` → `Q = 0, ET = ptMs`. | `IN` bật lại `1` khi đang đếm tắt (`0 < ET < PT`) → lập tức đặt `ET = 0`, giữ `Q = 1`, hủy đếm. |
| `BH-14` | `TP` (Pulse Timer) | Sườn lên `IN: 0 -> 1` khi `!PulseActive`: chốt `LatchedPresetMs = ptMs`; nếu `ptMs > 0` chốt `StartVirtualTimeMs = nowMs`, bật `Q = 1, ET = 0, PulseActive = true`. Trong lúc xung chạy không bị ảnh hưởng bởi `IN` hạ xuống `0` hay thay đổi `PT`. | Khi `elapsedMs >= LatchedPresetMs` (theo `[VERIFY-03]` Phương án A): đặt `Q = 0, PulseActive = false`; nếu **ngay tại lượt gọi đó `IN == false`** thì reset ngay `ET = 0`; nếu `IN == true` giữ `ET = LatchedPresetMs` cho tới lượt gọi nào `IN == false`. |
| `BH-15` | `TONR` (Retentive On-Delay) | Giữ `AccumulatedMs` khi `IN = 0`; khi `IN = 1` tích lũy tiếp theo thời gian ảo; `Q = (ET >= PT)`. Chân `R = 1` ưu tiên tuyệt đối: đặt `AccumulatedMs = 0, ET = 0, Q = 0` kể cả khi `IN = 1`. | Nếu `PT` giảm động xuống `<= AccumulatedMs` khi `R = 0`: kẹp `ET = ptMs`, bật `Q = 1`. |

### 3.4. IEC Counter (`CTU`, `CTD`, `CTUD`)

| Mã | Ngữ cảnh / Điều kiện vào | Hành vi mong đợi (Expected Behavior) | Trường hợp biên & Ngoại lệ (Edge Cases) |
|---|---|---|---|
| `BH-16` | `CTU` (Count Up) | Tăng `CV++` duy nhất ở sườn lên `CU: 0 -> 1` khi `R = 0` và `CV < MaxBound(DataType)`. `R = 1` ưu tiên cao hơn `CU` → `CV := 0`. `QU = (CV >= PV)`. | Chặn ngưỡng tại `MaxBound` (`127`, `255`, `32767`, `65535`, `2147483647`, `4294967295`) — không wrap-around. |
| `BH-17` | `CTD` (Count Down) | Giảm `CV--` duy nhất ở sườn lên `CD: 0 -> 1` khi `LD = 0` và `CV > MinBound(DataType)`. `LD = 1` ưu tiên cao hơn `CD` → `CV := PV`. `QD = (CV <= 0)`. | Kiểu không dấu (`USInt`/`UInt`/`UDInt`) kẹp tại `0`; kiểu có dấu kẹp tại `MinBound` (`-128`, `-32768`, `-2147483648`). |
| `BH-18` | `CTUD` (Count Up/Down) | Hỗ trợ độc lập `CU`, `CD`, `R`, `LD`, `QU = (CV >= PV)`, `QD = (CV <= 0)`. Sườn lên `CU` và `CD` đồng thời (khi `R = 0, LD = 0`) triệt tiêu nhau (`CV` không đổi). | Theo `[VERIFY-04]` Phương án A: khi `R = 1` và `LD = 1` đồng thời → **`R` ưu tiên hơn `LD`**, đặt `CV := 0`, `QD = 1`, `QU = (0 >= PV)`. |

### 3.5. Optimized DB mặc định, Zero-GC, Slice & Mã chẩn đoán (`E-DB-001..003`, `E-CPU-001`, `E-OP-001`)

| Mã | Ngữ cảnh / Điều kiện vào | Hành vi mong đợi (Expected Behavior) | Trường hợp biên & Ngoại lệ (Edge Cases) |
|---|---|---|---|
| `BH-19` | Khai báo `PlcDataBlock` trên `PlcProgramModel` | `CreateDataBlock(...)` và `new PlcDataBlock()` mặc định `IsOptimized = true`. DB cũ từ JSON chưa có trong `DataBlocks` tự động xem là `Non-optimized` (`IsOptimized = false`) để tương thích 100% (theo `[VERIFY-05]` Phương án A). | Instance DB Timer/Counter/Trig có thể đăng ký `IsOptimized = true` và vẫn truy cập biểu tượng `"T1".Q` / `%DB1.ET` bình thường. |
| `BH-20` | Mã lỗi `E-DB-001` | Phát lỗi biên dịch `Code = "E-DB-001"` khi dùng địa chỉ offset tuyệt đối (`%DBn.DBX/DBB/DBW/DBD`) trỏ vào `PlcDataBlock` có `IsOptimized == true`. | Không phát `E-DB-001` với DB có `IsOptimized == false` hoặc DB legacy không nằm trong `DataBlocks`. |
| `BH-21` | Mã lỗi `E-DB-002` | Phát lỗi biên dịch `Code = "E-DB-002"` khi truy cập thành viên biểu tượng (`"MyDB".Unknown` hoặc `%DB10.Unknown`) không tồn tại trong định nghĩa `PlcDataBlock` (hoặc tên DB không tồn tại). | Thành viên chuẩn Instance DB (`IN`, `PT`, `Q`, `ET`, `CU`, `CD`, `R`, `LD`, `PV`, `QU`, `QD`, `CV`, `CLK`) tiếp tục phân giải bình thường. |
| `BH-22` | Mã lỗi `E-DB-003` | Phát lỗi biên dịch `Code = "E-DB-003"` khi trùng số hiệu `%DBn` giữa hai `PlcDataBlock`, hoặc trùng số Instance DB giữa hai khối hàm, hoặc Instance DB xung đột với Global DB. | Bảo toàn thông điệp bản địa hóa hiện có, bổ sung `Code = "E-DB-003"`. |
| `BH-23` | Mã lỗi `E-CPU-001` | Phát lỗi biên dịch `Code = "E-CPU-001"` khi cấu hình CPU sai: `EnableSystemMemory && EnableClockMemory && SystemMemoryByte == ClockMemoryByte`, hoặc byte System/Clock ngoài `[0, MaxMemoryBytes - 1]`, hoặc `MaxCycleTimeMs` ngoài `[1, 6000]`. | Giữ nguyên thông điệp `Str.Plc.ErrSysClkOverlap` để 100% test cũ không gãy. |
| `BH-24` | Mã lỗi `E-OP-001` | Phát lỗi biên dịch `Code = "E-OP-001"` khi toán hạng rỗng, sai cú pháp, đọc `%Q...:P`, ghi `%I...`/`%I...:P`, ghi System/Clock bit, ghi hằng literal, hoặc sai loại Bit/Numeric/Time so với chân lệnh. | Giữ nguyên thông điệp bản địa hóa hiện tại kèm `Code = "E-OP-001"`. |
| `BH-25` | **Hợp đồng đồng hồ một điểm tăng (P1)** | Chỉ duy nhất `PlcScanScheduler` tăng `VirtualTimeMs` (1 lần duy nhất ở đầu/cuối bước quét); Clock Memory (`MB0`), Timer `on-call`, `LastCycleSeconds` đều đọc từ cùng một nguồn thời gian `VirtualTimeMs`. | Không cộng lặp `deltaSeconds` giữa `PlcControllerComponent`, `PlcScanScheduler` và `Phase1_UpdateProcessImageInputsAndSystemMemory`. `deltaSeconds <= 0` không tăng đồng hồ ảo. |
| `BH-26` | **Hợp đồng lưu trữ Optimized DB Zero-GC (P1b)** | Khi nạp/biên dịch operand Optimized DB (`"MyDB".Speed`, `%DB10.Run`), `OperandResolver` phân giải sẵn chỉ số `(DbNumber, OptimizedFieldIndex)` vào `ResolvedOperand` đã cache. `PlcRuntimeEngine` đọc/ghi trực tiếp mảng phẳng `PlcValue[]` theo chỉ số nguyên — **0 cấp phát bộ nhớ** trên vòng quét ổn định. | Khi cấu trúc `DataBlocks` đổi, `ComputeTagAndSysClkSignature()` thay đổi để tự vô hiệu hóa `_operandCache` và đồng bộ lại bảng slot. |
| `BH-27` | Cú pháp Slice TIA Portal (`.%X`/`.%B`/`.%W`) & `:P` đa kích thước | Hỗ trợ song song cả cú pháp `.x0`/`.b0`/`.w0` hiện tại lẫn cú pháp chuẩn TIA Portal `.%X0`/`.%B0`/`.%W0` (không phân biệt hoa/thường) trên `%IB/%IW/%ID/%QB/%QW/%QD/%MB/%MW/%MD` và Tag kiểu Byte/Word/DWord/Int/DInt. | Slice vượt số bit/byte của kiểu gốc (VD: `%MB0.%X8`, `%MW0.%W1`) báo lỗi `E-OP-001`. |
| `BH-28` | `STOP → RUN` (`Retain` & `InitialValue`) cho Optimized DB & `DiagnosticsBuffer` xác định | Khi `ApplyStartupMemoryClear` chạy lúc `STOP → RUN` (theo `[VERIFY-10]` Phương án A): trường Optimized DB có `Retain = true` giữ nguyên giá trị; trường `Retain = false` khôi phục về `InitialValue` (nếu khai báo hợp lệ) hoặc giá trị mặc định `0`/`false`/`""`. `ResetAllMemory()` xóa sạch toàn bộ slot và reset `Scheduler.Reset()`. | JSON round-trip qua `PlcProgramSerializer` bảo toàn đầy đủ `DataBlocks`, `IsOptimized`, `Fields`, `InitialValue`, `Retain`. |

---

## 4. Hợp đồng API & Danh sách tệp được phép sửa (API Contracts & File Allowlist)

### 4.1. Chữ ký API hiện có được bảo toàn 100% (Đối chiếu trực tiếp mã nguồn thật)

> **Cấu trúc partial class thực tế:** `PlcRuntimeEngine` nằm trên 3 tệp `PlcCompilerAndRuntime.cs`, `PlcRuntimeEngine.Graph.cs` và `PlcRuntimeEngine.Extended.cs` (không có tệp đơn `PlcRuntimeEngine.cs`).

Toàn bộ các chữ ký hiện có sau được bảo toàn tuyệt đối (không breaking change):
- `PlcTimerDbState`: `ElapsedSeconds`, `PresetSeconds`, `LatchedPresetSeconds`, `In`, `Q`, `PrevIn`, `PulseActive`, `TimingActive`.
- `PlcCounterDbState`: `Cv`, `Pv`, `DataType`, `Cu`, `Cd`, `R`, `Ld`, `Qu`, `Qd`, `PrevCu`, `PrevCd`.
- `PlcProgramCompiler`: `Compile(PlcProgramModel)`, `CompileGraphProgram(PlcProgramModel)`, `TryParseTimeSeconds(...)`, `IsValidBitAddress(...)`, `IsValidNumericOrAddress(...)`, `IsValidTimeOperand(...)`, `IsValidDbInstanceAddress(...)`.
- `PlcRuntimeEngine`: `PhysicalDi`, `PhysicalAi`, `PhysicalDq`, `Di`, `Dq`, `Ai`, `TimerDbs`, `CounterDbs`, `EdgeDbPrevState`, `LiveNodePowerIn`, `LiveNodePowerOut`, `LiveNodeStatusText`, `LivePinStates`, `LiveConnectionStates`, `DiagnosticsBuffer`, `CollectLiveOverlay`, `LastErrorCode`, `CpuStopRequested`, `LastCycleSeconds`, `PasswordProtected`, `IsForceTableEnabled`, `HasActiveForces`, `NotifyStopToRunTransition()`, `ResetAllMemory()`, `ClearOutputsAndOverlay()`, `ClearLiveOverlay()`, `ExecuteScanCycle(PlcProgramModel, double)`, `ReadBit`, `WriteBit`, `ReadTypedValue`, `WriteTypedValue`, `ReadNumber`, `ReadWordOrConstant`, `WriteNumber`, `ReadWatchFormatted`, `TryModifyFromWatch`, `MakePinKey`, `GetLivePinState`, `LogDiagnostic`, `ClearDiagnosticsBuffer`.
- `PlcDiagnostic(bool IsError, int NetworkNumber, string? NodeId, string Message)` — mở rộng bằng tham số mặc định ở cuối `string? Code = null`.

### 4.2. Kiểu dữ liệu & Hợp đồng kỹ thuật mới (P1, P1b, Mã chẩn đoán)

#### A. Mã chẩn đoán cấu trúc (`PlcLadderModels.cs`)
```csharp
public static class PlcDiagnosticCodes
{
    public const string DbOptimizedAbsoluteAccess = "E-DB-001";
    public const string DbMemberOrBlockNotFound   = "E-DB-002";
    public const string DbNumberConflictOrInvalid = "E-DB-003";
    public const string CpuConfigurationInvalid   = "E-CPU-001";
    public const string OperandInvalidOrAccess    = "E-OP-001";
}

public sealed record PlcDiagnostic(
    bool IsError,
    int NetworkNumber,
    string? NodeId,
    string Message,
    string? Code = null);
```

#### B. Hợp đồng P1 — Đồng hồ ảo một điểm tăng (`WiringSim.Core/Models/Plc/PlcScanScheduler.cs`)
```csharp
public sealed class PlcScanScheduler
{
    public long VirtualTimeMs { get; private set; }
    public double VirtualTimeSeconds => VirtualTimeMs / 1000.0;
    public long ScanCount { get; private set; }
    public int FixedCycleMs { get; set; } = 50;

    private double _fractionalRemainderMs;

    public void Reset();
    internal long AdvanceForScan(long deltaMs); // Điểm tăng duy nhất của VirtualTimeMs
    public void ExecuteSingleScan(PlcRuntimeEngine runtime, PlcProgramModel program, long deltaMs);
    public int StepFixedCycles(PlcRuntimeEngine runtime, PlcProgramModel program, double elapsedRealSeconds);
}
```
- **Bất biến P1 (Single-Writer Clock):**
  1. `PlcRuntimeEngine.Scheduler` là chủ sở hữu duy nhất của `VirtualTimeMs`.
  2. `PlcRuntimeEngine.ExecuteScanCycle(PlcProgramModel program, long deltaMs)` là điểm thực thi chuẩn duy nhất gọi `Scheduler.AdvanceForScan(clampedMs)` một lần trước Pha 1.
  3. Wrapper tương thích ngược `ExecuteScanCycle(PlcProgramModel program, double deltaSeconds)` quy đổi `long deltaMs = (long)Math.Round(Math.Clamp(deltaSeconds, 0.0, 60.0) * 1000.0)` rồi ủy quyền trực tiếp sang `ExecuteScanCycle(program, deltaMs)`.
  4. Clock Memory (`MB0`) và mọi IEC Timer `on-call` đọc trực tiếp từ `Scheduler.VirtualTimeMs` (không cộng song song biến `_clockElapsedSeconds` độc lập nữa).
  5. `PlcRuntimeEngine` công khai chỉ-đọc:
     - `public PlcScanScheduler Scheduler { get; } = new();`
     - `public long VirtualTimeMs => Scheduler.VirtualTimeMs;`
     - `public ReadOnlySpan<byte> ProcessImageInputs => _imageI;`
     - `public ReadOnlySpan<byte> ProcessImageOutputs => _imageQ;`

#### C. Hợp đồng P1b — Mô hình & Lưu trữ Optimized DB Zero-GC (`WiringSim.Core/Models/Plc/PlcDataBlockModels.cs`)
```csharp
public enum PlcDataBlockKind
{
    Global = 0,
    Instance = 1
}

public sealed class PlcDbField
{
    public string Name { get; set; } = string.Empty;
    public string DataType { get; set; } = "Bool";
    public string InitialValue { get; set; } = string.Empty;
    public bool Retain { get; set; }
    public int? ByteOffset { get; set; }
    public int? BitOffset { get; set; }
    public string Comment { get; set; } = string.Empty;
    public PlcDbField Clone();
}

public sealed class PlcDataBlock
{
    public int Number { get; set; } = 1;
    public string Name { get; set; } = "DB1";
    public PlcDataBlockKind Kind { get; set; } = PlcDataBlockKind.Global;
    public bool IsOptimized { get; set; } = true;
    public string? OwnerBlockRef { get; set; }
    public List<PlcDbField> Fields { get; set; } = new();
    public PlcDbField? FindFieldFast(string fieldName, out int fieldIndex);
    public PlcDataBlock Clone();
}
```
- **Bất biến P1b (Zero-GC Runtime Storage):**
  1. Trên `PlcProgramModel`: thêm `public List<PlcDataBlock> DataBlocks { get; set; } = new();`, `CreateDataBlock(...)`, `FindDataBlock(int dbNumber)`, `FindDataBlockByName(string name)`, cập nhật `Clone()` và `ComputeTagAndSysClkSignature()`.
  2. Trên `ResolvedOperand`: thêm `public int OptimizedFieldIndex { get; init; } = -1;` và `public string? DiagnosticCode { get; init; }` (chỉ lưu chỉ số nguyên, không cấp phát chuỗi trong vòng quét).
  3. Trên `PlcRuntimeEngine`: lưu trạng thái Optimized Global DB trong `Dictionary<int, PlcValue[]> _optimizedDbSlots` (mỗi `dbNum` cấp phát đúng 1 mảng `PlcValue[fields.Count]` khi khởi tạo hoặc khi cấu trúc DB thay đổi; đọc/ghi trong đường nóng chỉ là `_optimizedDbSlots[dbNum][op.OptimizedFieldIndex]` → **0 byte cấp phát**).

#### D. Bảng Allowlist có điều kiện (P2 — đã kiểm chứng qua cổng G2)

| Tệp có điều kiện (P2) | Điều kiện kích hoạt | Kết quả kiểm chứng Cổng G2 (§8.1) | Quyết định |
|---|---|---|---|
| `WiringSim.Core/Models/Plc/PlcProgramSerializer.cs` | Chỉ kích hoạt nếu dùng DTO thủ công / `JsonSerializerContext` | G2.1: Dùng reflection auto-serialize trực tiếp `PlcProgramModel` | **KHÔNG kích hoạt** |
| `WiringSim.Core/Models/Plc/PlcAddressHelper.cs` | Chỉ kích hoạt nếu tách thành tệp riêng phân tích `:P` / Slice | G2.2: Không tồn tại tệp riêng; `PlcAddressHelper` nằm trong `PlcLadderModels.cs` (đã có trong Allowlist) | **KHÔNG kích hoạt** |
| `WiringSim.Core/Models/Plc/PlcInstructionCatalog.cs` | Chỉ kích hoạt nếu thiếu `SInt`/`USInt`/`UInt`/`UDInt` | G2.3: Cả `PlcDataType` và `PlcInstructionCatalog` đều đã có đủ `SInt`, `USInt`, `UInt`, `UDInt` | **KHÔNG kích hoạt** |

#### E. API Public phát sinh ngoài hợp đồng ban đầu v1.1 (Đăng ký bổ sung tại `v1.2` — đã xác nhận)

Toàn bộ các thành viên `public` phát sinh trong quá trình triển khai B1–B6 (tương thích ngược 100%, không phá vỡ chữ ký cũ):

| STT | Tệp (trong Allowlist §8.3) | Thành viên `public` mới / mở rộng | Mục đích & Lý do kỹ thuật |
|---|---|---|---|
| 1 | `WiringSim.Core/Models/Plc/PlcCompilerAndRuntime.cs` | `PlcRuntimeEngine.OnAfterNetworkExecuted` (`Action<int>?`, mặc định `null`) | Hook tùy chọn 0-alloc gọi ngay sau mỗi Network OB1 trong Pha 2 (`_callDepth == 0`), cho phép kiểm chứng trực tiếp trạng thái giữa vòng quét của `PII`, `PIQ`, `PhysicalDq` và `:P` (`S01`, `S02`, `S03`, `S26`). |
| 2 | `WiringSim.Core/Models/Plc/PlcScanScheduler.cs` | `PlcScanScheduler.MaxSingleScanDeltaMs` (`public const long = 60_000`) | Công khai hằng số biên trên 60 s cho 1 vòng quét đơn của `AdvanceForScan(long)`. |
| 3 | `WiringSim.Core/Models/Plc/PlcScanScheduler.cs` | `PlcScanScheduler.FractionalRemainderMs` (`public double => _fractionalRemainderMs`) | Thuộc tính chỉ-đọc công khai phần dư mili-giây chưa đủ 1 chu kỳ cố định trong `StepFixedCycles`, phục vụ kiểm chứng `S22` và chẩn đoán. |
| 4 | `WiringSim.Core/Models/Plc/PlcCompilerAndRuntime.cs` | `PlcTimerDbState`: `StartVirtualTimeMs` (`long`), `AccumulatedMs` (`long`), `LastEvaluatedTimeMs` (`long`), `HasStarted` (`bool`) | Lưu mốc thời gian ảo cho lõi IEC Timer `on-call` (`REQ-03`, `BH-11..15`), đã mô tả khái niệm ở §1 nhưng đăng ký tường minh chữ ký tại `v1.2`. |
| 5 | `WiringSim.Core/Models/Plc/PlcValueAndOperandResolver.cs` | `ResolvedOperand.Invalid(string raw, string error, string? diagnosticCode = null)` | Mở rộng tham số mặc định ở cuối `string? diagnosticCode = null` (tương thích ngược 100% lời gọi 2 tham số cũ) để gắn mã `E-DB-001`/`E-DB-002`/`E-OP-001`. |

#### F. Hành vi gia cố nội bộ Đợt 2 & Ổn định `v1.3` (`API-F1`..`API-F7`)

| Mã | Tệp (trong Allowlist §8.3) | Hành vi gia cố | Ghi chú & Truy vết |
|---|---|---|---|
| `API-F1` | `WiringSim.Core/Models/Plc/PlcRuntimeEngine.Extended.cs` | Đồng bộ đọc/ghi trường `String` và `DTL` của Optimized Global DB trực tiếp vào `_optimizedDbSlots` trong `ReadStringOperand`, `WriteStringOperand`, `TryReadDtlOperand`, `WriteDtlOperand` (ghi `LastErrorCode = 0x8205` nếu slot không tồn tại). | Chủ dự án xác nhận giữ nhánh này kèm ghi nhận `DEV-06`. |
| `API-F2` | `WiringSim.Core/Models/Plc/PlcCompilerAndRuntime.cs` | `ReadWatchFormatted` và `TryModifyFromWatch` gọi `EnsureOperandCacheValid(program)` trước khi đọc/ghi để `_optimizedDbSlots` được khởi tạo đúng `InitialValue` ngay cả trước vòng quét đầu tiên. | Đường lạnh (Watch Table), không ảnh hưởng Zero-GC đường nóng. |
| `API-F3` | `WiringSim.Core/Models/Plc/PlcLadderModels.cs` | `ComputeTagAndSysClkSignature()` đưa thêm `fld.ByteOffset` và `fld.BitOffset` vào chữ ký băm để tự vô hiệu hóa `_operandCache` khi đổi offset thủ công trên Non-optimized DB. | Chỉ chạy khi cấu trúc/chương trình thay đổi, không gọi mỗi scan. |
| `API-F4` | `WiringSim.Core/Models/Plc/PlcValueAndOperandResolver.cs` | `BuildSlicedOperand(...)` kiểm tra bổ sung `IsOptimized == true` trên DB mục tiêu của Tag gốc và phát `E-DB-001` khi dùng Tag Slice (VD: `"DbTag".%X0`) trỏ vào offset của Optimized DB. | Bảo đảm nhất quán `BH-20` cho cả truy cập trực tiếp lẫn qua Tag Slice. |
| `API-F5` | `WiringSim.Core/Models/Plc/PlcValueAndOperandResolver.cs`, `PlcCompilerAndRuntime.cs` | Siết chặt phạm vi `E-DB-002`: chỉ phát khi (a) DB đã khai báo thiếu trường/thành viên hoặc (b) tên symbolic `"UnknownDB".Field` không khớp DB/Tag nào; địa chỉ `%DBn` sai cú pháp/vượt biên dùng `E-OP-001` lúc biên dịch nhưng vẫn được `IsDbAccessError` bắt lỗi `0x8205` lúc chạy. Bổ sung tra cứu `FindDataBlockByName` ở bước 5C. | Chốt chặn bảo vệ 100% 87 test nền cũ (`BH-21`). |
| `API-F6` | `WiringSim.Core/Models/Plc/PlcGraphCompiler.cs` | Gắn mã `E-OP-001` cho lỗi sai kiểu Timer DB trên `CoilRT`/`CoilPT` (`CheckTimerDbType`) và lỗi biểu thức `CALCULATE`, bảo toàn nguyên từng ký tự thông điệp cũ. | Hoàn thiện độ phủ `BH-24`. |
| `API-F7` | `WiringSim.Core/Models/Plc/PlcLadderModels.cs`, `PlcDataBlockModels.cs`, `PlcCompilerAndRuntime.cs`, `WiringSim.Tests/PlcS71200FidelityP0Tests.cs` | Loại bỏ bộ đếm tĩnh toàn tiến trình `PlcModelMutationCounter`, thay bằng `internal int MutationVersion` cục bộ trên `PlcTagEntry`/`PlcDbField`/`PlcDataBlock` và dấu băm 0-alloc `PlcProgramModel.ComputeLocalMutationStamp()` (không thêm back-reference `owner`, không đổi bất kỳ chữ ký `public` nào) để khóa hiệu lực `_operandCache` theo **từng `PlcProgramModel`**. Chỉnh sửa `DraftProgram` không còn làm mất hiệu lực cache của `LoadedProgram` đang chạy. Kiểm thử `S30` nâng warm-up `10 → 50` scan, cô lập `[Collection("PlcFidelityZeroGcIsolated", DisableParallelization = true)]` và gộp xác minh cách ly `DraftProgram` vs `LoadedProgram` ngay trong `S30` theo **PA-1a** (giữ nguyên mốc nền `122/122`). | Khắc phục triệt để nguyên nhân kép `H2 + H1` gây flake `S30` (`1048 B`, 1/7 lượt chạy trên clone sạch); đã xác minh `10/10` lượt chạy liên tiếp đạt `0 B` (`v1.3`). |

*(Danh sách File Allowlist chính thức cuối cùng đã khóa nằm tại **§8.3**.)*

---

## 5. Ma trận kiểm thử bắt buộc (`S01`..`S30`)

Toàn bộ **30 kịch bản** (`35` xUnit cases thực tế: `29` `[Fact]` + `S28` `[Theory]` 6 kiểu nguyên) dưới đây bắt buộc đạt **100% Passed** trong tệp mới `WiringSim.Tests/PlcS71200FidelityP0Tests.cs`, đồng thời giữ xanh **100% mốc nền kiểm thử hiện hành** quy định tại [00_PROJECT_INVARIANTS.md §5](./00_PROJECT_INVARIANTS.md) (**30 kịch bản S = 35 xUnit cases; mốc nền dự kiến sau merge: `87 → 122`**) và biên dịch toàn Solution đạt **0 Error, 0 C# Warning**:

| Mã Test | Nhóm | Kịch bản đầu vào (Given / When) | Kết quả kỳ vọng (Then) |
|---|---|---|---|
| `S01` | `PII/PIQ` | Bật `PhysicalDi[0] = true`, chạy 1 vòng quét `NO(%I0.0) -> Coil(%Q0.0)`; kiểm tra `ProcessImageInputs` và `ProcessImageOutputs`. | `PII` giữ snapshot đầu vòng quét cho đến hết Pha 2; `PhysicalDq[0]` chỉ đổi ở Pha 3. |
| `S02` | `:P` Input | Đặt `PhysicalDi[0] = false` trước Pha 1; đổi `PhysicalDi[0] = true` giữa Pha 2 (giữa NW1 và NW2 qua hook/trình tự); NW2 đọc `%I0.0` và `%I0.0:P`. | `%I0.0` trả `false` (từ `PII`), `%I0.0:P` trả `true` (từ `PhysicalDi`) và `PII` không bị thay đổi. |
| `S03` | `:P` Output | NW1 ghi `%Q0.0:P = true`, NW2 đọc `PhysicalDq[0]` ngay trong Pha 2; `%Q0.1` ghi thường. | `PhysicalDq[0] == true` ngay trong Pha 2 và `PIQ` bit 0 == `1`; `PhysicalDq[1]` chưa xả trước Pha 3. |
| `S04` | `:P` Invalid | Biên dịch chương trình đọc `%Q0.0:P` trên tiếp điểm và ghi `%I0.0:P` trên cuộn dây. | `Compile` thất bại; cả hai chẩn đoán mang mã `E-OP-001`. |
| `S05` | `EN/ENO` | Khối `ADD` và `MOVE` có `OUT = %MW10` đang mang giá trị `123`; chạy vòng quét với `EN = 0`. | Khối không thực thi, `%MW10` giữ nguyên `123`, `ENO == false`, cuộn dây nối sau `ENO` tắt. |
| `S06` | `EN/ENO` | Khối `DIV` (`Int`) với `EN = 1`, `IN1 = 100`, `IN2 = 0`, `OUT = %MW10` đang mang giá trị `77`. | `ENO == false`, `LastErrorCode == 0x8201`, `%MW10` giữ nguyên `77` (theo `[VERIFY-01]` A), nhánh sau `ENO` không chạy. |
| `S07` | `EN/ENO` | Khối `ADD` (`Int`) với `EN = 1`, `IN1 = 30000`, `IN2 = 10000`, `OUT = %MW10` đang bằng `55`; và `SUB` (`Int`) `-30000 - 10000`. | Tràn `Int` → `ENO == false`, `LastErrorCode == 0x8203`, `%MW10` giữ nguyên `55`. |
| `S08` | `EN/ENO` | Khối `MOVE` có `EN = 1`, truy cập trường/offset DB không hợp lệ tại runtime; `OUT = %MW12` đang bằng `88`. | `ENO == false`, `%MW12` giữ nguyên `88`, `LastErrorCode == 0x8205`, CPU không dừng. |
| `S09` | `Scheduler` | Chạy `PlcScanScheduler.StepFixedCycles` 20 vòng quét `50 ms` trên 2 phiên `PlcRuntimeEngine` độc lập. | `VirtualTimeMs == 1000`, `ScanCount == 20`, toàn bộ bit/word/timer/counter khớp bit-exact 100%. |
| `S10` | `Timer on-call` | `TON` (`PT = T#500ms`) bắt đầu ở `t = 0 ms`; bị `JMP` bỏ qua không gọi trong 400 ms, rồi gọi lại ở `t = 500 ms`. | Tại `t = 500 ms`, `ET == T#500ms` và `Q == true` (tính theo mốc thời gian ảo). |
| `S11` | `TON` | `TON` (`PT = T#300ms`): sườn lên `IN: 0 -> 1`, tích lũy nhiều scan, đạt `PT`, đổi động `PT`, rồi hạ `IN = 0`. | Khớp `[VERIFY-02]` A; đạt `300 ms` bật `Q = 1`; hạ `IN = 0` lập tức xóa `ET = 0, Q = 0`. |
| `S12` | `TOF` | `TOF` (`PT = T#300ms`): `IN = 1` → `IN = 0` (đếm 150 ms) → bật lại `IN = 1` → hạ `IN = 0` đủ 300 ms. | Bật lại `IN = 1` xóa `ET = 0`, giữ `Q = 1`; sau `300 ms` tắt thì `Q = 0, ET = 300 ms`. |
| `S13` | `TP` | `TP` (`PT = T#300ms`): kích xung `IN: 0 -> 1`, hạ `IN = 0` ở 100 ms, đổi `PT` sang `T#1s` giữa xung, kiểm tra đúng lượt gọi `t = 300 ms` khi `IN = 0` và kịch bản khác khi `IN = 1`. | Giữ `Q = 1` trọn `300 ms`; đúng lượt hết xung: nếu `IN = 0` thì reset ngay `ET = 0`, nếu `IN = 1` giữ `ET = 300 ms` đến khi `IN = 0` (`[VERIFY-03]` A). |
| `S14` | `TONR` | `TONR` (`PT = T#500ms`): `IN = 1` 200 ms → `IN = 0` 200 ms → `IN = 1` 300 ms → kích `R = 1` khi `IN = 1`. | Giữ `ET = 200 ms` khi `IN = 0`; bật `Q = 1` ở tổng 500 ms chạy; `R = 1` lập tức xóa `ET = 0, Q = 0`. |
| `S15` | `CTU` | `CTU` (`Int`, `PV = 3`): giữ `CU = 1` 3 scan, tạo 3 sườn lên, kích `R = 1` đồng thời `CU` lên, và đếm tại `CV = 32767`. | Chỉ tăng theo sườn lên; `R = 1` reset `CV = 0` ưu tiên hơn `CU`; kẹp ở `32767`. |
| `S16` | `CTD` | `CTD` (`UInt`, `PV = 2`): `LD = 1` (`CV = 2`), tạo 3 sườn lên `CD`, kích `LD = 1` đồng thời `CD` lên. | Giảm `2 -> 1 -> 0` rồi kẹp ở `0` (`QD = 1`); `LD = 1` ưu tiên hơn `CD`. |
| `S17` | `CTUD` | `CTUD` (`SInt`, `PV = 2`): sườn lên `CU` & `CD` đồng thời, kẹp `-128..127`, và `R = 1` đồng thời `LD = 1`. | `CU` + `CD` đồng thời không đổi `CV`; kẹp `-128..127`; `R = 1 && LD = 1` → `CV = 0` (`[VERIFY-04]` A). |
| `S18` | `Optimized DB` | Tạo DB mới `CreateDataBlock(10, "MotorDB")` (mặc định `IsOptimized = true`), thêm trường `Speed (Int)` và `Run (Bool)`; chạy đọc/ghi biểu tượng + JSON round-trip. | `IsOptimized == true`; đọc/ghi `"MotorDB".Speed` & `"MotorDB".Run` chính xác; JSON round-trip bảo toàn toàn vẹn. |
| `S19` | `E-DB-001` | Truy cập `%DB10.DBW0` / `%DB10.DBX0.0` trên `MotorDB` (`IsOptimized = true`) vs `%DB11.DBW0` trên `LegacyDB` (`IsOptimized = false`). | `DB10` lỗi biên dịch `E-DB-001`; `DB11` biên dịch thành công và đọc/ghi offset bình thường. |
| `S20` | `E-DB-002 / E-DB-003` | (a) Truy cập `"MotorDB".MissingField`; (b) Trùng số `DB10` giữa hai DB hoặc trùng Instance DB Timer. | (a) Lỗi `E-DB-002`; (b) Lỗi `E-DB-003`. |
| `S21` | `E-CPU-001` & Legacy | (a) `SystemMemoryByte == ClockMemoryByte` hoặc `MaxCycleTimeMs = 9999`; (b) Nạp JSON v1/v2 cũ không có `DataBlocks`. | (a) Lỗi `E-CPU-001`; (b) JSON cũ tương thích 100% Non-optimized. |
| `S22` | `Single Clock (P1)` | Gọi `Scheduler.StepFixedCycles(rt, prog, 0.175)` (175 ms với `FixedCycleMs = 50`) rồi gọi tiếp `0.075` (tổng 250 ms). | Lượt 1 chạy đúng 3 scan (`150 ms`, dư `25 ms`), lượt 2 chạy thêm 2 scan (tổng `250 ms`, `ScanCount == 5`); `VirtualTimeMs` chỉ tăng 1 điểm duy nhất, Clock Memory `MB0` khớp pha đồng hồ ảo. |
| `S23` | `Timer Same-Scan` | Gọi cùng 1 Timer (`TON` hoặc `TP`) 2 lần trong cùng 1 vòng quét (cùng `VirtualTimeMs`) qua 2 lệnh `CALL FC` hoặc 2 nhánh. | Lần gọi thứ 2 tại cùng `VirtualTimeMs` không làm tăng gấp đôi `ET`. |
| `S24` | `EN/ENO Math+Calc` | Kiểm tra `MOD` chia `0` (`Real`/`Int`), `CALCULATE` chia `0` / tràn biên, và `CONVERT` tràn kiểu (`DInt 40000 -> Int`) với `OUT` đang mang giá trị khác `0`. | Mọi trường hợp lỗi đều đặt `ENO = false` và **giữ nguyên `OUT` cũ** (`[VERIFY-01]` A). |
| `S25` | `Slice TIA Portal` | Đọc/ghi `%MW20.%X0`, `%MW20.%X15`, `%MD24.%B3`, `%MD24.%W1` song song `%MW20.x0`; thử Slice vượt biên `%MB20.%X8`. | Cú pháp `.%X`/`.%B`/`.%W` hoạt động bit-exact như `.x`/`.b`/`.w`; vượt biên báo lỗi `E-OP-001`. |
| `S26` | `:P` Word & Force | Ghi `%QB0:P = 16#05` và đọc `%IW64:P` khi Force Table đang ép `%I0.0:P = TRUE` và `%Q0.0:P = FALSE`. | Force Table luôn thắng cả đọc/ghi `:P`; `%QB0:P` chỉ xả byte 0 ra `PhysicalDq[0..7]` không ảnh hưởng `PhysicalDq[8..9]`. |
| `S27` | `DB Retain/Init` | Optimized DB có trường `BatchCount (Int, Retain=true, InitialValue="1")` và `TempStep (Int, Retain=false, InitialValue="5")`; ghi `BatchCount=9`, `TempStep=99`, sau đó chuyển `STOP → RUN`. | Sau `STOP → RUN`: `BatchCount == 9` (giữ Retain), `TempStep == 5` (khôi phục `InitialValue`, theo `[VERIFY-10]` A). |
| `S28` | `Counter DataTypes` | Kiểm tra đủ 6 kiểu nguyên `SInt`, `USInt`, `Int`, `UInt`, `DInt`, `UDInt` trên `CTU`/`CTD`/`CTUD` ở cả biên dưới và biên trên. | Mọi kiểu chặn ngưỡng chính xác tại `MinBound..MaxBound`, không tràn số âm/dương. |
| `S29` | `PlcDiagnostic Compat` | Tạo `new PlcDiagnostic(true, 1, "n1", "msg")` (4 tham số cũ) và `new PlcDiagnostic(true, 1, "n1", "msg", PlcDiagnosticCodes.DbOptimizedAbsoluteAccess)` (5 tham số). | Cả hai biên dịch và hoạt động bình thường; `Code` mặc định là `null` với constructor 4 tham số. |
| `S30` | `Zero-GC Hot Path` | Warm-up (50 scan) rồi chạy 1.000 vòng quét `ExecuteScanCycle` với `CollectLiveOverlay = false` trên mạch có Timer, Counter, Math, `:P` và đọc/ghi Optimized DB (`P1b`), đồng thời sửa một `DraftProgram` độc lập giữa vòng đo (`PA-1a`, cô lập song song). | Tổng cấp phát bộ nhớ trên luồng hiện tại (`GC.GetAllocatedBytesForCurrentThread()`) đạt ngân sách Zero-GC (**0 B / scan** sau warm-up); `DraftProgram` đổi không làm vô hiệu cache của `LoadedProgram`. |

---

## 6. Danh sách điểm xác nhận (`[VERIFY-01]`..`[VERIFY-11]`)

- **`[VERIFY-01]` Hành vi `OUT` khi `EN = 1` nhưng chia `0` (`DIV`/`MOD`) hoặc tràn số (`ADD`/`SUB`/`MUL`/`INC`/`DEC`/`CONVERT`/`CALCULATE`):**
  - *Phương án A (Đề xuất):* Giữ nguyên giá trị `OUT` cũ cho cả tràn số lẫn chia `0`, đặt `ENO = false`. (Đã xác minh tương thích 100% với `CoreWave1RegressionTests.cs:156` và `PlcScanCycleAlgorithmTests.cs:495-497`.)
  - *Quyết định:* **`[x] Phương án A (Đã chốt)`**

- **`[VERIFY-02]` Giá trị `ET` của `TON` ngay trên vòng quét sườn lên đầu tiên (`IN: 0 -> 1`):**
  - *Phương án A (Đề xuất):* Chốt `StartVirtualTimeMs = nowMs - deltaMs` trên sườn lên `IN: 0 -> 1` (bảo toàn 100% `PlcScanCycleAlgorithmTests.cs:266-271` assert `0.30 + 0.45 + 0.25 == 1000 ms`), mọi lượt gọi tiếp theo tính thuần `on-call` theo `nowMs - StartVirtualTimeMs`; riêng `TOF` và `TP` chốt `StartVirtualTimeMs = nowMs` (`ET = 0` ở vòng kích hoạt đầu).
  - *Quyết định:* **`[x] Phương án A (Đã chốt)`**

- **`[VERIFY-03]` Thời điểm reset `ET` của `TP` khi kết thúc xung `PT`:**
  - *Phương án A (Đề xuất):* Tại đúng lượt gọi hết xung (`elapsedMs >= LatchedPresetMs`): đặt `Q = false, PulseActive = false`; nếu `IN == false` reset ngay `ET = 0`, nếu `IN == true` giữ `ET = LatchedPresetMs` đến khi `IN == false`. (Tương thích 100% `PlcScanCycleAlgorithmTests.cs:364-369`.)
  - *Quyết định:* **`[x] Phương án A (Đã chốt)`**

- **`[VERIFY-04]` Thứ tự ưu tiên `R` vs `LD` khi đồng thời bằng `1` trên `CTUD`:**
  - *Phương án A (Đề xuất):* `R` ưu tiên hơn `LD` (`CV := 0`, `QD = 1`, `QU = (0 >= PV)`), chuẩn Siemens S7-1200.
  - *Quyết định:* **`[x] Phương án A (Đã chốt)`**

- **`[VERIFY-05]` Optimized DB mặc định cho DB mới vs tương thích ngược JSON cũ & Instance DB:**
  - *Phương án A (Đề xuất):* DB tạo mới qua `CreateDataBlock` mặc định `IsOptimized = true`; DB cũ chưa khai báo trong `DataBlocks` giữ `Non-optimized` (`IsOptimized = false`); Instance DB luôn cho phép truy cập biểu tượng (`"T1".Q`, `%DB1.ET`) và chỉ phát `E-DB-001` khi truy cập offset tuyệt đối vào DB có `IsOptimized = true`.
  - *Quyết định:* **`[x] Phương án A (Đã chốt)`**

- **`[VERIFY-06]` Ghi tức thời `%Q...:P` cập nhật đồng thời `PIQ` + `PhysicalDq`:**
  - *Phương án A (Đề xuất):* Cập nhật đồng thời cả `PIQ` (`_imageQ`) và `PhysicalDq` ngay lập tức để Pha 3 không ghi đè ngược.
  - *Quyết định:* **`[x] Phương án A (Đã chốt)`**

- **`[VERIFY-07]` Đơn vị đồng hồ ảo của `PlcScanScheduler`:**
  - *Phương án A (Đề xuất):* `long VirtualTimeMs` (độ phân giải `1 ms`, khớp chuẩn kiểu `Time` IEC 61131-3) — *xác nhận phụ qua cổng G3 tại §8.2*.
  - *Quyết định:* **`[x] Phương án A (Đã chốt — đã xác nhận phụ tại §8.2)`**

- **`[VERIFY-08]` Mở rộng `PlcDiagnostic` thêm `string? Code = null` & Allowlist có điều kiện:**
  - *Phương án A (Đề xuất):* Thêm tham số mặc định ở cuối `string? Code = null` trên `record PlcDiagnostic`, không bắt buộc viết `Deconstruct` 4 tham số thủ công nếu G2.4 không có vị trí deconstruct/equality — *xác nhận phụ qua cổng G2 tại §8.1*.
  - *Quyết định:* **`[x] Phương án A (Đã chốt — đã xác nhận phụ tại §8.1)`**

- **`[VERIFY-09]` Chiến lược lưu trữ Optimized DB tại runtime (P1b):**
  - *Phương án A (Đề xuất):* Cấp phát mảng slot phẳng `PlcValue[]` đánh chỉ số nguyên (`OptimizedFieldIndex`) phân giải sẵn trong `ResolvedOperand` để đạt 0 B cấp phát trong vòng quét.
  - *Quyết định:* **`[x] Phương án A (Đã chốt)`**

- **`[VERIFY-10]` Hành vi `Retain` & `InitialValue` của Optimized DB khi chuyển `STOP → RUN`:**
  - *Phương án A (Đề xuất):* Trường `Retain = true` giữ giá trị hiện tại; trường `Retain = false` khôi phục `InitialValue` (hoặc `0`/`false`/`""` nếu rỗng).
  - *Quyết định:* **`[x] Phương án A (Đã chốt)`**

- **`[VERIFY-11]` Hành vi `PlcRuntimeEngine.ResetAllMemory()` đối với các slot Optimized Global DB:**
  - *Phương án A (Đề xuất):* `ResetAllMemory()` xóa sạch toàn bộ slot Optimized DB về `0`/`false`/`""`, **bỏ qua** `InitialValue` và `Retain`, đồng thời gọi `Scheduler.Reset()` (khớp `BH-28`, tách biệt rõ với `ApplyStartupMemoryClear` khi `STOP → RUN` tại `[VERIFY-10]` A).
  - *Quyết định:* **`[x] Phương án A (Đã chốt — Chủ dự án — 2026-12-06)`**

---

## 7. Bảng ký chốt chủ dự án & Cổng kiểm duyệt (`G1..G4`)

### 7.1. Bảng ký chốt `[VERIFY-01]`..`[VERIFY-11]`

| Mã | Phương án chốt | Người chốt | Ngày chốt | Ghi chú |
|---|---|---|---|---|
| `[VERIFY-01]` | `A (Đã chốt)` | Chủ dự án | 2026-12-05 | Giữ nguyên `OUT` cũ khi chia 0 & tràn số, `ENO = false` |
| `[VERIFY-02]` | `A (Đã chốt)` | Chủ dự án | 2026-12-05 | `TON` sườn lên `StartVirtualTimeMs = nowMs - deltaMs` (bảo toàn test cũ); `TOF`/`TP` `ET = 0` vòng đầu |
| `[VERIFY-03]` | `A (Đã chốt)` | Chủ dự án | 2026-12-05 | `TP` reset ngay `ET = 0` tại lượt gọi hết xung nếu `IN == false` |
| `[VERIFY-04]` | `A (Đã chốt)` | Chủ dự án | 2026-12-05 | `CTUD`: `R` ưu tiên hơn `LD` (`CV := 0`) |
| `[VERIFY-05]` | `A (Đã chốt)` | Chủ dự án | 2026-12-05 | DB mới `IsOptimized = true`; DB legacy không khai báo giữ `Non-optimized` |
| `[VERIFY-06]` | `A (Đã chốt)` | Chủ dự án | 2026-12-05 | `%Q...:P` cập nhật đồng thời `PIQ` + `PhysicalDq` |
| `[VERIFY-07]` | `A (Đã chốt)` | Chủ dự án | 2026-12-05 | Chốt phụ tại §8.2: G3 có 0 test sub-ms/lẻ ms → chốt `long VirtualTimeMs` (1 ms) |
| `[VERIFY-08]` | `A (Đã chốt)` | Chủ dự án | 2026-12-05 | Chốt phụ tại §8.1: G2.4 có 0 deconstruct/equality → giữ record 5 tham số có mặc định `Code = null` |
| `[VERIFY-09]` | `A (Đã chốt)` | Chủ dự án | 2026-12-05 | Lưu trữ Optimized DB bằng mảng slot tĩnh `PlcValue[]` Zero-GC (P1b) |
| `[VERIFY-10]` | `A (Đã chốt)` | Chủ dự án | 2026-12-05 | `STOP → RUN`: giữ `Retain = true`, khôi phục `InitialValue` cho `Retain = false` |
| `[VERIFY-11]` | `A (Đã chốt)` | Chủ dự án | 2026-12-06 | `ResetAllMemory()` xóa sạch toàn bộ slot về `0`/`false`/`""`, bỏ qua `InitialValue`/`Retain`, gọi `Scheduler.Reset()` (ghi nhận `DEV-07`) |

### 7.2. Trạng thái cổng kiểm duyệt (`G1..G4`)

- `[x] G1` — Chủ dự án đã phê duyệt Phương án A cho toàn bộ 11 mục `[VERIFY-01]`..`[VERIFY-11]` (`2026-12-05` / `2026-12-06`).
- `[x] G2` — Đã hoàn tất grep/kiểm chứng mã nguồn thật cho `G2.1`, `G2.2`, `G2.3`, `G2.4` (§8.1).
- `[x] G3` — Đã rà soát toàn bộ 10 tệp kiểm thử nền / 87 Unit Tests (126 lời gọi `ExecuteScanCycle`), xác nhận **0** bước sub-ms và **0** bước lẻ ms (§8.2).
- `[x] G4` — `File Allowlist` chính thức đã khóa (§8.3); đặc tả đã hoàn tất triển khai và chuyển trạng thái **`IMPLEMENTED`**.

### 7.3. Khối ký xác nhận hoàn tất đặc tả (`v1.2` / `v1.3 IMPLEMENTED`)

| Hạng mục xác nhận | Trạng thái | Người xác nhận | Ngày xác nhận |
|---|---|---|---|
| Phê duyệt `[VERIFY-11]` Phương án A (`ResetAllMemory` xóa sạch slot, bỏ qua `InitialValue`/`Retain`, gọi `Scheduler.Reset()`) | `[x] Đã xác nhận` | Chủ dự án | 2026-12-06 |
| Phê duyệt đăng ký 5 API public bổ sung §4.2.E và 6 hành vi gia cố §4.2.F (`API-F1`..`API-F6`) | `[x] Đã xác nhận` | Chủ dự án | 2026-12-06 |
| Phê duyệt giữ nhánh đồng bộ `String`/`DTL` (`API-F1`) kèm sổ lệch chuẩn `DEV-06`, `DEV-07` | `[x] Đã xác nhận` | Chủ dự án | 2026-12-06 |
| Xác nhận nghiệm thu `122/122` xUnit cases (`87` nền cũ + `35` từ `30` kịch bản `S01..S30`), `0 Error / 0 Warning`, `S30 = 0 B/scan` | `[x] Đạt 100%` | Chủ dự án / Kỹ sư triển khai | 2026-12-06 |
| Phê duyệt bản vá `v1.3`: `API-F7` (cách ly cache theo từng model, xóa `PlcModelMutationCounter`, chọn **PA-1a** giữ nguyên `122/122`), hiệu chỉnh §8.2 và bổ sung `DEV-08` | `[x] Đã xác nhận` | Chủ dự án | 2026-12-06 |

---

## 8. Kết quả cổng G2/G3 & File Allowlist chính thức

### 8.1. Bảng kết quả grep Cổng G2 (`G2.1`..`G2.4`)

| Cổng | Hạng mục kiểm chứng | Bằng chứng trực tiếp từ mã nguồn | Kết luận & Tác động Allowlist |
|---|---|---|---|
| `G2.1` | `WiringSim.Core/Models/Plc/PlcProgramSerializer.cs` dùng auto-serialize hay DTO/context thủ công? | Dòng 37–89 dùng trực tiếp `JsonSerializer.Serialize(snapshot, ...)` và `JsonSerializer.Deserialize<PlcProgramModel>(json, ...)` với reflection auto-serialization (`PropertyNameCaseInsensitive = true`, `DefaultIgnoreCondition = WhenWritingNull`, `JsonStringEnumConverter(allowIntegerValues: true)`). Không có manual DTO hay `JsonSerializerContext`. | **KHÔNG kích hoạt** `PlcProgramSerializer.cs` vào Allowlist (`PlcProgramModel.DataBlocks` tự động serialize/deserialize). |
| `G2.2` | Vị trí phân tích cú pháp `:P` và Slice (`.%X` / `.x`) trong `WiringSim.Core/Models/Plc` | Không tồn tại tệp riêng `PlcAddressHelper.cs`. Lớp `PlcAddressHelper` nằm trong `PlcLadderModels.cs` (dòng 57, 60); phân tích đầy đủ `:P` và Slice nằm trong `PlcValueAndOperandResolver.cs` (dòng 496, 499, 735, 808–925, 1216–1390). Cả 2 tệp đều đã nằm trong Allowlist cơ sở. | **KHÔNG kích hoạt thêm** `PlcAddressHelper.cs`. |
| `G2.3` | `enum PlcDataType` và `PlcInstructionCatalog` đã có đủ `SInt`, `USInt`, `UInt`, `UDInt` chưa? | `PlcValueAndOperandResolver.cs:10-30` đã có đủ `SInt = 4`, `USInt = 5`, `Int = 6`, `UInt = 7`, `DInt = 8`, `UDInt = 9`. `PlcInstructionCatalog.cs:345-368` (`GetSupportedDataTypesForInstruction`) đã có đủ `SInt`, `USInt`, `UInt`, `UDInt` cho Counter, Math, Convert, Calculate và mặc định. | **KHÔNG kích hoạt** `PlcInstructionCatalog.cs`; không cần mở rộng `enum PlcDataType`. |
| `G2.4` | Toàn bộ Solution có `Deconstruct` 4 biến hoặc so sánh equality trên `PlcDiagnostic` không? | Quét 100% mã nguồn `.cs` (loại trừ `bin/`/`obj/`): tìm thấy **62 vị trí** tham chiếu `PlcDiagnostic` / `.Diagnostics` trên 5 project. **0 vị trí** dùng phân rã 4 biến (`Deconstruct` / `var (a, b, c, d) = ...`) và **0 vị trí** so sánh equality giữa hai `PlcDiagnostic`. Mọi caller chỉ đọc thuộc tính `d.IsError`, `d.NetworkNumber`, `d.NodeId`, `d.Message`. | Chốt phụ `[VERIFY-08]`: dùng `public sealed record PlcDiagnostic(bool IsError, int NetworkNumber, string? NodeId, string Message, string? Code = null);` — **không cần** viết overload `Deconstruct` 4 tham số thủ công. |

### 8.2. Kết quả audit Cổng G3 (`ExecuteScanCycle` trong toàn bộ 87 Unit Tests)

- **Phạm vi quét:** Toàn bộ **10 tệp kiểm thử nền (87 Unit Tests)** trong `WiringSim.Tests` (`CoreWave1RegressionTests.cs`, `CoreWave2RegressionTests.cs`, `CoreWave3RegressionTests.cs`, `CoreWave4PerformanceTests.cs`, `CrossPlatformSyncTests.cs`, `PlcBranchAndLayoutTests.cs`, `PlcGraphAndPinSchemaTests.cs`, `PlcMigrationAndSerializationTests.cs`, `PlcScanCycleAlgorithmTests.cs`, `UiWavesVerificationTests.cs`).
- **Tổng số lời gọi `ExecuteScanCycle(...)`:** **126 lời gọi** trong 10 tệp nền (`124` trong 8 tệp lõi + `2` trong `UiWavesVerificationTests.cs` + `0` trong `PlcBranchAndLayoutTests.cs` gồm `9 [Fact]`). *(Quét bổ sung trên tệp mới `PlcS71200FidelityP0Tests.cs` ở `v1.2`: toàn bộ lời gọi dùng `long` nguyên ms hoặc `double` nguyên ms, `0` sub-ms, `0` lẻ ms.)*
- **Tập giá trị `deltaSeconds` thực tế được truyền:**
  - `0.02` (`20 ms`), `0.05` (`50 ms`), `0.1` (`100 ms`), `0.2` (`200 ms`), `0.25` (`250 ms`), `0.30` (`300 ms`), `0.4` (`400 ms`), `0.45` (`450 ms`), `0.5` (`500 ms`), `0.6` (`600 ms`), `1.0` (`1000 ms`), `1.5` (`1500 ms`), `2.5` (`2500 ms`).
  - Tại `UiWavesVerificationTests.cs:647-650`, helper `Scan(int count = 1, double dt = 0.05)` luôn được gọi với giá trị mặc định `dt = 0.05` (`50 ms`).
- **Số lời gọi sub-ms (`deltaSeconds < 0.001`):** **`0`**.
- **Số lời gọi lẻ ms (`deltaSeconds * 1000` không nguyên):** **`0`**.
- **Kết luận G3 (Chốt phụ `[VERIFY-07]`):** Đạt chuẩn tuyệt đối cho đơn vị đồng hồ ảo **`long VirtualTimeMs` (1 ms)**. Đủ điều kiện bật **`Status: APPROVED`**.

### 8.3. File Allowlist chính thức cuối cùng (Đã khóa sau cổng G2/G3)

> **Khóa Allowlist (`10` tệp — `3 CREATE`, `7 MODIFY`):** Khi triển khai `FEAT-001`, tuyệt đối chỉ được phép tạo mới hoặc chỉnh sửa đúng 10 tệp sau:

| STT | Thao tác | Đường dẫn tương đối từ gốc dự án | Mục đích thay đổi |
|---|---|---|---|
| 1 | `CREATE` | `WiringSim.Core/Models/Plc/PlcScanScheduler.cs` | Bộ lập lịch thời gian ảo xác định `PlcScanScheduler` (P1 — `long VirtualTimeMs`) |
| 2 | `CREATE` | `WiringSim.Core/Models/Plc/PlcDataBlockModels.cs` | Mô hình `PlcDataBlockKind`, `PlcDbField`, `PlcDataBlock` (mặc định `IsOptimized = true`) |
| 3 | `MODIFY` | `WiringSim.Core/Models/Plc/PlcLadderModels.cs` | `PlcDiagnosticCodes`, tham số `Code = null` trên `PlcDiagnostic`, `DataBlocks` & helper trên `PlcProgramModel`, hỗ trợ chuẩn hóa Slice `.%X`/`.%B`/`.%W` trong `PlcAddressHelper` |
| 4 | `MODIFY` | `WiringSim.Core/Models/Plc/PlcValueAndOperandResolver.cs` | Phân giải Optimized Global DB (`OptimizedFieldIndex`), Slice TIA Portal `.%X`/`.%B`/`.%W`, gắn `DiagnosticCode` cho `E-DB-001`, `E-DB-002`, `E-OP-001` |
| 5 | `MODIFY` | `WiringSim.Core/Models/Plc/PlcGraphCompiler.cs` | Phát sinh mã chẩn đoán `E-DB-001`, `E-DB-002`, `E-DB-003`, `E-CPU-001`, `E-OP-001` trong `CompileGraphProgram` |
| 6 | `MODIFY` | `WiringSim.Core/Models/Plc/PlcCompilerAndRuntime.cs` | Tích hợp `PlcScanScheduler` (P1), `ProcessImageInputs`/`ProcessImageOutputs`, lưu trữ Optimized DB `PlcValue[]` Zero-GC (P1b), chuẩn hóa `EN`/`ENO` giữ `OUT` cũ khi chia 0 / tràn số / lỗi DB, và gắn mã chẩn đoán trên `PlcProgramCompiler` |
| 7 | `MODIFY` | `WiringSim.Core/Models/Plc/PlcRuntimeEngine.Graph.cs` | Cập nhật `EvaluateCompiledTimer` (`on-call` theo `VirtualTimeMs`, `TP` reset `ET` ngay khi hết xung & `IN=0`, `TON` bảo toàn test cũ), chuẩn hóa `EvaluateCompiledCounter` và `EN`/`ENO` |
| 8 | `MODIFY` | `WiringSim.Core/Models/Plc/PlcRuntimeEngine.Extended.cs` | Dọn/khôi phục `Retain` & `InitialValue` cho Optimized DB slots và đồng bộ `Scheduler` khi `ResetAllMemory` / `ApplyStartupMemoryClear` |
| 9 | `MODIFY` | `WiringSim.Core/Models/Components/Control/PlcControllerComponent.cs` | Tích hợp `Runtime.Scheduler` trong `EvaluateSimulationStep` tuân thủ P1 (một điểm tăng đồng hồ duy nhất) |
| 10 | `CREATE` | `WiringSim.Tests/PlcS71200FidelityP0Tests.cs` | Bộ 30 Unit Tests `S01`..`S30` (không sửa/xóa bất kỳ tệp test cũ nào) |

---

## 9. Ma trận truy vết (`REQ → BH → S`) & Ngân sách hiệu năng/alloc

### 9.1. Ma trận truy vết

| Mã Yêu cầu | Các hành vi (`BH`) | Các kịch bản kiểm thử (`S`) |
|---|---|---|
| `REQ-01` (`PII`/`PIQ` & `:P`) | `BH-01`, `BH-02`, `BH-03`, `BH-04`, `BH-05`, `BH-27` | `S01`, `S02`, `S03`, `S04`, `S25`, `S26` |
| `REQ-02` (`EN`/`ENO`) | `BH-06`, `BH-07`, `BH-08`, `BH-09` | `S05`, `S06`, `S07`, `S08`, `S24` |
| `REQ-03` (IEC Timer & `PlcScanScheduler`) | `BH-10`, `BH-11`, `BH-12`, `BH-13`, `BH-14`, `BH-15`, `BH-25` | `S09`, `S10`, `S11`, `S12`, `S13`, `S14`, `S22`, `S23` |
| `REQ-04` (IEC Counter) | `BH-16`, `BH-17`, `BH-18` | `S15`, `S16`, `S17`, `S28` |
| `REQ-05` (Optimized DB & Diagnostics) | `BH-19`, `BH-20`, `BH-21`, `BH-22`, `BH-23`, `BH-24`, `BH-26`, `BH-28` | `S18`, `S19`, `S20`, `S21`, `S27`, `S29`, `S30` |

### 9.2. Ngân sách hiệu năng & Cấp phát bộ nhớ

| Đường nóng (Hot Path) | Ngân sách cấp phát | Ngân sách thời gian | Kịch bản đo |
|---|---|---|---|
| Vòng quét `ExecuteScanCycle` (`CollectLiveOverlay = false`) gồm Timer, Counter, `:P`, Optimized DB | `0 B / scan` (sau warm-up 10 scan) | `< 0.5 ms / scan` trên mạch chuẩn 10 Network | `S30` (`GC.GetAllocatedBytesForCurrentThread()`) |
| `PlcScanScheduler.StepFixedCycles` | `0 B / scan` | `O(1)` tính bước | `S09`, `S22`, `S30` |

---

## Phụ lục A — Sổ lệch chuẩn có kiểm soát (`DEV-01`..`DEV-08`) & Changelog

### A.1. Sổ lệch chuẩn (`DEV-01`..`DEV-08`)

| Mã | Nội dung lệch chuẩn so với phần cứng S7-1200 vật lý | Lý do kỹ thuật / Tương thích ngược | Kế hoạch về sau |
|---|---|---|---|
| `DEV-01` | `TON` trên vòng quét sườn lên `IN: 0 -> 1` chốt `StartVirtualTimeMs = nowMs - deltaMs` nên `ET` vòng đầu bằng `deltaMs` thay vì `0 ms` (chốt tại `[VERIFY-02]` A). | Bảo toàn tuyệt đối test hồi quy cũ `PlcScanCycleAlgorithmTests.cs:266-271` (`0.30 + 0.45 + 0.25 == 1000 ms`) theo bất biến cấm sửa test cũ. | Giữ nguyên ở P0; chỉ xem xét chế độ `StrictHardwareTonEdge` nếu mở cấu hình CPU ở P1+. |
| `DEV-02` | DB legacy chưa khai báo trong `PlcProgramModel.DataBlocks` tự động xử lý như `Non-optimized` (`IsOptimized = false`) thay vì báo lỗi biên dịch (chốt tại `[VERIFY-05]` A). | Bảo toàn 100% tệp dự án `.json` v1/v2 cũ và các test dùng trực tiếp `%DBn.DBWn` trước khi có bảng `DataBlocks`. | Khi có màn hình DB Editor (UI), mọi DB mới người dùng tạo đều qua `CreateDataBlock` (`IsOptimized = true`). |
| `DEV-03` | Độ phân giải đồng hồ ảo của `PlcScanScheduler` là `1 ms` (`long VirtualTimeMs`), không mô phỏng độ trễ micro-giây của bus phần cứng (chốt tại `[VERIFY-07]` A + G3). | Khớp kiểu `Time` IEC 61131-3 (32-bit signed ms) và toàn bộ 126 lời gọi trong 10 tệp test nền hiện hành; loại trừ sai số tích lũy `double`. | Đủ cho toàn bộ mô phỏng OB1 / Timer / Clock Memory; nâng lên `µs` chỉ khi mô phỏng ngắt tốc độ cao OB40/PTO. |
| `DEV-04` | Lỗi truy cập DB / chia `0` / tràn số chỉ đặt `ENO = false` và ghi `LastErrorCode`, chưa kích hoạt khối ngắt lỗi `OB121`/`OB122`. | `OB121`/`OB122` nằm ngoài phạm vi P0 (§2 Out of Scope); tránh làm CPU dừng bất ngờ khi học viên thử nghiệm mạch. | Bổ sung trong đặc tả P1+ về hệ thống OB mở rộng. |
| `DEV-05` | Chưa có giao diện UI quản lý `DataBlocks` và nút chuyển đổi `Optimized / Non-optimized` trong `FEAT-001`. | Tách biệt rõ ràng tầng Core (`FEAT-001`) và tầng UI để tuân thủ quy tắc Single-Active-FEAT & giảm rủi ro hồi quy. | Mở đặc tả riêng `FEAT-002` (UI Data Block Editor cho cả WPF & Avalonia) sau khi `FEAT-001` hoàn tất. |
| `DEV-06` | Nhánh đồng bộ trường `String` / `DTL` của Optimized Global DB vào `_optimizedDbSlots` (`API-F1` trong `PlcRuntimeEngine.Extended.cs`) lưu trực tiếp `PlcValue` (`string` tối đa 254 ký tự / `PlcDtlValue`) thay vì bố cục byte thô có 2 byte header `[MaxLen, CurLen]` như S7-1200 vật lý; không ảnh hưởng Zero-GC đường nóng của các kiểu giá trị nhưng thao tác chuỗi động có thể cấp phát `string` .NET. | Đảm bảo nhất quán giữa lệnh String/DTL (`ReadStringOperand`/`WriteStringOperand`/`TryReadDtlOperand`/`WriteDtlOperand`) với mảng slot `PlcValue[]` của Optimized Global DB mà không phá vỡ tương thích ngược `StringStore`/`DtlStore`. | Giữ nguyên ở P0 (đã được chủ dự án phê duyệt); xem xét bộ đệm `char[]` cố định nếu tối ưu Zero-GC cho lệnh String ở P1+. |
| `DEV-07` | `PlcRuntimeEngine.ResetAllMemory()` (chốt tại `[VERIFY-11]` A) xóa sạch toàn bộ slot Optimized Global DB về `0`/`false`/`""` (bỏ qua cả `InitialValue` và `Retain`) kèm `Scheduler.Reset()`, khác với khởi động `STOP → RUN` (`ApplyStartupMemoryClear` khôi phục `InitialValue` cho `Retain = false` và giữ `Retain = true`). | Cung cấp thao tác xóa sạch trạng thái hoàn toàn (tương đương Memory Reset / MRES) xác định khi nạp chương trình mới hoặc đặt lại mô phỏng, tránh nhầm lẫn với chuyển chế độ `STOP → RUN`. | Giữ phân tách rõ hai đường `ResetAllMemory()` (MRES) và `NotifyStopToRunTransition()` (`STOP → RUN`). |
| `DEV-08` | Các mã lỗi thực thi (`LastErrorCode`) `0x8201` (chia `0`), `0x8203` (tràn số / vượt biên kiểu), `0x8205` (lỗi truy cập DB) và `0x8206` (lỗi biểu thức `CALCULATE`) là **quy ước nội bộ của WiringSim**, không phải mã sự kiện chẩn đoán / `RET_VAL` phần cứng công bố của Siemens S7-1200 (vốn sử dụng nhóm `16#80xx`/`16#81xx`/`16#85xx` theo từng lệnh và `Event ID` trong Diagnostic Buffer). | Giữ bảng mã lỗi ngắn gọn, nhất quán với `LastErrorCode` hiện hữu của `PlcRuntimeEngine` để phục vụ hiển thị chẩn đoán và kiểm thử P0 mà không phá vỡ cấu trúc lõi. | Khi mở rộng Diagnostic Buffer / `OB121`/`OB122` ở P1+, ánh xạ sang bảng `Event ID` / `RET_VAL` chuẩn TIA Portal. |

### A.2. Changelog (`FEAT-001-S71200-Fidelity-P0.md`)

- **`v1.3` (2026-12-06):** Bản vá ổn định `S30` Zero-GC, hiệu chỉnh audit cổng G3 §8.2 và bổ sung `DEV-08` *(trình chủ dự án xác nhận)*:
  - **Chẩn đoán flake `S30` (`TotalAlloc = 1048 B`, 1/7 lượt chạy trên clone sạch):** Xác định nguyên nhân kép **`H2` (xác nhận về mặt kiến trúc) + `H1` (nhiễu runtime bổ trợ)**:
    - `H2`: Bộ đếm tĩnh toàn tiến trình `PlcModelMutationCounter` (`PlcLadderModels.cs:13`) bị tăng khi mọi `PlcProgramModel` khác thay đổi (`PlcLadderModels.cs:37,50,63,658,696,702,708,714`; `PlcDataBlockModels.cs:27,33,39,45,51,57,89,95,101,107`), làm `PlcRuntimeEngine.EnsureOperandCacheValid` (`PlcCompilerAndRuntime.cs:1234-1248`) đánh rớt đường nóng của `LoadedProgram` vào `ComputeTagAndSysClkSignature()` khi chạy xUnit song song hoặc khi UI chỉnh sửa `DraftProgram`.
    - `H1`: `S30` chỉ warm-up `10` scan (dưới ngưỡng 30 lượt kích hoạt Tiered JIT của .NET 8) trong khi chạy song song với 10 test collection khác; chạy 5 lượt tuần tự (`xUnit.ParallelizeTestCollections=false`) đạt `5/5` Passed (`122/122`).
  - **Khắc phục triệt để (`API-F7`):** Xóa bỏ `PlcModelMutationCounter`, chuyển sang `internal int MutationVersion` cục bộ trên `PlcTagEntry`/`PlcDbField`/`PlcDataBlock` và `PlcProgramModel.ComputeLocalMutationStamp()` (0-alloc, dùng `RuntimeHelpers.GetHashCode`, **không** thêm back-reference `owner`, **không** đổi chữ ký `public`). Trong `S30`, giữ nguyên ngưỡng `Assert.Equal(0L, deltaBytes)`, nâng warm-up `10 → 50` scan, cô lập `[Collection("PlcFidelityZeroGcIsolated", DisableParallelization = true)]`, và chọn **PA-1a** (thêm bước sửa `DraftProgram` ngay trong `S30` ở vòng đo `i == 500`, giữ nguyên mốc nền `122/122` xUnit cases).
  - **Kiểm chứng ổn định:** `dotnet build WiringSim.sln --no-restore -m:1 -v minimal` đạt **0 Error / 0 C# Warning** (cùng 2 cảnh báo đóng gói NuGet Android `XA0141` đã biết trên `SkiaSharp.NativeAssets.Android 2.88.9`); chạy **10/10 lượt liên tiếp** full-suite đạt **122/122 Passed**, `S30 TotalAlloc = 0 B` ở cả 10 lượt (`0.0101–0.0107 ms/scan`). Tái xác nhận P1: `AdvanceForScan` đúng **1 điểm gọi** (`PlcCompilerAndRuntime.cs:1400`), `_clockElapsedSeconds` = `0`, `PlcModelMutationCounter` = `0`.
  - **Hiệu chỉnh tài liệu:** Cập nhật §8.2 từ `"9 tệp kiểm thử / 124 lời gọi"` thành **`10 tệp kiểm thử nền (87 Unit Tests) / 126 lời gọi`** (bổ sung `PlcBranchAndLayoutTests.cs` với `0` lời gọi và `2` lời gọi của `UiWavesVerificationTests.cs`; đồng bộ `DEV-03`); bổ sung **`DEV-08`** ghi rõ `0x8201`/`0x8203`/`0x8205`/`0x8206` là mã quy ước nội bộ của WiringSim.

- **`v1.2` (2026-12-06):** Chuyển trạng thái sang **`IMPLEMENTED`** và hoàn tất ký xác nhận (§7.3) sau khi hoàn thành toàn bộ Đợt 1 (`B1`–`B3`) và Đợt 2 (`B4`–`B6`) trên đúng `10/10` tệp Allowlist §8.3:
  - Kết quả nghiệm thu: `dotnet build WiringSim.sln --no-restore -m:1 -v minimal` đạt **0 Error / 0 Warning** (5 project); `dotnet test WiringSim.Tests\WiringSim.Tests.csproj --no-build -v minimal` đạt **122 / 122 Passed** (`0 Failed`, `0 Skipped`), gồm **87/87 test nền cũ** (nguyên vẹn 100%) + **30 kịch bản S = 35 xUnit cases** (`29 [Fact]` + `S28 [Theory]` × 6 kiểu nguyên).
  - Kết quả Zero-GC & Hiệu năng (`S30`, 10 Network, 1.000 scan sau warm-up 10 scan, `CollectLiveOverlay = false`): **`TotalAlloc = 0 B` (`0.000 B/scan`)**, tốc độ trung bình **`0.0110 ms/scan`** (đạt sâu ngân sách `< 0.5 ms/scan` tại §9.2).
  - Tái kiểm chứng P1: `AdvanceForScan` có đúng **1 điểm gọi** (`PlcCompilerAndRuntime.cs:1419`), `_clockElapsedSeconds` có **0 kết quả**.
  - Đăng ký đầy đủ mục **§4.2.E** (5 API `public` phát sinh ngoài §4.2 v1.1) và **§4.2.F** (6 hành vi gia cố B4–B5: `API-F1`..`API-F6`).
  - Chốt `[VERIFY-11]` Phương án A (`ResetAllMemory()` xóa sạch slot về `0`/`false`/`""`, bỏ qua `InitialValue`/`Retain`, gọi `Scheduler.Reset()`), bổ sung `DEV-06` và `DEV-07`, sửa nhãn §8.2 từ "8 tệp kiểm thử" thành "9 tệp kiểm thử", và thống nhất mốc nền mới là **`122` xUnit cases** (`87 + 35` từ `30` kịch bản `S01..S30`).
- **`v1.1` (2026-12-05):** Nâng cấp đầy đủ `BH-01`..`BH-28`, hợp đồng đồng hồ một điểm tăng (`P1`), lưu trữ Optimized DB Zero-GC (`P1b`), Allowlist có điều kiện (`P2`), ma trận kiểm thử `S01`..`S30`, 10 mục `[VERIFY-01]`..`[VERIFY-10]` đã chốt Phương án A, bảng ký chốt §7, kết quả kiểm chứng mã nguồn cổng `G2.1..G2.4` & `G3` (§8), ma trận truy vết & ngân sách hiệu năng (§9), và Phụ lục A (`DEV-01`..`DEV-05`). Khóa File Allowlist (10 tệp) và chuyển trạng thái sang **`APPROVED`**.
- **`v1.0` (2026-12-05):** Khởi tạo đặc tả ban đầu ở trạng thái `IN_REVIEW` với 6 mục `[VERIFY]` và ma trận `S01`..`S21`.
