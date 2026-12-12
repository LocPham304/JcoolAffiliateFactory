# Lộ trình và điểm dừng

| Mốc | Phạm vi | Trạng thái |
|---|---|---|
| T00 | Kiểm tra môi trường, nghiên cứu, prototype, tài liệu và bằng chứng Gemini | Đã thực hiện. Các phần chưa được cấp quyền có giới hạn trong [báo cáo](T00-REPORT.md). |
| T01 | Project Bootstrap | **Chưa bắt đầu. Chờ phê duyệt riêng.** |
| T02 | Account & Session Manager | Đề xuất |
| T03 | Muasam.pro Integration | Đề xuất, mặc định nhập tay khi chưa được cấp phép |
| T04 trở đi | Kho sản phẩm, AI, kênh xã hội, duyệt, lịch, đối soát | Chưa lập kế hoạch triển khai chi tiết |

## T01 đề xuất nếu được duyệt

- Khởi tạo solution C# .NET 10, khung WPF với WPF UI và CommunityToolkit.Mvvm, cấu hình cục bộ, DI và logging lọc dữ liệu nhạy cảm.
- SQLite và EF Core với migration tối thiểu cho cấu hình không nhạy cảm. Kiểm tra mở, đóng, mở lại, hủy tác vụ, build và smoke test xUnit.
- Giữ ranh giới IAIProvider. Chỉ đưa mã T00 vào sản phẩm sau khi review. Cập nhật danh sách tệp được Git cho phép khi tạo cây mã sản phẩm.

Không gồm đăng bài, thu thập dữ liệu, tích hợp tài khoản thật hay tự động chuyển link. Không cần thanh toán để phê duyệt T01.

## Việc còn mở từ nghiên cứu

- Thay khóa đã xuất hiện trong hội thoại. Kiểm tra xác thực mới, thu hồi khóa cũ sau khi xác minh.
- Xác nhận với muasam.pro quyền phát tán, ghi nhận đơn người khác, điều kiện từng sàn, API, tự động hóa, dữ liệu và sub-ID.
- Xác nhận loại Meta app, hồ sơ thử, Page được quản lý, redirect và luồng token phù hợp phần mềm desktop. Không nhúng app secret. Kiểm tra App Review và quyền xử lý dữ liệu trước khi thử.
