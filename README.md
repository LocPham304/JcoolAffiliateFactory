# Jcool Affiliate Factory

**T01 · Integration Prototype** cho một người dùng Windows. Dùng Gemini thật để thử bản nháp sản phẩm. Phần xuất bản là **dry run**, chưa có Meta App và chưa xác nhận quyền affiliate công khai. Không có lệnh CLI đăng bài. T02 chưa bắt đầu.

- [Báo cáo T01 và hướng dẫn thiết lập Meta](docs/T01-REPORT.md) · [Mẫu Threads đã duyệt thử](docs/T01-THREADS.html)

- [Kết quả và giới hạn T00](docs/T00-REPORT.md) · [Ma trận tích hợp](docs/INTEGRATION-MATRIX.md)
- [Yêu cầu sản phẩm](docs/PRD.md) · [Đặc tả](docs/SRS.md) · [Kiến trúc](docs/ARCHITECTURE.md) · [Lộ trình](docs/TASKS.md)

## T01 trên Windows với .NET 10 SDK

Chạy từ PowerShell tại thư mục gốc. Dùng kho và lưu lượng chung với T00. Cấu hình Gemini trước theo phần bên dưới nếu chưa có model được xác minh trong ngày Pacific hiện tại.

```powershell
dotnet build .\prototypes\T01 -c Release
dotnet test .\prototypes\T01.Tests -c Release -m:1
$integration = '.\prototypes\T01\bin\Release\net10.0-windows\T01.exe'
& $integration import
& $integration media
& $integration dry-run
& $integration fashion
& $integration review
```

- `import` kiểm tra riêng một bản ghi nhập tay. Trừ URL sản phẩm, có thể để trống mọi trường. Chỉ nhập dữ liệu có quyền sử dụng. Lệnh không mở link, không lưu kết quả hay gửi cho AI.
- `media` phân giải bộ ảnh theo ID sản phẩm từ URL đầy đủ (ưu tiên thư mục ảnh gốc có `source.json` đã duyệt `ApprovedForUse = true`, hoặc tạo bộ 3 ảnh minh họa AI gắn nhãn rõ ràng).
- `dry-run` nhập ba bản ghi công khai đã chọn (Shopee và TikTok Shop) và chạy một tác vụ Gemini. `fashion` thử riêng sản phẩm jean trắng theo phong cách Threads. Mỗi lệnh có thể phát sinh gọi API. Dùng tối đa 20 lượt tạo và 50.000 token/ngày, bao gồm lượt thử lại và các lần chạy T00. Chỉ tên đã kiểm tra và tình huống tự soạn được đưa vào yêu cầu.
- `review` mở lại nháp Threads gần nhất. Nhập `APPROVE` hoặc `REJECT`, một dấu cách rồi mã SHA-256 đầy đủ đang hiện. Enter giữ nguyên. Mã SHA-256 bao phủ kênh mô phỏng, văn bản và bộ ảnh đi kèm (nếu có); thay đổi văn bản hoặc ảnh sẽ đặt lại trạng thái về chờ duyệt. Duyệt ở đây chỉ áp dụng cho nội dung dry run. Mẫu đã duyệt trong báo cáo là bản lưu riêng.
- Mở `docs/T01-THREADS.html` cùng thư mục với `t01-outfits.png`. Ba khung là minh họa AI, vị trí link để trống. Không cần mạng để xem.
- `threads-auth`, `facebook-page` phục vụ thử xác thực khi có app. `threads-status`, `facebook-status` kiểm tra qua API khi đã có token. `threads-logout`, `facebook-logout` chỉ quên token trên máy. Xem điều kiện trong [báo cáo](docs/T01-REPORT.md). Không nhập bí mật vào tham số lệnh.

## T00 và cấu hình Gemini dùng chung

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
