# Báo cáo hoàn tất T05 — Affiliate Converter & Product Catalog

**Ngày hoàn tất:** 12/12/2026 · **Phiên bản ứng dụng:** `v0.5.0-t05` · **Commit nền T04:** `b9b2b24ad8a169f4570131ce7dc5f59e13a433cd`

## 1. Tóm tắt triển khai

TASK T05 chuyển đổi hai màn hình **D03 — Sản phẩm** và **D04 — Kho Affiliate** từ khung giao diện tĩnh T03 thành luồng nghiệp vụ sản xuất hoàn chỉnh, lưu trữ bền vững trên SQLite (`Migration 002`), đồng thời cập nhật **D01 — Tổng quan** bằng dữ liệu kho cục bộ thật mà không bịa số liệu click, đơn hàng hay doanh thu. Toàn bộ thiết lập và kết nối Gemini đã xác minh ở T04 (`gemini-3.5-flash-lite`, `credentials.dpapi`) được bảo toàn nguyên vẹn qua nâng cấp không phá hủy.

- **Core (`src/AffiliateFactory.Core/`):**
  - Mở rộng `Product` (mô tả, giá hiện tại/giá gốc `decimal?`, tên cửa hàng, thông số kỹ thuật, danh sách ảnh cục bộ, nguồn metadata, thời điểm rà soát, cờ `IsArchived`) và `AffiliateLink` (`ConversionMethod`, `VerificationStatus`, `LastVerifiedUtc`, `Notes`, `IsArchived`).
  - Bổ sung `AffiliateProviderCapabilities`, `CommissionBreakdown`, `IProductImageStorage`, `ConversionMethod`, `AffiliateVerificationStatus`, `ProductSortBy`.
  - Mở rộng `DomainValidation`: hỗ trợ HTTP/HTTPS an toàn cho Shopee (`shopee.vn`, `vn.shp.ee`, `s.shopee.vn`, `shope.ee`), TikTok Shop (`shop.tiktok.com`, `shop-vn.tiktok.com`, `vt.tiktok.com`), Lazada (`lazada.vn`, `s.lazada.vn`, trích mã chuẩn `-i<id>`), và `Other` khi người vận hành chọn tường minh; chặn scheme nguy hiểm (`javascript:`, `ftp:`, `file:`); giữ nguyên tuyệt đối URL affiliate kèm tham số phân bổ mà không tự truy cập URL tracking; tính hoa hồng thập phân (`decimal`) tách bạch 4 lớp: *ước tính gộp*, *ước tính nhập tay từ nhà cung cấp*, *hoa hồng xác nhận (`null`)* và *số dư rút (`null`)*.
