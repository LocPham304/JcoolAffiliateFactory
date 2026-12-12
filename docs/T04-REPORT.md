# T04 · Báo cáo Account Manager & Secure Connections

**12/12/2026 · Jcool Affiliate Factory (`v0.4.0-t04`) · Dừng ở T04**

T04 đã chuyển đổi màn hình **D02 — Tài khoản**, **D10 — Cài đặt** và phần trạng thái tích hợp trên **D01 — Tổng quan** thành quy trình quản lý tài khoản và bảo mật thông tin xác thực hoàn chỉnh, giữ nguyên Design System Modern Dark Control Center của T03 và không thêm gói NuGet mới hay đổi lược đồ SQLite. **Kết nối Gemini thật trên ứng dụng WPF sản phẩm (`v0.4.0-t04`) đã được người vận hành kiểm chứng trực tiếp (nhập khóa thay thế cục bộ, tải 9 model động, chọn `gemini-3.5-flash-lite`, giữ trần `20` lượt / `50.000` token/ngày, lưu bền vững qua khởi động lại và mã hóa DPAPI với 0 rò rỉ plaintext). T05 chưa bắt đầu.**

- Tài liệu liên quan: [Ma trận tích hợp](INTEGRATION-MATRIX.md) · [Lộ trình](TASKS.md) · [Thiết kế CSDL](DATABASE.md) · [Kiến trúc](ARCHITECTURE.md) · [Báo cáo T03](T03-REPORT.md)

---

## 1. Tóm tắt triển khai

- **Quản lý trạng thái tài khoản thống nhất ([Statuses.cs](../src/AffiliateFactory.Core/Enums/Statuses.cs), [AccountManagerService.cs](../src/AffiliateFactory.Application/Services/AccountManagerService.cs)):**
  - Hỗ trợ đầy đủ 9 trạng thái tường minh: `NotConfigured`, `Configured`, `Connecting`, `Connected`, `Expired`, `PermissionRequired`, `ManualOnly`, `Blocked`, `Error`.
  - Tách biệt rạch ròi giữa khóa đã lưu cục bộ (`Configured`) và kết nối đã xác minh trực tuyến (`Connected`). Không hiển thị `Connected` nếu chưa xác minh thành công qua API nhà cung cấp.
  - Tự động ánh xạ tương thích ngược các bản ghi SQLite cũ (`NotConnected` → `NotConfigured`, `RequiresPermission` → `PermissionRequired`) mà không cần thêm migration.
- **Cấu hình Google Gemini hoàn chỉnh (D02 & D10):**
  - Nhập/thay thế khóa qua `PasswordBox` (tự động xóa bộ nhớ `PasswordBox.Clear()` ngay sau khi lưu, không bao giờ hiển thị khóa dạng rõ), xác nhận hộp thoại modal trước khi xóa khóa (`Xóa khóa`).
  - `Kiểm tra kết nối & Tải model` bất đồng bộ có nút `Hủy` (`CancellationToken`), tải danh sách model động qua `IAIProvider.ListModelsAsync`, chỉ ưu tiên `gemini-3.5-flash-lite` khi model có mặt trong tài khoản, lưu trần `20` lượt / `50.000` token/ngày (không bật billing), hiển thị mức sử dụng ngày Pacific và thời điểm xác minh gần nhất.
  - D10 chỉ hiển thị tổng quan đồng bộ và nút mở nhanh sang D02 để tránh trùng lặp biểu mẫu bí mật.
