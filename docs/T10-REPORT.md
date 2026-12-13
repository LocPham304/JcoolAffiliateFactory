# T10 · Facebook Pages Publisher

**v0.10.0-t10 · Windows x64 · 13/12/2026**. Nền `183d2844a482014c0f19a90e632412f3298ba173`. Đã hoàn tất triển khai và QA cục bộ. **Chờ nghiệm thu Facebook thật** vì người vận hành chưa có Trang. Không có bài Facebook thật, External Post ID hoặc permalink thật. Dừng tại T10.

## Chạy và kiểm tra

```powershell
& 'C:\Project\JcoolAffiliateFactory\src\AffiliateFactory.Desktop\bin\x64\Release\net10.0-windows\JcoolAffiliateFactory.exe'
```

Đã mở bản Release chính thức và chuyển đến D02 → Facebook Pages. Đã thấy đúng phiên bản và kiểm tra HTTPS cục bộ đạt. Truy vấn chỉ đọc xác nhận một migration 007, một biên nhận Threads đã đăng còn ID và permalink, 0 lượt đăng Facebook thật, 0 liên kết Muasam.pro được mở khóa và cổng 8000 trống khi chưa cấp quyền. Không thay đổi hosts, CA hoặc thông tin đăng nhập.

## Phạm vi bằng chứng

| Hạng mục | Bằng chứng ngày 13/12 | Cần nghiệm thu thật |
|---|---|---|
| OAuth Facebook | Callback và HTTP giả lập, kiểm tra state, URI, danh tính và quyền. Listener TLS dùng lại kiểm thử T09.1. | Meta chấp nhận URI, trình duyệt, đổi mã thật, định danh, từ chối, đóng listener sau phiên. |
| Chọn Trang | Giả lập /me/accounts và /me/permissions. Từ chối Trang không có tác vụ, đối tượng ngoài danh sách hoặc thiếu quyền. DPAPI CurrentUser và SQLite thật trên kho tạm, đọc lại bằng service provider mới. | Chọn Trang thật, kiểm tra lại sau khi đóng và mở WPF. |
| Văn bản | POST feed và GET xác minh qua HTTP giả lập. D06 và D01 đọc được biên nhận. | Cần duyệt đích và nguyên văn một bài trước khi gửi. |
| Một ảnh | Đọc và giải mã tệp cục bộ, kiểm tra quyền sử dụng, SHA-256, multipart, caption và post_id giả lập. | Chưa đăng thật. Chỉ thực hiện khi duyệt riêng. |
| Liên kết | Kiểm tra nguồn D04 khi duyệt và khi gửi. Giữ URL nguyên văn sau giải mã biểu mẫu, không truy cập URL. Thử thay đổi điều kiện và chặn Muasam.pro. | Chưa đăng thật. Chưa có quyền quảng bá Muasam.pro. |
| Lỗi và chống trùng | 401/403/429/503, hết phiên, mất phản hồi, hai lượt giữ chỗ cạnh tranh, thay nội dung khi hộp xác nhận đang mở, phân tách kênh. | Không cố gây lỗi trên tài khoản thật. |

D02 hiển thị hạn phiên cục bộ theo thời gian OAuth trả về, trừ biên an toàn và giới hạn tối đa một giờ. Không suy diễn thời hạn chắc chắn của Page Token. Khi còn User Token trong bộ nhớ, ứng dụng kiểm tra lại quyền trước lúc gửi và có thể yêu cầu thu hồi bằng DELETE. Sau khi khởi động lại, kiểm tra danh tính qua Page Token đã ràng buộc trong DPAPI. Cần kết nối lại để lấy danh sách quyền mới. Không lưu User Token hoặc App Secret xuống đĩa.

D06 dùng chung hộp xác nhận, kho biên nhận SQLite và nhật ký với Threads. Chỉ chấp nhận một Trang do D02 chọn. Không hỗ trợ tài khoản cá nhân, nhóm, lịch đăng hay tự gửi nội dung AI. Giới hạn nội bộ 5.000 ký tự, JPEG/PNG 10 MB và 24 megapixel. Bản nháp tiếp thị cần liên kết gốc đủ điều kiện. Xem [kiến trúc](ARCHITECTURE.md) và [migration](DATABASE.md).

