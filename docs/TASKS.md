# Lộ trình và điểm dừng

| Mốc | Phạm vi | Trạng thái |
|---|---|---|
| T00 | Kiểm tra môi trường, nghiên cứu, prototype Gemini Free Tier, tài liệu và kiểm thử (`bd3ec8b`) | Hoàn thành ([báo cáo T00](T00-REPORT.md)). |
| T01 | Integration Prototype: hợp đồng tích hợp, khảo sát Muasam.pro, adapter Threads & Facebook Pages (Graph API v27.0), sản phẩm thật + media, dry run đầu-cuối, Opportunity Engine và kiểm thử (`28bb709`) | Hoàn thành ([báo cáo T01](T01-REPORT.md)). |
| T02 | Project Bootstrap & Core Foundation: solution sản phẩm `JcoolAffiliateFactory.sln`, WPF thuần, MVVM nhẹ, SQLite + Dapper + migration SQL, DPAPI, Serilog lọc bí mật, Worker nền và smoke test (`effff6e`) | Hoàn thành ([báo cáo T02](T02-REPORT.md)). |
| T03 | Desktop UI Shell & Design System: Modern Dark Control Center, `Tokens`/`Icons`/`Controls`, khung cửa sổ tùy biến `1440×900` / `1024×640`, sidebar thu gọn, điều hướng lazy 10 màn hình `D01–D10`, Visual QA và tài liệu `design_UI/` (`cc68478`) | Hoàn thành ([báo cáo T03](T03-REPORT.md)). |
| T04 | Account Manager & Secure Connections: `AccountManagerService` 9 trạng thái, cấu hình & kiểm chứng Gemini thật qua `PasswordBox` + DPAPI (9 model động, `gemini-3.5-flash-lite`), Muasam.pro `ManualOnly`, Threads OAuth PKCE+State, Facebook Page discovery + permission inspection + revocation, đồng bộ D01/D02/D10 (`b9b2b24`) | Hoàn thành ([báo cáo T04](T04-REPORT.md)). |
| T05 | Affiliate Converter & Product Catalog (`v0.5.0-t05`): `Migration 002`, `ProductService`, `AffiliateLinkService`, `LocalProductImageStorage`, `ManualAffiliateProvider` capability flags, hoàn thiện D03 Sản phẩm & D04 Kho Affiliate, đồng bộ chỉ số thật trên D01 (`d333973`) | Hoàn thành ([báo cáo T05](T05-REPORT.md)). |
| T06 | AI Content Studio & Review Queue (`v0.6.0-t06`): `Migration 003`, mẫu prompt có phiên bản `content-studio/v1.0.0`, `AIContentService` tích hợp `IAIProvider`/Gemini thật, bộ nhớ đệm 30 phút đa khóa, kiểm định chống bịa đặt, duyệt SHA-256 & tự hủy duyệt khi chỉnh sửa, bảo vệ link `Blocked`, hoàn thiện D06 Nội dung & cập nhật D01 (`19dcce6`) | Hoàn thành ([báo cáo T06](T06-REPORT.md)). |
| T07 | Product Hunter & Discovery Pipeline (`v0.7.0-t07`): `IProductDiscoveryProvider` (URL thủ công, Clipboard, CSV UTF-8 BOM + 3 điểm mở rộng API sàn chưa cấp quyền), `Migration 004`, phát hiện trùng lặp lô/ứng viên/D03, biên tập metadata, đưa hàng loạt nguyên tử vào D03, đồng bộ tức thời D06/D01, kiểm tra hiệu năng 1.000 dòng | Hoàn thành ([báo cáo T07](T07-REPORT.md)). |
| T08 | Product Scoring & AI Product Evaluation · `v0.8.0-t08` · D03, D01, D06, migration 005 | Hoàn thành ([báo cáo T08](T08-REPORT.md)). |
| T09 | Threads Publisher · `v0.9.0-t09` · D02, D06, D01, migration 006 | [Triển khai và QA giả lập](T09-REPORT.md). Đã nghiệm thu OAuth và một bài thật tại [T09.1](T09.1-REPORT.md). |
| T09.1 | HTTPS callback cục bộ cho Threads · D02, D06, D01 · `v0.9.1-t09.1` | [Hoàn thành nghiệm thu thật](T09.1-REPORT.md) ngày 13/12/2026. Phiên DPAPI còn hiệu lực sau khởi động lại, một bài đã xác minh, hạn mức 1/250. |
| T10 | Facebook Pages Publisher · `v0.10.0-t10` · D02, D06, D01, migration 007 | [Đã triển khai và kiểm thử cục bộ](T10-REPORT.md). Chờ Trang, xác minh OAuth và duyệt riêng một bài thử. **Dừng tại T10.** |
| T11 | Opportunity & Reply Engine | Chưa bắt đầu |
| T12 | Campaign Automation | Chưa bắt đầu |

## Blocker vận hành còn mở

1. Thu hồi khóa Gemini cũ đã từng xuất hiện trước T00 tại Google AI Studio (nếu còn hoạt động).
2. Xác nhận với `vyto.muasam.pro` quyền quảng bá công khai, hoa hồng từ đơn bên thứ ba và khả năng API/tự động hóa.
3. Phiên Threads đã thử là phiên có thời hạn. Khi hết hạn, [cấp quyền lại trong D02](THREADS-SETUP.md). Gia hạn phiên dài chưa được kiểm thử thật.
4. Tự đồng bộ hạn mức Threads sau khi đăng. Hiện kiểm tra lại tại D02 và chọn **Làm mới**.
5. [Tạo Trang thử và cấu hình Facebook Login](FACEBOOK-SETUP.md), kiểm tra URI Web OAuth, quyền, phiên sau khởi động lại và một bài văn bản đã duyệt. Ảnh và liên kết chỉ kiểm thử giả lập.
