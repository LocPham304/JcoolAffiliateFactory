# T02 · Báo cáo Project Bootstrap & Core Foundation

**12/12/2026 · Jcool Affiliate Factory · Dừng ở T02**

T02 đã khởi tạo nền tảng ứng dụng Windows Desktop sản phẩm ([JcoolAffiliateFactory.sln](../JcoolAffiliateFactory.sln)) trên C# / .NET 10 LTS theo đúng kiến trúc đã được người vận hành phê duyệt: WPF thuần với dark theme (`ResourceDictionary` / `ControlTemplate`), MVVM nhẹ (`ObservableObject`, `RelayCommand`, `AsyncRelayCommand`), `Microsoft.Data.Sqlite` + `Dapper` với migration SQL có phiên bản chạy trong transaction, `Microsoft.Extensions.Hosting`, `Microsoft.Extensions.DependencyInjection`, `Serilog` có lọc bí mật, Windows DPAPI `CurrentUser` và `xUnit`. Đã thực hiện thành công smoke test ứng dụng WPF thật trên Windows, xác minh mở/đóng/mở lại không mất dữ liệu SQLite và chụp ảnh màn hình đã làm sạch. **T03 chưa bắt đầu.**

- Tài liệu liên quan: [Thiết kế CSDL](DATABASE.md) · [Kiến trúc](ARCHITECTURE.md) · [Ma trận tích hợp](INTEGRATION-MATRIX.md) · [Lộ trình](TASKS.md) · [Báo cáo T01](T01-REPORT.md)

---

## 1. Kiến trúc và cấu trúc solution đã triển khai

```text
JcoolAffiliateFactory/
├── JcoolAffiliateFactory.sln
├── src/
│   ├── AffiliateFactory.Core/           (net10.0)         — 10 thực thể miền, enum, hợp đồng, DomainValidation
│   ├── AffiliateFactory.Application/    (net10.0)         — AiEngine, PublishingService, DraftReviewService, IntegrationStatusService, AppBootstrapService
│   ├── AffiliateFactory.Infrastructure/ (net10.0-windows) — SQLite + Dapper + migration, DPAPI, GeminiProvider, ManualAffiliateProvider, MetaClients, Serilog
│   ├── AffiliateFactory.Worker/         (net10.0)         — BackgroundExecutionService (IWorkerCoordinator)
│   └── AffiliateFactory.Desktop/        (net10.0-windows, x64, WPF) — DarkTheme, MVVM nhẹ, NavigationService, App/MainWindow
├── tests/
│   ├── AffiliateFactory.Core.Tests/
│   ├── AffiliateFactory.Application.Tests/
│   └── AffiliateFactory.Integration.Tests/
├── prototypes/                          — Bảo toàn nguyên vẹn T00 và T01
├── docs/                                — Báo cáo, thiết kế CSDL, ảnh smoke test
└── design_UI/                           — Giữ chỗ thiết kế giao diện cho T03+
```

### Quy chuẩn gói đã dùng (tương thích 100% cache cục bộ, không hạ bảo mật TLS)

- `Microsoft.Extensions.Hosting` `10.0.14`, `Microsoft.Extensions.DependencyInjection` `10.0.14`, `Microsoft.Extensions.Logging` `10.0.14`, `Microsoft.Extensions.Options` `10.0.14`
- `Microsoft.Data.Sqlite` `10.0.14`, `Dapper` `2.1.89`
- `Serilog` `4.3.0`, `Serilog.Extensions.Hosting` `10.0.0`, `Serilog.Extensions.Logging` `10.0.0`, `Serilog.Sinks.File` `7.0.0`, `Serilog.Sinks.Debug` `3.0.0`
- `System.Security.Cryptography.ProtectedData` `10.0.14`
- `Microsoft.NET.Test.Sdk` `18.11.0`, `xunit` `2.9.3`, `xunit.runner.visualstudio` `4.0.1`

---

## 2. Cơ sở dữ liệu SQLite + Dapper (`001_InitialSchema`)

