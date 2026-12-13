# Kiến trúc hệ thống · Jcool Affiliate Factory

## 1. Kiến trúc sản phẩm đã phê duyệt (T02)

Ứng dụng vận hành cục bộ cho một người dùng trên Windows x64, xây dựng trên solution [JcoolAffiliateFactory.sln](../JcoolAffiliateFactory.sln) với C# và .NET 10 LTS. Các quyết định công nghệ sản phẩm đã được người vận hành phê duyệt chính thức:

- **Giao diện Desktop:** WPF thuần (.NET 10 `<UseWPF>true</UseWPF>`, Windows x64) với `ResourceDictionary` dark theme ([DarkTheme.xaml](../src/AffiliateFactory.Desktop/Themes/DarkTheme.xaml)), `ControlTemplate` tùy biến và MVVM nhẹ (`ObservableObject`, `INotifyPropertyChanged`, `RelayCommand`, `AsyncRelayCommand` trong [MvvmFoundation.cs](../src/AffiliateFactory.Desktop/Mvvm/MvvmFoundation.cs)).
- **Lưu trữ dữ liệu:** `Microsoft.Data.Sqlite` (`10.0.14`) + `Dapper` (`2.1.89`) với cơ chế migration SQL có phiên bản chạy trong transaction (xem [DATABASE.md](DATABASE.md)).
- **Composition & Logging:** `Microsoft.Extensions.Hosting` (`10.0.14`), `Microsoft.Extensions.DependencyInjection` (`10.0.14`), `Serilog` (`4.3.0`) ghi tệp rolling hằng ngày kèm `RedactingTextFormatter` và `SensitiveDataRedactor`.
- **Bảo mật thông tin xác thực:** Windows DPAPI `CurrentUser` (`System.Security.Cryptography.ProtectedData` `10.0.14`) thông qua `ProtectedStore<T>`, `DpapiCredentialStore` và `DpapiAiStateStore`, hoàn toàn tách biệt với tệp prototype T00/T01 (không tự di chuyển khóa cũ).
- **Kiểm thử:** `xUnit` (`2.9.3`) tách theo 3 tầng kiểm thử (`Core.Tests`, `Application.Tests`, `Integration.Tests`), đồng thời bảo toàn nguyên vẹn 29 kiểm thử T00 và 12 kiểm thử T01 trong `prototypes/`.

## 2. Cấu trúc solution và ranh giới phụ thuộc

```text
JcoolAffiliateFactory/
├── JcoolAffiliateFactory.sln
├── src/
│   ├── AffiliateFactory.Core/           # Thực thể miền, enum trạng thái, hợp đồng, kiểm tra hợp lệ (không phụ thuộc tầng ngoài)
│   ├── AffiliateFactory.Application/    # AiEngine, AIContentService, PromptTemplateLibrary, ProductHunterService, AccountManagerService, ProductService, AffiliateLinkService, PublishingService, DraftReviewService, AppBootstrapService
│   ├── AffiliateFactory.Infrastructure/ # SQLite + Dapper + migration (001–007), DPAPI, GeminiProvider, ManualAffiliateProvider, ProductDiscoveryProviders (URL/Clipboard/CSV + API stubs), Threads/Facebook clients, Serilog
│   ├── AffiliateFactory.Worker/         # BackgroundExecutionService (IWorkerCoordinator), hủy bằng CancellationToken, cô lập lỗi
│   └── AffiliateFactory.Desktop/        # WPF views, ViewModels, MVVM nhẹ, NavigationService, DI composition root, xử lý ngoại lệ toàn cục
├── tests/
│   ├── AffiliateFactory.Core.Tests/
│   ├── AffiliateFactory.Application.Tests/
│   └── AffiliateFactory.Integration.Tests/
├── prototypes/                          # Tham chiếu kỹ thuật T00 và T01 được bảo toàn
├── docs/                                # PRD, SRS, ARCHITECTURE, DATABASE, INTEGRATION-MATRIX, TASKS, T00–T09 reports
└── design_UI/                           # Design System, đặc tả 10 màn hình và ảnh chụp QA thực tế (T03–T09)
```

Chiều phụ thuộc một chiều (không vòng lặp):

- `Core` → không tham chiếu dự án nào khác.
- `Application` → `Core`.
- `Worker` → `Core`, `Application`.
- `Infrastructure` → `Core`, `Application`.
- `Desktop` (Composition Root) → `Core`, `Application`, `Infrastructure`, `Worker`.

