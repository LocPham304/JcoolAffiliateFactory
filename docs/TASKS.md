# Lộ trình và điểm dừng

| Mốc | Phạm vi | Trạng thái |
|---|---|---|
| T00 | Kiểm tra môi trường, nghiên cứu, prototype Gemini Free Tier, tài liệu và kiểm thử (`bd3ec8b`) | Hoàn thành ([báo cáo T00](T00-REPORT.md)). |
| T01 | Integration Prototype: giữ nguyên T00, hợp đồng tích hợp, khảo sát Muasam.pro, adapter Threads & Facebook Pages (Graph API v27.0), sản phẩm thật + media, dry run đầu-cuối, khả thi Opportunity Engine và kiểm thử | **Hoàn thành — Dừng tại T01 ([báo cáo T01](T01-REPORT.md)). Chờ phê duyệt T02.** |
| T02 | Project Bootstrap & Core Local Foundation (WPF .NET 10 Lean MVP) | **Chưa bắt đầu. Chờ phê duyệt riêng.** |
| T03 | Account & Live Social Verification (OAuth thật cho Threads/Facebook Page khi đã có Meta App) | Đề xuất |
| T04 | Affiliate & Product Catalog Workflow (nhập tay ưu tiên; chỉ mở rộng tự động khi có xác nhận từ nhà cung cấp) | Đề xuất |
| T05 trở đi | Content & Approval Queue, Opportunity Hunter có kiểm duyệt, Scheduling cục bộ, Reconciliation & Diagnostics | Chưa lập kế hoạch triển khai chi tiết |

## Phạm vi T02 đề xuất (nếu được phê duyệt)

- Khởi tạo solution sản phẩm C# .NET 10 và khung WPF cục bộ (WPF UI, `CommunityToolkit.Mvvm`, DI, Serilog lọc trường nhạy cảm).
- Thiết lập SQLite + EF Core với migration tối thiểu cho dữ liệu không nhạy cảm: sản phẩm, metadata đã kiểm duyệt, bộ ảnh được phép, bản nháp, lịch sử duyệt và biên nhận chống trùng (`Attempts` / `NEEDS-RECONCILIATION`).
- Đưa các hợp đồng đã kiểm chứng ở T00/T01 (`IAIProvider`, `IAffiliateProvider`, `ISocialPublisher`, `IOpportunitySource`, `ICredentialStore`) và lớp `ProtectedStore<T>` (DPAPI `CurrentUser`) vào dự án sản phẩm sau khi rà soát.
- Xây dựng màn hình tối thiểu: Trạng thái tài khoản & quota Gemini, Nhập sản phẩm thủ công, Tạo & Duyệt bản nháp (kèm `CancellationToken`), và kiểm thử khói (smoke test) đóng/mở lại ứng dụng.
- Cập nhật `.gitignore` cho cây mã nguồn sản phẩm (`src/`, `tests/`).

Không bao gồm ở T02: tự động đăng bài hàng loạt, tự động hóa `vyto.muasam.pro` khi chưa có cấp phép, đa tài khoản, triển khai cloud hoặc tự rút tiền.

## Việc người vận hành cần chuẩn bị trước khi mở rộng sang kết nối thật

1. Tạo khóa Gemini thay thế trên [AI Studio](https://aistudio.google.com/api-keys), cập nhật bằng `T00.exe key` + `test` + `setup`, rồi thu hồi khóa cũ đã từng xuất hiện trong hội thoại.
2. Xác nhận với `vyto.muasam.pro` quyền quảng bá công khai, điều kiện hưởng hoa hồng từ đơn của bên thứ ba (Shopee/TikTok Shop), khả năng API/tự động hóa và sub-ID.
3. Tạo Meta Developer App, cấu hình Redirect HTTPS, mời tài khoản Threads Tester và/hoặc chuẩn bị Facebook Page thử có tác vụ `CREATE_CONTENT`, rồi chạy `T01.exe threads-auth` / `T01.exe facebook-page` để hoàn tất kiểm chứng kết nối thật.
