# Jcool Affiliate Factory

Ứng dụng Windows x64 cho một người vận hành, **v0.10.0-t10**. [Cấu hình Facebook Pages](docs/FACEBOOK-SETUP.md) · [Kết quả kiểm thử T10](docs/T10-REPORT.md).

D02 kết nối một Trang do người dùng quản lý. D06 → Facebook Pages cho phép soạn văn bản, chọn một ảnh cục bộ hoặc liên kết đủ điều kiện từ D04. Mỗi bài cần duyệt bản cuối rồi xác nhận đăng riêng. D01 tổng hợp từ SQLite. Đã kiểm thử bằng Graph API giả lập, chờ Trang để nghiệm thu thật. Muasam.pro vẫn bị chặn quảng bá.

D02 nhận callback Threads qua HTTPS cục bộ. [Hướng dẫn thiết lập](docs/THREADS-SETUP.md) · [Báo cáo T09.1](docs/T09.1-REPORT.md) · [Đăng bài T09](docs/T09-REPORT.md).

Đăng ký `https://threads-sample.meta:8000/callback` trong Meta → Threads. Sau khi thiết lập hosts và chứng chỉ, vào D02 → Threads → Kiểm tra máy, nhập thông tin Threads và chọn **Kết nối Threads**. Chỉ cấp quyền trong trình duyệt của bạn. Kiểm tra quyền đăng riêng. D06 → Đăng Threads yêu cầu duyệt và xác nhận từng bài. Không tự đăng khi đăng nhập hoặc mở ứng dụng.

Trong **D03 → Đánh giá sản phẩm**, chấm cục bộ cả kho và ứng viên Hunter bằng dữ liệu đã lưu. Bảng hiển thị điểm đóng góp trên 100, độ phủ và khoảng có thể đạt. Dùng **Nhu cầu** để ghi nguồn và thời điểm quan sát. Dùng **Trọng số** để chỉnh ngưỡng, khoảng giá và nhóm khách. Thay đổi hồ sơ cần chấm lại.

- Nhấn tiêu đề cột để sắp xếp. Chọn thuộc tính cạnh ô tìm kiếm để lọc. **Chấm chọn** và **Gemini** áp dụng cho các dòng đã tích đang hiển thị, hoặc dòng hiện tại nếu chưa tích. **Chấm tất cả** xét cả các dòng ẩn bởi bộ lọc. Chỉ gửi dữ liệu có quyền sử dụng sau khi xác nhận số lượt. Có thể hủy trong khi chạy.
- D06 nhận sản phẩm đã chấm trong kho. Đưa ứng viên vào kho rồi chấm lại trước khi mở D06. Gợi ý AI không thay đổi điểm hoặc quyền đăng. Muasam.pro vẫn chỉ nhập tay và bị chặn quảng bá công khai. Ứng dụng không tự bật billing.
- **Tài liệu chính:** [Báo cáo T08](docs/T08-REPORT.md) · [Báo cáo T07](docs/T07-REPORT.md) · [Báo cáo T06](docs/T06-REPORT.md) · [Báo cáo T05](docs/T05-REPORT.md) · [Báo cáo T04](docs/T04-REPORT.md) · [Báo cáo T03](docs/T03-REPORT.md) · [Design System](design_UI/DESIGN-SYSTEM.md) · [Điều hướng & 10 màn hình](design_UI/NAVIGATION-AND-SCREENS.md) · [Báo cáo T02](docs/T02-REPORT.md) · [Thiết kế CSDL SQLite + Dapper](docs/DATABASE.md) · [Kiến trúc](docs/ARCHITECTURE.md) · [Lộ trình](docs/TASKS.md)
- **Tài liệu tích hợp & tham chiếu:** [Ma trận tích hợp](docs/INTEGRATION-MATRIX.md) · [Báo cáo T01](docs/T01-REPORT.md) · [Báo cáo T00](docs/T00-REPORT.md) · [Yêu cầu sản phẩm](docs/PRD.md) · [Đặc tả](docs/SRS.md) · [Mẫu Threads Dry Run](docs/T01-THREADS.html)

## Kiến trúc sản phẩm đã phê duyệt

- **C# / .NET 10 LTS** · **WPF thuần** (`ResourceDictionary`, `ControlTemplate`, Modern Dark Control Center với Indigo accent `#6366F1`, vector `Path` icons) · **MVVM nhẹ** (`ObservableObject`, `RelayCommand`, `AsyncRelayCommand`)
- **Account Manager (D02 & D10):** Quản lý khóa Gemini qua `PasswordBox` + DPAPI `CurrentUser`, kiểm tra kết nối & khám phá model động (ưu tiên `gemini-3.5-flash-lite`, trần `20` lượt / `50.000` token/ngày, không billing), cấu hình nhập tay `vyto.muasam.pro` (`ManualOnly`), Threads OAuth (authorization code + state một lần) và Facebook Pages (Graph API v27.0 discovery + permission inspection + Page Token isolation + revocation).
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
