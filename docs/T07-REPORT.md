# Báo cáo hoàn tất T07 — Product Hunter & Discovery Pipeline

**Ngày hoàn tất:** 12/12/2026 · **Phiên bản ứng dụng:** `v0.7.0-t07` · **Commit nền T06:** `19dcce6e615af54ac08b6e65bafb29a9bea23fa6`

## 1. Tóm tắt triển khai

TASK T07 xây dựng **Product Hunter & Discovery Pipeline** ngay bên trong màn hình **D03 — Sản phẩm** (2 tab: **Kho sản phẩm** và **Product Hunter**, không thêm màn hình điều hướng chính thứ 11), cho phép thu thập ứng viên sản phẩm hàng loạt từ các nguồn hợp lệ cục bộ (**URL thủ công**, **Clipboard**, **CSV UTF-8 / UTF-8 BOM**), chuẩn hóa bằng đúng logic `ProductKey` của T05, phát hiện trùng lặp trong lô / ứng viên / kho D03, rà soát và chỉnh sửa metadata, rồi đưa hàng loạt ứng viên hợp lệ vào kho **D03** trong **1 transaction SQLite nguyên tử** — sẵn sàng ngay lập tức trên **D06 AI Content Studio** mà không cần khởi động lại ứng dụng và không tiêu tốn hạn mức Gemini.

- **Core (`src/AffiliateFactory.Core/`):**
  - Bổ sung hợp đồng mở rộng [DiscoveryContracts.cs](../src/AffiliateFactory.Core/Contracts/DiscoveryContracts.cs) (`IProductDiscoveryProvider`, `DiscoveryProviderCapabilities`, `DiscoveryRequest`, `DiscoveryProgress`, `DiscoveryRowResult`, `DiscoveryParseResult`).
  - Bổ sung thực thể `ProductCandidate`, `DiscoveryBatch`, `CandidatePromotionEntry` và enum `CandidateStatus` (`New`, `NeedsMetadata`, `ReadyForReview`, `Duplicate`, `Imported`, `Rejected`, `Archived`), `DiscoverySourceKind`.
- **Infrastructure (`src/AffiliateFactory.Infrastructure/`):**
  - Triển khai [ProductDiscoveryProviders.cs](../src/AffiliateFactory.Infrastructure/Providers/ProductDiscoveryProviders.cs):
    - **Nguồn hoạt động (3):** `ManualUrlDiscoveryProvider`, `ClipboardDiscoveryProvider`, `CsvDiscoveryProvider` (bộ phân tích RFC 4180 hỗ trợ UTF-8/UTF-8 BOM tiếng Việt, dấu ngoặc kép/dấu phẩy, đủ 16 cột chuẩn, vô hiệu hóa ký tự công thức đầu ô `= + - @`, không tự tải ảnh từ URL lạ và không truy cập link tracking).
    - **Điểm mở rộng chưa khả dụng (3):** `Shopee Open Platform API`, `TikTok Shop Partner API`, `Lazada Open Platform API` — hiển thị trung thực `CHƯA CẤP QUYỀN / KHÔNG KHẢ DỤNG`, không scraping trái phép, không vượt CAPTCHA hay dùng cookie trái phép.
  - Bổ sung migration SQL chạy trong transaction **`004_ProductDiscovery`** tạo `DiscoveryBatches` và `ProductCandidates` cùng 6 chỉ mục; thêm `InsertDiscoveryBatchAndCandidatesAsync` và `PromoteCandidatesTransactionAsync` chạy theo transaction lô.
- **Application (`src/AffiliateFactory.Application/Services/ProductHunterService.cs`):**
  - Phân tích & xem trước từng dòng, kiểm tra trùng lặp O(1) trên cùng lô / ứng viên hiện có / kho D03, lưu lô ứng viên 1 transaction, biên tập metadata, đưa hàng loạt vào D03 nguyên tử (bảo toàn URL affiliate & trạng thái `ManualOnly` / `Blocked` cho `Muasam.pro`), phát sự kiện làm mới trực tiếp D03/D04/D06/D01.
  - Cung cấp tệp mẫu CSV chuẩn UTF-8 BOM (`BuildCsvTemplateUtf8Content`).
