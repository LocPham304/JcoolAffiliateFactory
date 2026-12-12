# Kiến trúc đề xuất sau T00

Một tiến trình Windows, một người dùng, dữ liệu cục bộ. T00 chỉ có console và kiểm thử. Chưa khởi tạo ứng dụng WPF, solution sản phẩm, database hay scheduler.

| Thành phần đề xuất | Phạm vi và điểm kiểm soát |
|---|---|
| Desktop UI | .NET 10, WPF, WPF UI và CommunityToolkit.Mvvm. Tách cấu hình tài khoản, sản phẩm, duyệt bản nháp, hàng đợi và chẩn đoán. ViewModel nhận trạng thái và lệnh hủy. |
| Account Manager | OAuth qua trình duyệt hệ thống khi nền tảng cho phép. Kiểm tra state và redirect, quyền, hạn và thu hồi. DPAPI CurrentUser giữ token ngoài Git. Không nhúng app secret vào ứng dụng phân phối. Nếu nền tảng yêu cầu trao đổi bí mật ở server, chặn luồng tới khi có cách được duyệt. |
| Affiliate Provider Adapter | Nhập tay trước. Chỉ dùng API chính thức hoặc Playwright khi có quyền rõ ràng. Không chia sẻ cookie giữa dịch vụ. Không thao tác rút tiền. |
| Product Repository | SQLite và EF Core cho hàng, thuộc tính có nguồn, thời điểm xác minh, ảnh được phép, URL gốc và URL liên kết. Tránh ghi đè lịch sử chuyển đổi. |
| AI Content Engine | Lọc nguồn, ẩn dữ liệu riêng, giới hạn ngân sách, cache, gọi IAIProvider, kiểm tra JSON và dữ kiện, chuyển sang duyệt. |
| Opportunity Hunter | Lọc trùng, kiểm quyền nguồn, trích nhu cầu, lọc điều kiện cứng trước khi AI xếp hạng, cho phép kết quả không khớp. |
| Social Publisher Adapters | Facebook Page và Threads tách biệt. Kiểm tra quyền, nội dung, disclosure, trạng thái hàng đợi, hạn mức nền tảng và xác nhận trước mỗi lần gửi. |
| Campaign Scheduler | Quartz.NET chạy cục bộ khi ứng dụng hoạt động. Lưu hạn gửi UTC và múi giờ. Không đăng bù hàng loạt sau khi máy ngủ. |
| Revenue Tracker | Đối soát theo ID đơn và trạng thái từ nguồn được phép. Giữ riêng ước tính và đã xác nhận. Bỏ trống attribution khi không có bằng chứng. |
| Activity Logger | Serilog với danh sách trường cho phép gồm thời điểm, loại thao tác, trạng thái, mã HTTP, số token và mã công việc cục bộ. Không ghi header, body, URL nhạy cảm hay toàn bộ exception. |

## Ranh giới đã thử

- [AiEngine.cs](../prototypes/T00/AiEngine.cs) định nghĩa `IAIProvider` với tên, truy vấn model và sinh JSON theo schema. Test Connection chạy truy vấn model. Xác nhận Free Tier và thử schema trước khi lưu lựa chọn. Chỉ ghi cache sau kiểm tra kết quả.
- [GeminiProvider.cs](../prototypes/T00/GeminiProvider.cs) dùng HttpClient với [REST chính thức](https://aistudio.google.com/api-reference/generate-content/generate-content). Cách này cho phép kiểm soát URL, header, retry và ghi nhận từng lần thử. Không dùng endpoint trung gian. Giới hạn Flash-Lite, Flash và Pro phiên bản cụ thể có generateContent. Loại nhánh âm thanh, hình, live và preview. Tên có định dạng mới cần rà soát lại.
- Adapter tương lai có thể ánh xạ sang model list, JSON schema và usage của OpenAI-compatible hoặc Ollama. Tách khóa, endpoint, cache và giới hạn từng nhà cung cấp. Giữ bước kiểm tra schema ở ứng dụng. Không tự chuyển nhà cung cấp khi hết quota.
- [LocalState.cs](../prototypes/T00/LocalState.cs) khóa độc quyền lúc chạy, mã hóa trạng thái và ghi thay thế. Một ngày theo Pacific Time, cửa sổ trượt một phút. Giữ lượt và dự phòng token trước khi gửi. Giải phóng dự phòng khi có tổng token thực tế. Không lấy bộ đếm này làm báo cáo thanh toán.
- [AccountProbe.cs](../prototypes/T00/AccountProbe.cs) thử giao thức phiên bằng authority giả. Key Gemini và quyền OAuth của Meta độc lập. Xóa khóa cục bộ khác với thu hồi trên máy chủ.

## Điều phối dự kiến

Luồng đi từ nháp → chờ duyệt → đã duyệt → chờ lịch → đang gửi → đã xác nhận. Thay đổi nội dung hay URL hủy duyệt cũ. Khóa chống trùng gồm kênh, tài khoản, đích, nội dung chuẩn hóa và URL. Nếu mất kết nối sau khi gửi, tra cứu ID từ xa trước khi thử lại. Giữ trạng thái chưa rõ nếu thiếu bằng chứng. Pause ngăn nhận việc mới. Stop hủy thao tác có thể hủy và giữ kết quả đã xác nhận. Hết quota AI chỉ chặn việc cần gọi AI.
