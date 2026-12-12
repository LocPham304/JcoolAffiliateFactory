# Lộ trình và điểm dừng

| Mốc | Phạm vi | Trạng thái |
|---|---|---|
| T00 | Kiểm tra môi trường, nghiên cứu, prototype Gemini Free Tier, tài liệu và kiểm thử (`bd3ec8b`) | Hoàn thành ([báo cáo T00](T00-REPORT.md)). |
| T01 | Integration Prototype: hợp đồng tích hợp, khảo sát Muasam.pro, adapter Threads & Facebook Pages (Graph API v27.0), sản phẩm thật + media, dry run đầu-cuối, Opportunity Engine và kiểm thử (`28bb709`) | Hoàn thành ([báo cáo T01](T01-REPORT.md)). |
| T02 | Project Bootstrap & Core Foundation: solution sản phẩm `JcoolAffiliateFactory.sln`, WPF thuần, MVVM nhẹ, SQLite + Dapper + migration SQL, DPAPI, Serilog lọc bí mật, Worker nền và smoke test (`effff6e`) | Hoàn thành ([báo cáo T02](T02-REPORT.md)). |
| T03 | Desktop UI Shell & Design System: Modern Dark Control Center, `Tokens`/`Icons`/`Controls`, khung cửa sổ tùy biến `1440×900` / `1024×640`, sidebar thu gọn, điều hướng lazy 10 màn hình `D01–D10`, Visual QA và tài liệu `design_UI/` (`cc68478`) | Hoàn thành ([báo cáo T03](T03-REPORT.md)). |
| T04 | Account Manager & Secure Connections: `AccountManagerService` 9 trạng thái, cấu hình & kiểm chứng Gemini thật qua `PasswordBox` + DPAPI (9 model động, `gemini-3.5-flash-lite`), Muasam.pro `ManualOnly`, Threads OAuth PKCE+State, Facebook Page discovery + permission inspection + revocation, đồng bộ D01/D02/D10 | **Hoàn thành — Dừng tại T04 ([báo cáo T04](T04-REPORT.md)). Chờ phê duyệt T05.** |
| T05 | Product Catalog & Manual Affiliate Links Workflow (`D03 Sản phẩm` & `D04 Kho Affiliate`) | **Chưa bắt đầu. Chờ phê duyệt riêng.** |
| T06 trở đi | AI Content Generation & Manual Review Queue (`D06`), Opportunity Hunter (`D07`), Local Scheduler (`D05`), Live Publishing Gate & Reconciliation (`D08`) | Chưa lập kế hoạch triển khai chi tiết |

## Phạm vi T05 đề xuất (chưa bắt đầu, chờ phê duyệt)

- **D03 — Sản phẩm:** Biểu mẫu thêm/sửa/xóa sản phẩm thật (Shopee, TikTok Shop, Lazada) lưu trực tiếp vào bảng `Products` trên SQLite, xác thực URL qua `DomainValidation`, giữ nguyên `null` cho metadata chưa rõ, lọc tìm kiếm và gắn bộ ảnh nguồn đã duyệt (`source.json`) hoặc ảnh minh họa AI có nhãn.
- **D04 — Kho Affiliate:** Biểu mẫu nhập tay liên kết tiếp thị (`OriginalUrl`, `ConvertedUrl`, `CommissionPercent`, `EstimatedCommissionVnd`) lưu vào bảng `AffiliateLinks`, mở nhanh `https://vyto.muasam.pro`, hiển thị rõ trạng thái `ManualOnly` / `Eligibility = Blocked` (không tự động hóa trình duyệt khi chưa có xác nhận cấp phép).
- **Kiểm thử & QA:** Kiểm thử xác thực URL/hoa hồng, lưu bền vững SQLite qua khởi động lại và Visual QA cho `D03`/`D04`.

## Blocker vận hành còn mở

1. Xác nhận thủ công dự án Free Tier trên Google AI Studio (tích ô xác nhận & lưu cấu hình Gemini tại D02) và thu hồi khóa Gemini cũ đã từng xuất hiện trong hội thoại trước T00.
2. Xác nhận với `vyto.muasam.pro` quyền quảng bá công khai, hoa hồng từ đơn bên thứ ba và khả năng API/tự động hóa.
3. Tạo Meta Developer App, Redirect HTTPS, tài khoản Threads Tester và Facebook Page thử có `CREATE_CONTENT` để kiểm chứng OAuth thật trên D02.
4. Xử lý chứng chỉ TLS ở môi trường mạng/shell nếu muốn `git push` tự động chạy từ phiên agent (`schannel: SEC_E_UNTRUSTED_ROOT`).
