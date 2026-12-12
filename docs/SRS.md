# Đặc tả yêu cầu · T00

Đối chiếu kết quả tại [ma trận](INTEGRATION-MATRIX.md). Các yêu cầu vận hành đầy đủ thuộc thiết kế cho giai đoạn sau.

## AI và dữ liệu

| Mã | Tiêu chí chấp nhận | Phạm vi kiểm chứng |
|---|---|---|
| AI-01 | C# gọi Gemini Developer API qua HTTPS chính thức. Gửi key ở header x-goog-api-key, cấm redirect. Không bật billing, không tìm khóa từ cấu hình của phần mềm khác. | T00 |
| AI-02 | Test Connection đọc hết các trang models, kiểm tra generateContent, ưu tiên Flash-Lite rồi Flash. Không mặc định model khi chưa xác minh. | T00 |
| AI-03 | Chọn đúng model trong danh sách hiện hành. Xác nhận Free Tier, RPM, TPM, RPD dương của dự án, trần cục bộ hợp lệ và thử JSON thành công trước khi lưu. Kiểm lại khi đổi key hoặc sang ngày Pacific mới. | T00, cần người xem AI Studio |
| AI-04 | Sinh JSON theo schema. Phân tích, nhận diện intent, tiêu chí, ghép sản phẩm, mô tả, Facebook, Threads, phản hồi và disclosure. Từ chối JSON thiếu trường, bị cắt, sai sản phẩm hoặc thêm dữ kiện ngoài mẫu. | T00 với một tình huống cố định |
| AI-05 | Đếm HTTP riêng với lượt generateContent, kể cả retry. Bộ đếm input, output, thinking, tổng Google trả về và dự phòng tách biệt. Lưu trước khi gửi. | T00 |
| AI-06 | Giới hạn lượt tạo và token mỗi ngày. Không vượt RPD do người dùng xác nhận. Kiểm tra RPM và TPM trên cửa sổ trượt 60 giây. Dùng countTokens và trần output để giữ ngân sách. Cùng một máy dùng chung bộ đếm qua đổi key, không xoay key để né quota. | T00, cục bộ, không biết lưu lượng từ ứng dụng khác |
| AI-07 | Chỉ cache kết quả hợp lệ. Khóa SHA-256 gồm provider, model, prompt, schema, trần output. Tối đa một mục trong 30 phút, kiểm tra lại khi đọc. Cache hit không tạo HTTP. Đổi key hoặc model xóa cache. | T00 |
| AI-08 | Pause khi hết quota. Tôn trọng Retry-After và RetryInfo. Không gửi lại lỗi xác thực. Cho phép hủy. Không tự dùng provider hoặc model khác. | T00, lỗi kiểm thử mô phỏng |
| AI-09 | IAIProvider độc lập API cụ thể. Có thể viết adapter OpenAI-compatible hoặc Ollama theo cùng hợp đồng. | T00 chỉ có Gemini |
| SEC-01 | Khóa cục bộ, cache và phiên mã hóa bằng Windows DPAPI CurrentUser ở LocalAppData. Không truyền khóa qua tham số, URL, log hoặc Git. Không in body lỗi. Thay key làm mất lựa chọn model cũ. | T00 |
| SEC-02 | Không chuyển dữ liệu cá nhân, bí mật hoặc nội dung bên thứ ba chưa đủ quyền vào Gemini Free Tier. Chỉ dùng tình huống giả cho thử nghiệm. | T00 |
| ACC-01 | Xác nhận quyền, khôi phục phiên, phát hiện hết hạn, thu hồi, xóa phiên. Khi thu hồi lỗi phải báo rõ chưa xác nhận phía máy chủ. | Mô phỏng T00, chờ OAuth thật |
| AFF-01 | Chấp nhận URL HTTPS hợp lệ ở sàn đã biết, URL sau chuyển đổi khác URL gốc, tên, ước tính VND tùy chọn không âm. Không mở link hoặc coi dữ liệu nhập tay là đã đối soát. | T00 nhập trong bộ nhớ |

## Hành vi lỗi đã thiết kế cho prototype

- Hết quota ngày, quota bằng 0, HTTP 402 hay 429 không có thời gian thử lại và không rõ chu kỳ sẽ chặn API đến nửa đêm Pacific. Hạn mức theo phút sẽ hoãn đến lần tiếp theo đủ điều kiện. Cửa sổ phút vẫn áp dụng khi đổi ngày.
- HTTP 408, 500, 502, 503, 504, timeout và lỗi mạng có tối đa hai lần thử lại với backoff lũy thừa và jitter. Khi phải chờ trên 10 giây hoặc hết số lần thử, ghi thời điểm được thử lại rồi trả điều khiển cho người dùng. Không chạy nền.
- Bộ đếm trừ dự phòng khi có totalTokenCount. Nếu kết quả truyền tải không rõ, dự phòng còn lại đến hết ngày. Tổng token quan sát và ngân sách cục bộ có thể khác nhau. Nếu API không trả usage, không suy đoán lượng đã tiêu thụ.
- Lệnh mới kiểm tra trạng thái đã lưu. Tác vụ bị hoãn không tự gửi lại. Cache hợp lệ đọc được khi hết quota vì không phát sinh API.

## Điều kiện nghiệm thu ở giai đoạn sản phẩm

| Mã | Điều kiện |
|---|---|
| OPS-01 | Start/Pause/Resume/Stop và CancellationToken kiểm soát từng công việc. Kiểm thử tiếp tục sau khi tắt máy, không bỏ qua duyệt. |
| OPS-02 | Kiểm tra trùng theo tài khoản, kênh, đích, nội dung và URL. Xác minh kết quả chưa rõ trước khi gửi lại. |
| OPS-03 | Chặn xuất bản khi thiếu quyền, disclosure, dữ kiện đã kiểm chứng hoặc phê duyệt. Mọi phản hồi cộng đồng đều duyệt riêng. Tôn trọng hạn mức nền tảng. |
| OPS-04 | Nhật ký lọc trường, trạng thái dễ hiểu, hướng khắc phục, không lưu nội dung nhạy cảm. Không có lệnh rút tiền. |
| OPS-05 | Chỉ cho phép đối soát theo dữ liệu hợp lệ của nhà cung cấp. Chưa rõ attribution thì để trống. Không tự xác nhận doanh thu. |
