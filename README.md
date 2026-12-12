# Jcool Affiliate Factory

Ứng dụng Windows Desktop (`.NET 10 LTS`, x64, vận hành cục bộ cho một người dùng, tiếng Việt) đang ở mốc **T02 · Project Bootstrap & Core Foundation**. Các nguyên mẫu kỹ thuật T00/T01 được bảo toàn trong `prototypes/`. **Chưa mở đăng bài thật lên Threads/Facebook và chưa xác nhận quyền affiliate công khai trên `vyto.muasam.pro`. T03 chưa bắt đầu.**

- **Tài liệu chính:** [Báo cáo T02](docs/T02-REPORT.md) · [Thiết kế CSDL SQLite + Dapper](docs/DATABASE.md) · [Kiến trúc](docs/ARCHITECTURE.md) · [Lộ trình](docs/TASKS.md)
- **Tài liệu tích hợp & tham chiếu:** [Ma trận tích hợp](docs/INTEGRATION-MATRIX.md) · [Báo cáo T01](docs/T01-REPORT.md) · [Báo cáo T00](docs/T00-REPORT.md) · [Yêu cầu sản phẩm](docs/PRD.md) · [Đặc tả](docs/SRS.md) · [Mẫu Threads Dry Run](docs/T01-THREADS.html)

## Kiến trúc sản phẩm đã phê duyệt (T02)

- **C# / .NET 10 LTS** · **WPF thuần** với `ResourceDictionary` dark theme & `ControlTemplate` · **MVVM nhẹ** (`ObservableObject`, `RelayCommand`, `AsyncRelayCommand`)
- **`Microsoft.Data.Sqlite` + `Dapper`** với migration SQL có phiên bản chạy trong transaction (`%LOCALAPPDATA%\JcoolAffiliateFactory\App\jcool.db`, ngoài Git)
- **`Microsoft.Extensions.Hosting` & DI** · **`Serilog`** rolling log có lọc bí mật (`%LOCALAPPDATA%\JcoolAffiliateFactory\App\logs\`) · **Windows DPAPI `CurrentUser`** (`%LOCALAPPDATA%\JcoolAffiliateFactory\App\credentials\credentials.dpapi`) · **`xUnit`**

## Build, kiểm thử và chạy ứng dụng Desktop (T02)

Chạy từ PowerShell tại thư mục gốc (hỗ trợ restore ngoại tuyến từ cache NuGet cục bộ):

```powershell
dotnet restore .\JcoolAffiliateFactory.sln --source "$env:USERPROFILE\.nuget\packages" /p:NuGetAudit=false
dotnet build .\JcoolAffiliateFactory.sln -c Release --no-restore
dotnet test .\JcoolAffiliateFactory.sln -c Release --no-build
.\src\AffiliateFactory.Desktop\bin\x64\Release\net10.0-windows\JcoolAffiliateFactory.exe
```

- Ứng dụng mặc định ưu tiên provider `Gemini`, model cấu hình ban đầu `gemini-3.5-flash-lite`, trần thử nghiệm nội bộ `20` lượt tạo và `50.000` token/ngày, không bật thanh toán trả phí và **không gọi API ngoài khi mở ứng dụng**.
- Không tự di chuyển khóa Gemini cũ từ T00.

## Chạy hồi quy các nguyên mẫu T00 & T01

```powershell
dotnet build .\prototypes\T00 -c Release --no-restore
dotnet test .\prototypes\T00.Tests -c Release --no-restore
dotnet build .\prototypes\T01 -c Release --no-restore
dotnet test .\prototypes\T01.Tests -c Release -m:1 --no-restore
```

### Lệnh tham chiếu T01 CLI

```powershell
$integration = '.\prototypes\T01\bin\Release\net10.0-windows\T01.exe'
& $integration import
& $integration media
& $integration dry-run
& $integration fashion
& $integration review
```

- `import`: kiểm tra riêng bản ghi nhập tay (không mở link, không gửi AI).
- `media`: phân giải bộ ảnh theo ID sản phẩm (`source.json` được duyệt hoặc bộ 3 ảnh minh họa AI có nhãn).
- `dry-run` / `fashion`: chạy thử bản nháp tiếng Việt với Gemini thật trong trần `20` lượt / `50.000` token/ngày.
- `review`: duyệt thử bản nháp dry run theo mã SHA-256 đầy đủ (bao phủ văn bản và ảnh).
- `threads-auth`, `facebook-page`, `threads-status`, `facebook-status`, `threads-logout`, `facebook-logout`: thử xác thực khi có Meta App (xem hướng dẫn trong [báo cáo T01](docs/T01-REPORT.md)).

### Lệnh tham chiếu T00 CLI và bảo vệ khóa Gemini

**Bảo vệ khóa:** Nếu khóa cũ đã từng xuất hiện trong hội thoại, tạo khóa mới tại [AI Studio](https://aistudio.google.com/api-keys), nhập ở ô ẩn của `T00.exe key`, kiểm tra bằng `test` và `setup`, sau đó thu hồi thủ công khóa cũ theo [hướng dẫn Google](https://ai.google.dev/gemini-api/docs/api-key#leak-response). Không dán khóa vào dòng lệnh, chat hoặc tệp cấu hình.

```powershell
$tool = '.\prototypes\T00\bin\Release\net10.0-windows\T00.exe'
& $tool sample
& $tool import
& $tool status
```
