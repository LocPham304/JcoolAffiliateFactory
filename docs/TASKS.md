# Lộ trình và điểm dừng

| Mốc | Phạm vi | Trạng thái |
|---|---|---|
| T00 | Kiểm tra môi trường, nghiên cứu, prototype Gemini Free Tier, tài liệu và kiểm thử (`bd3ec8b`) | Hoàn thành ([báo cáo T00](T00-REPORT.md)). |
| T01 | Integration Prototype: hợp đồng tích hợp, khảo sát Muasam.pro, adapter Threads & Facebook Pages (Graph API v27.0), sản phẩm thật + media, dry run đầu-cuối, Opportunity Engine và kiểm thử (`28bb709`) | Hoàn thành ([báo cáo T01](T01-REPORT.md)). |
| T02 | Project Bootstrap & Core Foundation: solution sản phẩm `JcoolAffiliateFactory.sln`, WPF thuần, MVVM nhẹ, SQLite + Dapper + migration SQL, DPAPI, Serilog lọc bí mật, Worker nền và smoke test (`effff6e`) | Hoàn thành ([báo cáo T02](T02-REPORT.md)). |
| T03 | Desktop UI Shell & Design System: Modern Dark Control Center, `Tokens`/`Icons`/`Controls`, khung cửa sổ tùy biến `1440×900` / `1024×640`, sidebar thu gọn, điều hướng lazy 10 màn hình `D01–D10`, Visual QA và tài liệu `design_UI/` (`cc68478`) | Hoàn thành ([báo cáo T03](T03-REPORT.md)). |
| T04 | Account Manager & Secure Connections: `AccountManagerService` 9 trạng thái, cấu hình & kiểm chứng Gemini thật qua `PasswordBox` + DPAPI (9 model động, `gemini-3.5-flash-lite`), Muasam.pro `ManualOnly`, Threads OAuth PKCE+State, Facebook Page discovery + permission inspection + revocation, đồng bộ D01/D02/D10 (`b9b2b24`) | Hoàn thành ([báo cáo T04](T04-REPORT.md)). |
| T05 | Affiliate Converter & Product Catalog (`v0.5.0-t05`): `Migration 002`, `ProductService`, `AffiliateLinkService`, `LocalProductImageStorage`, `ManualAffiliateProvider` capability flags, hoàn thiện D03 Sản phẩm & D04 Kho Affiliate, đồng bộ chỉ số thật trên D01 (`d333973`) | Hoàn thành ([báo cáo T05](T05-REPORT.md)). |
| T06 | AI Content Studio & Review Queue (`v0.6.0-t06`): `Migration 003`, mẫu prompt có phiên bản `content-studio/v1.0.0`, `AIContentService` tích hợp `IAIProvider`/Gemini thật, bộ nhớ đệm 30 phút đa khóa, kiểm định chống bịa đặt, duyệt SHA-256 & tự hủy duyệt khi chỉnh sửa, bảo vệ link `Blocked`, hoàn thiện D06 Nội dung & cập nhật D01 | **Hoàn thành — Dừng tại T06 ([báo cáo T06](T06-REPORT.md)). Chờ phê duyệt T07.** |
| T07 | Product Hunter (khám phá & nhập ứng viên sản phẩm theo nguồn hợp lệ / người vận hành cung cấp, không scraping trái phép) | **Chưa bắt đầu. Chờ phê duyệt riêng.** |
| T08 | Product Scoring (chấm điểm tiềm năng sản phẩm dựa trên dữ liệu minh bạch trong kho, không bịa chỉ số) | Chưa lập kế hoạch triển khai chi tiết |
| T09 trở đi | Giữ nguyên thứ tự lộ trình đã duyệt (Opportunity Engine `D07`, Campaign Scheduler `D05`, Live Social Publishing & Reconciliation, Revenue Sync `D08`) | Chưa lập kế hoạch triển khai chi tiết |

## Phạm vi T07 đề xuất — Product Hunter (chưa bắt đầu, chờ phê duyệt)

- Xây dựng quy trình tìm kiếm/săn ứng viên sản phẩm hợp lệ và minh bạch (nhập danh sách URL/CSV/nguồn được phép, kiểm tra nhanh trùng lặp với kho D03, trích xuất trường hợp lệ có kiểm soát mà không scraping trái phép hay vượt CAPTCHA).
- Đưa ứng viên đã lọc qua hàng đợi xem trước trước khi lưu chính thức vào kho sản phẩm `Products` (D03), giữ nguyên `null` cho trường chưa rõ và ghi nhận rõ nguồn metadata.
- Kiểm thử chống trùng, xác thực URL/nguồn hợp lệ, lưu bền vững SQLite và Visual QA trên Desktop.

## Blocker vận hành còn mở

1. Thu hồi khóa Gemini cũ đã từng xuất hiện trước T00 tại Google AI Studio (nếu còn hoạt động).
2. Xác nhận với `vyto.muasam.pro` quyền quảng bá công khai, hoa hồng từ đơn bên thứ ba và khả năng API/tự động hóa.
3. Tạo Meta Developer App, Redirect HTTPS, tài khoản Threads Tester và Facebook Page thử có `CREATE_CONTENT` để kiểm chứng OAuth thật trên D02.
4. Xử lý chứng chỉ TLS ở môi trường mạng/shell nếu muốn `git push` tự động chạy từ phiên agent (`schannel: SEC_E_UNTRUSTED_ROOT`).
