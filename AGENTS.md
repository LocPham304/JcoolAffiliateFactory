# Jcool Affiliate Factory

Đọc [báo cáo T00](docs/T00-REPORT.md), [báo cáo T01](docs/T01-REPORT.md), [ma trận tích hợp](docs/INTEGRATION-MATRIX.md) và [danh sách việc](docs/TASKS.md) trước khi tiếp tục.

- Chỉ thực hiện giai đoạn người vận hành giao. Dừng sau mỗi giai đoạn hoàn tất cho tới khi giai đoạn tiếp theo được duyệt riêng. Giữ mã thử nghiệm trong `prototypes/`.
- Ưu tiên một người dùng Windows, .NET 10, vận hành cục bộ. Không thêm dịch vụ trả phí, bật billing hay tự đổi nhà cung cấp khi gặp lỗi.
- Gemini là mặc định qua `IAIProvider`. Kiểm tra danh sách model, gói và quota của đúng dự án trước khi thử JSON. Không dùng cấu hình proxy hoặc khóa có sẵn của công cụ khác.
- Chỉ nhập khóa qua ô ẩn. Mã hóa bằng DPAPI CurrentUser ngoài Git. Cấm đưa khóa, token, cookie, hồ sơ trình duyệt, dữ liệu cá nhân hay log HTTP thô vào prompt, tham số lệnh, Git và báo cáo. Dùng dữ liệu giả khi thử Free Tier.
- Tôn trọng điều khoản và phạm vi cấp quyền. Không lấy API nội bộ, gửi bình luận hàng loạt, vượt CAPTCHA, tự rút tiền hoặc tự đăng bài. Duyệt từng trả lời và công khai quan hệ tiếp thị.
- Chỉ gắn VERIFIED cho đúng phạm vi đã kiểm chứng kèm bằng chứng. Tách kiểm thử giả lập, giao diện nhìn thấy và phép thử thật.

## Quy trình Git tự động (Commit & Push)

Người vận hành đã ủy quyền tự động commit và push lên `origin/main` sau khi hoàn tất mỗi nhiệm vụ. Không cần phê duyệt bổ sung cho các lần push thông thường.

Sau khi hoàn tất mỗi nhiệm vụ:

1. Chạy build và kiểm thử bắt buộc theo [README](README.md).
2. Xác minh đầy đủ tiêu chí nghiệm thu của nhiệm vụ.
3. Cập nhật tài liệu liên quan và báo cáo nhiệm vụ.
4. Kiểm tra `git status` và `git diff`.
5. Quét thay đổi để phát hiện bí mật và thông tin nhạy cảm.
6. Chỉ stage các tệp thuộc nhiệm vụ đã hoàn tất.
7. Tạo commit Git có mô tả rõ ràng.
8. Tự động push commit lên `origin/main`.
9. Xác minh nhánh từ xa (`origin/main`) đã chứa commit mới.
10. Xác nhận working tree sạch.

## Yêu cầu bảo mật khi commit và push

Không bao giờ commit hoặc push:

- API keys và access tokens.
- Mật khẩu.
- Cookies và hồ sơ trình duyệt.
- Kho lưu thông tin xác thực cục bộ (`*.dpapi`, `.env*`, `secrets.*`).
- Thông tin tài khoản nhạy cảm.
- Dữ liệu tài chính cá nhân.
- Cơ sở dữ liệu cục bộ chứa thông tin cá nhân.

Không bao giờ dùng force push. Nếu push thất bại do xác thực, bảo vệ nhánh, xung đột từ xa hoặc thay đổi bị từ chối, dừng và báo cáo chính xác blocker mà không ghi đè lịch sử từ xa.

## Báo cáo hoàn tất bắt buộc

Mọi báo cáo hoàn tất nhiệm vụ phải bao gồm:

- Kết quả build.
- Kết quả kiểm thử.
- Tóm tắt triển khai.
- Các blocker còn lại.
- Mã commit Git.
- Trạng thái Git push.
- Nhánh từ xa.
- Trạng thái working tree.
