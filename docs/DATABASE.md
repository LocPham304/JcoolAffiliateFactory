# Thiết kế cơ sở dữ liệu · SQLite + Dapper

**Phiên bản schema:** `007_FacebookPublisher` · **Ngày cập nhật:** 13/12/2026

## 1. Quyết định kiến trúc đã phê duyệt

Tầng dữ liệu sản phẩm sử dụng **`Microsoft.Data.Sqlite` (`10.0.14`)** kết hợp **`Dapper` (`2.1.89`)** và bộ chạy migration SQL có phiên bản chạy trong transaction ([SqliteDatabaseInitializer.cs](../src/AffiliateFactory.Infrastructure/Persistence/SqliteDatabaseInitializer.cs), [SqliteAppRepository.cs](../src/AffiliateFactory.Infrastructure/Persistence/SqliteAppRepository.cs)).

- **Vị trí tệp runtime (ngoài Git):** `%LOCALAPPDATA%\JcoolAffiliateFactory\App\jcool.db`. Các tệp `*.db`, `*.db-wal`, `*.db-shm`, `*.sqlite*` bị chặn trong [.gitignore](../.gitignore).
- **Thiết lập kết nối:** `PRAGMA foreign_keys = ON;`, `PRAGMA journal_mode = WAL;`, `PRAGMA busy_timeout = 5000;`.
- **Quy ước dữ liệu:**
  - Mọi dấu thời gian lưu UTC theo chuẩn ISO-8601 (`O`).
  - Mọi giá trị tiền tệ và phần trăm (`CurrentPriceVnd`, `OriginalPriceVnd`, `CommissionPercent`, `EstimatedCommissionVnd`) lưu dạng chuỗi thập phân bất biến (`CultureInfo.InvariantCulture`) và ánh xạ sang `decimal?` trong C#, tránh sai số dấu phẩy động.
  - Các trường metadata chưa rõ giữ `NULL` (không điền giá trị suy diễn).
  - Mọi trạng thái lưu tường minh bằng tên enum (`NotConnected`, `ManualOnly`, `Blocked`, `Pending`, `ApprovedDryOnly`, `NeedsReconciliation`, v.v.).
  - Thông điệp ghi vào `ActivityLogs` đi qua `ISensitiveDataRedactor` trước khi lưu.
  - Không lưu API key hoặc OAuth token dạng rõ trong SQLite; bí mật nằm riêng trong kho Windows DPAPI (`%LOCALAPPDATA%\JcoolAffiliateFactory\App\credentials\credentials.dpapi`).

## 2. Cơ chế migration có phiên bản

Bảng `SchemaMigrations (Version TEXT PRIMARY KEY, Name TEXT NOT NULL, AppliedUtc TEXT NOT NULL)` theo dõi các bản nâng cấp đã áp dụng.

Mỗi migration chưa chạy được thực thi trọn vẹn trong một `SqliteTransaction`: nếu bất kỳ câu lệnh DDL nào lỗi, toàn bộ transaction sẽ rollback và không ghi bản ghi vào `SchemaMigrations`. Việc chạy lại `InitializeAsync()` là lũy đẳng (idempotent).