Khi phản hồi chưa rõ, khóa Trang và chỉ cho đối soát đọc sau ít nhất một phút. Khi có ID bài, kiểm tra lại ID, tác giả, nội dung và thời gian. Nếu mất ID của bài văn bản, tìm đúng một bài phù hợp trong tối đa 50 bài gần đây, loại bài có tệp đính kèm. Không xác nhận ảnh hay liên kết chỉ dựa vào chú thích. Trường hợp không đủ bằng chứng vẫn giữ khóa. Hạn chế hiện tại là cần đối chiếu thủ công nếu không thể khôi phục ID. Không tự retry. Khi bị giới hạn, áp dụng Retry-After hoặc tạm ngừng một phút trong tiến trình nếu thiếu chỉ dẫn.

## Tài liệu Meta đã đối chiếu ngày 13/12/2026

- [Graph API changelog](https://developers.facebook.com/docs/graph-api/changelog/) công bố v27.0 ngày 04/11/2026. Dùng phiên bản cố định cho login và Graph.
- [Facebook Login thủ công](https://developers.facebook.com/docs/facebook-login/guides/advanced/manual-flow/), [bảo mật](https://developers.facebook.com/docs/facebook-login/security/) và [Login for Business](https://developers.facebook.com/docs/facebook-login/facebook-login-for-business/). T10 triển khai máy chủ nhận mã Web OAuth cục bộ, trình duyệt ngoài, state ngẫu nhiên, trùng khớp URI và cấu hình User access token. Khi có config_id, dùng cấu hình thay cho scope. Không giả định PKCE hay quy tắc desktop webview giống Threads.
- **Giới hạn cần kiểm chứng**. Meta mô tả luồng mã phía máy chủ và yêu cầu Strict Mode, không xác nhận riêng tên máy `threads-sample.meta` cho Facebook. Chỉ dùng đường dẫn riêng `https://threads-sample.meta:8000/facebook/callback` sau khi Meta chấp nhận trong Web OAuth. Không dùng cấu hình Native/Desktop để chạy luồng này. Tài liệu minh họa GET khi đổi mã, adapter gửi POST biểu mẫu HTTPS tới endpoint OAuth để tránh đặt bí mật vào URL. Khả năng chấp nhận của ứng dụng thực chưa được xác minh. Không tự hạ bảo mật nếu bị từ chối. Kiểm thử thủ công qua Explorer không thay thế nghiệm thu OAuth.
- [Pages API](https://developers.facebook.com/docs/pages-api/getting-started/), [User Accounts](https://developers.facebook.com/docs/graph-api/reference/user/accounts/), [Page Feed](https://developers.facebook.com/docs/graph-api/reference/page/feed/) và [Page Photos](https://developers.facebook.com/docs/graph-api/reference/page/photos/). Theo yêu cầu cụ thể của các endpoint tạo bài, chỉ xin `pages_show_list`, `pages_read_engagement`, `pages_manage_posts` và kiểm tra tác vụ tạo nội dung. Dùng Page Token. Không xin quyền quản lý bình luận, quảng cáo hoặc webhook chỉ vì trang tổng quan liệt kê thêm quyền.
- [Page posts](https://developers.facebook.com/docs/pages-api/posts/) và hai tham chiếu endpoint trên. Văn bản và liên kết dùng `/{page-id}/feed` với message và link tùy loại. Ảnh dùng `/{page-id}/photos`, source và caption. ID đối tượng ảnh chưa đủ để coi là ID bài.
- [Vòng đời token](https://developers.facebook.com/docs/facebook-login/guides/access-tokens/), [thu hồi quyền](https://developers.facebook.com/docs/graph-api/reference/user/permissions/) và [rate limits](https://developers.facebook.com/docs/graph-api/overview/rate-limiting/). Không gán quota Threads cho Facebook. Hạn mức phụ thuộc loại token và trường hợp sử dụng.
- [Development mode](https://developers.facebook.com/docs/development/build-and-test/app-modes/), [App Review](https://developers.facebook.com/docs/app-review/) và [Business Verification](https://developers.facebook.com/docs/development/release/business-verification/). Ưu tiên thử bằng vai trò app, quyền sẵn có và Trang do người thử quản lý. Xem xét Advanced Access cùng yêu cầu xét duyệt khi mở rộng phạm vi.

## Build, kiểm thử và ảnh

Release x64 và nguyên mẫu build thành công, 0 cảnh báo và 0 lỗi. **111/111 đạt** gồm T00 29, T01 12, Core 5, Application 2 và Integration 63. Tổng 100 ca hồi quy và [11 ca Facebook](../tests/AffiliateFactory.Integration.Tests/FacebookPublisherTests.cs). Cập nhật kỳ vọng migration và dữ liệu quyền của fixture T04. Không thêm gói NuGet.

Ảnh WPF thật với kho tạm và HTTP giả lập, có nhãn trên thanh tiêu đề. Màn hình chọn Trang dùng đường khám phá thủ công với dữ liệu thử. Ảnh mẫu tái sử dụng tệp T01. Không có thông tin của tài khoản thật. Đã loại thông báo che tab và kiểm tra lại hai kích thước. D02 và D01 cuộn dọc ở kích thước nhỏ.

| Màn hình | Mặc định | Tối thiểu |
|---|---|---|
| D02 chưa kết nối | [1440 × 900](../design_UI/screenshots/t10-disconnected-1440x900.png) | [1024 × 640](../design_UI/screenshots/t10-disconnected-1024x640.png) |
| D02 chọn Trang | [1440 × 900](../design_UI/screenshots/t10-selection-1440x900.png) | [1024 × 640](../design_UI/screenshots/t10-selection-1024x640.png) |
| D02 đã lưu Trang | [1440 × 900](../design_UI/screenshots/t10-connected-1440x900.png) | [1024 × 640](../design_UI/screenshots/t10-connected-1024x640.png) |
| D02 kiểm tra danh tính và quyền | [1440 × 900](../design_UI/screenshots/t10-permissions-1440x900.png) | [1024 × 640](../design_UI/screenshots/t10-permissions-1024x640.png) |
| D06 văn bản | [1440 × 900](../design_UI/screenshots/t10-text-1440x900.png) | [1024 × 640](../design_UI/screenshots/t10-text-1024x640.png) |
| D06 ảnh | [1440 × 900](../design_UI/screenshots/t10-photo-1440x900.png) | [1024 × 640](../design_UI/screenshots/t10-photo-1024x640.png) |
| D06 liên kết | [1440 × 900](../design_UI/screenshots/t10-link-1440x900.png) | [1024 × 640](../design_UI/screenshots/t10-link-1024x640.png) |
| D06 xác nhận cuối | [1440 × 900](../design_UI/screenshots/t10-confirmation-1440x900.png) | [1024 × 640](../design_UI/screenshots/t10-confirmation-1024x640.png) |
| D06 lịch sử | [1440 × 900](../design_UI/screenshots/t10-history-1440x900.png) | [1024 × 640](../design_UI/screenshots/t10-history-1024x640.png) |
| D01 tổng quan | [1440 × 900](../design_UI/screenshots/t10-dashboard-1440x900.png) | [1024 × 640](../design_UI/screenshots/t10-dashboard-1024x640.png) |

## Điểm dừng và công việc còn lại

Theo [hướng dẫn tạo Trang và cấp quyền](FACEBOOK-SETUP.md), người vận hành tạo Trang, kiểm tra quyền, tự điền thông tin tại D02. Chờ xác nhận Trang trước khi trình duyệt bài trung tính. Chưa có quyền đăng bất kỳ bài Facebook nào. Sau nghiệm thu sẽ cập nhật bằng chứng và Git riêng.

Backlog Threads gồm nghiệm thu thật gia hạn phiên dài và tự đồng bộ quota sau khi đăng. Chưa triển khai T11. SHA, kết quả push, xác minh nhánh từ xa và working tree được báo trong bàn giao.
