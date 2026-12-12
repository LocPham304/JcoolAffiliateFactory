# Đặc tả điều hướng và 10 màn hình (`D01–D10`)

## 1. Kiến trúc điều hướng

- Triển khai tại [NavigationService.cs](../src/AffiliateFactory.Desktop/Navigation/NavigationService.cs) thông qua `INavigationService` và `NavigationSection`.
- **Khởi tạo trễ (Lazy initialization):** Mỗi ViewModel màn hình chỉ được tạo qua factory `Func<ObservableObject>` trong lần truy cập đầu tiên, sau đó tự gọi `EnsureLoadedAsync()` để tải dữ liệu cục bộ từ SQLite (không gọi API mạng ngoài).
- **Thanh điều hướng thu gọn:** Chuyển đổi mượt giữa `228px` (hiển thị icon + tên + mã `D01..D10`) và `64px` (chỉ hiển thị icon kèm tooltip đầy đủ).
- **Phím tắt bàn phím:** `Ctrl+1` → `Ctrl+9` (`D01` → `D09`), `Ctrl+0` (`D10`), `Ctrl+B` (thu gọn/mở rộng sidebar), `F5` (làm mới dữ liệu cục bộ của màn hình hiện tại).

## 2. Mô tả 10 màn hình

| Mã | Tên màn hình | Phím tắt | Nguồn dữ liệu thực tế ở T03 | Trạng thái khóa an toàn / Chưa khả dụng |
|---|---|---|---|---|
| **D01** | **Tổng quan** | `Ctrl+1` | SQLite (`PublishingReceipts`, `ActivityLogs`, `AppSettings`), `IntegrationStatusService`, `IWorkerCoordinator` | `Hoa hồng hôm nay` và `Lượt nhấp` hiển thị `Chưa khả dụng`; 4 nút điều khiển chiến dịch bị khóa (`CanExecute=false`). |
| **D02** | **Tài khoản** | `Ctrl+2` | SQLite (`Accounts`) + `IntegrationStatusService` | 4 thẻ nhà cung cấp (Gemini, Muasam.pro, Threads, Facebook Pages) hiển thị trạng thái thật; nút cấu hình khóa tới T04. |
| **D03** | **Sản phẩm** | `Ctrl+3` | SQLite (`Products`), bộ lọc tìm kiếm & sàn hoạt động cục bộ | Nút `Thêm sản phẩm (T04)` bị khóa; hiển thị Empty State khi chưa có sản phẩm. |
| **D04** | **Kho Affiliate** | `Ctrl+4` | SQLite (`AffiliateLinks`) | Cảnh báo `MUASAM.PRO · MANUAL ONLY / BLOCKED`; ô nhập và nút lưu khóa tới T04. |
| **D05** | **Chiến dịch** | `Ctrl+5` | Trạng thái nền cục bộ | Toàn bộ nút `Tạo / Bắt đầu / Tạm dừng / Dừng` bị khóa an toàn chờ bộ lập lịch T05+. |
| **D06** | **Nội dung** | `Ctrl+6` | SQLite (`ContentDrafts`) | Bố cục 2 cột (Danh sách nháp + Xem trước nội dung, disclosure, SHA-256); nút sinh/duyệt khóa tới T04. |
| **D07** | **Cơ hội** | `Ctrl+7` | SQLite (`Opportunities`, `ReplyDrafts`) | Gắn nhãn `XÃ HỘI: REQUIRES PERMISSION`; không quét trái phép, không bình luận hàng loạt. |
| **D08** | **Doanh thu** | `Ctrl+8` | Trạng thái đối soát thật | 3 thẻ tổng hợp hiển thị `Chưa khả dụng`; nút `Đồng bộ dữ liệu (BLOCKED)` bị khóa; không tạo số giả. |
| **D09** | **Nhật ký** | `Ctrl+9` | SQLite (`ActivityLogs` đã lọc bí mật) | Lọc theo từ khóa, mức (`Information`/`Warning`/`Error`), thời gian (`Hôm nay UTC`) và nút `Tải lại` hoạt động thực tế. |
| **D10** | **Cài đặt** | `Ctrl+0` | SQLite (`AppSettings`, thống kê 10 bảng, migration) + `ICredentialStore` | 3 tab (`Nhà cung cấp AI`, `Tùy chọn hệ thống`, `Lưu trữ & Cơ sở dữ liệu`), `PasswordBox` khóa tới T04, có nút xem mẫu `Dialog` & `Toast`. |
