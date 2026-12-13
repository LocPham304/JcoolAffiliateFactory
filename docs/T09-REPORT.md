# T09 · Threads Publisher và OAuth

Ngày 13/12/2026 · Windows x64 · **v0.9.0-t09** · Nền T08 `1ce5ee093d304e0db4e0b97000c2cf65f3a0a746`.

**Hoàn tất triển khai và kiểm tra cục bộ. Nghiệm thu Threads thật đang chờ.** Người vận hành xác nhận chưa có Meta App hoặc tester và yêu cầu hoàn tất cục bộ trước. Chưa có phiên OAuth thật, danh tính, quyền đăng, hạn mức thật, ID bài hoặc permalink thật. Không gửi bài lên Threads. Không suy diễn lỗi 403 hay việc Meta từ chối quyền khi chưa thực hiện OAuth.

## Chạy ứng dụng

```powershell
& 'C:\Project\JcoolAffiliateFactory\src\AffiliateFactory.Desktop\bin\x64\Release\net10.0-windows\JcoolAffiliateFactory.exe'
```

Xem [hướng dẫn tiếng Việt](THREADS-SETUP.md). Tạo Meta App có use case Threads, đăng ký HTTPS redirect chính xác, thêm và chấp nhận Threads Tester. Vào **D02 → Threads** để đăng nhập và kiểm tra quyền. Sau khi mở lại ứng dụng, xác minh quyền một lần nữa. Vào **D06 → Đăng Threads**, chọn bài thử trung tính, kiểm tra bản cuối. Chỉ tiếp tục khi người vận hành tự xác nhận một bài. Đối chiếu ID và nội dung trên Threads, rồi kiểm tra D06 sau khi mở lại. Đây là các bước nghiệm thu còn thiếu.

## Phạm vi đã triển khai

- **D02** dùng AccountManagerService và ThreadsClient. Mã ủy quyền sử dụng state ngẫu nhiên 256 bit, đối chiếu URI, hạn 10 phút, tiêu thụ một lần. Không nhúng bí mật vào EXE. Mã và App Secret nhập tại PasswordBox, gửi bằng POST qua HTTPS. ID trả về từ bước đổi mã phải khớp với hồ sơ đọc lại. Sau khi xác minh mới lưu DPAPI CurrentUser. Kiểm tra hạn mức riêng để chứng minh khả năng dùng quyền đăng tại thời điểm đó. Không suy ra quyền từ danh sách scope đã yêu cầu.
- **D06** nhận bản nháp Threads đang hoạt động hoặc mẫu trung tính cố định. Kiểm tra SHA-256 của nguồn, phiên bản sản phẩm, liên kết và SHA-256 văn bản cuối. URL và câu công khai nằm ngoài vùng sửa. Chỉ chấp nhận liên kết đúng sản phẩm đã được nhà cung cấp xác minh và đủ điều kiện. Muasam.pro vẫn ManualOnly và bị chặn. Từ chối URL bổ sung, nội dung vượt giới hạn và tệp đính kèm. Không mở URL affiliate để kiểm tra. Duyệt dry run tiếp tục là duyệt nội bộ.
- **ThreadsPublishingService** nhận duyệt riêng dùng một lần, kiểm tra lại trước khi tạo container và ngay trước công bố. Cổng đồng thời và khóa duy nhất SQLite chống gửi trùng. WPF vô hiệu hóa thao tác khi bận, cho hủy trước lúc công bố, hiển thị đích và văn bản trong hộp xác nhận. Không có tác vụ Worker tự gửi.
- **Biên nhận** lưu tiến trình trước và sau lệnh gửi. Chỉ khi đọc lại bài đúng ID mới chuyển Published. Nếu kết quả không chắc chắn, giữ OutcomeUnknown và khóa trùng. Biên nhận Publishing bị gián đoạn cũng cho đối soát. Người vận hành bấm Đối soát sau ít nhất một phút. Nếu có ID thì đọc lại, nếu chỉ có container thì cần trạng thái PUBLISHED và duy nhất một kết quả trùng SHA-256 trong 25 bài gần nhất của cùng tài khoản, trong 10 phút từ lúc tạo lượt. Xác minh lại ID. Sai khác chuẩn hóa, thiếu dữ liệu, ngoài khoảng hoặc nhiều kết quả sẽ giữ khóa. Không tự gửi lại.
- **SQLite** nâng cấp theo [migration 006](DATABASE.md) trong transaction trên PublishingReceipts, bổ sung FinalHash, ContainerId, Permalink, PublishedUtc và SafeError. D01 đọc số kết nối, bản nháp đủ điều kiện nội dung, bài xác minh, thất bại, chờ đối soát và hoạt động gần nhất. Chỉ số nháp là kiểm tra nội dung cục bộ, vẫn phải duyệt từng bài và kiểm tra quyền trực tuyến. Không tạo số liệu tương tác hay doanh thu.