| Phiên bản | Tên | Phạm vi |
|---|---|---|
| `001` | `InitialSchema` | Khởi tạo 10 bảng nghiệp vụ cốt lõi cùng khóa ngoại, ràng buộc duy nhất và chỉ mục |
| `002` | `ProductCatalogAndAffiliateLinks` | Bổ sung cột danh mục sản phẩm (mô tả, giá hiện tại/giá gốc, cửa hàng, thông số, ảnh cục bộ JSON, nguồn metadata, `LastVerifiedUtc`, `IsArchived`), cột quản lý link affiliate (`ConversionMethod`, `VerificationStatus`, `LastVerifiedUtc`, `Notes`, `IsArchived`) và chỉ mục lọc (`IX_Products_Category`, `IX_Products_IsArchived`, `IX_AffiliateLinks_EligibilityStatus`, `IX_AffiliateLinks_IsArchived`). Nâng cấp không phá hủy dữ liệu T04 hiện có. |
| `003` | `ContentStudioDrafts` | Mở rộng bảng `ContentDrafts` phục vụ AI Content Studio & Review Queue (`AffiliateLinkId`, `ProviderName`, `ModelId`, `PromptVersion`, `ContentType`, `Style`, `Length`, `CallToAction`, `HashtagsJson`, `ReferencedFactsJson`, `ValidationWarningsJson`, `AppendedAffiliateUrl`, `AffiliateEligibilityStatus`, `VariantIndex`, `IsArchived`) cùng chỉ mục `IX_ContentDrafts_IsArchived` và `IX_ContentDrafts_AffiliateLinkId`. Nâng cấp không phá hủy dữ liệu T04/T05 hiện có. |
| `004` | `ProductDiscovery` | Tạo 2 bảng `DiscoveryBatches` và `ProductCandidates` cùng 6 chỉ mục (`IX_DiscoveryBatches_CreatedUtc`, `IX_ProductCandidates_Key`, `IX_ProductCandidates_Status`, `IX_ProductCandidates_Marketplace`, `IX_ProductCandidates_SourceProvider`, `IX_ProductCandidates_OriginalUrl`) phục vụ Product Hunter, lưu vết nguồn gốc, phát hiện trùng lặp và đưa hàng loạt vào `Products` trong 1 transaction nguyên tử. Nâng cấp không phá hủy dữ liệu T04–T06 hiện có. |
| `005` | `ProductScoring` | Thêm hồ sơ v1, lịch sử chấm và đánh giá cho cả kho lẫn Hunter trong một transaction. |
| `006` | `ThreadsPublisher` | Mở rộng PublishingReceipts bằng 5 cột TEXT nullable và chỉ mục IX_ThreadsHistory(Channel, IsDryRun, AttemptedUtc DESC). Chạy cùng bản ghi phiên bản trong transaction. |
| `007` | `FacebookPublisher` | Thêm bốn cột TEXT nullable vào PublishingReceipts trong transaction. Giữ lịch sử và khóa chống trùng cũ. |

### Lưu điểm và truy nguyên

- `ScoringProfiles` lưu Version, Settings JSON và CreatedUtc. Mỗi lần lưu dùng phiên bản nối tiếp, không cập nhật hồ sơ cũ.
- `ScoringHistory` có Id tăng dần, Kind (Demand, Score, AI), ProfileVersion, Fingerprint, CreatedUtc, CacheHit và Payload JSON. Kiểm tra XOR giữa hai khóa ngoại ProductId và CandidateId, xóa phụ thuộc theo đối tượng. Nhu cầu lưu giá trị tùy chọn, nguồn, thời điểm và cờ xác minh. Điểm lưu cả sáu tiêu chí, nguồn, điểm nullable, cảnh báo, độ phủ và khoảng. AI lưu model, phiên bản prompt và kết quả kiểm định. Không lưu khóa hay nội dung HTTP.
- Chỉ mục IX_ScoringLatest và IX_ScoringCandidate phục vụ truy vấn bản mới nhất và xem lịch sử. Chuyển ứng viên dùng ImportedProductId của 004 để truy ngược. Điểm trước chuyển được đánh dấu cũ, bằng chứng nhu cầu được kế thừa cho tới khi có bản riêng. Không sao chép danh mục. Chấm lô dùng một transaction và bỏ qua các mục còn hiệu lực.

## 3. Lược đồ 10 bảng cốt lõi (`001_InitialSchema`)