## 3. Kế thừa thành phần đã kiểm chứng từ T00 và T01

| Thành phần T00/T01 | Vị trí trong kiến trúc sản phẩm | Ghi chú |
|---|---|---|
| `IAIProvider`, `JsonTask`, `AiLimits`, `AiError` | [ProviderContracts.cs](../src/AffiliateFactory.Core/Contracts/ProviderContracts.cs) | Giữ nguyên ranh giới độc lập nhà cung cấp, trần nội bộ `20` lượt / `50.000` token/ngày. |
| `AiEngine` | [AiEngine.cs](../src/AffiliateFactory.Application/Services/AiEngine.cs) | Giữ nguyên `TestConnectionAsync`, `SelectAsync` (xác nhận Free Tier + JSON probe), `DraftAsync` (cache SHA-256 30 phút). |
| `GeminiProvider` | [GeminiProvider.cs](../src/AffiliateFactory.Infrastructure/Providers/GeminiProvider.cs) | Giữ `x-goog-api-key`, cấm redirect, lọc model theo phiên bản, `countTokens`, cửa sổ 1 phút + ngày Pacific, backoff HTTP 429/5xx, chẩn đoán cố định `KeyRejected`. |
| `ProtectedStore<T>`, `ICredentialStore` | [DpapiStores.cs](../src/AffiliateFactory.Infrastructure/Security/DpapiStores.cs) | Kho DPAPI riêng tại `%LOCALAPPDATA%\JcoolAffiliateFactory\App\credentials\credentials.dpapi`, khóa tệp độc quyền, xóa bộ nhớ đệm giải mã, phục hồi an toàn khi tệp lỗi. |
| `IAffiliateProvider`, `ManualAffiliateProvider`, `IOpportunitySource`, `IProductDiscoveryProvider` | [ManualAffiliateProvider.cs](../src/AffiliateFactory.Infrastructure/Providers/ManualAffiliateProvider.cs), [ProductDiscoveryProviders.cs](../src/AffiliateFactory.Infrastructure/Providers/ProductDiscoveryProviders.cs), [ProductHunterService.cs](../src/AffiliateFactory.Application/Services/ProductHunterService.cs) | Nhập tay ưu tiên (URL đơn/lô, Clipboard, CSV UTF-8 BOM, mẫu CSV), giữ trường thiếu là `null`, tái sử dụng chuẩn hóa `ProductKey`, đưa hàng loạt vào D03 theo transaction nguyên tử, và báo trung thực `CHƯA CẤP QUYỀN` cho API sàn chưa có khóa đối tác. |
| `ISocialPublisher`, `ThreadsLogin`, `ThreadsClient`, `FacebookClient` | [MetaClients.cs](../src/AffiliateFactory.Infrastructure/Providers/MetaClients.cs) | Giữ nguyên chuẩn Threads API v1.0 và Meta Graph API v27.0; chỉ Page được quản lý, cấm profile cá nhân/Group. |
| `PublishingService`, `DraftReviewService`, `AIContentService` | [PublishingService.cs](../src/AffiliateFactory.Application/Services/PublishingService.cs), [DraftReviewService.cs](../src/AffiliateFactory.Application/Services/DraftReviewService.cs), [AIContentService.cs](../src/AffiliateFactory.Application/Services/AIContentService.cs), [PromptTemplateLibrary.cs](../src/AffiliateFactory.Application/Prompts/PromptTemplateLibrary.cs) | Mẫu prompt có phiên bản (`content-studio/v1.0.0`), cách ly dữ liệu không tin cậy, kiểm định chống bịa đặt, gắn URL affiliate xác định (lược bỏ URL `Blocked` khi sao chép), duyệt SHA-256 tự hủy khi chỉnh sửa, tách rạch ròi `ApprovedDryOnly` với đăng thật, khóa chống trùng và `NeedsReconciliation` trong SQLite. |

## 4. Vòng đời Desktop, Worker nền và Bảo mật

