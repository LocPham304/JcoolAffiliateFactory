# Jcool Affiliate Factory

Ứng dụng Windows Desktop (`.NET 10 LTS`, x64, vận hành cục bộ cho một người dùng, tiếng Việt) đang ở mốc **T07 · Product Hunter & Discovery Pipeline** (`v0.7.0-t07`). Các nguyên mẫu kỹ thuật T00/T01 được bảo toàn trong `prototypes/`. **Product Hunter (`D03` tab 2: nhập lô URL, Clipboard, CSV UTF-8 BOM, chống trùng, đưa hàng loạt nguyên tử vào D03 & sẵn sàng ngay trên D06), AI Content Studio (`D06`, Gemini thật `gemini-3.5-flash-lite`), kho sản phẩm (`D03`), liên kết affiliate nhập tay (`D04`, `ManualOnly`) và bảng điều khiển thật (`D01`) đã vận hành trên SQLite (`Migration 004`); chưa mở đăng bài thật lên Threads/Facebook và chưa xác nhận quyền affiliate công khai trên `vyto.muasam.pro`. T08 chưa bắt đầu.**

- **Tài liệu chính:** [Báo cáo T07](docs/T07-REPORT.md) · [Báo cáo T06](docs/T06-REPORT.md) · [Báo cáo T05](docs/T05-REPORT.md) · [Báo cáo T04](docs/T04-REPORT.md) · [Báo cáo T03](docs/T03-REPORT.md) · [Design System](design_UI/DESIGN-SYSTEM.md) · [Điều hướng & 10 màn hình](design_UI/NAVIGATION-AND-SCREENS.md) · [Báo cáo T02](docs/T02-REPORT.md) · [Thiết kế CSDL SQLite + Dapper](docs/DATABASE.md) · [Kiến trúc](docs/ARCHITECTURE.md) · [Lộ trình](docs/TASKS.md)
- **Tài liệu tích hợp & tham chiếu:** [Ma trận tích hợp](docs/INTEGRATION-MATRIX.md) · [Báo cáo T01](docs/T01-REPORT.md) · [Báo cáo T00](docs/T00-REPORT.md) · [Yêu cầu sản phẩm](docs/PRD.md) · [Đặc tả](docs/SRS.md) · [Mẫu Threads Dry Run](docs/T01-THREADS.html)

## Kiến trúc sản phẩm đã phê duyệt

- **C# / .NET 10 LTS** · **WPF thuần** (`ResourceDictionary`, `ControlTemplate`, Modern Dark Control Center với Indigo accent `#6366F1`, vector `Path` icons) · **MVVM nhẹ** (`ObservableObject`, `RelayCommand`, `AsyncRelayCommand`)
- **Account Manager (D02 & D10):** Quản lý khóa Gemini qua `PasswordBox` + DPAPI `CurrentUser`, kiểm tra kết nối & khám phá model động (ưu tiên `gemini-3.5-flash-lite`, trần `20` lượt / `50.000` token/ngày, không billing), cấu hình nhập tay `vyto.muasam.pro` (`ManualOnly`), Threads OAuth (PKCE + State) và Facebook Pages (Graph API v27.0 discovery + permission inspection + Page Token isolation + revocation).
- **Product Catalog, Product Hunter & Affiliate Links (D03 & D04):** Quản lý kho sản phẩm Shopee/TikTok Shop/Lazada/Other và quy trình **Product Hunter** (`IProductDiscoveryProvider`: nhập lô URL, Clipboard, CSV UTF-8 BOM, tải mẫu CSV, phát hiện trùng lặp lô/ứng viên/D03, đưa hàng loạt vào D03 theo 1 transaction SQLite cho ≥ 1.000 dòng, sẵn sàng ngay trên D06), lưu ảnh cục bộ ≤ 5 MB, nhập tay liên kết từ `https://vyto.muasam.pro/app/links` giữ nguyên tham số phân bổ và khóa `Eligibility = Blocked`.
- **AI Content Studio & Review Queue (D06):** Sinh 1–3 biến thể nội dung tiếng Việt có cấu trúc JSON từ metadata kho D03/D04 qua `IAIProvider` (`gemini-3.5-flash-lite`, mẫu prompt `content-studio/v1.0.0`, cache 30 phút, trần `20` lượt / `50.000` token/ngày), kiểm định chống bịa đặt, gắn URL affiliate xác định (lược bỏ URL `Blocked` khi sao chép) và duyệt cục bộ theo mã SHA-256 (tự hủy duyệt khi chỉnh sửa).
- **10 màn hình điều hướng lazy (`D01–D10`):** Tổng quan, Tài khoản, Sản phẩm, Kho Affiliate, Chiến dịch, Nội dung, Cơ hội, Doanh thu, Nhật ký, Cài đặt (`Ctrl+1..Ctrl+0`, `Ctrl+B`, `F5`).
- **`Microsoft.Data.Sqlite` + `Dapper`** với migration SQL có phiên bản chạy trong transaction (`%LOCALAPPDATA%\JcoolAffiliateFactory\App\jcool.db`, ngoài Git)
- **`Microsoft.Extensions.Hosting` & DI** · **`Serilog`** rolling log có lọc bí mật (`%LOCALAPPDATA%\JcoolAffiliateFactory\App\logs\`) · **Windows DPAPI `CurrentUser`** (`%LOCALAPPDATA%\JcoolAffiliateFactory\App\credentials\credentials.dpapi`) · **`xUnit`**

## Build, kiểm thử và chạy ứng dụng Desktop

Chạy từ PowerShell tại thư mục gốc (hỗ trợ restore ngoại tuyến từ cache NuGet cục bộ):

```powershell
dotnet restore .\JcoolAffiliateFactory.sln --source "$env:USERPROFILE\.nuget\packages" /p:NuGetAudit=false
dotnet build .\JcoolAffiliateFactory.sln -c Release --no-restore
dotnet test .\JcoolAffiliateFactory.sln -c Release --no-build
.\src\AffiliateFactory.Desktop\bin\x64\Release\net10.0-windows\JcoolAffiliateFactory.exe
```

- Cửa sổ mặc định `1440 × 900`, tối thiểu `1024 × 640`, hỗ trợ thu phóng Windows 100% / 125% / 150%.
- Không gọi API ngoài khi mở ứng dụng; không tự di chuyển khóa Gemini cũ từ T00.

## Chạy hồi quy các nguyên mẫu T00 & T01

```powershell
dotnet build .\prototypes\T00 -c Release --no-restore
dotnet test .\prototypes\T00.Tests -c Release --no-restore
dotnet build .\prototypes\T01 -c Release --no-restore
dotnet test .\prototypes\T01.Tests -c Release -m:1 --no-restore
```

### Bảo vệ khóa Gemini

Nếu khóa cũ đã từng xuất hiện trong hội thoại, nhập khóa mới trực tiếp trong màn hình **D02 — Tài khoản** của ứng dụng Desktop (ô `PasswordBox`), chạy **Kiểm tra kết nối & Tải model**, sau đó thu hồi thủ công khóa cũ tại [Google AI Studio](https://aistudio.google.com/api-keys) theo [hướng dẫn Google](https://ai.google.dev/gemini-api/docs/api-key#leak-response).
