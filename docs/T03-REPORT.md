# T03 · Báo cáo Desktop UI Shell & Design System

**12/12/2026 · Jcool Affiliate Factory · Dừng ở T03**

T03 đã nâng cấp cửa sổ WPF tối thiểu của T02 thành khung ứng dụng Windows Desktop hoàn chỉnh theo phong cách **Modern Dark Control Center** (tiếng Việt, Windows x64, `1440 × 900`, tối thiểu `1024 × 640`), xây dựng Design System tập trung bằng WPF thuần (`ResourceDictionary` / `ControlTemplate`, 0 gói NuGet mới), triển khai điều hướng lazy cho đầy đủ 10 màn hình `D01–D10`, giữ nguyên dữ liệu SQLite/trạng thái tích hợp trung thực và hoàn tất kiểm thử giao diện trực quan trên ứng dụng chạy thật. **T04 chưa bắt đầu.**

- Tài liệu liên quan: [design_UI/README.md](../design_UI/README.md) · [DESIGN-SYSTEM.md](../design_UI/DESIGN-SYSTEM.md) · [NAVIGATION-AND-SCREENS.md](../design_UI/NAVIGATION-AND-SCREENS.md) · [Kiến trúc](ARCHITECTURE.md) · [Thiết kế CSDL](DATABASE.md) · [Lộ trình](TASKS.md)

---

## 1. Tóm tắt triển khai

- **Không thêm gói NuGet mới, không sửa lược đồ SQLite, không gọi API ngoài khi khởi động.**
- **Design System tập trung (`src/AffiliateFactory.Desktop/Themes/`):**
  - [Tokens.xaml](../src/AffiliateFactory.Desktop/Themes/Tokens.xaml): Áp dụng chuẩn bảng màu Modern Dark Control Center (`#101319`, `#141820`, `#1A1E28`, `#222735`, `#2C3342`, điểm nhấn Indigo `#6366F1`, chữ `#F1F5F9`/`#94A3B8`, trạng thái `#22C55E`/`#EAB308`/`#EF4444`) và font `Segoe UI Variable Text, Segoe UI`.
  - [Icons.xaml](../src/AffiliateFactory.Desktop/Themes/Icons.xaml): 23 icon vector `Geometry` (`24×24`), loại bỏ hoàn toàn emoji.
  - [Controls.xaml](../src/AffiliateFactory.Desktop/Themes/Controls.xaml): 19 nhóm control tái sử dụng (Primary/Secondary/Icon/Destructive buttons, TextBox, PasswordBox, ComboBox, CheckBox, ToggleSwitch, DataGrid, ScrollBar, TabControl, Cards, Status Badges, Empty/Loading/Error states, Dialog, Toast).
- **Khung ứng dụng ([MainWindow.xaml](../src/AffiliateFactory.Desktop/MainWindow.xaml) & [MainWindow.xaml.cs](../src/AffiliateFactory.Desktop/MainWindow.xaml.cs)):**
  - Thanh tiêu đề tối tùy biến dùng `WindowChrome` (giữ nguyên resize, Aero Snap, Minimize/Maximize/Restore/Close và bù viền khi phóng to).
  - Thanh điều hướng trái thu gọn được (`228px` ↔ `64px`, phím tắt `Ctrl+B`), phím tắt bàn phím `Ctrl+1..Ctrl+0` và `F5`, tooltip nhất quán và `AutomationProperties.AutomationId`.
  - Thanh trạng thái hệ thống phía đáy hiển thị SQLite, cấu hình Gemini, trạng thái Worker nền và phiên bản `v0.3.0-t03`.
- **10 màn hình khởi tạo trễ ([NavigationService.cs](../src/AffiliateFactory.Desktop/Navigation/NavigationService.cs), [DashboardViewModel.cs](../src/AffiliateFactory.Desktop/ViewModels/DashboardViewModel.cs), [ScreenViewModels.cs](../src/AffiliateFactory.Desktop/ViewModels/ScreenViewModels.cs), `Views/*.xaml`):**
  - Đủ 10 màn hình `D01` → `D10` với dữ liệu SQLite thật khi có, trạng thái `Chưa khả dụng` trung thực cho chỉ số bên ngoài, và khóa an toàn mọi nút thuộc giai đoạn sau.

---

## 2. Trạng thái hoàn thành 10 màn hình

| Mã | Màn hình | Trạng thái | Ghi chú kiểm chứng |
|---|---|---|---|
| D01 | Tổng quan | **VERIFIED (UI Shell)** | 4 KPI (trung thực `Chưa khả dụng` cho hoa hồng/click), điều khiển chiến dịch khóa an toàn, trạng thái tích hợp thật, Worker nền, hoạt động SQLite gần đây. |
| D02 | Tài khoản | **VERIFIED (UI Shell)** | 4 thẻ nhà cung cấp (Gemini, Muasam.pro, Threads, Facebook Pages), trạng thái thật, nút cấu hình khóa tới T04. |
| D03 | Sản phẩm | **VERIFIED (UI Shell)** | Thanh tìm kiếm + lọc sàn + bảng `DataGrid` + Empty State. |
| D04 | Kho Affiliate | **VERIFIED (UI Shell)** | Bố cục nhập link thủ công gắn nhãn `MANUAL ONLY / BLOCKED`, bảng liên kết + Empty State. |
| D05 | Chiến dịch | **VERIFIED (UI Shell)** | Khu vực trạng thái và 4 nút điều khiển khóa an toàn + Empty State. |
| D06 | Nội dung | **VERIFIED (UI Shell)** | Bố cục 2 cột danh sách bản nháp + khung xem trước disclosure & SHA-256. |
| D07 | Cơ hội | **VERIFIED (UI Shell)** | Bố cục 2 cột cơ hội + xem trước ngữ cảnh & bản nháp phản hồi, gắn nhãn `REQUIRES PERMISSION`. |
| D08 | Doanh thu | **VERIFIED (UI Shell)** | 3 thẻ tổng hợp `Chưa khả dụng`, bảng đơn hàng và trạng thái không giả lập số liệu. |
| D09 | Nhật ký | **VERIFIED (UI Shell)** | Hiển thị bản ghi thật từ bảng `ActivityLogs` (đã lọc bí mật) kèm lọc từ khóa, mức và ngày hoạt động. |
| D10 | Cài đặt | **VERIFIED (UI Shell)** | 3 tab (`Nhà cung cấp AI`, `Tùy chọn hệ thống`, `Lưu trữ & Cơ sở dữ liệu`), đường dẫn đã ẩn tên người dùng Windows, nút xem mẫu Dialog & Toast. |

