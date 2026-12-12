# Jcool Affiliate Factory

Đọc [báo cáo T00](docs/T00-REPORT.md), [báo cáo T01](docs/T01-REPORT.md), [báo cáo T02](docs/T02-REPORT.md), [thiết kế CSDL](docs/DATABASE.md), [ma trận tích hợp](docs/INTEGRATION-MATRIX.md) và [danh sách việc](docs/TASKS.md) trước khi tiếp tục.

- Chỉ thực hiện giai đoạn người vận hành giao. Dừng sau mỗi giai đoạn hoàn tất cho tới khi giai đoạn tiếp theo được duyệt riêng. Giữ mã nguồn sản phẩm trong `src/`, `tests/` (`JcoolAffiliateFactory.sln`) và giữ nguyên mã tham chiếu trong `prototypes/`.
- Kiến trúc sản phẩm đã được phê duyệt cho một người dùng Windows x64, vận hành cục bộ: C#, .NET 10 LTS, WPF thuần với `ResourceDictionary` / `ControlTemplate` và dark theme, MVVM nhẹ (`ObservableObject`, `INotifyPropertyChanged`, `RelayCommand`, `AsyncRelayCommand`), `Microsoft.Data.Sqlite` + `Dapper` kèm migration SQL có phiên bản chạy trong transaction, `Microsoft.Extensions.Hosting`, `Microsoft.Extensions.DependencyInjection`, `Serilog` có lọc dữ liệu nhạy cảm, Windows DPAPI `CurrentUser`, và `xUnit`. Không thêm dịch vụ trả phí, bật billing hay tự đổi nhà cung cấp khi gặp lỗi.
- Gemini là mặc định qua `IAIProvider` (ưu tiên cấu hình `gemini-3.5-flash-lite`, giữ trần thử nghiệm nội bộ 20 lượt tạo và 50.000 token/ngày). Kiểm tra danh sách model, gói và quota của đúng dự án trước khi thử JSON. Không gọi API ngoài khi mở ứng dụng. Không dùng cấu hình proxy hoặc khóa có sẵn của công cụ khác.
- Chỉ nhập khóa qua ô ẩn. Mã hóa bằng DPAPI CurrentUser ngoài Git (`%LOCALAPPDATA%\JcoolAffiliateFactory\App\credentials\credentials.dpapi`). Không tự di chuyển khóa cũ đã lộ hoặc bị thu hồi. Cấm đưa khóa, token, cookie, hồ sơ trình duyệt, tệp `.db`, dữ liệu cá nhân hay log HTTP thô vào prompt, tham số lệnh, Git và báo cáo. Không bao giờ tắt kiểm tra chứng chỉ TLS hoặc `git sslVerify`.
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
- Cơ sở dữ liệu cục bộ chứa thông tin cá nhân (`*.db`, `*.db-wal`, `*.db-shm`, `*.sqlite*`).

Không bao giờ dùng force push và không bao giờ tắt kiểm tra chứng chỉ TLS/SSL. Nếu push thất bại do xác thực, lỗi chứng chỉ TLS/mạng, bảo vệ nhánh, xung đột từ xa hoặc thay đổi bị từ chối, giữ nguyên commit cục bộ, dừng và báo cáo chính xác blocker mà không ghi đè lịch sử từ xa.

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
