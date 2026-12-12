# Design System · Modern Dark Control Center (T03)

Hệ thống giao diện được xây dựng hoàn toàn bằng **WPF thuần (.NET 10)** với `ResourceDictionary`, `ControlTemplate` và MVVM nhẹ — **không thêm gói NuGet ngoài**.

## 1. Cấu trúc tệp tập trung

- [Tokens.xaml](../src/AffiliateFactory.Desktop/Themes/Tokens.xaml) — Tập trung toàn bộ bảng màu, brush, font chữ, bán kính bo góc và lề chuẩn.
- [Icons.xaml](../src/AffiliateFactory.Desktop/Themes/Icons.xaml) — 23 vector `Geometry` (tọa độ `24×24`, nét mảnh tròn đầu), tuyệt đối không dùng emoji làm icon điều hướng.
- [Controls.xaml](../src/AffiliateFactory.Desktop/Themes/Controls.xaml) — Hợp nhất `Tokens.xaml` và `Icons.xaml`, định nghĩa đầy đủ style và `ControlTemplate` tái sử dụng.
- [DarkTheme.xaml](../src/AffiliateFactory.Desktop/Themes/DarkTheme.xaml) — Điểm hợp nhất duy nhất nạp vào [App.xaml](../src/AffiliateFactory.Desktop/App.xaml).

## 2. Design Tokens

| Nhóm | Token | Mã màu / Giá trị | Mục đích |
|---|---|---|---|
| Bề mặt | `WindowBackgroundColor` | `#101319` | Nền cửa sổ chính |
| Bề mặt | `SidebarBackgroundColor` | `#141820` | Thanh điều hướng trái, thanh tiêu đề, thanh trạng thái đáy |
| Bề mặt | `CardSurfaceColor` | `#1A1E28` | Nền thẻ thông tin và DataGrid |
| Bề mặt | `ElevatedSurfaceColor` | `#222735` | Bề mặt nổi, nút phụ, hàng lồng bên trong thẻ, popup |
| Viền | `BorderColor` / `BorderStrongColor` | `#2C3342` / `#3B4458` | Viền mảnh 1px tách vùng gọn gàng |
| Điểm nhấn | `PrimaryAccentColor` | `#6366F1` (Indigo) | Nút chính, thanh active điều hướng, viền focus, tab đang chọn |
| Chữ | `PrimaryTextColor` / `SecondaryTextColor` / `MutedTextColor` | `#F1F5F9` / `#94A3B8` / `#64748B` | Thứ bậc đọc rõ nét, độ tương phản cao trên nền tối |
| Ngữ nghĩa | `SuccessColor` / `WarningColor` / `ErrorColor` / `InfoColor` | `#22C55E` / `#EAB308` / `#EF4444` / `#38BDF8` | Nhãn trạng thái, thông báo và chỉ báo tích hợp |
| Chữ viết | `AppFontFamily` / `MonoFontFamily` | `Segoe UI Variable Text, Segoe UI` / `Cascadia Mono, Consolas` | Hiển thị dấu tiếng Việt rõ nét ở `TextFormattingMode="Display"` |
| Bo góc | `RadiusSmall` / `RadiusMedium` / `RadiusLarge` | `6` / `8` / `10` | Đồng nhất toàn bộ nút, ô nhập, thẻ và hộp thoại |

## 3. Danh mục 19 thành phần tái sử dụng (`Controls.xaml` + `MainWindow.xaml`)

1. **Primary Button** (`PrimaryButtonStyle`) — Nền Indigo, hiệu ứng hover/pressed/focus/disabled.
2. **Secondary Button** (`SecondaryButtonStyle`) — Nền `ElevatedSurface`, viền mảnh rõ ràng.
3. **Icon Button** (`IconButtonStyle`) — Vuông `32×32`, dùng cho nút thu gọn sidebar và đóng toast.
4. **Destructive Button** (`DestructiveButtonStyle`) — Tông đỏ trầm an toàn cho hành động dừng/từ chối.
5. **TextBox** (style mặc định) — Hỗ trợ placeholder qua `Tag`, viền focus Indigo.
6. **PasswordBox** (style mặc định) — Tương đồng kích thước/viền với `TextBox`.
7. **ComboBox** + `ComboBoxItem` — Popup nền tối, mũi tên vector `IconChevronDown`.
8. **CheckBox** — Ô vuông `16×16` bo `4px` kèm dấu kiểm vector `IconCheck`.
9. **Toggle Switch** (`ToggleSwitchStyle`) — Công tắc dạng viên thuốc trên `ToggleButton`.
10. **DataGrid** + `DataGridColumnHeader` / `DataGridRow` / `DataGridCell` — Nền tối xen kẽ nhẹ, không cuộn ngang ngoài ý muốn.
11. **ScrollBar** — Thanh cuộn mảnh `8px` đồng bộ nền tối cho cả chiều dọc và ngang.
12. **TabControl** + `TabItem` — Chỉ báo gạch chân Indigo `2px` cho tab đang chọn.
13. **Cards** (`CardBorderStyle`, `ElevatedCardStyle`) — Viền 1px, đệm gọn `14px`.
14. **Status Indicators** (`SuccessBadgeStyle`, `WarningBadgeStyle`, `ErrorBadgeStyle`, `NeutralBadgeStyle`, `AccentBadgeStyle`).
15. **Empty States** (`EmptyStateBorderStyle`) — Biểu tượng vector, tiêu đề ngắn và giải thích rõ ràng.
16. **Loading States** (`LoadingStateBorderStyle`) — Dải thông báo tải dữ liệu cục bộ.
17. **Error States** (`ErrorStateBorderStyle`) — Khung lỗi đỏ trầm đã lọc dữ liệu nhạy cảm.
18. **Dialogs** — Lớp phủ modal tối trong `MainWindow.xaml` gắn `ShellFeedbackHub.ActiveDialog`.
19. **Toast Notifications** — Thông báo nổi góc trên phải trong `MainWindow.xaml` gắn `ShellFeedbackHub.ActiveToast`.

## 4. Khung cửa sổ, phím tắt và hiển thị DPI

- Sử dụng `WindowChrome` (`CaptionHeight="38"`, `ResizeBorderThickness="6"`, `UseAeroCaptionButtons="False"`) giữ nguyên kéo thả, resize, Aero Snap, double-click phóng to/khôi phục và tự bù viền `7px` khi `WindowState == Maximized`.
- Kích thước mặc định: **`1440 × 900`**; tối thiểu: **`1024 × 640`**.
- Thiết lập `UseLayoutRounding="True"` và `SnapsToDevicePixels="True"` để giữ sắc nét ở mức tỷ lệ Windows **100%, 125% và 150%**.
- Gắn `AutomationProperties.AutomationId` và `ToolTip` nhất quán trên các nút điều hướng và điều khiển khung cửa sổ.