---

## 3. Kết quả Visual QA trực tiếp trên Windows và ảnh chụp thật

Khởi chạy trực tiếp `src\AffiliateFactory.Desktop\bin\x64\Release\net10.0-windows\JcoolAffiliateFactory.exe` trên Windows, điều hướng tự động qua toàn bộ 10 màn hình bằng Windows UI Automation (`D01..D10`), kiểm tra thu gọn sidebar, đổi kích thước `1440 × 900` ↔ `1024 × 640`, phóng to/khôi phục (`2528×1456` ↔ `1024×640`) và đóng ứng dụng an toàn (`ExitCode = 0`).

### Các lỗi phát hiện và đã sửa ngay trong quá trình Visual QA

1. **Lỗi nạp tài nguyên khi khởi động (`{DependencyProperty.UnsetValue}` trên `Foreground`):** Phát hiện khi chạy thật lần đầu do `Controls.xaml` dùng `StaticResource` tới các brush ở tệp anh em `Tokens.xaml`. Đã hợp nhất trực tiếp `Tokens.xaml` và `Icons.xaml` trong `Controls.xaml` → ứng dụng mở ổn định, đóng `ExitCode = 0`.
2. **Chạm nhãn trạng thái trên `D02 — Tài khoản` ở kích thước nhỏ `1024 × 640`:** Tiêu đề thẻ nhà cung cấp chạm vào badge bên phải. Đã tách `Grid.ColumnDefinitions` (`*` / `Auto`) và bật `TextWrapping="Wrap"` trong [AccountsView.xaml](../src/AffiliateFactory.Desktop/Views/AccountsView.xaml), chụp lại xác nhận hết chồng lấn.
3. **Cắt chữ cột `Mức` và thiếu ellipsis cột `Thông điệp` trên `D09 — Nhật ký` ở `1024 × 640`:** Đã nâng độ rộng cột `Mức` lên `92`, bật `TextTrimming="CharacterEllipsis"` kèm `ToolTip` và tắt cuộn ngang không mong muốn trong [ActivityLogsView.xaml](../src/AffiliateFactory.Desktop/Views/ActivityLogsView.xaml), chụp lại xác nhận rõ nét 100%.

### Ảnh chụp đại diện (`1440 × 900` và `1024 × 640`)

- Toàn bộ 16 ảnh chụp kiểm thử lưu tại `design_UI/screenshots/` (đã làm sạch, chụp riêng cửa sổ WPF).

![D01 Tổng quan 1440x900](../design_UI/screenshots/t03-d01-1440x900.png)

![D01 Sidebar thu gọn 1440x900](../design_UI/screenshots/t03-d01-collapsed-1440x900.png)

![D02 Tài khoản 1024x640 sau sửa QA](../design_UI/screenshots/t03-d02-1024x640.png)

![D09 Nhật ký 1024x640 sau sửa QA](../design_UI/screenshots/t03-d09-1024x640.png)

---

## 4. Kết quả build và kiểm thử

Build `Release` với `TreatWarningsAsErrors=true` (0 cảnh báo, 0 lỗi) và chạy đủ 5 bộ kiểm thử (**53/53 đạt, 0 lỗi, 0 bỏ qua**):

- `AffiliateFactory.Core.Tests`: **4 đạt**
- `AffiliateFactory.Application.Tests`: **2 đạt**
- `AffiliateFactory.Integration.Tests`: **6 đạt** (gồm [ShellAndNavigationTests.cs](../tests/AffiliateFactory.Integration.Tests/ShellAndNavigationTests.cs) kiểm tra điều hướng 10 màn hình, lazy initialization, thu gọn sidebar, trạng thái tích hợp thật, khóa an toàn các nút chiến dịch/tài khoản/doanh thu/cài đặt và lọc nhật ký)
- `prototypes/T00.Tests` (hồi quy): **29 đạt**
- `prototypes/T01.Tests` (hồi quy): **12 đạt**

---

## 5. Blocker còn lại

- Các blocker tích hợp T01 giữ nguyên trạng thái trung thực: chưa xác nhận quyền quảng bá/hoa hồng bên thứ ba và tự động hóa của `vyto.muasam.pro`; chưa có Meta Developer App, Redirect HTTPS, Threads Tester và Facebook Page thử để OAuth/đăng bài thật.
- Môi trường shell hiện tại tiếp tục gặp lỗi chứng chỉ TLS `schannel: SEC_E_UNTRUSTED_ROOT (0x80090325)` khi `git push` tới GitHub (không tắt kiểm tra chứng chỉ SSL).