## Đối chiếu nguồn Meta ngày 13/12/2026

| Chủ đề | Căn cứ và quyết định |
|---|---|
| Phiên bản và quyền | [Tổng quan](https://developers.facebook.com/documentation/threads/overview) và [tham chiếu người dùng](https://developers.facebook.com/documentation/threads/reference/user) dùng Graph Threads v1.0. Đọc `/me?fields=id,username`, sau đó `/{user-id}/threads_publishing_limit?fields=quota_usage,config` với `threads_basic` và `threads_content_publish`. Mức công bố là 250 bài trong cửa sổ 24 giờ trượt. Luôn so sánh số đã dùng với quota_total trả về. |
| Cấp quyền | [Cấu hình app](https://developers.facebook.com/documentation/threads/get-started/create-an-app) và [OAuth](https://developers.facebook.com/documentation/threads/get-started/get-access-tokens-and-permissions) mô tả `https://threads.com/oauth/authorize` rồi POST `https://graph.threads.com/oauth/access_token`. Tài liệu tra cứu chưa mô tả PKCE cho luồng này, D02 tắt PKCE. Thử bằng tester, ngoài phạm vi vai trò cần phê duyệt nâng cao theo Meta. |
| Vòng đời | [Token dài hạn](https://developers.facebook.com/documentation/threads/get-started/long-lived-tokens). Phiên ngắn khoảng 1 giờ. Đổi sang token dài hạn cần máy chủ riêng, không thực hiện trên Desktop. D02 hỗ trợ làm mới token dài hạn còn hạn, đủ 24 giờ, cùng người dùng qua `/refresh_access_token` với grant `th_refresh_token`, giới hạn 60 ngày. Truyền Bearer qua header mới kiểm thử giả lập. Thu hồi từ xa thủ công trong [cài đặt Threads](https://www.threads.com/settings/account). |
| Đăng bài | [Đăng bài](https://developers.facebook.com/documentation/threads/posts) và [tham chiếu đăng](https://developers.facebook.com/documentation/threads/reference/publishing). T09 dùng TEXT, giới hạn 500 ký tự, ước lượng emoji theo byte UTF-8, đánh dấu nội dung AI. Meta còn hỗ trợ ảnh, video và carousel 2–20 mục. Chưa có hạ tầng lưu trữ media công khai được phép nên T09 chặn đính kèm. |
| Kết quả | POST `/{user-id}/threads`, chờ khoảng 30 giây, GET `/{container-id}?fields=status`. Chỉ FINISHED mới POST `/{user-id}/threads_publish` với creation_id. Trạng thái khác dừng trước công bố. Đọc lại ID, permalink và timestamp theo [đọc bài](https://developers.facebook.com/documentation/threads/retrieve-and-discover-posts/retrieve-posts). [Sự cố container](https://developers.facebook.com/documentation/threads/troubleshooting) và [lỗi Graph](https://developers.facebook.com/docs/graph-api/guides/error-handling) được tóm tắt trong hướng dẫn. |

## Bằng chứng kiểm tra

- Build Release của solution và hai nguyên mẫu đạt, 0 lỗi, 0 cảnh báo. Kiểm thử xUnit dùng HTTP giả lập và SQLite tách biệt. **95 đạt, 0 lỗi, 0 bỏ qua** gồm T00 29, T01 12, Core 5, Application 2, Integration 47. Giữ 77 ca hồi quy và thêm 18 ca T09. Xem [bộ kiểm thử](../tests/AffiliateFactory.Integration.Tests/ThreadsPublishingTests.cs).
- Kiểm tra state sai và phát lại, kho DPAPI và che dữ liệu, refresh, thiếu quyền, hết hạn, 429, 5xx, timeout sau gửi, đọc lại thất bại, đối soát không POST, sửa khi đang mở xác nhận, mã SHA-256, điều kiện affiliate, form TEXT, hủy, hai lượt đồng thời, trùng sau khởi động lại và giữ biên nhận cũ qua migration.
- EXE Release mở và đóng bình thường hai lần với dữ liệu ứng dụng cục bộ. Kiểm tra đếm trước và sau cho thấy số migration tăng từ 5 lên 6. Có 0 trường cấu hình Threads đã điền, 0 tài khoản Threads đã xác minh và 0 bài thật được ghi nhận. Phép thử giữ phiên sau mở lại với token chỉ có bằng chứng trên kho QA.
- Ảnh dưới đây kết xuất từ chính WPF trong bản đo kiểm riêng, dùng SQLite riêng, đồng hồ rút ngắn và HTTP giả lập. Thanh tiêu đề ghi rõ phạm vi. Đã sửa bố cục thống kê D01, đưa cảnh báo D06 lên trước bản xem thử, cho cuộn nội dung dài và Việt hóa trạng thái lịch sử. ID và URL trên ảnh chỉ là mẫu.

| Màn hình | Cửa sổ mặc định | Cửa sổ tối thiểu |
|---|---|---|
| D02 trước kết nối | [1440 × 900](../design_UI/screenshots/t09-account-1440x900.png) | [1024 × 640](../design_UI/screenshots/t09-account-1024x640.png) |
| D02 kiểm tra quyền | [1440 × 900](../design_UI/screenshots/t09-permissions-1440x900.png) | [1024 × 640](../design_UI/screenshots/t09-permissions-1024x640.png) |
| D06 bản nháp sản phẩm bị chặn | [1440 × 900](../design_UI/screenshots/t09-validation-1440x900.png) | [1024 × 640](../design_UI/screenshots/t09-validation-1024x640.png) |
| D06 bài thử và xem trước | [1440 × 900](../design_UI/screenshots/t09-preview-1440x900.png) | [1024 × 640](../design_UI/screenshots/t09-preview-1024x640.png) |
| Xác nhận bản cuối | [1440 × 900](../design_UI/screenshots/t09-confirmation-1440x900.png) | [1024 × 640](../design_UI/screenshots/t09-confirmation-1024x640.png) |
| Kết quả giả lập | [1440 × 900](../design_UI/screenshots/t09-result-1440x900.png) | [1024 × 640](../design_UI/screenshots/t09-result-1024x640.png) |
| Lịch sử và đối soát | [1440 × 900](../design_UI/screenshots/t09-history-1440x900.png) | [1024 × 640](../design_UI/screenshots/t09-history-1024x640.png) |
| Tổng quan D01 | [1440 × 900](../design_UI/screenshots/t09-dashboard-1440x900.png) | [1024 × 640](../design_UI/screenshots/t09-dashboard-1024x640.png) |

## Điểm dừng

Giữ T09 chờ nghiệm thu thật. Đề xuất T10 là **Facebook Publisher** cho Page được quản lý, duyệt riêng từng bài và đọc lại biên nhận. Chưa bắt đầu T10, T11 hoặc T12. Mã commit, SHA đối chiếu trên origin/main và trạng thái cây làm việc được báo sau khi hoàn tất quy trình Git.
