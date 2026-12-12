# Lộ trình và điểm dừng

| Mốc | Phạm vi | Trạng thái |
|---|---|---|
| T00 | Kiểm tra môi trường, nghiên cứu, prototype Gemini Free Tier, tài liệu và kiểm thử (`bd3ec8b`) | Hoàn thành ([báo cáo T00](T00-REPORT.md)). |
| T01 | Integration Prototype: hợp đồng tích hợp, khảo sát Muasam.pro, adapter Threads & Facebook Pages (Graph API v27.0), sản phẩm thật + media, dry run đầu-cuối, Opportunity Engine và kiểm thử (`28bb709`) | Hoàn thành ([báo cáo T01](T01-REPORT.md)). |
| T02 | Project Bootstrap & Core Foundation: solution sản phẩm `JcoolAffiliateFactory.sln`, WPF thuần, MVVM nhẹ, SQLite + Dapper + migration SQL, DPAPI, Serilog lọc bí mật, Worker nền và smoke test (`effff6e`) | Hoàn thành ([báo cáo T02](T02-REPORT.md)). |
| T03 | Desktop UI Shell & Design System: Modern Dark Control Center, `Tokens`/`Icons`/`Controls`, khung cửa sổ tùy biến `1440×900` / `1024×640`, sidebar thu gọn, điều hướng lazy 10 màn hình `D01–D10`, Visual QA và tài liệu `design_UI/` | **Hoàn thành — Dừng tại T03 ([báo cáo T03](T03-REPORT.md)). Chờ phê duyệt T04.** |
| T04 | Account & Gemini Credential Management UI + Manual Product & Affiliate Link Import UI + Draft Generation & Review Queue | **Chưa bắt đầu. Chờ phê duyệt riêng.** |
| T05 trở đi | Live Meta OAuth Verification (khi có Meta App), Opportunity Hunter có kiểm duyệt, Local Campaign Scheduler, Reconciliation & Diagnostics | Chưa lập kế hoạch triển khai chi tiết |

## Phạm vi T04 đề xuất (chưa bắt đầu, chờ phê duyệt)

- Màn hình **D02 — Tài khoản & D10 — Cài đặt AI**: nhập/thay thế/xóa khóa Gemini an toàn qua `PasswordBox` (DPAPI `CurrentUser`), chạy `Test Connection`, chọn model Free Tier và xác nhận hạn mức dự án ngay trên WPF UI (không bật billing, không tự di chuyển khóa cũ).
- Màn hình **D03 — Sản phẩm & D04 — Kho Affiliate**: biểu mẫu nhập tay sản phẩm thật (Shopee/TikTok Shop/Lazada), kiểm tra URL/hoa hồng hợp lệ và lưu trực tiếp vào SQLite (`Products`, `AffiliateLinks`).
- Màn hình **D06 — Nội dung**: sinh bản nháp tiếng Việt có schema qua `AiEngine` trong trần `20` lượt / `50.000` token/ngày, xem trước disclosure & SHA-256 và duyệt/từ chối thủ công (`ApprovedDryOnly` / `Rejected`).

## Blocker vận hành còn mở

1. Thay và thu hồi khóa Gemini cũ đã xuất hiện trong hội thoại trước T00 tại [AI Studio](https://aistudio.google.com/api-keys).
2. Xác nhận với `vyto.muasam.pro` quyền quảng bá công khai, hoa hồng từ đơn bên thứ ba và khả năng API/tự động hóa.
3. Tạo Meta Developer App, cấu hình Redirect HTTPS, tài khoản Threads Tester và Facebook Page thử có tác vụ `CREATE_CONTENT` để kiểm chứng OAuth/đăng bài thật.
4. Xử lý chứng chỉ TLS ở môi trường mạng/shell nếu muốn `git push` tự động chạy từ trong phiên agent (`schannel: SEC_E_UNTRUSTED_ROOT`).