- **Desktop (`src/AffiliateFactory.Desktop/`):**
  - Nâng cấp **D03 — Sản phẩm** thành 2 tab (`Kho sản phẩm` + `Product Hunter`), bổ sung [ProductHunterViewModel.cs](../src/AffiliateFactory.Desktop/ViewModels/ProductHunterViewModel.cs), hộp thoại xem trước nhập URL / Clipboard / CSV có tiến trình và nút hủy (`CancellationToken`), đa chọn đưa vào D03 và chỉnh sửa metadata.
  - Cập nhật **D01 — Tổng quan** hiển thị số liệu Product Hunter thực tế (`Hunter: X ứng viên · Y chờ duyệt · Z trùng · W đã nhập`) cùng nhật ký `DISCOVERY_*` / `CANDIDATES_*`.

## 2. Kết quả build, kiểm thử và hiệu năng (71/71 PASSED)

| Bộ kiểm thử / Bước build | Lệnh | Kết quả |
|---|---|---|
| Release Build (`JcoolAffiliateFactory.sln`, x64) | `dotnet build .\JcoolAffiliateFactory.sln -c Release --no-restore` | **Thành công · 0 Warning · 0 Error** |
| `AffiliateFactory.Core.Tests` | `dotnet test .\JcoolAffiliateFactory.sln -c Release --no-build` | **5/5 PASSED** |
| `AffiliateFactory.Application.Tests` | `dotnet test .\JcoolAffiliateFactory.sln -c Release --no-build` | **2/2 PASSED** |
| `AffiliateFactory.Integration.Tests` | `dotnet test .\JcoolAffiliateFactory.sln -c Release --no-build` | **23/23 PASSED** (gồm 5 bộ test T07 mới: URL/Clipboard + trùng trong lô/ứng viên/D03 + 3 nguồn API chưa khả dụng; CSV UTF-8 BOM tiếng Việt + dấu ngoặc kép + vô hiệu hóa công thức + lỗi giá/URL + sửa metadata + đưa hàng loạt vào D03 + đồng bộ D06 không cần khởi động lại + bền vững qua restart; rollback transaction nguyên tử khi lỗi ràng buộc SQLite; hiệu năng **1.000 dòng CSV trong 1 batch transaction** + hủy `CancellationToken`; tương thích Migration `003 -> 004`) |
| `prototypes/T00.Tests` | `dotnet test .\prototypes\T00.Tests -c Release --no-restore` | **29/29 PASSED** |
| `prototypes/T01.Tests` | `dotnet test .\prototypes\T01.Tests -c Release -m:1 --no-restore` | **12/12 PASSED** |
| **Tổng cộng** | **5 bộ kiểm thử** | **71/71 PASSED · 0 Failed · 0 Skipped** |

- **Hiệu năng lô lớn:** Toàn bộ 23 kiểm thử tích hợp (bao gồm phân tích + kiểm tra trùng + ghi SQLite **1.000 ứng viên CSV** trong 1 transaction) hoàn tất trong **~2 giây**, không chặn giao diện WPF và hỗ trợ `CancellationToken`.

## 3. Bằng chứng Live WPF QA (`v0.7.0-t07`)

Kiểm thử trực tiếp trên `C:\Project\JcoolAffiliateFactory\src\AffiliateFactory.Desktop\bin\x64\Release\net10.0-windows\JcoolAffiliateFactory.exe` (`FileVersion=0.7.0.0`, `ProductVersion=0.7.0-t07+...`) với dữ liệu thật T04/T05/T06 được bảo toàn nguyên vẹn:

