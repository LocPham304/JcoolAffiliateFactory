# Tài liệu Thiết kế Giao diện (`design_UI/`) · Jcool Affiliate Factory

Thư mục này lưu đặc tả Design System, quy chuẩn điều hướng, mô tả 10 màn hình và **ảnh chụp thật từ ứng dụng WPF Windows x64 đã triển khai ở T03** (`v0.3.0-t03`). Không sử dụng ảnh mockup giả làm bằng chứng triển khai.

## Tài liệu

- [DESIGN-SYSTEM.md](DESIGN-SYSTEM.md) — Bảng màu Modern Dark Control Center, typography tiếng Việt, hệ thống 19 nhóm control WPF thuần (`ResourceDictionary` / `ControlTemplate`), bộ icon vector `Path` và chuẩn hiển thị 100%/125%/150% DPI.
- [NAVIGATION-AND-SCREENS.md](NAVIGATION-AND-SCREENS.md) — Đặc tả điều hướng `D01–D10`, phím tắt, khởi tạo lazy ViewModel và mô tả từng màn hình cùng trạng thái trống/khóa an toàn.

## Ảnh chụp kiểm thử giao diện thật (`screenshots/`)

Toàn bộ ảnh chụp được thu trực tiếp từ cửa sổ WPF thật bằng Win32 `PrintWindow` (đã làm sạch, không hiển thị thông tin cá nhân hay bí mật):

- **Kích thước chuẩn `1440 × 900`:** `t03-d01-1440x900.png` → `t03-d10-1440x900.png` và trạng thái thanh điều hướng thu gọn `t03-d01-collapsed-1440x900.png`.
- **Kích thước tối thiểu `1024 × 640`:** `t03-d01-1024x640.png`, `t03-d02-1024x640.png`, `t03-d06-1024x640.png`, `t03-d09-1024x640.png`, `t03-d10-1024x640.png`.

![D01 Tổng quan 1440x900](screenshots/t03-d01-1440x900.png)