- **Khởi động ứng dụng (`App.OnStartup`):** Khởi tạo Serilog có lọc bí mật → build `IHost` → chạy `AppBootstrapService.InitializeAsync()` (chạy migration SQLite, nạp cấu hình mặc định không nhạy cảm, ghi `ActivityLog` khởi động — **tuyệt đối không gọi API ngoài**) → khởi động `BackgroundExecutionService` ở trạng thái `Idle` → mở `MainWindow`.
- **Ngoại lệ toàn cục:** Đăng ký `DispatcherUnhandledException`, `AppDomain.CurrentDomain.UnhandledException`, `TaskScheduler.UnobservedTaskException`; mọi thông điệp đều đi qua `ISensitiveDataRedactor` trước khi ghi log.
- **Worker nền (`BackgroundExecutionService`):** Không tự động đăng bài, không duyệt web, không chạy chiến dịch khi mở app; chỉ chạy tác vụ được gọi tường minh với `CancellationToken`, `CorrelationId` và cô lập lỗi.
- **Đóng ứng dụng (`App.OnExit`):** Ghi nhật ký tắt ứng dụng, gọi `host.StopAsync()` hủy an toàn mọi tác vụ nền trong 5 giây và xả bộ đệm `Log.CloseAndFlush()`.

## 5. Đánh giá sản phẩm T08

- `ProductScoringService` ghép ảnh chụp dữ liệu trong bộ nhớ từ IAppRepository và IScoringStore. SHA-256 bao gồm loại đối tượng, metadata, link được xét, nhu cầu, hồ sơ và trạng thái còn hạn. Đọc và chấm chạy ngoài luồng giao diện, có CancellationToken. `SqliteScoringStore` lưu các thay đổi trong SQLite, D01 dùng điểm còn hiệu lực.
- `ProductEvaluationService` kiểm tra lại dấu vân tay trước mỗi mục đã chọn, dùng mẫu JSON nhúng và danh sách gợi ý giới hạn, kiểm định lại cả khi đọc cache. D06 và T08 đi qua cùng `AIContentService.GenerateValidatedAsync`, dùng một SemaphoreSlim trong tiến trình, IAIProvider, bộ đếm DPAPI, cache 30 phút và AIUsages. Không sinh AI khi nhập, mở tab hay chấm cục bộ.
- ScoringViewModel trong D03 điều khiển chọn lô, xác nhận, hủy, cấu hình và xem lịch sử. Chuyển D06 chỉ chọn sản phẩm trong kho. Quyền link, kiểm định nội dung và duyệt nháp tiếp tục theo D04/D06.

## 6. Đăng Threads thủ công T09

- D02 dùng AccountManagerService, ThreadsClient và PasswordBox. Chỉ đăng nhập qua trình duyệt do người vận hành điều khiển. Phiên mã ủy quyền có state ngẫu nhiên, ràng buộc redirect và thời hạn 10 phút. Chỉ sau khi danh tính khớp mới ghi DPAPI CurrentUser. Kiểm tra hạn mức là bước kiểm tra quyền riêng. Không lưu App Secret. [Cấu hình và thu hồi](THREADS-SETUP.md).
- D06 dùng ThreadsPublisherViewModel và ThreadsPublishingService. ThreadsText kiểm tra lại D03, D04, bản gốc D06, SHA-256, giới hạn và câu công khai. ApprovedForPublishing là đối tượng một lần trong bộ nhớ, ràng buộc tài khoản, phiên bản nguồn và văn bản cuối. Chỉnh sửa hủy duyệt. ApprovedDryOnly không cấp quyền xuất bản. Không đưa yêu cầu vào Worker.
- IThreadsGateway mở phiên cho một danh tính, kiểm tra token không đổi trước mỗi yêu cầu. Giao diện ISocialPublisher cũ không mang được xác nhận và biên nhận giữa hai bước nên khóa lối đăng Threads cũ. Chỉ gửi lệnh công bố sau xác nhận trên WPF, kiểm tra quyền, giữ chỗ duy nhất, chờ container sẵn sàng và kiểm định lại. Không thử lại POST sau lỗi.
- IThreadsJournal dùng SQLite và Dapper. Ghi container, ID, rồi đọc lại bài để xác nhận. Lỗi sau khi gửi mà không rõ kết quả giữ khóa và cho phép đối soát chỉ đọc. D01 tổng hợp từ kho cục bộ và ActivityLogs. [Chi tiết dữ liệu](DATABASE.md) · [Kết quả và giới hạn](T09-REPORT.md).

## 7. T09.1 · Callback OAuth tại máy

