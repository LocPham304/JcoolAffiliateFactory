# Jcool Affiliate Factory

Đọc [báo cáo T00](docs/T00-REPORT.md), [ma trận tích hợp](docs/INTEGRATION-MATRIX.md) và [danh sách việc](docs/TASKS.md) trước khi tiếp tục.

- Chỉ thực hiện giai đoạn người vận hành giao. Dừng ở T00 cho tới khi T01 được duyệt riêng. Giữ mã thử nghiệm trong `prototypes/`.
- Ưu tiên một người dùng Windows, .NET 10, vận hành cục bộ. Không thêm dịch vụ trả phí, bật billing hay tự đổi nhà cung cấp khi gặp lỗi.
- Gemini là mặc định qua `IAIProvider`. Kiểm tra danh sách model, gói và quota của đúng dự án trước khi thử JSON. Không dùng cấu hình proxy hoặc khóa có sẵn của công cụ khác.
- Chỉ nhập khóa qua ô ẩn. Mã hóa bằng DPAPI CurrentUser ngoài Git. Cấm đưa khóa, token, cookie, hồ sơ trình duyệt, dữ liệu cá nhân hay log HTTP thô vào prompt, tham số lệnh, Git và báo cáo. Dùng dữ liệu giả khi thử Free Tier.
- Tôn trọng điều khoản và phạm vi cấp quyền. Không lấy API nội bộ, gửi bình luận hàng loạt, vượt CAPTCHA, tự rút tiền hoặc tự đăng bài. Duyệt từng trả lời và công khai quan hệ tiếp thị.
- Chỉ gắn VERIFIED cho đúng phạm vi đã kiểm chứng kèm bằng chứng. Tách kiểm thử giả lập, giao diện nhìn thấy và phép thử thật. Trước khi commit, kiểm tra tệp được stage và chạy kiểm thử theo README.
