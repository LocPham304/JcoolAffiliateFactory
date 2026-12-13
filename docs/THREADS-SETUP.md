# Kết nối Threads và kiểm tra một bài văn bản

**T09.1 · v0.9.1-t09.1 · Đối chiếu ngày 13/12/2026.** Dùng cùng máy Windows và trình duyệt trên máy đó. Người vận hành tự đăng nhập và xác nhận riêng từng bài. Không cần hosting, tài khoản trả phí, tunnel hoặc tên miền mua ngoài.

## 1. Chuẩn bị ứng dụng Meta

1. Dùng tài khoản quản trị của bạn vào [Meta for Developers](https://developers.facebook.com/apps/). Hoàn thành đăng ký nhà phát triển nếu được yêu cầu. Chọn **Create App**, đặt tên và email liên hệ rồi chọn trường hợp sử dụng **Access the Threads API**. Nếu đã có ứng dụng hỗ trợ Threads, mở bảng điều khiển của ứng dụng đó.
2. Trong **Use cases → Access the Threads API → Customize**, kiểm tra quyền đọc hồ sơ `threads_basic` và thêm quyền đăng `threads_content_publish`. Vào **Settings** của Threads để lấy **Threads App ID** và **Threads App Secret** dành riêng cho Threads. Giữ bí mật trên máy của chủ ứng dụng. Không gửi khóa, URL callback, mã ủy quyền, cookie hoặc token cho người hỗ trợ.
3. Mở **Settings → Client OAuth Settings** của Threads. Trong danh sách Redirect Callback URLs, đăng ký duy nhất địa chỉ sau cho luồng cục bộ rồi lưu. Đối chiếu lại chính xác cổng, đường dẫn, dấu gạch cuối ở Meta và D02. Địa chỉ này không có dấu gạch chéo sau callback, query hay fragment.

   ```text
   https://threads-sample.meta:8000/callback
   ```

4. Theo [mẫu chính thức của Meta](https://github.com/fbsamples/threads_api), dùng tên cục bộ ánh xạ tới 127.0.0.1, HTTPS và chứng chỉ đúng tên. Không dùng localhost, đổi sang HTTP hoặc đặt URL này làm webhook nhận yêu cầu từ máy chủ Meta. Đây chỉ là chuyển hướng trình duyệt cho tài khoản thử trên máy đã cấu hình. Đối chiếu [cài đặt](https://developers.facebook.com/documentation/development/create-an-app/threads-use-case) và [luồng OAuth](https://developers.facebook.com/documentation/threads/get-started/get-access-tokens-and-permissions).
5. Trong **App roles → Roles → Add People**, chọn **Threads Tester**, tìm đúng tên Threads và gửi lời mời. Dùng chính tài khoản đó vào [Threads → Settings → Account](https://www.threads.com/settings/account) → **Website permissions → Tester invites** để chấp nhận. Kiểm tra lại vai trò trong Meta. Khi quyền đăng chưa được duyệt nâng cao, chỉ thử với Threads Tester được cấp quyền. Mở cho người ngoài vai trò cần hoàn tất các yêu cầu App Review, Advanced Access và phát hành ứng dụng theo Meta. Xem [tạo ứng dụng](https://developers.facebook.com/documentation/threads/get-started/create-an-app), [quyền thử nghiệm](https://developers.facebook.com/documentation/threads/get-started) và [điều kiện đăng](https://developers.facebook.com/documentation/threads/posts).

**Điểm dừng** — nếu chưa có Meta App, redirect hợp lệ hoặc tester đã nhận lời, dừng trước khi tạo phiên OAuth. Không cần bật dịch vụ trả phí.

## 2. Thiết lập Windows một lần

**Người vận hành** đọc [Setup-Threads.ps1](Setup-Threads.ps1) trước khi chạy. D02 không tự yêu cầu quyền quản trị, sửa hosts, tải phần mềm hoặc cài CA. Dùng PowerShell trên Windows x64. Mỗi khối lệnh chạy riêng, chỉ khi đã đồng ý bước đó.

### 2.1 Kiểm tra và ánh xạ tên

Trong PowerShell thường, chạy từ thư mục dự án.

```powershell
Set-Location C:\Project\JcoolAffiliateFactory
.\docs\Setup-Threads.ps1 -Step Check
```

Nếu Hosts chưa đạt, sau khi người vận hành đồng ý, mở riêng PowerShell bằng **Run as administrator**, chạy hai lệnh sau rồi đóng cửa sổ quản trị.

```powershell
Set-Location C:\Project\JcoolAffiliateFactory
.\docs\Setup-Threads.ps1 -Step Hosts
```

Script kiểm tra tệp `%SystemRoot%\System32\drivers\etc\hosts`. Nếu ánh xạ đúng đã có, script giữ nguyên. Nếu có đích khác, dừng để người quản trị xử lý. Nếu thiếu, script lưu bản sao cùng thư mục có tên `hosts.jcool-<thời điểm>.bak`, so sánh SHA-256 rồi nối thêm một dòng `127.0.0.1 threads-sample.meta`. Ghi lại tên bản sao. Không sửa các mục khác.

### 2.2 Tạo và kiểm tra chứng chỉ riêng

Trở lại PowerShell **không nâng quyền**, dùng đúng tài khoản Windows chạy Jcool.

```powershell
Set-Location C:\Project\JcoolAffiliateFactory
.\docs\Setup-Threads.ps1 -Step Prepare
$folder = Join-Path $env:LOCALAPPDATA 'JcoolAffiliateFactory\App\oauth-https'
Get-FileHash -LiteralPath "$folder\mkcert.exe" -Algorithm SHA256
[Security.Cryptography.X509Certificates.X509Certificate2]::new("$folder\ca\rootCA.pem").Thumbprint
```

- Script tải [mkcert v1.4.4 Windows amd64](https://github.com/FiloSottile/mkcert/releases/tag/v1.4.4) từ kho của tác giả. Kiểm tra SHA-256 `D2660B50A9ED59EADA480750561C96ABC2ED4C9A38C6A24D93E30E0977631398` theo [manifest Microsoft WinGet](https://github.com/microsoft/winget-pkgs/blob/master/manifests/f/FiloSottile/mkcert/1.4.4/FiloSottile.mkcert.installer.yaml) trước khi chạy. Nếu khác, dừng.
- Chỉ tài khoản hiện tại và SYSTEM có quyền trong thư mục mới. CAROOT đặt tạm ở `oauth-https\ca`. Công cụ tạo CA riêng cùng cặp `server.pem`, `server-key.pem`. Bước Prepare không cài CA. Không gửi hoặc sao chép khóa riêng, kể cả để hỗ trợ. [Cảnh báo của tác giả mkcert](https://github.com/FiloSottile/mkcert) nêu rõ rủi ro nếu lộ khóa CA.
- CA gốc cho phép ký cho cả tên khác. Chỉ sau khi xác nhận rõ ràng việc tin cậy CA này, chạy lệnh dưới đây và đối chiếu dấu vân tay với hộp thoại **Security Warning**. Nếu khác, chọn No và dừng. Không chạy mkcert -install toàn hệ thống.

```powershell
.\docs\Setup-Threads.ps1 -Step Trust
.\docs\Setup-Threads.ps1 -Step Check
```

Trust chỉ thêm chứng chỉ công khai của CA vào `Cert:\CurrentUser\Root`. Check kiểm tra hosts, DNS, cổng 8000, mkcert, tệp và CA. D02 → **Kiểm tra máy** còn kiểm tra SAN, ngày hiệu lực, cặp khóa, quyền truy cập và chuỗi tới đúng CA. mkcert chỉ cần cho cấp mới hoặc gia hạn. Nếu trình duyệt cảnh báo chứng chỉ, dừng, kiểm tra kho tin cậy, khởi động lại trình duyệt. Không bỏ qua cảnh báo hoặc tắt TLS.

### 2.3 D02 · Kết nối

1. **Người vận hành** mở [EXE Release](T09.1-REPORT.md), bấm **Ctrl+2 → Threads → Kiểm tra máy**. Cần đúng hosts, cổng 8000 trống và HTTPS hợp lệ. Nhập Threads App ID, Threads App Secret qua ô ẩn, kiểm tra Redirect URI. Không dùng ID/secret Facebook Pages. Cấu hình URI đã lưu khác sẽ được giữ nguyên cho tới khi bạn đổi.
2. Chọn **Kết nối Threads**. **Ứng dụng** khởi động HTTPS chỉ trên 127.0.0.1:8000 rồi mở trang ủy quyền Threads bằng trình duyệt mặc định. Không có máy chủ thường trực.
3. **Người vận hành** kiểm tra tên miền Threads và tài khoản, đăng nhập thủ công, chỉ đồng ý quyền cần thiết. Không sao chép URL, chụp màn hình thanh địa chỉ hoặc gửi thông tin đăng nhập. Có thể bấm Hủy trong D02. Phiên hết hạn sau 10 phút.
4. **Ứng dụng** xác minh đường dẫn và state, trả trang thông báo nhận phản hồi rồi đóng cổng. Quay lại D02. Chỉ sau khi đổi mã và đối chiếu ID với hồ sơ, ứng dụng mới lưu token bằng DPAPI CurrentUser. Không lưu App Secret. Kiểm tra quyền đăng là bước riêng. Từ chối hoặc gián đoạn cần bắt đầu phiên mới.
5. **Người vận hành** kiểm tra đúng danh tính và giá trị `threads_content_publish`, đóng rồi mở lại, chọn **Kiểm tra quyền đăng** để xác minh trực tuyến và xem hạn mức. Kết nối không tự đăng bài.

**Nâng cao** dành cho luồng T09 cũ khi có trang HTTPS riêng đáng tin cậy. Chỉ dùng URI đã đăng ký, không nhật ký query, analytics hay chuyển hướng. Mở rộng mục này, chọn Tạo URL OAuth → Mở trình duyệt, cấp quyền và dán URL trả về vào ô ẩn trong cùng phiên. Dùng ô App Secret ở trên rồi bấm Hoàn tất OAuth. Không dùng dịch vụ nhận mã bên thứ ba. Không nhập mã vào chat hoặc tham số lệnh. Tránh lịch sử và đồng bộ clipboard, xóa clipboard sau khi dùng.

### 2.4 Xử lý sự cố, gia hạn và hoàn tác

- Nếu sai tên, kiểm tra hosts và kết quả `[Net.Dns]::GetHostAddresses('threads-sample.meta')`. Chỉ chấp nhận 127.0.0.1. Nếu cổng bận, kiểm tra `Get-NetTCPConnection -State Listen -LocalPort 8000`. Không tự dừng ứng dụng khác hoặc thay đổi cổng. Nếu sai redirect, kiểm tra lại mục Threads trong Meta, kể cả dấu gạch chéo cuối.
- Đóng phiên OAuth trước khi thay khóa. Chạy `.\docs\Setup-Threads.ps1 -Step Renew` bằng tài khoản thường để cấp lại chứng chỉ máy chủ từ CA hiện tại. Chạy Check rồi Kiểm tra máy trong D02. Nếu CA hết hạn hoặc bị lộ, gỡ tin cậy trước, loại bỏ khóa cũ an toàn và thực hiện lại Prepare, Trust với xác nhận mới.
- Để hoàn tác, hủy phiên, ngắt kết nối và gỡ quyền trên Threads nếu cần. Đóng ứng dụng. Đối chiếu CA riêng, chấp thuận việc gỡ rồi chạy `.\docs\Setup-Threads.ps1 -Step Untrust` bằng tài khoản đã Trust. Kiểm tra RootTrusted đã thành False trước khi xóa riêng thư mục `oauth-https` của Jcool. Không xóa kho credentials, CSDL hay thư mục mkcert dùng cho dự án khác.
- Sau khi quản trị viên đồng ý, mở hosts bằng quyền quản trị, sao lưu bản hiện tại rồi chỉ bỏ dòng do bước Hosts thêm nếu có. Dùng bản sao để so sánh, không ghi đè chỉnh sửa mới của ứng dụng khác. Xóa Redirect Callback URL tương ứng trong Meta nếu không còn sử dụng.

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
