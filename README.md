
# ⚡ WiringSim — Phần mềm Mô phỏng Đấu nối Thiết bị Điện Trực quan

![Platform](https://img.shields.io/badge/Platform-Windows%2010%2F11%20(x64)-0078D6?style=flat-square&logo=windows)
![Framework](https://img.shields.io/badge/.NET-8.0%20WPF-512BD4?style=flat-square&logo=dotnet)
![Language](https://img.shields.io/badge/Language-Tiếng%20Việt%20%7C%20English-orange?style=flat-square)

**WiringSim** là ứng dụng desktop mã nguồn mở trên Windows hỗ trợ học tập, giảng dạy và mô phỏng trực quan quá trình đấu nối mạch điện từ dân dụng đến công nghiệp. Phần mềm cho phép kéo thả khí cụ điện, đi dây theo màu tiêu chuẩn, cấu hình thông số thiết bị và chạy thử nghiệm trạng thái đóng cắt theo thời gian thực.

<img width="1189" height="710" alt="Screenshot 2026-11-26 143213" src="https://github.com/user-attachments/assets/c71514d4-16a4-4fb0-8710-1b3651d9cf4f" />
<img width="1526" height="903" alt="Screenshot 2026-11-26 143158" src="https://github.com/user-attachments/assets/d1ebd67f-c1bb-43e2-b272-7bbbaaab8a1a" />


---

## ✨ Tính năng nổi bật (v1.0_Release)

* **Đấu nối trực quan & Đi dây linh hoạt:**
  * Hỗ trợ 5 màu dây tiêu chuẩn kỹ thuật: **Đỏ** (`L1 / DC+`), **Vàng** (`L2`), **Xanh dương** (`L3`), **Đen** (`N / DC-`), **Xanh lá** (`PE`).
  * Hai chế độ vẽ dây: **Vuông góc (90°)** tự động bắt dính lưới hoặc **Đường cong mượt (Smooth Curve)**; cho phép tạo điểm bẻ góc (`Waypoints`), kéo nắn dây tự do và đi dây chéo góc khi giữ phím `Shift`.
  * Hỗ trợ **Xoay (90°)** và **Lật ngang/dọc** mọi thiết bị trên bảng lắp mạch.
* **Cấu hình thông số chuyên sâu qua Menu chuột phải:**
  * Tùy chỉnh thông số kỹ thuật sát với khí cụ thực tế: điện áp cuộn hút (`24VDC`, `24VAC`, `110VAC`, `220VAC`, `380VAC`), cấu hình tiếp điểm `NO/NC`, dòng định mức Aptomat, dải dòng Rơ-le nhiệt, chế độ Timer và ngõ ra `PNP/NPN` của cảm biến.
* **Tích hợp Biến tần (VFD) & Hộp thoại lập trình Keypad:**
  * Mô phỏng mặt điều khiển biến tần trực quan với màn hình LED tần số, phím bấm `RUN / STOP / MODE`, núm xoay chiết áp ảo và bảng cài đặt thông số (`P01`–`P06`: nguồn lệnh chạy, nguồn đặt tần số, tần số tối đa, thời gian tăng tốc `ACC`, giảm tốc `DEC`, chạy đa cấp tốc độ).
* **Mô phỏng trạng thái & Bảo vệ thông minh:**
  * **Live Wire:** Dây dẫn tự động phát sáng khi có dòng điện chạy qua; trục động cơ quay thuận/nghịch và thay đổi tốc độ theo tần số biến tần hoặc kiểu đấu Sao/Tam giác.
  * **Phát hiện sự cố thực tế:** Tự động ngắt Aptomat khi phát hiện ngắn mạch pha-pha hoặc pha-trung tính; cảnh báo quá tải, cháy cuộn hút khi cấp quá điện áp; bắt lỗi đấu nhầm đồng hồ Ampe song song với nguồn.
* **Giao diện hiện đại & Tiện ích:**
  * Thiết kế tối ưu cho Windows 11, hỗ trợ 3 chế độ giao diện **Tối (Dark) / Sáng (Light) / Theo hệ thống**, song ngữ **Tiếng Việt — English**.
  * Tích hợp sẵn bộ **Mạch mẫu**, lưu/mở sơ đồ định dạng `.json`, nhắc lưu trước khi thoát và tự động kiểm tra cập nhật từ GitHub Releases.

---

## 🧰 Thư viện khí cụ & thiết bị hỗ trợ

| Nhóm thiết bị | Danh sách khí cụ & thông số |
| :--- | :--- |
| **Nguồn cấp điện** | Nguồn DC (`5V / 12V / 24V / 48V`), Nguồn AC 1 pha (`220V`), Nguồn AC 3 pha (`380V` — hỗ trợ giả lập mất từng pha `L1, L2, L3`). |
| **Đóng cắt & Điều khiển** | Aptomat MCB `1P / 3P` (`6A–63A`, đặc tuyến `B/C/D`), Công tắc 1 chiều, Công tắc 2 chiều (cầu thang), Công tắc xoay 3 vị trí (`1-0-2`), Nút nhấn $\varnothing 22$ (`NO`, `NC`, kép `NO+NC`, tự nhả hoặc có nhớ), Công tắc hành trình (`WLCA2`). |
| **Rơ-le & Khởi động từ** | Contactor (`LC1D / MC`), Rơ-le trung gian (`MY2N` 8 chân / `MY4N` 14 chân), Rơ-le nhiệt (`LRD / MT` có nút `TEST Trip` & `RESET`), Rơ-le thời gian (`Omron H3CR`: `ON-Delay`, `OFF-Delay`, `Star-Delta`). |
| **Cảm biến công nghiệp** | Cảm biến từ (Inductive), Cảm biến điện dung (Capacitive), Cảm biến quang (Photoelectric), Cảm biến siêu âm/báo mức — hỗ trợ 3 dây/4 dây, chuẩn `PNP / NPN`. |
| **Động cơ & Truyền động** | Động cơ 3 pha 3 chân (chọn đấu Sao/Tam giác nội bộ), Động cơ 3 pha 6 chân (đấu mạch Sao - Tam giác hoặc 2 cấp tốc độ), Biến tần (`VFD / Inverter`). |
| **Tải & Đo lường** | Đèn báo pha, Bóng đèn dân dụng, Đồng hồ Volt (`AC/DC`, Digital/Analog), Đồng hồ Ampe (`AC/DC`), Biến dòng đo lường `CT` (`50/5A` – `200/5A`). |

---

## 🚀 Cài đặt & Sử dụng

### Cách 1: Tải bản phát hành sẵn (Khuyên dùng)
1. Truy cập trang [**Releases**](https://github.com/dangdinhnambhlc2709-alt/WiringSim/releases) của dự án.
2. Tải về một trong hai gói cài đặt ở phiên bản mới nhất (`v1.0_Release`):
   * **`WiringSim_Setup_v1.0.exe`:** Trình cài đặt chuẩn trên Windows (tự động tạo lối tắt trên Desktop và Start Menu).
   * **`WiringSim_v1.0_Release_win-x64.zip`:** Bản chạy độc lập (Portable) — giải nén và chạy trực tiếp tệp `WiringSim.exe` không cần cài đặt.
3. Yêu cầu hệ thống: Windows 10 hoặc Windows 11 (64-bit).

### Cách 2: Tự biên dịch từ mã nguồn
Yêu cầu máy tính đã cài đặt **.NET 8.0 SDK** và **Visual Studio 2022** (hoặc .NET CLI):

```powershell
git clone https://github.com/dangdinhnambhlc2709-alt/WiringSim.git
cd WiringSim
dotnet run
```

Đóng gói thành một tệp `.exe` độc lập duy nhất:
```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o ./publish/Standalone
```

---

## ⌨️ Phím tắt & Thao tác nhanh

| Thao tác / Phím tắt | Chức năng |
| :--- | :--- |
| **Kéo thả / Nhấp đúp** thiết bị ở thanh trái | Đưa thiết bị vào bảng lắp mạch |
| **Chuột trái chân A $\rightarrow$ điểm trống $\rightarrow$ chân B** | Vẽ dây dẫn có điểm bẻ góc theo ý muốn |
| **Giữ `Shift` khi kéo dây** | Đi dây chéo góc tự do không bắt dính lưới |
| **Chuột phải vào thiết bị / dây dẫn** | Mở menu cấu hình thông số, đổi nhãn, xoay/lật hoặc đổi màu dây |
| **Phím `R`** | Xoay nhanh thiết bị đang chọn góc 90° |
| **Phím `Delete`** | Xóa thiết bị hoặc dây dẫn đang chọn |
| **Lăn chuột / Kéo nền trống** | Phóng to, thu nhỏ (Zoom) và di chuyển vùng nhìn (Pan) |

---


## 📱 WiringSim for Android (v1.0.0) — Phiên bản Di động (Tiếng Việt & English)

![Android](https://img.shields.io/badge/Platform-Android%207.0%2B%20(API%2024%2B)-3DDC84?style=flat-square&logo=android&logoColor=white)
![UI](https://img.shields.io/badge/Framework-.NET%2010%20%7C%20Avalonia%20UI-8B44AC?style=flat-square&logo=dotnet)
![Version](https://img.shields.io/badge/Android%20Release-v1.0.0-0078D6?style=flat-square)
![Compatibility](https://img.shields.io/badge/Project%20Format-.json%20100%25%20PC%20Compatible-orange?style=flat-square)

### 🇻🇳 Giới thiệu & Tính năng nổi bật (Tiếng Việt)

**WiringSim for Android (`v1.0.0`)** mang trọn vẹn lõi mô phỏng điện công nghiệp và lập trình PLC của WiringSim lên điện thoại & máy tính bảng Android, chia sẻ chung nền tảng tính toán `WiringSim.Core` với bản Windows PC.

* **Giao diện cảm ứng xoay ngang tối ưu không gian vẽ:** Tự động khóa chế độ màn hình ngang toàn màn hình (Immersive Landscape), hỗ trợ vùng an toàn tai thỏ / camera nốt ruồi (Display Cutout) và bố cục thích ứng linh hoạt 2 cột trên điện thoại / 3 cột trên máy tính bảng.
* **Đi dây cảm ứng thông minh & tự động rẽ nhánh T-Junction:** Kéo thả thiết bị mượt mà, chạm 2 điểm cực để đi dây theo màu pha tiêu chuẩn (`L1 / L2 / L3 / N / PE`), tùy chỉnh tiết diện dây điều khiển / động lực, hỗ trợ dây vuông góc hoặc cong mượt và tự động tạo nút rẽ nhánh chữ T (**T-Junction**) khi đấu vào thân dây.
* **Tương thích 100% tệp `.json` với bản Windows PC:** Mở, chỉnh sửa và lưu trực tiếp các bản vẽ mạch điện `.json` qua bộ chọn tệp hệ thống Android — hoàn toàn tương thích hai chiều với WiringSim trên Windows.
* **Tích hợp Mạch nguyên lý IEC 60617, Netlist Check & PLC Ladder:** Chuyển đổi nhanh giữa bảng đấu dây thực tế và **Sơ đồ nguyên lý chuẩn IEC 60617** có **Kiểm tra đối chiếu đấu dây (Netlist Check)**, cùng trình **Lập trình PLC Ladder** (Ladder OB1, PLC Tags, I/O Monitor, biên dịch & nạp chạy trực tiếp trên thiết bị).
* **Tự động kiểm tra cập nhật qua GitHub Releases:** Tự động kiểm tra bản phát hành Android mới (`android-v*`) trên GitHub Releases và hỗ trợ tải nhanh tệp `.apk` trực tiếp ngay trong ứng dụng.

#### Ảnh chụp màn hình trên Android

**1. Giao diện vẽ mạch & đi dây cảm ứng trên màn hình ngang:**

![WiringSim Android - Wiring Canvas](docs/images/android/android-wiring-canvas.png)

**2. Ngăn kéo Menu chính & Ngăn kéo Thư viện thiết bị:**

![WiringSim Android - Main Menu and Component Library](docs/images/android/android-menu-library.png)

**3. Mạch nguyên lý chuẩn IEC 60617 & Kiểm tra đối chiếu đấu dây (Netlist Check):**

![WiringSim Android - IEC 60617 Schematic and Netlist Check](docs/images/android/android-schematic-plc.png)

#### Cách tải và cài đặt trên Android (`.apk`)
1. Truy cập mục [**GitHub Releases**](https://github.com/dangdinhnambhlc2709-alt/WiringSim/releases) và chọn bản phát hành **`android-v1.0.0`** (hoặc bản `android-v*` mới nhất).
2. Tải tệp **`WiringSim-Android-v1.0.0.apk`** về điện thoại hoặc máy tính bảng Android (yêu cầu **Android 7.0 / API 24** trở lên).
3. Mở tệp `.apk` vừa tải; nếu hệ thống yêu cầu, bật quyền **Cài đặt ứng dụng không xác định** (*Install unknown apps*) cho trình duyệt hoặc trình quản lý tệp, sau đó nhấn **Cài đặt (Install)**.

---

### 🇬🇧 Overview & Key Features (English)

**WiringSim for Android (`v1.0.0`)** brings the full industrial electrical wiring & PLC simulation engine of WiringSim to Android phones and tablets, powered by the shared `WiringSim.Core` engine used by the Windows PC edition.

* **Touch-First Landscape Workspace:** Optimized immersive landscape layout that maximizes canvas area, respects display cutouts / safe areas, and adapts responsively between phones (2-column library) and tablets (3-column library).
* **Smart Touch Wiring & Automatic T-Junctions:** Drag and place industrial components, tap two terminals to route standard color-coded wires (`L1 / L2 / L3 / N / PE`) with selectable control/power gauges and orthogonal/curved styles, plus automatic **T-Junction** branching when tapping existing wires.
* **100% `.json` Compatibility with Windows PC:** Open, edit, and save `.json` circuit projects via Android's native Storage Provider with full two-way compatibility with WiringSim for Windows.
* **Built-In IEC 60617 Schematic, Netlist Check & PLC Ladder:** Switch seamlessly between the physical wiring panel, the **IEC 60617 Schematic Editor** with automated **Wiring Netlist Check**, and the mobile **PLC Ladder Editor** (OB1 Ladder, PLC Tags, I/O Monitor, compile & live simulation).
* **Automatic GitHub Update Checker:** Checks GitHub Releases (`android-v*`) automatically in the background and lets you download updated `.apk` builds directly.

#### How to Download & Install (`.apk`)
1. Open the project's [**GitHub Releases**](https://github.com/dangdinhnambhlc2709-alt/WiringSim/releases) page and locate the **`android-v1.0.0`** release (or the latest `android-v*` tag).
2. Download **`WiringSim-Android-v1.0.0.apk`** on your Android phone or tablet (**Android 7.0 / API 24** or higher).
3. Tap the downloaded `.apk` file; if prompted, allow **Install unknown apps** for your browser or file manager, then tap **Install**.