1. **Migration `004` không phá hủy:** `SQLite: Sẵn sàng (4 migration · Lần #34–#36)`, không gọi API ngoài khi mở.
2. **Nhập nhiều URL hỗn hợp:** Dán 4 dòng (1 Shopee mới + 1 Shopee trùng sản phẩm D03 `Chuột không dây Logitech M331 Silent` qua định dạng URL khác + `javascript:alert(1)` + miền không hỗ trợ) → xem trước báo chính xác `Tổng: 4 dòng · Mới hợp lệ: 1 · Trùng lặp: 1 · Lỗi: 2 | Trùng D03 (Chuột không dây Logitech M331 Silent)`.
3. **Nhập CSV tiếng Việt UTF-8 BOM (`t07-qa-vietnamese.csv`):** Mở qua `OpenFileDialog`, xem trước báo chính xác `Tổng: 3 dòng · Mới hợp lệ: 2 · Trùng lặp: 0 · Lỗi: 1` (từ chối dòng giá âm `-12000`), giữ nguyên URL affiliate kèm tham số phân bổ ở trạng thái `ManualOnly / Blocked`.
4. **Biên tập metadata & Đưa hàng loạt vào D03:** Bổ sung tiêu đề/danh mục/giá cho ứng viên URL `Đèn bàn học LED chống cận (Mẫu URL QA T07)` → chọn tất cả ứng viên hợp lệ → nhấn **Đưa vào D03** → 3 ứng viên hợp lệ chuyển thành `Đã nhập D03` (1 ứng viên trùng giữ nguyên `Trùng lặp`, không ghi đè D03).
5. **Đồng bộ tức thời D03 & D06 (không khởi động lại):** Tab **Kho sản phẩm** hiển thị ngay 5 sản phẩm (gồm 3 mẫu QA T07 mới); màn hình **D06 — Nội dung** hiển thị ngay cả 3 sản phẩm mới trong danh sách chọn mà vẫn giữ nguyên `FREE TIER ĐÃ XÁC NHẬN`, 6 bản nháp T06 và `3,668 / 50,000 token`.
6. **Khởi động lại & Bảo mật:** Cả 2 phiên đóng sạch (`ExitCode = 0`); sau khởi động lại D01 hiển thị `5` sản phẩm (`2 SP có link · 2 link Affiliate`), `Hunter: 4 ứng viên · 0 chờ duyệt · 1 trùng · 3 đã nhập`. Quét `6` tệp runtime dưới `%LOCALAPPDATA%\JcoolAffiliateFactory\App\` xác nhận **`0`** bí mật dạng rõ.
7. **Sửa lỗi Visual QA phát hiện từ ảnh chụp:** Khắc phục ComboBox `Tất cả nguồn` bị trống chữ sau khi làm mới danh sách `Sources` và nới rộng cột `Chọn` (`46 → 54px`) để không bị cắt chữ ở `1024 × 640`.

### Ảnh chụp Visual QA thực tế (đã làm sạch)

- [t07-d03-hunter-empty-1440x900.png](../design_UI/screenshots/t07-d03-hunter-empty-1440x900.png) — Trạng thái trống Product Hunter & chỉ báo nguồn sẵn sàng / chưa cấp quyền.
- [t07-d03-hunter-bulk-preview-1440x900.png](../design_UI/screenshots/t07-d03-hunter-bulk-preview-1440x900.png) — Hộp thoại nhập nhiều URL & xem trước phát hiện trùng D03 + lọc URL lỗi.
- [t07-d03-hunter-csv-preview-1440x900.png](../design_UI/screenshots/t07-d03-hunter-csv-preview-1440x900.png) — Hộp thoại xem trước nhập CSV tiếng Việt UTF-8 BOM.
- [t07-d03-hunter-candidates-1440x900.png](../design_UI/screenshots/t07-d03-hunter-candidates-1440x900.png) & [t07-d03-hunter-candidates-1024x640.png](../design_UI/screenshots/t07-d03-hunter-candidates-1024x640.png) — Danh sách ứng viên, cảnh báo trùng lặp D03 và trình biên tập metadata ở 2 độ phân giải.
- [t07-d03-catalog-promoted-1440x900.png](../design_UI/screenshots/t07-d03-catalog-promoted-1440x900.png) & [t07-d03-catalog-promoted-1024x640.png](../design_UI/screenshots/t07-d03-catalog-promoted-1024x640.png) — Tab Kho sản phẩm D03 sau khi đưa hàng loạt ứng viên vào kho.
- [t07-d01-1440x900.png](../design_UI/screenshots/t07-d01-1440x900.png) — D01 Tổng quan hiển thị chỉ số Product Hunter, bản nháp T06 và mức dùng AI thực tế.

## 4. Các blocker còn lại

1. **API khám phá sàn (Shopee/TikTok Shop/Lazada Open Platform):** Chưa có tài khoản đối tác/khóa API chính thức → giữ trạng thái `CHƯA CẤP QUYỀN / KHÔNG KHẢ DỤNG`, không scraping trái phép.
2. **Muasam.pro (`vyto.muasam.pro`):** Giữ nguyên `MANUAL ONLY / BLOCKED` cho quảng bá công khai & tự động chuyển link.
3. **Threads & Facebook Pages OAuth thật:** Giữ nguyên `REQUIRES PERMISSION / BLOCKED`.
4. **Chứng chỉ TLS trong shell agent (`SEC_E_UNTRUSTED_ROOT`):** Chặn `git push` tự động từ shell agent; giữ nguyên commit cục bộ và cung cấp lệnh push thủ công.