- **Muasam.pro (`https://vyto.muasam.pro`):** Nút mở trang chính thức trong trình duyệt hệ thống, hiển thị rõ trạng thái quyền affiliate công khai (`BLOCKED`) và tự động hóa (`REQUIRES PERMISSION`), cấu hình quy trình nhập tay không nhạy cảm và luôn giữ trạng thái `ManualOnly` (không đánh dấu giả là API đã kết nối).
- **Threads (`IThreadsAccountAdapter` / [MetaClients.cs](../src/AffiliateFactory.Infrastructure/Providers/MetaClients.cs)):** Hỗ trợ cấu hình `App ID` + `Redirect URI` (HTTPS), tạo phiên OAuth kèm `state` 256-bit và **PKCE S256**, hoàn tất đổi mã bằng ô ẩn (không lưu App Secret hay URL callback), xác minh danh tính `v1.0/me`, xử lý hết hạn/thiếu quyền và ngắt kết nối có xác nhận. Không đăng bài trong T04.
- **Facebook Pages (`IFacebookAccountAdapter` / [MetaClients.cs](../src/AffiliateFactory.Infrastructure/Providers/MetaClients.cs)):** Khám phá danh sách Page quản lý (`v27.0/me/accounts`, không đi theo URL `paging.next`), kiểm tra quyền (`v27.0/me/permissions`), chọn Page có tác vụ `CREATE_CONTENT`, chỉ lưu **Page Access Token** vào DPAPI (tuyệt đối không lưu User Token), kiểm tra kết nối và thử thu hồi quyền `DELETE v27.0/me/permissions` khi ngắt kết nối. Không hỗ trợ trang cá nhân/Group và không đăng bài trong T04.

---

## 2. Kết quả Live Integration QA & Kiểm chứng bảo mật DPAPI

### 2.1 Kiểm chứng Gemini thật trên `JcoolAffiliateFactory.exe` (`v0.4.0-t04`)

Người vận hành đã nhập khóa Gemini thay thế trực tiếp vào ô ẩn `PasswordBox` trên màn hình **D02 — Tài khoản** (không gửi qua chat):

