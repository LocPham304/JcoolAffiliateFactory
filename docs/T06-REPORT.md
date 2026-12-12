# Báo cáo hoàn tất T06 — AI Content Studio & Review Queue

**Ngày hoàn tất:** 12/12/2026 · **Phiên bản ứng dụng:** `v0.6.0-t06` · **Commit nền T05:** `d3339736793a8c2681e8f7604c71caa8859a8e8f`

## 1. Tóm tắt triển khai

TASK T06 chuyển đổi màn hình **D06 — Nội dung** từ khung giao diện tĩnh T03 thành **AI Content Studio & Review Queue** vận hành thực tế trên nền kết nối Google Gemini (`IAIProvider` / `GeminiProvider`, `gemini-3.5-flash-lite`) đã xác minh từ T04 và kho sản phẩm / liên kết tiếp thị từ T05. Toàn bộ dữ liệu sản phẩm, liên kết, tài khoản và khóa DPAPI hiện có được bảo toàn qua migration không phá hủy **`003_ContentStudioDrafts`**.

- **Core (`src/AffiliateFactory.Core/`):**
  - Mở rộng `ReviewStatus` (`Draft`, `Generated`, `NeedsReview`, `Pending`, `ApprovedDryOnly`, `ApprovedLive`, `Rejected`, `Archived`), bổ sung `ContentType` (7 loại), `ContentStyle` (6 phong cách), `ContentLength` (3 mức độ dài).
  - Mở rộng `ContentDraft` (giữ tương thích ngược) với `AffiliateLinkId`, `ProviderName`, `ModelId`, `PromptVersion`, `ContentType`, `Style`, `Length`, `CallToAction`, `Hashtags`, `ReferencedFacts`, `ValidationWarnings`, `AppendedAffiliateUrl`, `AffiliateEligibilityStatus`, `VariantIndex`, `IsArchived`.
  - Mở rộng `AiProviderState` thêm `CacheEntries` (bộ nhớ đệm đa khóa 30 phút lưu trong `DpapiAiStateStore`).
  - Bổ sung bộ kiểm định an toàn nội dung `DomainValidation.ValidateGeneratedContent` và `ComputeContentApprovalHash` (SHA-256 trên toàn bộ nội dung + metadata liên quan).
- **Prompt Templates có phiên bản (`src/AffiliateFactory.Application/Prompts/`):**
  - Lưu cục bộ trong dự án dưới dạng tài nguyên nhúng [content-studio-v1.0.json](../src/AffiliateFactory.Application/Prompts/content-studio-v1.0.json) (`version: content-studio/v1.0.0`) và nạp qua [PromptTemplateLibrary.cs](../src/AffiliateFactory.Application/Prompts/PromptTemplateLibrary.cs) (không hardcode prompt trong WPF ViewModels).
  - Tách rạch ròi 6 tầng: `SYSTEM_INSTRUCTIONS`, `PLATFORM_REQUIREMENTS`, `STYLE_AND_LENGTH_REQUIREMENTS`, `PRODUCT_METADATA` (chỉ gồm trường sản phẩm cần thiết, đóng khung `<untrusted_product_metadata>`), `OPERATOR_INSTRUCTIONS` (đóng khung `<untrusted_operator_instructions>`, không được ghi đè quy tắc an toàn) và `OutputSchema` JSON nghiêm ngặt sinh 1–3 biến thể trong 1 yêu cầu duy nhất.
- **Application (`src/AffiliateFactory.Application/Services/AIContentService.cs`):**
  - Bắt buộc xác nhận gói **Free Tier** trên D02 trước khi gọi Gemini thật; kiểm tra hạn mức cục bộ (`20` lượt / `50.000` token/ngày) trước khi gọi mạng; không tự nâng hạn mức và không bật billing.
  - Bộ nhớ đệm 30 phút khóa theo `Provider + Model + PromptVersion + MetadataFingerprint + Platform + ContentType + Style + Length + VariantCount + OperatorInstructions`; thay đổi metadata sản phẩm tự vô hiệu hóa cache cũ; trúng cache tăng `CacheHits` mà không tiêu tốn lượt tạo mới.
  - Gắn `AffiliateLink.ConvertedUrl` một cách xác định sau bước sinh (AI không được phép tự sinh hay sửa URL); với `Muasam.pro` (`Blocked`), hiển thị cảnh báo rõ và **lược bỏ URL bị chặn** khi sao chép nội dung để không xuất bài quảng bá công khai chưa đủ điều kiện.
  - Duyệt nội bộ tính SHA-256 (`ApprovedDryOnly`, không bao hàm quyền đăng bài ra ngoài); mọi chỉnh sửa nội dung sau duyệt tự hủy trạng thái duyệt về `NeedsReview` và xóa `ReviewedUtc`.
