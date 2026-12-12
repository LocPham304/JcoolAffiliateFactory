# Lộ trình và điểm dừng

| Mốc | Phạm vi | Trạng thái |
|---|---|---|
| T00 | Kiểm tra môi trường, nghiên cứu, prototype Gemini Free Tier, tài liệu và kiểm thử (`bd3ec8b`) | Hoàn thành ([báo cáo T00](T00-REPORT.md)). |
| T01 | Integration Prototype: hợp đồng tích hợp, khảo sát Muasam.pro, adapter Threads & Facebook Pages (Graph API v27.0), sản phẩm thật + media, dry run đầu-cuối, Opportunity Engine và kiểm thử (`28bb709`) | Hoàn thành ([báo cáo T01](T01-REPORT.md)). |
| T02 | Project Bootstrap & Core Foundation: solution sản phẩm `JcoolAffiliateFactory.sln`, WPF thuần, MVVM nhẹ, SQLite + Dapper + migration SQL, DPAPI, Serilog lọc bí mật, Worker nền và smoke test (`effff6e`) | Hoàn thành ([báo cáo T02](T02-REPORT.md)). |
| T03 | Desktop UI Shell & Design System: Modern Dark Control Center, `Tokens`/`Icons`/`Controls`, khung cửa sổ tùy biến `1440×900` / `1024×640`, sidebar thu gọn, điều hướng lazy 10 màn hình `D01–D10`, Visual QA và tài liệu `design_UI/` (`cc68478`) | Hoàn thành ([báo cáo T03](T03-REPORT.md)). |
| T04 | Account Manager & Secure Connections: `AccountManagerService` 9 trạng thái, cấu hình & kiểm chứng Gemini thật qua `PasswordBox` + DPAPI (9 model động, `gemini-3.5-flash-lite`), Muasam.pro `ManualOnly`, Threads OAuth PKCE+State, Facebook Page discovery + permission inspection + revocation, đồng bộ D01/D02/D10 (`b9b2b24`) | Hoàn thành ([báo cáo T04](T04-REPORT.md)). |
| T05 | Affiliate Converter & Product Catalog (`v0.5.0-t05`): `Migration 002`, `ProductService`, `AffiliateLinkService`, `LocalProductImageStorage`, `ManualAffiliateProvider` capability flags, hoàn thiện D03 Sản phẩm & D04 Kho Affiliate, đồng bộ chỉ số thật trên D01 | **Hoàn thành — Dừng tại T05 ([báo cáo T05](T05-REPORT.md)). Chờ phê duyệt T06.** |
| T06 | AI Content Generation & Manual Review Queue (`D06 Nội dung`) tích hợp dữ liệu sản phẩm thật từ D03/D04 và Gemini (`IAIProvider`) | **Chưa bắt đầu. Chờ phê duyệt riêng.** |
| T07 trở đi | Opportunity Engine (`D07`), Local Campaign Scheduler (`D05`), Live Social Publishing & Reconciliation, Revenue Sync (`D08`) | Chưa lập kế hoạch triển khai chi tiết |

## Phạm vi T06 đề xuất (chưa bắt đầu, chờ phê duyệt)

- **D06 — Nội dung (AI Content Studio & Review Queue):** Chọn sản phẩm đã lưu ở D03/D04, gọi `IAIProvider` (`gemini-3.5-flash-lite`, tôn trọng cache 30 phút và trần `20` lượt / `50.000` token/ngày) sinh bộ nội dung tiếng Việt (Threads, Facebook, giới thiệu ngắn, disclosure bắt buộc) chỉ dựa trên metadata đã lưu (giữ nguyên ẩn số, chặn bịa thông số/chính hãng/trị bệnh).
- **Quy trình duyệt thủ công & lưu `ContentDrafts`:** Xem trước nội dung, chỉnh sửa bản nháp, duyệt rõ ràng theo SHA-256 (`Pending` -> `ApprovedDryOnly` / `Rejected`), sao chép nhanh bài đã duyệt cho quy trình đăng thủ công khi Threads/Facebook live OAuth còn bị chặn.
- **Kiểm thử & QA:** Kiểm thử sinh JSON có kiểm soát, chống bịa đặt, tôn trọng hạn mức AI, lưu `ContentDrafts` & `AIUsages` trên SQLite, và Visual QA cho `D06`.

## Blocker vận hành còn mở

1. Xác nhận thủ công dự án Free Tier trên Google AI Studio (tích ô xác nhận & lưu cấu hình Gemini tại D02) và thu hồi khóa Gemini cũ đã từng xuất hiện trong hội thoại trước T00.
2. Xác nhận với `vyto.muasam.pro` quyền quảng bá công khai, hoa hồng từ đơn bên thứ ba và khả năng API/tự động hóa.
3. Tạo Meta Developer App, Redirect HTTPS, tài khoản Threads Tester và Facebook Page thử có `CREATE_CONTENT` để kiểm chứng OAuth thật trên D02.
4. Xử lý chứng chỉ TLS ở môi trường mạng/shell nếu muốn `git push` tự động chạy từ phiên agent (`schannel: SEC_E_UNTRUSTED_ROOT`).