1. **Lưu khóa (`09:27:51 UTC`, `GEMINI_KEY_SAVED`):** Khóa được mã hóa vào `%LOCALAPPDATA%\JcoolAffiliateFactory\App\credentials\credentials.dpapi` (`326` bytes), trạng thái chuyển `Configured`.
2. **Kiểm tra kết nối thật (`09:28:12 UTC`, `GEMINI_TEST_OK`):** Kết nối thành công tới Gemini API, khám phá động **9 model văn bản**, tự động đề xuất **`gemini-3.5-flash-lite`**, trạng thái chuyển **`ĐÃ KẾT NỐI (VERIFIED)`**, ghi nhận `HTTP 1` cho ngày `2026-12-12 PT`, `0/20` lượt tạo, `0/50.000` token.
3. **Khởi động lại ứng dụng (`09:29:11 UTC`, `APP_STARTUP` lần #14):** Đóng hoàn toàn và mở lại `JcoolAffiliateFactory.exe` — ứng dụng khôi phục đầy đủ trạng thái `ĐÃ KẾT NỐI`, model `gemini-3.5-flash-lite`, thời điểm xác minh `2026-12-12 09:28:12 UTC`, giới hạn `20` lượt / `50.000` token/ngày trên cả **D01**, **D02** và **D10**, **không gọi API ngoài khi khởi động**, đóng êm ái `ExitCode = 0`.

### 2.2 Kiểm toán bảo mật thông tin xác thực

Kiểm tra trực tiếp kho cục bộ `%LOCALAPPDATA%\JcoolAffiliateFactory\App\` sau khi lưu khóa thật và khởi động lại:

| Tệp / Thư mục | Tồn tại / Kích thước | Khớp mẫu khóa rõ (`AIza...`) | Kết quả |
|---|---:|---:|---|
| `credentials\credentials.dpapi` | Có (`326` bytes) | **0** | **VERIFIED** — Đã mã hóa Windows DPAPI `CurrentUser` |
| `jcool.db` (SQLite) | Có | **0** | **VERIFIED** — Không có khóa rõ trong SQLite |
| `logs\*.log` (Serilog) | Có | **0** | **VERIFIED** — Không lộ bí mật trong log |

- Không tự động di chuyển khóa cũ từ `T00\state.dpapi`.

### 2.3 Trạng thái các nhà cung cấp còn lại

- **Muasam.pro:** `MANUAL ONLY` / `BLOCKED` (chưa xác nhận quyền affiliate công khai & hoa hồng bên thứ ba; chưa được cấp phép tự động hóa; chuyển link & nhập sản phẩm thuộc T05).
- **Threads:** Giao thức OAuth PKCE + State, hết hạn 401/190 và ngắt kết nối đã xác minh bằng kiểm thử HTTP giả lập; kết nối thật giữ nguyên `REQUIRES PERMISSION` do chưa có Meta App & Threads Tester.
- **Facebook Pages:** Giao thức khám phá Page, kiểm tra quyền `/me/permissions`, tách Page Token và thu hồi quyền đã xác minh bằng kiểm thử HTTP giả lập; kết nối thật giữ nguyên `REQUIRES PERMISSION` do chưa có Meta App & Page thử được cấp quyền.

---

## 3. Ảnh chụp thật sau khi xác minh và khởi động lại (đã làm sạch)

Toàn bộ ảnh chụp được thu từ cửa sổ WPF thật sau khi khởi động lại (`v0.4.0-t04`, không lộ khóa hay tên người dùng Windows):

![D01 Tổng quan sau khi xác minh Gemini](../design_UI/screenshots/t04-d01-1440x900.png)

![D02 Tài khoản Gemini đã kết nối 1440x900](../design_UI/screenshots/t04-d02-gemini-1440x900.png)

![D02 Tài khoản Gemini 1024x640](../design_UI/screenshots/t04-d02-gemini-1024x640.png)

![D10 Cài đặt đồng bộ Gemini 1440x900](../design_UI/screenshots/t04-d10-1440x900.png)

Các ảnh chụp panel cấu hình còn lại: [Muasam.pro](../design_UI/screenshots/t04-d02-muasampro-1440x900.png), [Threads](../design_UI/screenshots/t04-d02-threads-1440x900.png), [Facebook Pages](../design_UI/screenshots/t04-d02-facebook-1440x900.png).

---

## 4. Kết quả build và kiểm thử

Build `Release` (`TreatWarningsAsErrors=true`) đạt **0 cảnh báo, 0 lỗi**. Tổng **56/56 kiểm thử đạt (0 lỗi, 0 bỏ qua)** — tách biệt rõ kiểm thử giả lập HTTP với kiểm chứng thật mục 2:

- `AffiliateFactory.Core.Tests`: **4 đạt**
- `AffiliateFactory.Application.Tests`: **2 đạt**
- `AffiliateFactory.Integration.Tests`: **9 đạt** (bổ sung [AccountManagerTests.cs](../tests/AffiliateFactory.Integration.Tests/AccountManagerTests.cs): vòng đời trạng thái Gemini `NotConfigured -> Configured -> Connected -> Expired`, tải model động, thay/xóa khóa, mã hóa DPAPI, hủy `CancellationToken`, lọc bí mật, lưu bền vững qua khởi động lại, Muasam.pro `ManualOnly`, Threads OAuth PKCE+State + 401 hết hạn, Facebook Page discovery + thiếu `CREATE_CONTENT` + Page Token isolation + thu hồi quyền)
- `prototypes/T00.Tests` (hồi quy): **29 đạt**
- `prototypes/T01.Tests` (hồi quy): **12 đạt**

---

## 5. Hành động cần người vận hành thực hiện & Blocker còn lại

1. **Thu hồi khóa Gemini cũ (nếu chưa làm)** trên [Google AI Studio](https://aistudio.google.com/api-keys) và tích xác nhận `Đã kiểm tra đúng dự án Free Tier trên AI Studio` rồi nhấn **Lưu cấu hình Gemini** trong D02 trước khi dùng tạo nội dung ở giai đoạn sau.
2. **Xác nhận điều khoản `vyto.muasam.pro`:** Quyền quảng bá công khai, hoa hồng đơn bên thứ ba và tự động hóa.
3. **Thiết lập Meta App (Threads & Facebook Page):** Khi có App ID, Redirect HTTPS, Threads Tester và Page thử `CREATE_CONTENT`, thực hiện xác thực trực tiếp ngay trên màn hình D02.
4. **Blocker TLS tại môi trường shell:** `git push` từ phiên agent gặp `schannel: SEC_E_UNTRUSTED_ROOT (0x80090325)`; không tắt kiểm tra chứng chỉ SSL.