Xem chi tiết lược đồ tại [DATABASE.md](DATABASE.md).

- Lưu tệp tại `%LOCALAPPDATA%\JcoolAffiliateFactory\App\jcool.db` (ngoài Git, đã chặn trong `.gitignore`).
- Bật `PRAGMA foreign_keys = ON;`, `PRAGMA journal_mode = WAL;`, `PRAGMA busy_timeout = 5000;`.
- Chạy migration `001_InitialSchema` trong transaction và ghi vết vào bảng `SchemaMigrations`.
- Khởi tạo đầy đủ 10 bảng cốt lõi: `Accounts`, `Products`, `AffiliateLinks`, `ContentDrafts`, `Opportunities`, `ReplyDrafts`, `PublishingReceipts`, `AIUsages`, `ActivityLogs`, `AppSettings`.
- Cài đặt mặc định không nhạy cảm khi khởi tạo: `ai.default_provider = Gemini`, `ai.gemini.preferred_model = gemini-3.5-flash-lite`, `ai.limits.daily_calls = 20`, `ai.limits.daily_tokens = 50000`, `ai.billing.enabled = false`, `ui.language = vi-VN`, `ui.theme = Dark`.

---

## 3. Tái sử dụng thành phần T00 và T01

- Đưa toàn bộ hợp đồng và cơ chế đã kiểm chứng vào kiến trúc sản phẩm: `IAIProvider`, `GeminiProvider`, `AiEngine`, `IAffiliateProvider`, `ManualAffiliateProvider`, `ISocialPublisher`, `ThreadsLogin`/`ThreadsClient`/`FacebookClient`, `IOpportunitySource`, `ICredentialStore`, `ProtectedStore<T>` (DPAPI `CurrentUser`), bộ nhớ đệm AI 30 phút, theo dõi quota ngày Pacific + cửa sổ 1 phút, chống trùng SHA-256 và khóa `NeedsReconciliation` trong SQLite, kiểm tra metadata sản phẩm và chống bịa đặt nội dung.
- **Bảo mật di chuyển khóa:** Kho DPAPI sản phẩm (`%LOCALAPPDATA%\JcoolAffiliateFactory\App\credentials\credentials.dpapi`) tách hoàn toàn khỏi T00/T01 và **không tự động di chuyển** khóa Gemini cũ đã từng xuất hiện trong hội thoại.
- **Trung thực trạng thái tích hợp:** [IntegrationStatusService.cs](../src/AffiliateFactory.Application/Services/IntegrationStatusService.cs) hiển thị chính xác các giới hạn T01 (`Muasam.pro: MANUAL ONLY / BLOCKED`, `Threads: REQUIRES PERMISSION / BLOCKED`, `Facebook Pages: REQUIRES PERMISSION / BLOCKED`, `Opportunity Engine: cục bộ VERIFIED / xã hội REQUIRES PERMISSION`).

---

## 4. Kết quả build và kiểm thử

Chạy trong cấu hình `Release` với `TreatWarningsAsErrors=true`:

| Hạng mục | Lệnh | Kết quả |
|---|---|---|
| Restore ngoại tuyến | `dotnet restore .\JcoolAffiliateFactory.sln --source "$env:USERPROFILE\.nuget\packages" /p:NuGetAudit=false` | **Thành công** (8/8 dự án) |
| Build solution sản phẩm | `dotnet build .\JcoolAffiliateFactory.sln -c Release --no-restore` | **Thành công** (0 cảnh báo, 0 lỗi) |
| `AffiliateFactory.Core.Tests` | `dotnet test .\JcoolAffiliateFactory.sln -c Release --no-build` | **4 đạt, 0 lỗi, 0 bỏ qua** |
| `AffiliateFactory.Application.Tests` | (nt) | **2 đạt, 0 lỗi, 0 bỏ qua** |
| `AffiliateFactory.Integration.Tests` | (nt) | **4 đạt, 0 lỗi, 0 bỏ qua** |
| `T00.Tests` (hồi quy) | `dotnet test .\prototypes\T00.Tests -c Release --no-restore` | **29 đạt, 0 lỗi, 0 bỏ qua** |
| `T01.Tests` (hồi quy) | `dotnet test .\prototypes\T01.Tests -c Release -m:1 --no-restore` | **12 đạt, 0 lỗi, 0 bỏ qua** |