- **Infrastructure & Desktop (`src/AffiliateFactory.Infrastructure/`, `src/AffiliateFactory.Desktop/`):**
  - Migration **`003_ContentStudioDrafts`** chạy trong transaction, bổ sung cột và chỉ mục cho `ContentDrafts` mà không mất dữ liệu T04/T05.
  - Giao diện **D06 — Nội dung** gồm thanh chỉ số AI/Free Tier + 2 tab gọn gàng (`Xưởng sinh nội dung AI` và `Hàng đợi duyệt & Lịch sử`), hỗ trợ `1440 × 900` và `1024 × 640`, khắc phục lỗi vùng nhấn `CheckBox` (`Background="Transparent"`) và bổ sung `PART_SelectedContentHost` cho `TabControl`.
  - Cập nhật **D01 — Tổng quan** bằng số liệu thật (`BẢN NHÁP NỘI DUNG (D06)`, `MỨC DÙNG AI HÔM NAY`, hoạt động `CONTENT_*`), giữ nguyên `Chưa khả dụng` cho click và hoa hồng thật.

## 2. Kết quả kiểm chứng Gemini thật (`v0.6.0-t06`)

Thực hiện trực tiếp trên `JcoolAffiliateFactory.exe` (`v0.6.0-t06`) với khóa Gemini mã hóa DPAPI và cấu hình Free Tier đã xác nhận (`gemini-3.5-flash-lite`, giới hạn `20` lượt / `50.000` token/ngày, đúng trần ≤ 3 lượt cho Live QA):

- **Lượt gọi thật #1 — Threads (`2026-12-12 10:40:39 UTC`):** Sinh 2 biến thể tiếng Việt tự nhiên cho sản phẩm kho D03 `[TikTokShop] Bình giữ nhiệt thép không gỉ 500ml` (giá `159,000 ₫`, link Muasam.pro `Blocked`).
  - *Ví dụ Biến thể #1 (`5200946d`, 499/500 ký tự):*
    - **Hook:** *"Hôm nay thời tiết thế này mà có chiếc bình giữ nhiệt bên cạnh thì tuyệt vời nhỉ!"*
    - **Body:** *"Mình vừa nghía qua mẫu bình giữ nhiệt thép không gỉ dung tích 500ml này. Thấy mức giá tham khảo tại kho là 159.000₫, khá vừa vặn cho nhu cầu mang nước đi học hay đi làm hằng ngày. Bạn nhớ kiểm tra lại giá mới nhất trên sàn nhé."*
    - **Disclosure:** *"Đây là nội dung tiếp thị liên kết. Mình có thể nhận hoa hồng nếu bạn mua hàng qua liên kết."*
