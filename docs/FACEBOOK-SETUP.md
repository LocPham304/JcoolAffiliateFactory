# Thiết lập Facebook Pages · T10

Dùng một tài khoản có quyền hợp lệ trên một Trang thử nghiệm. Bài thử có thể hiển thị công khai khi ứng dụng chuyển sang Live. Không gửi khóa, ảnh chứa khóa, URL callback có tham số hoặc token qua chat.

## 1. Tạo và kiểm tra Trang

1. Đăng nhập Facebook bằng hồ sơ cá nhân sẽ quản lý Trang. Mở [Tạo Trang](https://www.facebook.com/pages/create) hoặc chọn **Menu → Trang → Tạo Trang mới** trên máy tính.
2. Nhập tên Trang đúng mục đích sử dụng, chọn hạng mục phù hợp, thêm tiểu sử nếu cần rồi chọn **Tạo Trang**. Có thể bỏ qua bước mời bạn bè, quảng cáo và thêm phương thức thanh toán.
3. Chọn ảnh đại diện → **Xem tất cả trang cá nhân** → chuyển sang Trang vừa tạo. Mở **Cài đặt & quyền riêng tư → Cài đặt → Thiết lập Trang → Quyền truy cập Trang**. Nếu quản lý Trang có sẵn, nhờ người có toàn quyền cấp quyền quản lý nội dung, chấp nhận lời mời trên tài khoản dùng thử.
4. Tài khoản cần tạo được nội dung. Bằng chứng cuối cùng là danh sách Trang do Graph API trả về có tác vụ `CREATE_CONTENT` hoặc `PROFILE_PLUS_CREATE_CONTENT`. Quyền trên Trang và vai trò trong Meta App là hai điều kiện riêng.

## 2. Cấu hình Meta App hiện có

1. Vào [Meta for Developers → My Apps](https://developers.facebook.com/apps/). Mở ứng dụng đã chứa **Manage everything on your Page**. Giữ nguyên cấu hình Threads. Trong **App roles**, xác nhận người đăng nhập là quản trị viên, nhà phát triển hoặc tester đã nhận lời mời.
2. Mở **Use cases → Manage everything on your Page → Customize → Permissions and features**. Bật `pages_show_list` để liệt kê Trang, `pages_read_engagement` để đọc lại nội dung và `pages_manage_posts` để tạo bài. Bắt đầu với quyền truy cập mà bảng điều khiển cho phép cho vai trò thử nghiệm trong Development.
3. Mở **Facebook Login → Settings** hoặc **Facebook Login for Business → Settings** tùy bảng điều khiển. Bật **Client OAuth Login**, **Web OAuth Login**, giữ HTTPS và chế độ so khớp chính xác. Nếu dùng Login for Business, trong **Configurations** tạo cấu hình **User access token**, chọn Trang và ba quyền trên, ghi nhận **Configuration ID**. Không chọn tài khoản hệ thống cho quy trình duyệt thủ công này.
4. Trong **Valid OAuth Redirect URIs**, nhập đúng một dòng bên dưới, lưu và dùng **Redirect URI Validator** nếu có.

```text
https://threads-sample.meta:8000/facebook/callback
```

Tên máy dùng chứng chỉ có sẵn từ T09.1. Đường dẫn của Facebook khác `/callback` của Threads. Không thêm dấu gạch chéo, tham số hoặc đổi cổng. Đây là địa chỉ đích của máy chủ Web OAuth tại máy người vận hành. **Chưa kiểm chứng Meta chấp nhận tên máy này cho Facebook App thực tế.** Chỉ đánh dấu ô xác nhận D02 sau khi Meta chấp nhận chính xác URI. Không dùng thiết lập Native/Desktop hoặc webview thay cho Web OAuth. Nếu Meta từ chối, dừng luồng này và ghi lại thông báo đã che thông tin. Không thay đổi hosts, CA, tắt TLS hay dùng dịch vụ nhận mã của bên thứ ba.

5. Trong **App settings → Basic**, dùng **App ID** và **App Secret của Facebook App**. Không lấy Threads App ID hay Threads App Secret từ phần Threads. Không chép bí mật vào tài liệu, PowerShell, tham số dòng lệnh hoặc tệp cấu hình.

## 3. Đăng nhập và chọn Trang ở D02

1. Trong bản Release, nhấn **Ctrl+2 → Facebook Pages → Kiểm tra máy**. Kiểm tra ánh xạ loopback, HTTPS và cổng 8000. Không chạy đồng thời hai phiên cấp quyền. Nếu thiếu môi trường, xem [thiết lập máy T09.1](THREADS-SETUP.md) và chỉ thay đổi cấu hình hệ thống khi được phép.
2. Điền Facebook App ID, nhập App Secret trực tiếp trong ô ẩn và điền Config ID nếu dùng Login for Business. Chỉ xác nhận URI nếu đúng bước 2.4, rồi bấm **Kết nối Facebook**. Bí mật chỉ dùng cho lần đổi mã này.
3. Trong trình duyệt mặc định, kiểm tra ứng dụng và tài khoản, chọn đúng Trang thử và đồng ý ba quyền. Có thể bấm **Hủy** trong D02. Phiên nhận mã tự đóng sau một phản hồi hợp lệ hoặc tối đa 10 phút. Trang callback chỉ xác nhận đã nhận phản hồi.
4. Trở lại D02. Kiểm tra tên người dùng, ba quyền và danh sách Trang. Chọn đúng tên và ID Trang có tác vụ tạo nội dung, bấm **Lưu Trang**. D02 đối chiếu danh tính qua Page token rồi mới ghi phiên vào Windows DPAPI CurrentUser. Mỗi lúc chỉ có một Trang được chọn.
5. Chọn **Kiểm tra kết nối Page** để đọc lại danh tính và tải ảnh đại diện khi có. Kiểm tra thời hạn. Đóng và mở lại ứng dụng, xác minh lại Trang và kiểm tra cổng 8000 đã trống. Sau khởi động lại, kết quả quyền khi chọn Trang là dữ liệu đã lưu. Muốn kiểm tra lại toàn bộ danh sách quyền và thay đổi Trang, kết nối lại.
6. **Nâng cao** dành cho kiểm tra riêng bằng [Graph API Explorer](https://developers.facebook.com/tools/explorer/) của chính ứng dụng. Nếu cần, cấp đúng ba quyền, nhập User Token ngắn hạn trực tiếp vào ô ẩn và số phút còn lại (tối đa 60), chọn **Khám phá Trang**. Cách này không chứng minh callback OAuth của D02 hoạt động. Không nhập Page Token hoặc token của công cụ khác.

## 4. Duyệt và kiểm chứng bài thử

Mở **Ctrl+6 → Facebook Pages → Soạn thủ công → Văn bản**. Kiểm tra tên và ID Trang. Bài thử dự kiến là

> Xin chào! Đây là bài kiểm tra kết nối Facebook Pages từ Jcool Affiliate Factory.

Trình người vận hành duyệt đúng Trang và nguyên văn trước khi đăng. Sau khi được phép đăng đúng một lần, chọn **Kiểm tra và duyệt → Đăng bài**. Đọc hộp xác nhận lần cuối và chỉ chọn **Xác nhận đăng** nếu không có thay đổi. So khớp ID bài, permalink nếu có, nội dung, giờ và tác giả với kết quả API, D06 → Lịch sử và D01. Không đăng thử ảnh hoặc liên kết khi chưa có phê duyệt riêng.

- Ảnh cần tệp JPEG/PNG hợp lệ trên ổ cục bộ, tối đa 10 MB và 24 megapixel. Xác nhận quyền sử dụng. Nếu thay tệp, chọn lại và duyệt lại.
- Liên kết chỉ chọn từ D04 khi nguồn đủ điều kiện. D06 hiển thị đúng URL và câu công khai hoa hồng. Muasam.pro vẫn bị chặn. Không mở URL để tạo lượt truy cập kiểm thử.

## 5. Xử lý sự cố và vòng đời phiên

| Hiện tượng | Thao tác |
|---|---|
| Không lưu được URI, lỗi redirect hoặc đổi mã | Kiểm tra đúng sản phẩm Facebook Login, kiểu Web, URI, App ID, cấu hình Business và quyền. Dừng nếu chưa được Meta chấp nhận. Không chuyển tiếp URL trả về. |
| Danh sách trống hoặc thiếu quyền | Kiểm tra tài khoản, vai trò app, quyền nội dung, Trang đã chọn và trạng thái cấp từng quyền. Cấp lại từ Facebook khi đã chỉnh quyền. |
| 401 hoặc mã 190 | Đăng nhập lại. Hạn cục bộ tối đa một giờ có thể ngắn hơn hạn bên Meta. Phiên có thể mất hiệu lực sớm. |
| 403 | Kiểm tra quyền tạo bài và quyền đọc. Không đổi sang Trang khác để né giới hạn. |
| 429 | Dừng thao tác và chờ theo Meta. Không gửi lại tự động. |
| Mất mạng sau khi gửi hoặc thiếu bằng chứng | Sau ít nhất một phút chọn **Lịch sử → Đối soát**. Chỉ đọc, không đăng lại. Nếu vẫn chưa rõ, giữ khóa và đối chiếu tại Trang. Ảnh và liên kết thiếu ID bài phải giữ trạng thái chưa xác minh. |
| Muốn gỡ quyền | **Ngắt kết nối & Thu hồi** xóa phiên cục bộ và thử thu hồi quyền ứng dụng khi còn User Token của phiên. Thao tác từ xa có thể ảnh hưởng mọi Trang đã cấp cho ứng dụng. Nếu chưa xác nhận được, vào Facebook → Cài đặt → Tích hợp doanh nghiệp hoặc Ứng dụng và trang web → chọn ứng dụng → Gỡ. |

Chỉ xem xét [App Review](https://developers.facebook.com/docs/app-review/) và [Business Verification](https://developers.facebook.com/docs/development/release/business-verification/) khi cần Advanced Access hoặc phục vụ người ngoài vai trò thử nghiệm. Xem [nguồn và giới hạn nghiệm thu](T10-REPORT.md).
