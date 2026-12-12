# Jcool Affiliate Factory

T00 là bộ thử nghiệm C# cho một người vận hành trên Windows. **Gemini** là nhà cung cấp mặc định. Đã thử trực tiếp `gemini-3.5-flash-lite` trên Free Tier của JcoolAff ngày 12/12/2026. Model lưu theo người dùng sau xác minh, không được gắn cứng trong mã. Chưa bắt đầu T01.

- [Kết quả và giới hạn T00](docs/T00-REPORT.md) · [Ma trận tích hợp](docs/INTEGRATION-MATRIX.md)
- [Yêu cầu sản phẩm](docs/PRD.md) · [Đặc tả](docs/SRS.md) · [Kiến trúc](docs/ARCHITECTURE.md) · [Lộ trình](docs/TASKS.md)

## Chạy trên Windows với .NET 10 SDK

Trong PowerShell tại thư mục gốc, chạy các lệnh sau để thử ngoại tuyến.

```powershell
dotnet build .\prototypes\T00 -c Release
dotnet test .\prototypes\T00.Tests -c Release
$tool = '.\prototypes\T00\bin\Release\net10.0-windows\T00.exe'
& $tool sample
& $tool import
& $tool status
```

`sample` dùng kết quả dựng sẵn. `import` nhận URL gốc, URL đã chuyển, tên và tiền ước tính VND tùy chọn, chỉ giữ trong bộ nhớ. Không có lệnh đăng bài, gửi bình luận hoặc rút tiền.

## Chạy Gemini thật

**Bảo vệ khóa.** Nếu đã chia sẻ khóa trong hội thoại, tạo khóa thay thế ở [AI Studio](https://aistudio.google.com/api-keys), nhập khóa mới tại ô ẩn của `key`, kiểm tra, rồi vô hiệu hóa khóa cũ và rà soát usage theo [hướng dẫn của Google](https://ai.google.dev/gemini-api/docs/api-key#leak-response). Không dán khóa vào dòng lệnh, chat hoặc tệp cấu hình.

```powershell
& $tool key
& $tool test
& $tool setup
& $tool demo
& $tool demo
& $tool status
```

1. Chỉ cần `key` khi cài lần đầu hoặc thay khóa. Công cụ giữ một khóa đang dùng trong `%LOCALAPPDATA%\JcoolAffiliateFactory\T00\state.dpapi` bằng DPAPI CurrentUser. Đổi khóa sẽ xóa lựa chọn model và cache, giữ bộ đếm và trạng thái tạm dừng. Công cụ bỏ qua khóa và base URL môi trường.
2. `test` là Test Connection, gọi danh sách model và lọc các ứng viên tạo văn bản. Tìm thấy model chưa chứng minh model miễn phí.
3. Mở [Rate Limit](https://aistudio.google.com/rate-limit) và chọn chính xác dự án của khóa. Kiểm tra Free tier, model, [giá tiêu chuẩn](https://ai.google.dev/gemini-api/docs/pricing) và quota đang áp dụng. Không bật billing. Nếu không xác nhận được, dừng bằng Ctrl+C.
4. `setup` cho chọn ID hoặc số thứ tự. Nhập RPM, TPM đầu vào, RPD đúng như dự án đang hiển thị dưới dạng số nguyên. Sau đó nhập trần lượt tạo và ngân sách token/ngày của riêng bạn. Xác nhận bằng `FREE` khi đủ điều kiện. Lệnh thử JSON thật, tính vào ngân sách. Chỉ lưu lựa chọn nếu thử thành công.
5. `demo` dùng hai bình nước giả và một yêu cầu mua hàng giả. Kết quả là bản nháp cần duyệt. Chạy lại trong 30 phút để kiểm tra cache. Khi sang ngày mới theo Pacific Time, chạy lại `setup` trước khi tạo mới. Nếu đã có lựa chọn hợp lệ, dùng thẳng `demo`.
6. `status` không gọi mạng. HTTP đếm cả liệt kê model, đếm token và retry. Generations là số lần thử tạo. Reserved là phần ngân sách giữ lại khi thiếu metadata. `logout` xóa khóa và cache cục bộ. Việc thu hồi khóa trên Google thực hiện riêng.

Không dùng thông tin nhận dạng, bí mật kinh doanh hay dữ liệu cá nhân cho thử nghiệm miễn phí. Xem [điều khoản dữ liệu của Gemini](https://ai.google.dev/gemini-api/terms#unpaid-services). Các hạn mức quan sát trong báo cáo là ảnh chụp tại một thời điểm và không được tái sử dụng tự động cho dự án khác.
