# Ma trận tích hợp · T10

Ngày cập nhật 13/12/2026. Xem [báo cáo T10](T10-REPORT.md), [báo cáo T09.1](T09.1-REPORT.md), [báo cáo T09](T09-REPORT.md) và [báo cáo T08](T08-REPORT.md). Đối chiếu bằng chứng chi tiết tại [T00-REPORT.md](T00-REPORT.md), [T01-REPORT.md](T01-REPORT.md), [T02-REPORT.md](T02-REPORT.md), [T03-REPORT.md](T03-REPORT.md), [T04-REPORT.md](T04-REPORT.md), [T05-REPORT.md](T05-REPORT.md), [T06-REPORT.md](T06-REPORT.md) và [T07-REPORT.md](T07-REPORT.md). Nhãn `VERIFIED` chỉ áp dụng cho đúng phạm vi đã kiểm chứng kèm bằng chứng; tách biệt rõ kiểm thử HTTP giả lập với xác thực thật.

## Google Gemini & Bảo mật thông tin xác thực

| Thao tác | Trạng thái | Căn cứ và giới hạn |
|---|---|---|
| Nhập/thay thế/xóa khóa API qua `PasswordBox` & mã hóa Windows DPAPI `CurrentUser` trên Desktop (`v0.4.0-t04`) | VERIFIED | T04 §2. Kiểm chứng thật trên `JcoolAffiliateFactory.exe`: `credentials.dpapi` (`326` bytes), `0` plaintext trong DPAPI, SQLite `jcool.db` và Serilog `logs\*.log`. Không tự di chuyển khóa T00 cũ. |
| Test Connection thật & khám phá danh sách model động trên Desktop (`D02`) | VERIFIED | T04 §2. Kết nối thật lúc `2026-12-12 09:28:12 UTC`, tải 9 model văn bản, chọn `gemini-3.5-flash-lite`, lưu bền vững qua khởi động lại (`Lần #14`), không gọi API khi mở ứng dụng. |
| Xác nhận gói Free Tier trên Google AI Studio | MANUAL ONLY | Kết nối API thành công không tự chứng minh Free Tier; người vận hành tự kiểm tra đúng dự án trên AI Studio và tích xác nhận trên D02. Không bật billing. |
| Sinh JSON theo schema, cache 30 phút, đếm token và trần `20` lượt / `50.000` token/ngày | VERIFIED | T00 E3–E5, T01 §5, T02/T04 tests và **T06 Live QA thật (`v0.6.0-t06`)**: 2 lượt sinh thật trên `gemini-3.5-flash-lite` (Threads + Facebook, `content-studio/v1.0.0`, 4 biến thể tiếng Việt, `3,668` token thực tế), trúng cache 30 phút (`CacheHits = 1`, `0` API mới), duyệt SHA-256 và tự hủy duyệt khi chỉnh sửa. |
| Xử lý khóa bị từ chối (`API_KEY_REVOKED`), HTTP 429, hết quota ngày, hủy `CancellationToken` và lọc bí mật | VERIFIED | T00 E5, T01 §9, T04 §4 (`AccountManagerTests`, HTTP giả lập). |
| Thu hồi API key Google cũ | MANUAL ONLY | Thực hiện thủ công tại [AI Studio](https://aistudio.google.com/api-keys). |
| OpenAI-compatible, Ollama | BLOCKED | Chưa có adapter. Giữ nguyên hợp đồng `IAIProvider`. |
| Tự nâng billing hoặc xoay key vượt hạn mức | UNSUPPORTED | Loại khỏi thiết kế. |

## Muasam.pro (`https://vyto.muasam.pro`)

| Thao tác | Trạng thái | Căn cứ và giới hạn |
|---|---|---|
| Màn hình cấu hình tài khoản nhập tay (`D02`), mở website chính thức và lưu ghi chú không nhạy cảm | VERIFIED | T04 §1–§2. Giữ chặt trạng thái `ManualOnly`, không đánh dấu giả là API đã kết nối. |
| Quản lý danh mục sản phẩm (`D03`: Shopee, TikTok Shop, Lazada, Other), chống trùng, ảnh cục bộ hợp lệ ≤ 5 MB & giữ trường thiếu là `null` | VERIFIED | T05 §1–§3 (`ProductService`, `LocalProductImageStorage`, `Migration 002`, QA WPF thật `v0.5.0-t05` qua khởi động lại). |
| Quy trình nhập tay liên kết affiliate (`D04`), mở `https://vyto.muasam.pro/app/links`, bảo toàn nguyên vẹn tham số phân bổ & tính hoa hồng ước tính `decimal` | VERIFIED | T05 §1–§3 (`AffiliateLinkService`, `ManualAffiliateProvider`, khóa cứng `EligibilityStatus = Blocked` khi chưa xác nhận công khai). |
| Chuyển đổi link affiliate, lấy tiêu đề, ảnh gốc, % và hoa hồng ước tính trên web | MANUAL ONLY | Người vận hành thao tác thủ công trên `https://vyto.muasam.pro/app/links`. |
| API chính thức, đồng bộ click/đơn/hoa hồng/sub-ID | BLOCKED | Không có tài liệu API công khai, xác thực, hạn mức hay hợp đồng attribution. |
| Tự động chuyển link bằng trình duyệt (Playwright) | REQUIRES PERMISSION | Chưa có xác nhận cho phép từ nhà cung cấp; cấm đọc cookie hoặc API nội bộ. |
| Quảng bá công khai và hưởng hoa hồng từ đơn hàng bên thứ ba | BLOCKED | Chưa xác nhận điều khoản từ `vyto.muasam.pro` và sàn áp dụng. |
| Tạo click giả, đơn giả, mua hàng tự động hoặc tự rút tiền | UNSUPPORTED | Ngoài phạm vi và bị cấm. |

## Threads (Official Threads API)

| Thao tác | Trạng thái | Căn cứ và giới hạn |
|---|---|---|
| Callback HTTPS D02 | VERIFIED · kiểm thử TLS cục bộ | Bind IPv4 loopback, kiểm tra chứng chỉ, phương thức, Host, đường dẫn, state, từ chối, hủy, hết hạn, chống đồng thời và giải phóng cổng. Xem [kết quả trên máy](T09.1-REPORT.md). |
| OAuth code, state 256-bit dùng một lần, kiểm tra ID và quyền độc lập, làm mới phiên dài, xóa cục bộ | VERIFIED · giả lập | HTTP giả lập + DPAPI thật và SQLite riêng, xem [T09](T09-REPORT.md). PKCE tắt theo luồng công bố hiện tại. |
| Chống trùng, lỗi gửi, đối soát khi chưa rõ kết quả | VERIFIED · giả lập | ThreadsPublishingTests trong [T09](T09-REPORT.md). Không cố gây lỗi hoặc thử đăng lặp trên tài khoản thật. |
| OAuth qua callback HTTPS, xác minh tài khoản, lưu phiên và quyền đăng | VERIFIED · thật | [T09.1](T09.1-REPORT.md) ngày 13/12/2026. Cổng 8000 được giải phóng. DPAPI CurrentUser giữ phiên còn hạn qua lần khởi động lại. D02 kiểm tra được `threads_content_publish` trước và sau khi đăng. |
| D06 đăng thủ công một bài văn bản trung tính | VERIFIED · thật | [Biên nhận D06](../design_UI/screenshots/t091-live-history.png) và [D01](../design_UI/screenshots/t091-live-dashboard.png) khớp đúng một bài. GET theo ID trả HTTP 200, khớp permalink, nội dung, loại bài, tác giả và giờ đăng. Hạn mức 0/250 → 1/250. Không thử ảnh hoặc quảng bá affiliate. |
| Làm mới phiên dài trên tài khoản thật | SUPPORTED BUT NOT TESTED | [Thiết lập D02](THREADS-SETUP.md). Phiên dài tùy chọn cần máy chủ của chủ ứng dụng. |
| Thu hồi quyền từ xa | MANUAL ONLY | Gỡ tại cài đặt Threads. D02 xóa phiên máy này. |
| Tìm kiếm từ khóa (`threads_keyword_search`), đọc/trả lời (`threads_read_replies`, `threads_manage_replies`) | REQUIRES PERMISSION | Tìm công khai cần App Review / Advanced Access; mọi trả lời bắt buộc duyệt từng câu. |
| Insights (`threads_manage_insights`) | SUPPORTED BUT NOT TESTED | Tài liệu chính thức hỗ trợ; chưa triển khai adapter. |
| Bình luận/trả lời hàng loạt ngoài ngữ cảnh | UNSUPPORTED | Bị cấm trong thiết kế. |

## Facebook Pages (Meta Graph API v27.0)

| Thao tác | Trạng thái | Căn cứ và giới hạn |
|---|---|---|
| Web OAuth, danh tính, danh sách Trang, quyền và lưu phiên | VERIFIED · giả lập | [T10](T10-REPORT.md). HTTP và callback Facebook giả lập, DPAPI và SQLite thật trên kho QA riêng. Chỉ lưu Page Token. |
| Facebook Login thật, callback, chọn Trang và kiểm tra sau khởi động lại | REQUIRES PERMISSION | Đã có Meta App, chưa có Trang thử. [Đăng ký URI trên Facebook Login](FACEBOOK-SETUP.md), kiểm tra tác vụ và ba quyền. |
| Đăng văn bản, một ảnh hoặc liên kết, lịch sử D06 và D01 | VERIFIED · giả lập | Kiểm thử HTTP, xác nhận, SHA-256 ảnh, URL nguyên văn, giữ chỗ, xử lý lỗi và đối soát. |
| Đăng bài thật | BLOCKED | Chờ xác minh Trang và duyệt riêng đúng một bài trung tính. Chưa có ID hoặc permalink thật. Ảnh và link cần phê duyệt riêng. Muasam.pro bị chặn. |
| Thu hồi quyền ứng dụng | VERIFIED · giả lập | DELETE bằng User Token khi còn phiên. Nếu không xác nhận được, gỡ thủ công trong cài đặt Facebook. |
| Lên lịch bài đăng Page & Insights | SUPPORTED BUT NOT TESTED | Tài liệu Graph API hỗ trợ; ngoài phạm vi T10. |
| Đọc bình luận và trả lời thay mặt Page quản lý | REQUIRES PERMISSION | Cần `pages_read_user_content`, `pages_manage_engagement` và duyệt từng phản hồi. |
| Trang cá nhân, Group bất kỳ, quét feed trái phép, bình luận hàng loạt | UNSUPPORTED | Không được Pages API hỗ trợ và bị cấm. |

## Product Hunter & Nguồn khám phá sản phẩm (`IProductDiscoveryProvider`)

| Thao tác | Trạng thái | Căn cứ và giới hạn |
|---|---|---|
| Nhập URL thủ công (đơn/hàng loạt), dán Clipboard, nhập tệp CSV tiếng Việt (UTF-8 / UTF-8 BOM, 16 cột), phát hiện trùng lặp lô/ứng viên/D03 & đưa hàng loạt vào D03 theo transaction nguyên tử (≥ 1.000 dòng) | VERIFIED | T07 §1–§3 (`ManualUrlDiscoveryProvider`, `ClipboardDiscoveryProvider`, `CsvDiscoveryProvider`, `ProductHunterService`, `Migration 004`, QA WPF thật `v0.7.0-t07` + đồng bộ D06 không cần khởi động lại). |
| Shopee Open Platform API, TikTok Shop Partner API, Lazada Open Platform API | REQUIRES PERMISSION | Đã có điểm mở rộng `IProductDiscoveryProvider` nhưng chưa có tài khoản/khóa đối tác API chính thức; hiển thị trung thực `CHƯA CẤP QUYỀN / KHÔNG KHẢ DỤNG`. |
| Scraping trang sàn bị hạn chế, vượt CAPTCHA, dùng cookie trái phép hoặc tự tải ảnh từ URL chưa được phép | UNSUPPORTED | Bị cấm tuyệt đối trong thiết kế. |

## Chấm điểm và đánh giá T08

| Thao tác | Trạng thái | Bằng chứng và phạm vi |
|---|---|---|
| Chấm cục bộ D03 và Hunter, lịch sử, cấu hình, lọc, chuyển D06 và thống kê D01 | VERIFIED | [T08](T08-REPORT.md), SQLite mẫu, WPF thật và xUnit. Giá, nhu cầu và mốc kinh doanh trong QA đều là dữ liệu thử. |
| Đánh giá JSON thủ công bằng model D02 | VERIFIED | Một lần tạo thật, 470 token, kiểm tra lại từ cache với 0 HTTP mới. Mẫu product-evaluation/v1.0.0. Dùng chung DPAPI và hạn mức với D06. |
| Hết hạn mức, lỗi API, đầu ra sai cấu trúc và hủy | VERIFIED | Kiểm thử cục bộ và mô phỏng. Không cố gây lỗi quota trên mạng thật. |
| Doanh thu thực, dữ liệu xu hướng tự động, tự cấp quyền đăng từ điểm hoặc AI | UNSUPPORTED | Không suy diễn hoặc tự nâng quyền. Muasam.pro vẫn bị chặn quảng bá. |

## Opportunity Engine

| Thao tác | Trạng thái | Căn cứ và giới hạn |
|---|---|---|
| Nguồn nhu cầu tự soạn cục bộ (`IOpportunitySource`), phân loại `shopping`/`other` & soạn nháp cần duyệt | VERIFIED | T01 §5, §7, §9. |
| Khám phá thảo luận xã hội thật | REQUIRES PERMISSION | Phụ thuộc App Review / Advanced Access của Meta. |
| Scraping trái phép, vượt CAPTCHA, né giới hạn tài khoản | UNSUPPORTED | Bị cấm tuyệt đối. |
