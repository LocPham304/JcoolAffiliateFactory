# T00 · Kết quả kiểm chứng kỹ thuật

**12/12/2026 · Jcool Affiliate Factory · Dừng ở T00**

Đã xác minh đường gọi Gemini thật từ Windows, JSON có schema, giới hạn cục bộ và cache. Có thể tiếp tục chuẩn bị bản nháp cục bộ. **Chưa đủ căn cứ để tự động chuyển link, công bố link hay tính hoa hồng từ đơn của người khác.** T01 chưa triển khai.

## E1 · Môi trường

| Hạng mục | Kết quả đo trên máy |
|---|---|
| Windows | Windows 11 Home Single Language 25H2, build 26200.9711. Dùng build và DisplayVersion để nhận diện vì trường ProductName cũ trong registry còn ghi Windows 10. |
| .NET | SDK 10.0.403, MSBuild 18.9.15, .NET, ASP.NET Core và Windows Desktop Runtime 10.0.14. Có bộ tham chiếu Windows Desktop. |
| Công cụ | Git 2.52.0.windows.1, VS Code, Node.js 22.22.0 và npm. Không tìm thấy devenv, msbuild độc lập, gh hay Playwright CLI toàn cục trên PATH. Có thể build bằng dotnet. |
| Trình duyệt | Chrome 158.0.8127.108 và Edge 158.0.4370.61. Cache máy có chromium_headless_shell-1255. |
| Playwright | [Microsoft.Playwright](https://www.nuget.org/packages/Microsoft.Playwright/) có target .NET Standard 2.0 tương thích .NET 10. Chưa thấy gói .NET trong cache ban đầu, chưa thử khởi động browser qua SDK. Cần [cài browser khớp phiên bản](https://playwright.dev/dotnet/docs/intro) nếu được phép sử dụng. |
| Kho mã | Thư mục ban đầu trống, đã khởi tạo Git main tại C:\Project\JcoolAffiliateFactory. Không cấu hình remote hay push. Chỉ có prototype, kiểm thử và tài liệu. |

Lệnh kiểm tra gồm dotnet --list-sdks, dotnet --list-runtimes, dotnet msbuild -version, git --version, Get-Command và đọc phiên bản tệp trình duyệt. Đã dùng gói có sẵn trong NuGet cache. Bước restore ngoại tuyến tắt NuGet Audit cho riêng lần chạy đó, chưa có kết quả quét lỗ hổng phụ thuộc.

## E2 · Hạn mức thực trên Google AI Studio

Ban đầu dashboard mở dự án khác. Sau khi nhận ảnh của người vận hành, đã chọn **JcoolAff**, kiểm tra đúng tên và nhãn **Free tier**, mở rộng bảng [Rate Limit](https://aistudio.google.com/rate-limit) và đọc các dòng Text-out models. Không lưu ảnh, ID dự án hoặc khóa vào kho mã.

| Model trên dashboard JcoolAff | RPM | TPM đầu vào | RPD |
|---|---:|---:|---:|
| Gemini 3.5 Flash Lite | 15 | 250.000 | 500 |
| Gemini 3.1 Flash Lite | 15 | 250.000 | 500 |
| Gemini 2.5 Flash Lite | 10 | 250.000 | 20 |
| Gemini 3.8 Flash | 5 | 250.000 | 20 |
| Gemini 3.6 Flash | 5 | 250.000 | 20 |

Các giá trị là trần hiển thị tại thời điểm xem. Bảng dùng số đỉnh trong kỳ và có thể cập nhật trễ. Không lấy các giá trị đó làm số lượt còn lại. [Google áp hạn mức theo dự án](https://ai.google.dev/gemini-api/docs/rate-limits) và reset RPD lúc nửa đêm giờ Thái Bình Dương. Trong mã, trần của người vận hành và quota xác nhận được lưu tách biệt. Không cộng quota theo số key.

## E3 · Kết nối thật và quyết định model

- Đã bỏ qua cấu hình Gemini môi trường có base URL khác Google. Chỉ dùng khóa người vận hành đã lưu qua DPAPI. Không có mã kích hoạt thanh toán, xoay khóa, đổi provider hay chuyển sang model tính phí khi lỗi.
- `T00.exe test` gọi GET /v1beta/models thành công. Bộ lọc trả 9 ứng viên generateContent gồm Flash-Lite 3.5, 3.1, 2.5, Flash 3.8, 3.7, 3.6, 3.5, 2.5 và Pro 2.5. Danh sách này là khả năng API sau lọc, chưa bảo đảm quota của từng model. Thử kết nối đầu tiên rơi vào ngày 11/12 giờ Pacific.
- Chọn **gemini-3.5-flash-lite** vì có mặt trong API và bảng Free Tier JcoolAff, cùng RPD cao nhất trong các dòng đã đối chiếu, ưu tiên bản Flash-Lite mới hơn. Google ghi nhận [structured outputs](https://ai.google.dev/gemini-api/docs/models/gemini-3.5-flash-lite) và [giá Free Tier](https://ai.google.dev/gemini-api/docs/pricing#gemini-3.5-flash-lite) cho nội dung tiêu chuẩn. Chỉ lưu model khi countTokens và generateContent trả được JSON khớp schema kiểm tra.
- Quyết định thử nghiệm cục bộ là **20 lượt tạo và 50.000 token mỗi ngày**. Đây là mức chọn cho T00, có thể đổi trong setup. Xác nhận thủ công mức miễn phí theo dự án. ListModels không chứng thực khóa thuộc dự án nào hay gói cước. Không có thao tác mua dịch vụ.

## E4 · Kết quả Gemini, kiểm tra nội dung và cache

Đầu vào giả gồm bình nước A 500 ml, B 750 ml và câu hỏi tìm bình đúng 500 ml. Kết quả thực tế sau sửa có intent shopping, yêu cầu 500 ml và chọn A. Phần phân tích, phân loại, mã sản phẩm và disclosure dùng giá trị giới hạn trong schema. Bốn trường nội dung do Gemini viết theo dữ kiện và từ vựng của ca thử.

| Trường | Kết quả cuối thu được |
|---|---|
| Facebook | Chào bạn, nếu đang tìm bình nước A 500 ml, bạn có thể tham khảo mẫu này nhé! |
| Threads | Mình gợi ý cho bạn bình nước A 500 ml, phù hợp với nhu cầu của bạn nhé. |
| Mô tả | bình nước A 500 ml |
| Trả lời | Theo đúng dung tích, bạn hãy thử chọn bình nước A 500 ml nhé! |
| Disclosure kèm bài và trả lời | Đây là nội dung tiếp thị liên kết. Mình có thể nhận hoa hồng nếu bạn mua qua liên kết. |

Khi mở rộng từ chọn câu mẫu sang viết tự do, bản thử đầu đã thêm “chính hãng” thiếu căn cứ. Đã đổi bộ kiểm tra để yêu cầu đúng một cụm dữ kiện với từ vựng bao quanh giới hạn, thêm kiểm thử hồi quy và chạy lại Gemini. Bản cuối đã qua kiểm tra. Phạm vi hẹp này chưa chứng minh khả năng kiểm chứng mọi sản phẩm. Nội dung phải qua người duyệt.

| Mốc trong ngày 12/12 Pacific | HTTP lũy kế | Lần thử tạo | Tổng token Google báo | Dự phòng | Cache hit |
|---|---:|---:|---:|---:|---:|
| setup và thử JSON | 5 | 2 | 20 | 523 | 0 |
| Mẫu chọn câu và đọc lại | 7 | 3 | 308 | 523 | 1 |
| Bản viết tự do đầu và đọc lại | 9 | 4 | 681 | 523 | 2 |
| Sau sửa, tạo mới | 11 | 5 | 1.160 | 523 | 2 |
| Chạy lại bằng tiến trình mới | 11 | 5 | 1.160 | 523 | 3 |

Số cuối gồm 605 token vào, 555 token ra, 0 thinking theo metadata. Có một lần thử lại trong setup không ghi nhận được usage. Giữ riêng 523 token dự phòng, chưa biết số thực tế của lần đó. Không suy đoán mã lỗi từ bộ đếm. Cache hit cuối không tăng lưu lượng. Không đăng bài hay gửi dữ liệu người thật.

## E5 · Kiểm thử cục bộ

Build Release thành công. Chạy `dotnet test .\prototypes\T00.Tests -c Release --no-restore` với **29 đạt, 0 lỗi, 0 bỏ qua**.

- [GeminiTests](../prototypes/T00.Tests/GeminiTests.cs) dùng DPAPI thật trong thư mục tạm, đóng rồi mở lại, kiểm tra khóa độc quyền, logout, reset ngày Pacific, phân trang, lọc model, cổng xác minh Free Tier, header, số lượt, ngân sách token, JSON sai hoặc thiếu, cache, hủy và đổi khóa. HTTP giả chứng minh phân biệt 429 ngày/phút, Retry-After, phục hồi sau 503 và không phản chiếu lỗi chứa khóa thử.
- [OtherProbes](../prototypes/T00.Tests/OtherProbes.cs) kiểm tra phiên giả được cấp quyền, khôi phục, hết hạn, thu hồi, đăng xuất, đầu vào nhập tay và chặn sáu trường hợp nội dung thiếu căn cứ. Chưa cấp quyền OAuth Meta thật. Không chủ động gây lỗi quota trên dịch vụ thật.

## E6 và E7 · Nhà cung cấp và kênh xuất bản

**E6.** Trên [vyto.muasam.pro](https://vyto.muasam.pro/) đã thấy nút chuyển đổi và hướng dẫn nhập nhiều dòng. Phiên sẵn có hiển thị các mục chuyển link, đơn hàng và Premium. Không gửi URL, không đọc API nội bộ, không thực hiện giao dịch. Chưa xác nhận điều khoản công khai, hoa hồng khi người khác mua, truy cập API, nguồn ảnh, đồng bộ đơn/click hoặc phân bổ theo chiến dịch.

**E7.** Chạy `T00.exe import` với URL mẫu thuộc shopee.vn, URL đích example.invalid và ước tính 123.45 VND. Lệnh báo đã nhập vào bộ nhớ, chưa xác minh. Ca kiểm thử từ chối tên miền giả, HTTP, URL giống nhau, giao thức không hợp lệ và số tiền âm.

[Ma trận](INTEGRATION-MATRIX.md) ghi rõ quyền Facebook Pages, Threads, tìm kiếm, trả lời, insights, hạn mức và App Review. Nghiên cứu tài liệu chính thức, chưa có thử đăng hoặc OAuth thật. Không gửi liên hệ thay người vận hành.

## Việc cần làm và điểm dừng

1. Người vận hành nên thay khóa đã xuất hiện trong hội thoại, chỉ nhập ở ô ẩn của `key`, chạy `test` và `setup`, sau đó thu hồi khóa cũ và kiểm tra usage. Xem [quy trình Google](https://ai.google.dev/gemini-api/docs/api-key#leak-response).
2. Xin xác nhận nhà cung cấp cho phép marketing công khai và có cơ chế attribution hợp lệ trước khi triển khai. Chuẩn bị Meta app, tài khoản thử và phương án OAuth desktop đúng chính sách.
3. Khuyến nghị [ứng dụng Windows cục bộ theo mô-đun](ARCHITECTURE.md). [Đề xuất T01](TASKS.md) chỉ gồm khung WPF, cấu hình, persistence tối thiểu và smoke test. **Không có T01 trong lần bàn giao này.**

Xem commit T00 tại kho cục bộ bằng `git log -1 --format=%H -- docs/T00-REPORT.md`. Mã commit cụ thể được ghi trong thông báo bàn giao.