| Bảng | Khóa chính | Khóa ngoại / Ràng buộc duy nhất | Chỉ mục chính & mục đích |
|---|---|---|---|
| `Accounts` | `Id` | `UNIQUE(Platform, ExternalAccountId)` khi không `NULL` | `IX_Accounts_Platform`. Lưu trạng thái kết nối, khóa tham chiếu DPAPI (`CredentialKey`), hạn token và lần xác minh gần nhất. |
| `Products` | `Id` | `ProductKey UNIQUE`, `SourceUrl UNIQUE` | `IX_Products_Marketplace`, `IX_Products_MetadataStatus`, `IX_Products_Category`, `IX_Products_IsArchived`. Lưu sản phẩm nguồn (Shopee/TikTok Shop/Lazada/Other), giá VND thập phân, cửa hàng, ảnh cục bộ (JSON dưới `%LOCALAPPDATA%\JcoolAffiliateFactory\App\media\products\`), metadata chưa rõ giữ `NULL`, cờ `IsArchived`. |
| `AffiliateLinks` | `Id` | `FK ProductId -> Products(Id) ON DELETE CASCADE`; `UNIQUE(ProductId, ProviderName, ConvertedUrl)` khi không `NULL` | `IX_AffiliateLinks_ProductId`, `IX_AffiliateLinks_EligibilityStatus`, `IX_AffiliateLinks_IsArchived`. Lưu link gốc, link đã chuyển giữ nguyên tham số phân bổ, `%`, ước tính VND (`decimal?`), `ConversionMethod`, `VerificationStatus`, attribution, eligibility (`Blocked`/`Unverified`/`Confirmed`), `Notes` và `IsArchived`. |
| `ContentDrafts` | `Id` | `FK ProductId -> Products(Id) ON DELETE CASCADE` | `IX_ContentDrafts_Product_Channel`, `IX_ContentDrafts_ReviewStatus`, `IX_ContentDrafts_Digest`, `IX_ContentDrafts_IsArchived`, `IX_ContentDrafts_AffiliateLinkId`. Lưu bản nháp Threads/Facebook (provider, model, `PromptVersion`, loại, phong cách, độ dài, CTA, hashtags, dữ kiện tham chiếu, cảnh báo kiểm định, URL affiliate gắn xác định, trạng thái eligibility), disclosure, mã SHA-256, cờ `IsDryRun`, `IsArchived` và trạng thái duyệt (`Draft`/`Generated`/`NeedsReview`/`ApprovedDryOnly`/`Rejected`/`Archived`). |
| `Opportunities` | `Id` | `FK MatchedProductId -> Products(Id) ON DELETE SET NULL`; `UNIQUE(SourceType, SourceExternalId)` khi không `NULL` | `IX_Opportunities_Status`. Lưu nhu cầu mua sắm từ nguồn nội bộ hoặc nguồn được cấp phép, phân loại `Intent` (`Unknown`/`Shopping`/`Other`). |
| `ReplyDrafts` | `Id` | `FK OpportunityId -> Opportunities(Id) ON DELETE CASCADE`; `FK ProductId -> Products(Id) ON DELETE SET NULL` | `IX_ReplyDrafts_OpportunityId`, `IX_ReplyDrafts_ReviewStatus`. Lưu bản nháp phản hồi kèm disclosure và SHA-256 bắt buộc duyệt thủ công. |
| `PublishingReceipts` | `Id` | `DeduplicationKey UNIQUE`; `FK ContentDraftId -> ContentDrafts(Id) ON DELETE SET NULL`; `FK ReplyDraftId -> ReplyDrafts(Id) ON DELETE SET NULL` | `IX_PublishingReceipts_Channel_Status`. Ngăn đăng trùng và khóa trạng thái `NeedsReconciliation` qua khởi động lại. |
| `AIUsages` | `Id` | `UNIQUE(ProviderName, PacificDate)` | `IX_AIUsages_Date`. Theo dõi số lượt HTTP, `GenerationCalls`, `CacheHits`, input/output/thought/total/reserved tokens, cờ `IsExhausted` và `RetryAfterUtc` theo ngày Pacific. |
| `ActivityLogs` | `Id` | — | `IX_ActivityLogs_CreatedUtc`, `IX_ActivityLogs_CorrelationId`, `IX_ActivityLogs_Level`. Lưu nhật ký hoạt động đã lọc bí mật kèm `EventId` và `CorrelationId`. |
| `AppSettings` | `Key` | — | Lưu cấu hình không nhạy cảm (provider mặc định `Gemini`, model ưu tiên `gemini-3.5-flash-lite`, trần `20`/`50000`, `ai.billing.enabled=false`, ngôn ngữ `vi-VN`, `Dark`, bộ đếm khởi động). |
| `DiscoveryBatches` | `Id` | — | `IX_DiscoveryBatches_CreatedUtc`. Lưu thông tin từng lô nhập Product Hunter (nguồn `ManualUrl`/`Clipboard`/`CsvFile`, tham chiếu tệp, tổng dòng, hợp lệ, trùng, lỗi). |
| `ProductCandidates` | `Id` | `FK BatchId -> DiscoveryBatches(Id) ON DELETE SET NULL`; `FK DuplicateProductId -> Products(Id) ON DELETE SET NULL`; `FK ImportedProductId -> Products(Id) ON DELETE SET NULL` | `IX_ProductCandidates_Key`, `IX_ProductCandidates_Status`, `IX_ProductCandidates_Marketplace`, `IX_ProductCandidates_SourceProvider`, `IX_ProductCandidates_OriginalUrl`. Lưu ứng viên sản phẩm chờ rà soát, metadata chưa rõ giữ `NULL`, cảnh báo kiểm định, liên kết affiliate tùy chọn (giữ `Blocked`), trạng thái vòng đời (`New`/`NeedsMetadata`/`ReadyForReview`/`Duplicate`/`Imported`/`Rejected`/`Archived`). |

## Biên nhận Threads T09

- `Id` là mã thao tác do máy tạo. `TargetId` là ID Threads đã xác minh, `Channel=Threads`, `ContentDraftId` để trống với bài thử, `IsDryRun=0`. `AttemptedUtc` ghi lúc tạo, `UpdatedUtc` ghi lần xử lý cuối. `RemotePostId` được ghi ngay khi nhận ID từ Meta.
- Cột mới gồm `FinalHash` (SHA-256 trên UTF-8 của đúng bản cuối), `ContainerId`, `Permalink`, `PublishedUtc` (thời gian Meta hoặc thời điểm xác minh khi thiếu timestamp) và `SafeError` (thông báo cố định). Dữ liệu cũ có FinalHash NULL, không lẫn vào lịch sử T09. Không lưu lại toàn văn bản sửa tạm, mã OAuth, token hay phản hồi HTTP thô.
- Ràng buộc UNIQUE trên `DeduplicationKey` giữ chỗ trước khi tạo container. `Publishing`, `OutcomeUnknown` và `Published` giữ khóa. `Failed`, `PermissionRequired` và `Blocked` chuyển khóa thành `failed:<Id>` khi biết chưa công bố, để có thể duyệt lại. ActivityLogs lưu kết quả và mã tương quan. Xem [quy trình đối soát](THREADS-SETUP.md).
- Tách phiên DPAPI khỏi SQLite. Thêm thời điểm bắt đầu phiên dài tùy chọn vào SocialGrant. Các phiên cũ không có trường này tiếp tục dùng đến khi hết hạn.

## Biên nhận Facebook Pages T10

- `Channel=Facebook`, `IsDryRun=0`, `TargetId` là ID Trang, `ContentDraftId` tham chiếu bản nháp nếu có. Bài soạn tay dùng ID biên nhận và băm nội dung làm tham chiếu. `PostKind` là Text, Photo hoặc Link. `FinalHash` bao gồm đích, loại, văn bản, URL và băm ảnh nếu có. `MessageHash` là SHA-256 văn bản UTF-8 để đối chiếu khi đọc lại.
- `PhotoHash` chứa SHA-256 của byte ảnh đã duyệt. `Destination` lưu chính xác URL đã duyệt cho Link. Không lưu đường dẫn ảnh, ảnh, toàn văn bài hoặc bí mật OAuth trong biên nhận.
- Giữ chỗ trong một lệnh INSERT có điều kiện. Không cho đăng mới khi cùng Trang còn lượt chưa rõ. `Publishing` dang dở và `OutcomeUnknown` phải đối soát. `Published` chỉ sau khi đọc lại đúng Trang và nội dung. Lỗi rõ ràng giải phóng khóa nội dung, vẫn giữ biên nhận. Không có hàng đợi gửi lại.
- `Accounts` giữ thông tin hiển thị Trang. `AppSettings` giữ Facebook App ID và tác vụ Page. DPAPI thêm VerifiedPageId để ràng buộc phiên với Trang. Phiên Facebook cũ thiếu trường này cần chọn lại Trang. Không sửa dữ liệu phiên Threads.