- **Infrastructure (`src/AffiliateFactory.Infrastructure/`):**
  - Bổ sung migration SQL chạy trong transaction **`002_ProductCatalogAndAffiliateLinks`** (`SqliteDatabaseInitializer.cs`), nâng cấp bảng `Products` và `AffiliateLinks` không làm mất dữ liệu T04 hiện có.
  - Cập nhật `SqliteAppRepository` (Dapper), thêm `LocalProductImageStorage` (lưu ảnh cục bộ dưới `%LOCALAPPDATA%\JcoolAffiliateFactory\App\media\products\`, kiểm tra đuôi tệp `.png/.jpg/.jpeg/.webp`, kiểm tra magic bytes đầu tệp và giới hạn 5 MB, dọn tệp khi xóa sản phẩm).
  - Cập nhật `ManualAffiliateProvider` với tập cờ năng lực tường minh (`ManualLinkImport = true`; tất cả cờ tự động hóa, tra cứu hoa hồng, thống kê click/đơn và quảng bá công khai = `false`; URL chính thức `https://vyto.muasam.pro/app/links`).
- **Application (`src/AffiliateFactory.Application/`):**
  - Triển khai `ProductService` (tạo/sửa/lưu trữ/khôi phục/xóa, chống trùng `ProductKey` & `SourceUrl`, tìm kiếm, lọc theo sàn/danh mục/trạng thái affiliate/lưu trữ, sắp xếp giá/ngày tạo/hoa hồng ước tính, ghi nhật ký đã lọc bí mật).
  - Triển khai `AffiliateLinkService` (tạo/sửa/lưu trữ/khôi phục, bảo toàn nguyên vẹn URL đã chuyển, chống trùng lặp, xem trước tính hoa hồng thập phân, khóa cứng `EligibilityStatus = Blocked` cho `Muasam.pro` khi chưa có xác nhận quyền quảng bá công khai).
  - Cập nhật phiên bản ứng dụng `0.5.0-t05`.
- **Desktop (`src/AffiliateFactory.Desktop/`):**
  - **D03 — Sản phẩm:** 4 thẻ đếm tổng quan, thanh tìm kiếm, bộ lọc sàn/danh mục/trạng thái link/sắp xếp/lưu trữ, `DataGrid` hiển thị thumbnail/sàn/giá/hoa hồng ước tính/số link, bảng chi tiết metadata bên phải (chuyển nhanh sang D04, sửa, lưu trữ, xóa có xác nhận), và hộp thoại thêm/sửa tối màu hỗ trợ chọn ảnh cục bộ từ máy.
  - **D04 — Kho Affiliate:** Biểu ngữ năng lực `MANUAL ONLY` và `QUẢNG BÁ CÔNG KHAI: BLOCKED`, nút **Mở Muasam.pro** (`https://vyto.muasam.pro/app/links`), bộ chọn sản phẩm từ D03 tự điền URL gốc và giá, nút **Sao chép URL gốc**, **Dán Clipboard**, nhập URL affiliate + `%` + ước tính VND kèm bảng xem trước 3 cột hoa hồng thập phân, danh sách liên kết, tìm kiếm/lọc, và nút **Sao chép URL Affiliate** / **Chỉnh sửa** / **Lưu trữ**.
  - **D01 — Tổng quan:** Hiển thị trực tiếp thẻ **KHO SẢN PHẨM** (tổng sản phẩm hoạt động, số sản phẩm có link, tổng liên kết affiliate) cùng hoạt động `PRODUCT_*` / `AFFILIATE_LINK_*` trong `ActivityLogs`, giữ nguyên trạng thái `Chưa khả dụng` cho click và hoa hồng thật.

## 2. Kết quả build và kiểm thử (61/61 PASSED)

| Bộ kiểm thử / Bước build | Lệnh | Kết quả |
|---|---|---|
| Release Build (`JcoolAffiliateFactory.sln`, x64) | `dotnet build .\JcoolAffiliateFactory.sln -c Release --no-restore` | **Thành công · 0 Warning · 0 Error** |
| `AffiliateFactory.Core.Tests` | `dotnet test .\JcoolAffiliateFactory.sln -c Release --no-build` | **5/5 PASSED** (gồm URL Shopee/TikTok/Lazada/Other, bảo toàn tham số affiliate, tính hoa hồng `decimal`) |
| `AffiliateFactory.Application.Tests` | `dotnet test .\JcoolAffiliateFactory.sln -c Release --no-build` | **2/2 PASSED** |
| `AffiliateFactory.Integration.Tests` | `dotnet test .\JcoolAffiliateFactory.sln -c Release --no-build` | **13/13 PASSED** (gồm 4 bộ test T05 mới: CRUD + trùng lặp + lọc/sắp xếp + khởi động lại; xác thực magic bytes & dọn ảnh cục bộ; tương thích Migration `001 -> 002` giữ nguyên dữ liệu T04; năng lực `ManualOnly` + cập nhật D01 trung thực) |
| `prototypes/T00.Tests` | `dotnet test .\prototypes\T00.Tests -c Release --no-restore` | **29/29 PASSED** |
| `prototypes/T01.Tests` | `dotnet test .\prototypes\T01.Tests -c Release -m:1 --no-restore` | **12/12 PASSED** |
| **Tổng cộng** | **5 bộ kiểm thử** | **61/61 PASSED · 0 Failed · 0 Skipped** |

## 3. Bằng chứng kiểm thử WPF thực tế (`v0.5.0-t05`)

Kiểm thử trực tiếp trên tệp thực thi phát hành `C:\Project\JcoolAffiliateFactory\src\AffiliateFactory.Desktop\bin\x64\Release\net10.0-windows\JcoolAffiliateFactory.exe` (`FileVersion=0.5.0.0`, `ProductVersion=0.5.0-t05+...`) sử dụng trực tiếp cơ sở dữ liệu thật `%LOCALAPPDATA%\JcoolAffiliateFactory\App\jcool.db` và kho `credentials.dpapi` của T04 (không xóa hay reset dữ liệu):

1. **Nâng cấp Migration không phá hủy:** Ứng dụng tự áp dụng `002_ProductCatalogAndAffiliateLinks` trên `jcool.db` thật (`SQLite: Sẵn sàng (2 migration · Lần #19)`). Tài khoản Gemini đã xác minh ở T04 vẫn giữ nguyên **`ĐÃ KẾT NỐI`**, model **`gemini-3.5-flash-lite`**, trần **`20 lượt / 50.000 token/ngày`**, không gọi API ngoài khi mở.
2. **Luồng D03 — Sản phẩm:** Thêm sản phẩm Shopee (`Chuột không dây Logitech M331 Silent`, giá `299,000 ₫`), sửa giá thành `289,000 ₫`, thêm sản phẩm TikTok Shop (`Bình giữ nhiệt thép không gỉ 500ml`, giá `159,000 ₫`), xác minh tìm kiếm `Logitech` khớp đúng và xóa lọc hiển thị đủ 2 sản phẩm.
3. **Luồng D04 — Kho Affiliate (`ManualOnly`):** Xác nhận nhãn `MANUAL ONLY` và `QUẢNG BÁ CÔNG KHAI: BLOCKED`, nút sao chép URL gốc chép đúng URL TikTok Shop vào Clipboard, nhập bản ghi thử nghiệm được dán nhãn rõ (`https://example.invalid/muasam-qa-t05?sub_id=jcool_t05&utm_source=muasam_manual`, `5.5%`, ước tính `15,500 ₫` — không phát sinh click, đơn hàng hay giao dịch thật), sao chép URL Affiliate xác nhận giữ nguyên 100% tham số `?sub_id=jcool_t05&utm_source=muasam_manual`.
4. **Cập nhật D01 & Khởi động lại (Session 2):** Đóng ứng dụng (`ExitCode = 0`), mở lại phiên mới xác nhận cả 2 sản phẩm, 1 liên kết affiliate (`1 SP có link · 1 link Affiliate`) và cấu hình Gemini T04 vẫn bền vững, đóng sạch (`ExitCode = 0`).
5. **Kiểm tra rò rỉ bí mật runtime:** `credentials.dpapi` (`326` bytes), `jcool.db` và toàn bộ `logs\*.log` đều có **`0`** chuỗi plaintext dạng `AIza...` / `EAAB...`.
6. **Sửa lỗi Visual QA phát hiện từ ảnh chụp:**
   - Sửa hiển thị `ComboBox` chọn sản phẩm trên `D04` bằng `ItemTemplate` (`[Sàn] Tiêu đề sản phẩm`) và cập nhật `ContentSite` trong `Controls.xaml` thay vì hiển thị `ToString()` mặc định của record `Product`.
   - Điều chỉnh độ rộng cột và `CharacterEllipsis` + `ToolTip` trên bảng `D03`/`D04` để hiển thị gọn, không bị cắt chữ tiếng Việt ở cả `1440 × 900` và `1024 × 640`.

### Ảnh chụp QA đã làm sạch

- [t05-d01-1440x900.png](../design_UI/screenshots/t05-d01-1440x900.png) — D01 Tổng quan (`1440 × 900`) với thẻ `KHO SẢN PHẨM` live và trạng thái Gemini `ĐÃ KẾT NỐI (VERIFIED)` bảo toàn từ T04.
- [t05-d03-modal-1440x900.png](../design_UI/screenshots/t05-d03-modal-1440x900.png) — Hộp thoại thêm/sửa sản phẩm tối màu trên D03 (`1440 × 900`).
- [t05-d03-1440x900.png](../design_UI/screenshots/t05-d03-1440x900.png) — D03 Sản phẩm (`1440 × 900`) sau khi gắn liên kết affiliate.
- [t05-d03-1024x640.png](../design_UI/screenshots/t05-d03-1024x640.png) — D03 Sản phẩm ở độ phân giải tối thiểu (`1024 × 640`).
- [t05-d04-1440x900.png](../design_UI/screenshots/t05-d04-1440x900.png) — D04 Kho Affiliate (`1440 × 900`) với bộ chọn `[Sàn] Sản phẩm`, cảnh báo `MANUAL ONLY`/`BLOCKED` và bảng liên kết.
- [t05-d04-1024x640.png](../design_UI/screenshots/t05-d04-1024x640.png) — D04 Kho Affiliate ở độ phân giải tối thiểu (`1024 × 640`).

## 4. Các blocker còn lại (giữ nguyên trung thực)

1. **Muasam.pro (`vyto.muasam.pro`):** Chưa xác nhận quyền quảng bá công khai, hoa hồng từ đơn hàng bên thứ ba và chưa được phép tự động hóa/API chính thức -> tiếp tục khóa ở `MANUAL ONLY` và `EligibilityStatus = Blocked`.
2. **Threads & Facebook Pages OAuth thật:** Chưa có Meta App, Redirect HTTPS, tài khoản Threads Tester và Facebook Page thử có `CREATE_CONTENT` -> giữ ở `REQUIRES PERMISSION / BLOCKED`.
3. **Google AI Studio Free Tier & thu hồi khóa cũ:** Người vận hành tự kiểm tra trạng thái Free Tier của dự án Gemini và thu hồi thủ công khóa cũ nếu còn hoạt động.
4. **Môi trường TLS cho `git push` tự động:** Nếu lỗi `schannel: SEC_E_UNTRUSTED_ROOT (0x80090325)` vẫn xuất hiện từ shell agent, giữ nguyên commit cục bộ và chạy `git push origin main` từ máy trạm người vận hành (không tắt xác minh TLS).