- **Lượt gọi thật #2 — Facebook Page (`2026-12-12 10:41:29 UTC`):** Sinh 2 biến thể tiếng Việt mạch lạc cho cùng sản phẩm.
  - *Ví dụ Biến thể #1 (`ee5a022a`, 541/2000 ký tự):*
    - **Hook:** *"Gợi ý nhỏ cho bạn chiếc bình giữ nhiệt 500ml tiện lợi hàng ngày nè!"*
    - **Body:** *"Mình vừa xem qua mẫu bình giữ nhiệt thép không gỉ dung tích 500ml này, thấy khá phù hợp để mang theo đi học hoặc đi làm. Sản phẩm có mức giá tham khảo tại thời điểm kho ghi nhận là 159.000đ. Bạn nhớ kiểm tra lại giá và thông tin chi tiết trên sàn trước khi quyết định nhé."*
  - *Kiểm chứng trung thực thông tin thiếu (Biến thể #2 `153a58a1`):* Gemini chủ động ghi *"Lưu ý rằng thông tin về thông số kỹ thuật chưa được cập nhật đầy đủ"* thay vì bịa đặt thông số.
- **Mức tiêu thụ thực tế (ghi nhận trong `AIUsages`, ngày Pacific `2026-12-12`):**
  - `InputTokens`: **2,251** · `OutputTokens`: **1,417** · `ThoughtTokens`: **0** · **`TotalTokens`: 3,668 / 50,000 token**.
  - `GenerationCalls`: **3 / 20 lượt** (2 lượt thành công từ phiên Windows trực tiếp + 1 lượt thất bại TLS từ shell agent được hạch toán riêng trong `ReservedTokens = 2,732`).
- **Kiểm chứng bộ nhớ đệm 30 phút (`2026-12-12 10:43:05 UTC`):** Gọi lại cấu hình Threads trùng khớp → **`CACHE HIT · 0 API`**, `CacheHits` tăng `0 -> 1`, `GenerationCalls` giữ nguyên `3 / 20`, `TotalTokens` giữ nguyên `3,668` (không tốn thêm lượt API hay token).
- **Kiểm chứng duyệt SHA-256, bảo vệ link `Blocked` & hủy duyệt khi chỉnh sửa:**
  - Duyệt `ee5a022a` → `ApprovedDryOnly` (`SHA-256: B1D0F20CC7202E1F...`).
  - Sao chép nội dung (`541` ký tự) → chứa đầy đủ nội dung + disclosure và **lược bỏ hoàn toàn** link `Blocked` (`COPY_HAS_BLOCKED_URL = False`).
  - Sửa nội dung `ee5a022a` và lưu → hệ thống tự hủy duyệt về `NeedsReview`, phát sinh `CONTENT_APPROVAL_INVALIDATED` và cập nhật `SHA-256: 49E096DA41D6C04D...`; duyệt lại thành công.
- **Kiểm chứng bền vững sau khởi động lại:** Đóng ứng dụng (`ExitCode = 0`), mở lại phiên mới xác nhận đủ 6 bản nháp (4 chờ duyệt, 2 đã duyệt nội bộ), mức dùng AI (`3 / 20 lượt`, `3,668 / 50,000 token`, `1 cache hit`) và toàn bộ cấu hình T04/T05 được bảo toàn. Quét `6` tệp runtime trong `%LOCALAPPDATA%\JcoolAffiliateFactory\App\` xác nhận **`0`** chuỗi bí mật dạng rõ.

## 3. Kết quả build và kiểm thử tự động (66/66 PASSED)

| Bộ kiểm thử / Bước build | Lệnh | Kết quả |
|---|---|---|
| Release Build (`JcoolAffiliateFactory.sln`, x64) | `dotnet build .\JcoolAffiliateFactory.sln -c Release --no-restore` | **Thành công · 0 Warning · 0 Error** |
| `AffiliateFactory.Core.Tests` | `dotnet test .\JcoolAffiliateFactory.sln -c Release --no-build` | **5/5 PASSED** |
| `AffiliateFactory.Application.Tests` | `dotnet test .\JcoolAffiliateFactory.sln -c Release --no-build` | **2/2 PASSED** |
| `AffiliateFactory.Integration.Tests` | `dotnet test .\JcoolAffiliateFactory.sln -c Release --no-build` | **18/18 PASSED** (gồm 5 bộ test T06 giả lập nhà cung cấp AI: prompt + cách ly dữ liệu, kiểm định chống bịa đặt/URL tự sinh, sinh + cache + vô hiệu hóa khi sửa metadata + duyệt/hủy duyệt SHA-256 + khởi động lại, trần 20 lượt / 50.000 token + JSON lỗi + HTTP 429 + `CancellationToken`, và tương thích Migration `002 -> 003`) |
| `prototypes/T00.Tests` | `dotnet test .\prototypes\T00.Tests -c Release --no-restore` | **29/29 PASSED** |
| `prototypes/T01.Tests` | `dotnet test .\prototypes\T01.Tests -c Release -m:1 --no-restore` | **12/12 PASSED** |
| **Tổng cộng** | **5 bộ kiểm thử** | **66/66 PASSED · 0 Failed · 0 Skipped** |

## 4. Ảnh chụp Visual QA thực tế (đã làm sạch)

- [t06-d06-empty-1440x900.png](../design_UI/screenshots/t06-d06-empty-1440x900.png) & [t06-d06-empty-1024x640.png](../design_UI/screenshots/t06-d06-empty-1024x640.png) — Trạng thái trống ban đầu D06, cảnh báo xác nhận Free Tier, chọn sản phẩm, cấu hình sinh và cảnh báo `Muasam.pro BLOCKED`.
- [t06-d06-generated-threads-1440x900.png](../design_UI/screenshots/t06-d06-generated-threads-1440x900.png) & [t06-d06-generated-threads-1024x640.png](../design_UI/screenshots/t06-d06-generated-threads-1024x640.png) — Nội dung Threads thật do Gemini sinh, bộ chuyển biến thể `#1/#2`, đếm `499 / 500 ký tự`, cảnh báo độ tươi giá và `Cache hit: 1`.
- [t06-d06-generated-facebook-1440x900.png](../design_UI/screenshots/t06-d06-generated-facebook-1440x900.png) — Nội dung Facebook Page thật đã duyệt (`Đã duyệt nội bộ`), `SHA-256` và khung URL affiliate đính kèm xác định.
- [t06-d06-history-1440x900.png](../design_UI/screenshots/t06-d06-history-1440x900.png) & [t06-d06-history-1024x640.png](../design_UI/screenshots/t06-d06-history-1024x640.png) — Tab Hàng đợi duyệt & Lịch sử bản nháp ở cả 2 độ phân giải.
- [t06-d01-1440x900.png](../design_UI/screenshots/t06-d01-1440x900.png) — D01 Tổng quan hiển thị chỉ số bản nháp, mức dùng AI thực tế và nhật ký `CONTENT_*`.

## 5. Các blocker còn lại

1. **Muasam.pro (`vyto.muasam.pro`):** Chưa xác nhận quyền quảng bá công khai, hoa hồng bên thứ ba và API/tự động hóa -> giữ `MANUAL ONLY / BLOCKED`.
2. **Threads & Facebook Pages OAuth thật:** Chưa có Meta App, Redirect HTTPS, Threads Tester và Facebook Page thử có `CREATE_CONTENT` -> giữ `REQUIRES PERMISSION / BLOCKED`.
3. **Chứng chỉ TLS trong shell agent (`SEC_E_UNTRUSTED_ROOT`):** Chặn `git push` tự động từ shell agent; không tắt xác minh TLS, giữ commit cục bộ để đẩy từ máy trạm người vận hành.
