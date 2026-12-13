# Kết nối Threads và kiểm tra một bài văn bản

**T09 · v0.9.0-t09 · Đối chiếu tài liệu ngày 13/12/2026.** Người vận hành tự đăng nhập, chọn tài khoản và xác nhận bài. Ảnh trong hướng dẫn là cửa sổ WPF với Meta giả lập. Tên, ID, URL và hạn mức trên ảnh chỉ là dữ liệu thử.

## 1. Chuẩn bị ứng dụng Meta

1. Dùng tài khoản quản trị của bạn vào [Meta for Developers](https://developers.facebook.com/apps/). Hoàn thành đăng ký nhà phát triển nếu được yêu cầu. Chọn **Create App**, đặt tên và email liên hệ rồi chọn trường hợp sử dụng **Access the Threads API**. Nếu đã có ứng dụng hỗ trợ Threads, mở bảng điều khiển của ứng dụng đó.
2. Trong **Use cases → Access the Threads API → Customize**, kiểm tra quyền đọc hồ sơ `threads_basic` và thêm quyền đăng `threads_content_publish`. Vào **Settings** của Threads để lấy **Threads App ID** và **Threads App Secret** dành riêng cho Threads. Giữ bí mật trên máy của chủ ứng dụng. Không gửi khóa, URL callback, mã ủy quyền, cookie hoặc token cho người hỗ trợ.
3. Đăng ký **Redirect Callback URL** của bạn. Dùng một đường dẫn HTTPS riêng trên tên miền mình kiểm soát, chứng chỉ hợp lệ, ví dụ dạng `https://<tên-miền-của-bạn>/threads/callback`. Trang đích chỉ cần cho phép đọc URL sau chuyển hướng, không ghi chuỗi truy vấn vào log, không nhúng phân tích, không chuyển hướng tiếp. Tắt ghi query tại máy chủ và proxy. Không dùng trang nhận callback công cộng. D02 không chạy máy chủ và không tự cấp chứng chỉ. Tên miền mẫu trong ảnh không dùng để đăng nhập.
4. Khi thử trên máy, có thể làm theo [mẫu Meta](https://github.com/fbsamples/threads_api) về ánh xạ tên miền thử riêng và HTTPS đáng tin cậy. Tránh `localhost`, địa chỉ loopback trực tiếp, query và fragment trong cấu hình. Dùng chính xác cùng giao thức, tên máy, cổng, đường dẫn và dấu gạch cuối ở Meta và D02. Lưu cấu hình. Khai báo URL thu hồi hoặc xóa dữ liệu theo yêu cầu của bảng điều khiển khi triển khai công khai.
5. Trong **App roles → Roles → Add People**, chọn **Threads Tester**, tìm đúng tên Threads và gửi lời mời. Dùng chính tài khoản đó vào [Threads → Settings → Account](https://www.threads.com/settings/account) → **Website permissions → Tester invites** để chấp nhận. Kiểm tra lại vai trò trong Meta. Khi quyền đăng chưa được duyệt nâng cao, chỉ thử với Threads Tester được cấp quyền. Mở cho người ngoài vai trò cần hoàn tất các yêu cầu App Review, Advanced Access và phát hành ứng dụng theo Meta. Xem [tạo ứng dụng](https://developers.facebook.com/documentation/threads/get-started/create-an-app), [quyền thử nghiệm](https://developers.facebook.com/documentation/threads/get-started) và [điều kiện đăng](https://developers.facebook.com/documentation/threads/posts).

**Điểm dừng** — nếu chưa có Meta App, redirect hợp lệ hoặc tester đã nhận lời, dừng trước khi tạo phiên OAuth. Không cần bật dịch vụ trả phí.

## 2. D02 · Xác thực trong ứng dụng

1. Mở bản Release theo [báo cáo T09](T09-REPORT.md). Nhấn **Ctrl+2 → Threads**. Nhập ID dạng số và Redirect URI đã đăng ký, chọn **Tạo URL OAuth**. Chỉ hai cấu hình này được lưu trong AppSettings.
2. Bấm **Mở trình duyệt**, tự đăng nhập đúng tài khoản thử và đọc quyền mà Meta yêu cầu. Nếu đúng, cho phép. Không chụp màn hình có URL hoặc bí mật. Không cấp thêm quyền ngoài nhu cầu.
3. Sao chép toàn bộ địa chỉ trả về trên trang callback vào ô ẩn **URL Callback sau đăng nhập**. Nhập **Threads App Secret** vào ô ẩn còn lại. Bấm **Hoàn tất OAuth** trong vòng 10 phút kể từ khi tạo phiên. Xóa nội dung clipboard và tránh bật lịch sử/đồng bộ clipboard khi thao tác. Mỗi phiên dùng một lần. Nếu hủy, sai địa chỉ hoặc hết hạn, tạo lại phiên từ đầu.
4. D02 đổi mã, xác minh ID và tên tài khoản, lưu token bằng DPAPI CurrentUser rồi kiểm tra quyền đăng. **Đã kết nối** chỉ xác nhận danh tính. Cuộn xuống và bấm **Kiểm tra quyền đăng** để xác minh lại. Chỉ tiếp tục khi đúng tài khoản, có dòng `threads_content_publish · đã kiểm tra` và số bài đã dùng thấp hơn hạn mức. Quyền có thể bị thu hồi sau lần kiểm tra.
5. Thoát ứng dụng bình thường. Mở lại cùng người dùng Windows. Kiểm tra D02 còn đúng tài khoản, bấm lại **Kiểm tra quyền đăng**. Việc mở ứng dụng không gọi Meta. Nếu phiên hết hạn, đăng nhập lại.

[Trước kết nối](../design_UI/screenshots/t09-account-1440x900.png) · [Kiểm tra quyền với máy chủ giả lập](../design_UI/screenshots/t09-permissions-1440x900.png) · [OAuth chính thức](https://developers.facebook.com/documentation/threads/get-started/get-access-tokens-and-permissions)

## 3. D06 · Phép thử thật do người vận hành quyết định

1. Chọn **Ctrl+6 → Đăng Threads**. Kiểm tra lại tài khoản. Chọn **Bài thử trung tính · không liên kết**. Đọc nguyên văn trong phần xem trước.

   > Chào Threads! Đây là bài kiểm tra kết nối từ Jcool Affiliate Factory.

2. Nhấn **Kiểm tra và duyệt** để xác minh danh tính, hạn mức và bản cuối. **Đăng bài…** chỉ mở hộp thoại. **Dừng tại đây nếu chưa muốn đăng thật.** Chọn **Hủy** để đóng hộp thoại.
3. Chỉ khi đồng ý đăng đúng một bài lên tài khoản đang hiển thị, chọn **Xác nhận đăng**. Có thể hủy trong thời gian chuẩn bị, trước khi gửi lệnh công bố. Giữ cửa sổ mở khi ứng dụng đang xác minh. Không nhấn gửi lần nữa khi chưa rõ kết quả.
4. Vào **Lịch sử**. Kiểm tra ID bên ngoài, thời gian, trạng thái **Đã xác minh** và dùng **Mở bài** nếu có permalink. Kiểm tra bài thật trên Threads. Mở lại ứng dụng để đối chiếu cùng biên nhận ở D06 và số bài trên D01. Không gửi bài thứ hai để kiểm tra lưu trữ.
5. Nếu **Chờ đối soát** hoặc lần trước bị gián đoạn, chờ ít nhất một phút rồi nhấn **Đối soát**. Thao tác chỉ đọc. Nếu chưa ghép được bài duy nhất, kiểm tra trực tiếp tài khoản và giữ khóa trùng. Không sửa câu chữ để lách khóa.

Với bài sản phẩm, trong trình soạn D06 dùng **Lưu và chuyển sang Threads** hoặc chọn bản đã lưu ngay tại tab đăng. Chỉnh phần thân cho riêng lần đăng. Chọn lại nguồn hoặc tải lại sẽ bỏ sửa tạm. Đổi nội dung buộc duyệt lại. Câu công khai và URL gốc do ứng dụng ghép cố định. Muasam.pro vẫn bị chặn. T09 chỉ đăng văn bản và từ chối tệp đính kèm.

## 4. Hết hạn, thu hồi và xử lý lỗi

- Phiên ngắn có thời hạn khoảng một giờ. Với máy cá nhân, thực hiện OAuth lại là đủ. Đổi sang phiên dài cần máy chủ tin cậy của chủ ứng dụng. T09 không chạy dịch vụ đó. Nếu đã có phiên dài cùng tài khoản, còn hạn và đã đủ 24 giờ, có thể nhập vào ô ẩn cuối D02 rồi bấm **Làm mới phiên dài**. Các lần tiếp theo để trống ô này. Meta quy định thời hạn dài khoảng 60 ngày. Nếu làm mới thất bại, thực hiện OAuth lại. Xem [vòng đời token](https://developers.facebook.com/documentation/threads/get-started/long-lived-tokens).
- **Ngắt kết nối** xóa phiên cục bộ. **Quản lý thu hồi** mở cài đặt Threads. Tại Website permissions, chọn ứng dụng đang hoạt động, gỡ quyền và kiểm tra lại danh sách. Không coi việc xóa cục bộ là bằng chứng đã thu hồi từ xa.
- HTTP 401 hoặc mã 190/102 cần xác thực lại. HTTP 403 hoặc mã 10/200–299 cần kiểm tra vai trò, quyền và tài khoản. HTTP 429 hoặc mã 4/17/32/613 cần chờ Meta mở hạn mức. Không đổi tài khoản để vượt giới hạn. Mã 100/506 cần kiểm tra dữ liệu hoặc bài trùng. Mất kết nối hoặc lỗi máy chủ sau lệnh công bố cần đối soát. Xem [xử lý lỗi Graph](https://developers.facebook.com/docs/graph-api/guides/error-handling) và [khắc phục sự cố Threads](https://developers.facebook.com/documentation/threads/troubleshooting).
