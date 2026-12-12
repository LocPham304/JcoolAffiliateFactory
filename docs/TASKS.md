# Lộ trình và điểm dừng

| Mốc | Phạm vi | Trạng thái |
|---|---|---|
| T00 | Kiểm tra môi trường, nghiên cứu, prototype Gemini Free Tier, tài liệu và kiểm thử (`bd3ec8b`) | Hoàn thành ([báo cáo T00](T00-REPORT.md)). |
| T01 | Integration Prototype: hợp đồng tích hợp, khảo sát Muasam.pro, adapter Threads & Facebook Pages (Graph API v27.0), sản phẩm thật + media, dry run đầu-cuối, Opportunity Engine và kiểm thử (`28bb709`) | Hoàn thành ([báo cáo T01](T01-REPORT.md)). |
| T02 | Project Bootstrap & Core Foundation: solution sản phẩm `JcoolAffiliateFactory.sln`, WPF thuần dark theme + MVVM nhẹ, SQLite + Dapper + migration SQL có phiên bản, DPAPI, Serilog lọc bí mật, Worker nền, kế thừa T00/T01, kiểm thử và smoke test WPF | **Hoàn thành — Dừng tại T02 ([báo cáo T02](T02-REPORT.md)). Chờ phê duyệt T03.** |
| T03 | Account & Credential Management UI + Gemini Setup/Key Entry + Product Catalog Manual Import UI | **Chưa bắt đầu. Chờ phê duyệt riêng.** |
| T04 | Content Generation, Draft Review Queue & Dry-Run / Live Publishing Gate UI | Đề xuất |
| T05 trở đi | Live Meta OAuth Verification (khi có Meta App), Opportunity Hunter có kiểm duyệt, Local Scheduler, Reconciliation & Diagnostics | Chưa lập kế hoạch triển khai chi tiết |

## Phạm vi T03 đề xuất (chưa bắt đầu, chờ phê duyệt)

- Màn hình quản lý tài khoản & bảo mật cục bộ: nhập/thay thế/xóa khóa Gemini bằng `PasswordBox` (không lưu rõ), chạy `Test Connection` + chọn model Free Tier và xác nhận hạn mức dự án ngay trên WPF UI (không bật billing).
- Màn hình nhập và quản lý danh mục sản phẩm thủ công (`Products` + `AffiliateLinks` trên SQLite): dán URL Shopee/TikTok Shop/Lazada, kiểm tra hợp lệ, nhập tùy chọn tiêu đề, URL đã chuyển, `%`, ước tính VND, và gắn thư mục ảnh đã duyệt/minh họa.
- Chuẩn hóa hệ thống giao diện chi tiết (`design_UI/` + hoàn thiện `Themes/DarkTheme.xaml`) cho các màn hình sản phẩm đầu tiên.
- Giữ nguyên nguyên tắc an toàn: không tự động hóa `vyto.muasam.pro` khi chưa có giấy phép, không tự đăng bài thật khi chưa có Meta App và xác nhận người vận hành.

## Blocker vận hành còn mở từ T01

1. Thay và thu hồi khóa Gemini cũ đã xuất hiện trong hội thoại trước T00 tại [AI Studio](https://aistudio.google.com/api-keys).
2. Xác nhận với `vyto.muasam.pro` quyền quảng bá công khai, hoa hồng từ đơn bên thứ ba và khả năng API/tự động hóa.
3. Tạo Meta Developer App, cấu hình Redirect HTTPS, tài khoản Threads Tester và Facebook Page thử có tác vụ `CREATE_CONTENT` để kiểm chứng OAuth/đăng bài thật.
4. Xử lý chứng chỉ TLS ở môi trường mạng/shell nếu muốn `git push` tự động chạy từ trong phiên agent (môi trường hiện tại báo `schannel: SEC_E_UNTRUSTED_ROOT`).