- Core định nghĩa ILocalOAuthCallbackService, OAuthCallbackSession và OAuthCallbackResult. Infrastructure tách LocalOAuthEnvironmentValidator, LocalCertificateProvider và LocalHttpsListener khỏi ThreadsClient. Không thêm gói hoặc máy chủ nền. URI tự động do D02 cố định theo [mẫu Meta](https://github.com/fbsamples/threads_api).
- D02 kiểm tra hosts, chỉ chấp nhận kết quả phân giải 127.0.0.1, tình trạng cổng, SAN, thời hạn, khóa riêng và CA riêng đã nằm trong kho tin cậy của người dùng. Kiểm tra ngoại tuyến cho chứng chỉ mkcert không có CRL được giới hạn vào chuỗi hai chứng chỉ với đúng gốc đó. Không sửa chính sách xác minh TLS của trình duyệt hoặc HTTP client. Chứng chỉ máy chủ được nạp qua khóa tạm của Schannel, không ghi PFX vào dự án.
- Khi bấm Kết nối Threads, tạo phiên một lần, bind độc quyền IPv4 loopback cổng 8000 trước khi mở trình duyệt. Tối đa bốn kết nối TLS đồng thời, 5 giây mỗi kết nối, tối đa 16 KiB header và 8 KiB request target. Chỉ nhận HTTP/1.1 GET, một Host đúng gồm cổng và đường dẫn /callback. Sai state hoặc request không hợp lệ trả lỗi cố định. Khi có phản hồi đúng, từ chối cấp quyền, hủy hoặc hết phiên, đóng listener và giải phóng cổng. Trang HTML tiếng Việt không có tài nguyên ngoài, cấm cache và referrer.
- Chỉ đổi mã qua adapter sau khi xác minh URI và state lại. Không dùng lại state khi người vận hành hủy. Nâng cao giữ quy trình thủ công T09. Không đăng nhập tự động, không ghi bí mật vào AppSettings hoặc đính kèm callback trong log. Cấu hình máy và thao tác tin cậy tách khỏi ứng dụng. Xem [hướng dẫn](THREADS-SETUP.md).

## 8. T10 · Facebook Pages

- D02 dùng AccountManagerService và FacebookClient. Luồng Web OAuth dùng phiên một lần 10 phút, state 256 bit và đường dẫn riêng `/facebook/callback`. Chỉ mở phiên sau xác nhận đăng ký URI của Facebook Login. Tái sử dụng kiểm tra HTTPS, chứng chỉ và listener của T09.1. Không thay đổi hosts, trust store, cấu hình Threads hay gọi API khi khởi động.
- Người dùng chọn một Trang có tác vụ tạo nội dung. Ba quyền được kiểm tra qua User Token chỉ trong bộ nhớ. Đối chiếu lại ID qua Page Token trước khi lưu ID đã xác minh kèm phiên trong DPAPI. Sau khởi động lại, chỉ còn Page Token. D02 đọc lại danh tính khi kiểm tra thủ công. Không tải avatar khi mở app.
- [FacebookPublishingService](../src/AffiliateFactory.Application/Services/FacebookPublishingService.cs) cấp lượt duyệt một lần cho đúng Trang, loại bài, nội dung, URL hoặc SHA-256 ảnh. D06 hủy duyệt khi chỉnh sửa và dùng hộp xác nhận chung. Kiểm tra lại bản nguồn và quyền trước gửi. Tệp xác minh và tệp gửi dùng chung mảng byte của lần kiểm tra cuối. FacebookPhotoReader dùng bộ giải mã WPF của Windows, không thêm NuGet.
- [FacebookGateway](../src/AffiliateFactory.Infrastructure/Providers/FacebookGateway.cs) giữ phiên riêng theo Trang. Gửi văn bản hoặc liên kết qua feed, gửi ảnh multipart qua photos. Tách biệt giao thức container của Threads. Đường ISocialPublisher cũ không được phép gửi ngoài quy trình duyệt.
- SqlitePublishingJournal dùng chung thao tác giữ chỗ, cập nhật và đọc lịch sử, ràng buộc Channel khi đọc và ghi. D01 hiển thị chỉ số của từng kênh. D06 đối soát chỉ đọc, không có scheduler. Xem [nghiệm thu và giới hạn](T10-REPORT.md).