**Tổng cộng: 51/51 kiểm thử đạt**, bao phủ khởi tạo dịch vụ/DI, tạo và lưu bền vững CSDL sau khởi động lại, kiểm tra hợp lệ thực thể, mã hóa/giải mã/thay thế/xóa/phục hồi tệp DPAPI hỏng, lọc bí mật trên Serilog file và `ActivityLogs`, hủy và cô lập lỗi trên Worker nền, cùng hồi quy T00/T01.

---

## 5. Bằng chứng WPF Smoke Test thật trên Windows

Chạy trực tiếp tệp thực thi Release x64 `src\AffiliateFactory.Desktop\bin\x64\Release\net10.0-windows\JcoolAffiliateFactory.exe`:

1. **Lần mở #1:** Cửa sổ `Jcool Affiliate Factory` kích thước `1120x720` hiển thị dark theme tiếng Việt, khởi tạo `%LOCALAPPDATA%\JcoolAffiliateFactory\App\jcool.db` (`192.512` bytes, migration `001_InitialSchema`, 10 bảng), `BackgroundExecutionService` vào trạng thái `Idle` (không phát sinh yêu cầu mạng ngoài), đóng cửa sổ êm ái với `ExitCode = 0`.
2. **Lần mở #2 (kiểm chứng bền vững):** Mở lại ứng dụng, `AppBootstrapService` đọc lại trạng thái SQLite và tăng bộ đếm khởi động lên `Lần khởi động #2`, ghi log `APP_LAUNCH` → `WORKER_STARTED` → `APP_READY` → `APP_SHUTDOWN` → `WORKER_STOPPED` trong tệp rolling `app-20261212.log` (`18` dòng, không có bí mật hay ngoại lệ), đóng êm ái với `ExitCode = 0`.
3. **Ảnh chụp cửa sổ đã làm sạch (chụp riêng cửa sổ WPF qua `PrintWindow`, không hiển thị tên người dùng Windows hay khóa bí mật):**

![Jcool Affiliate Factory T02 WPF Smoke Test](t02-desktop-smoke.png)

---

## 6. Các blocker còn lại

- **Blocker tích hợp từ T01 (giữ nguyên trạng thái trung thực):**
  - Chưa xác nhận quyền quảng bá affiliate công khai và hoa hồng từ đơn hàng bên thứ ba trên `vyto.muasam.pro`; chưa có API chính thức hay quyền tự động hóa Playwright.
  - Chưa có Meta Developer App, Redirect HTTPS, tài khoản Threads Tester và Facebook Page thử có tác vụ `CREATE_CONTENT` để xác thực OAuth/đăng bài thật.
  - Khám phá thảo luận công khai và gửi phản hồi xã hội cần App Review / Advanced Access từ Meta.
- **Blocker mạng/TLS tại môi trường shell hiện tại:** Kết nối HTTPS ra GitHub (`git push`) gặp `schannel: SEC_E_UNTRUSTED_ROOT (0x80090325)`; không tắt kiểm tra chứng chỉ SSL để vượt lỗi.

---

## 7. Phạm vi T03 đề xuất (chưa bắt đầu, chờ phê duyệt)

- Màn hình quản lý tài khoản & nhập/thay thế/xóa khóa Gemini an toàn qua `PasswordBox` + `Test Connection` + chọn model Free Tier.
- Màn hình nhập tay và quản lý danh mục sản phẩm (`Products`, `AffiliateLinks`, ràng buộc media) lưu trên SQLite.
- Hoàn thiện hệ thống giao diện chi tiết (`design_UI/` và `Themes/DarkTheme.xaml`).
