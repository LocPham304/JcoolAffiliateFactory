# Ma trận tích hợp · T01

Ngày cập nhật 12/12/2026. Đối chiếu bằng chứng chi tiết tại [báo cáo T00](T00-REPORT.md) (E1–E7) và [báo cáo T01](T01-REPORT.md). Nhãn `VERIFIED` chỉ áp dụng cho đúng phạm vi đã kiểm chứng kèm bằng chứng; không suy rộng từ kiểm thử giao thức giả lập sang xác thực/xuất bản thật.

## Gemini và bảo mật thông tin xác thực

| Thao tác | Trạng thái | Căn cứ và giới hạn |
|---|---|---|
| Kiểm tra gói, RPM, TPM, RPD dự án JcoolAff | VERIFIED | T00 E2. Đọc [Rate Limit](https://aistudio.google.com/rate-limit) đúng dự án ở Free tier. |
| Test Connection và tìm model động | VERIFIED | T00 E3. `ListModels` trả 9 ứng viên sau lọc; phân trang thử bằng HTTP giả (T00 E5). |
| Sinh JSON theo schema, đếm token, chọn model | VERIFIED | T00 E3–E4, T01 §5. `gemini-3.5-flash-lite` chạy thật trong trần 20 lượt / 50.000 token/ngày. |
| Nội dung tiếng Việt cho sản phẩm thật kèm disclosure & chống bịa đặt | VERIFIED | T01 §5. Đầu ra Gemini thật đã xác thực cho `fashion` (Shopee jean trắng, cache hit 0 HTTP) và kiểm thử tự động cho bộ 3 sản phẩm `Catalog.Products` + lọc câu `other`. Lần gọi lại `dry-run` lúc 08:33Z–08:35Z gặp lỗi tạm thời, kích hoạt tạm dừng đúng thiết kế. |
| Khôi phục DPAPI, khóa độc quyền, cache 30 phút qua tiến trình | VERIFIED | T00 E3–E5, T01 §1, §5. Dùng chung `ProtectedStore<T>`; cache hit `fashion` tăng từ 4 lên 5 với 0 HTTP. |
| HTTP 429, hết quota ngày, trần 20/50k, từ chối API key (`API_KEY_REVOKED`), hủy tác vụ | VERIFIED | T00 E5, T01 §9 (`T01.Tests`). Không phản chiếu khóa hoặc body lỗi; không chủ động làm cạn quota thật. |
| Thu hồi API key Gemini cũ | MANUAL ONLY | Thực hiện thủ công tại [AI Studio](https://aistudio.google.com/api-keys) sau khi thay khóa qua `T00.exe key`. |
| OpenAI-compatible, Ollama | BLOCKED | Chưa có adapter. Giữ nguyên hợp đồng `IAIProvider` cho giai đoạn sau. |
| Tự nâng billing hoặc xoay key vượt hạn mức | UNSUPPORTED | Loại khỏi thiết kế. |

## Muasam.pro (`https://vyto.muasam.pro`)

| Thao tác | Trạng thái | Căn cứ và giới hạn |
|---|---|---|
| Xem giao diện dán URL trên web | VERIFIED | T00 E6. Có nút chuyển đổi và hướng dẫn mỗi dòng một URL; không gửi URL hay dò API nội bộ. |
| Kiểm tra trạng thái xác thực & khôi phục phiên `vyto.muasam.pro` | BLOCKED | Không có API chính thức hay quyền tự động hóa để kiểm tra phiên; không đọc cookie/hồ sơ trình duyệt. |
| API chính thức, đồng bộ click/đơn/hoa hồng/sub-ID | BLOCKED | Không tìm thấy tài liệu API công khai, xác thực, hạn mức hay hợp đồng attribution. |
| Tự động chuyển link bằng Microsoft Playwright | REQUIRES PERMISSION | Chưa có xác nhận cho phép từ nhà cung cấp; chưa chạy tự động hóa lên trang thật. |
| Chuyển đổi link affiliate, lấy tiêu đề, ảnh gốc, % và ước tính hoa hồng trên web | MANUAL ONLY | Người vận hành thao tác thủ công trên web rồi nhập vào ứng dụng. |
| Nhập tay URL sản phẩm thật (Shopee, TikTok Shop, Lazada), giữ trường thiếu là `null` & chặn URL/số sai | VERIFIED | T01 §2, §9 (`IAffiliateProvider` / `ManualAffiliate`). Đã kiểm chứng qua `T01.exe import` với URL Shopee thật, TikTok Shop thật và ca lỗi. |
| Ràng buộc thư mục ảnh theo ID sản phẩm (`source.json` được duyệt hoặc ảnh minh họa AI có nhãn) | VERIFIED | T01 §2, §6, §9 (`ProductMedia`). Từ chối ảnh sai sản phẩm hoặc chưa có `ApprovedForUse = true`. |
| Quảng bá công khai và hưởng hoa hồng từ đơn hàng bên thứ ba | BLOCKED | Chưa có xác nhận điều khoản từ `vyto.muasam.pro` và sàn áp dụng; giao dịch tự mua không chứng minh quyền này. |
| Tạo click giả, đơn giả, mua hàng tự động hoặc tự rút tiền | UNSUPPORTED | Ngoài phạm vi và bị cấm bởi chính sách dự án. |

## Threads (Official Threads API)

| Thao tác | Trạng thái | Căn cứ và giới hạn |
|---|---|---|
| Adapter giao thức OAuth, lưu token DPAPI, kiểm tra danh tính, hết hạn/mã 190, xuất bản 2 bước (text + `link_attachment`), kiểm tra hạn mức, chặn trùng & khóa `NEEDS-RECONCILIATION` | VERIFIED | T01 §3, §9 (`ThreadsLogin`, `ThreadsClient`, `Publication`). Kiểm chứng bằng HTTP giả lập và kho DPAPI thật trong `T01.Tests`. |
| OAuth thật & lấy thông tin tài khoản Threads (`threads-auth`, `threads-status`) | REQUIRES PERMISSION | T01 §3. `T01.exe threads-status` báo `NotConnected`. Cần Meta App (Threads use case), Redirect HTTPS và tài khoản Threads Tester. |
| Đăng bài thật (chữ / link) và lấy Post ID thật trên Threads | BLOCKED | Cần hoàn tất cấp quyền `threads_basic`, `threads_content_publish` và duyệt thao tác thật; T01 CLI cố ý không gọi `Publication.SendAsync` và chỉ chạy **DRY RUN**. |
| Duyệt bản nháp cục bộ (DRY RUN) kèm SHA-256 văn bản và ảnh | VERIFIED | T01 §6 (`T01.exe review`, `docs/T01-THREADS.html`). Đổi văn bản hoặc ảnh tự reset trạng thái về `PENDING`. |
| Tìm kiếm theo từ khóa (`threads_keyword_search`) | REQUIRES PERMISSION | Standard Access chỉ tìm bài của chính người dùng; tìm công khai cần App Review / Advanced Access (2.200 truy vấn có kết quả / 24h trượt). |
| Đọc, quản lý và gửi phản hồi (`threads_read_replies`, `threads_manage_replies`, `reply_to_id`) | REQUIRES PERMISSION | Giới hạn 1.000 phản hồi / 24h trượt; bắt buộc duyệt từng phản hồi trước khi gửi. |
| Insights (`threads_manage_insights`) | SUPPORTED BUT NOT TESTED | Tài liệu chính thức hỗ trợ; chưa triển khai adapter trong T01. |
| Gửi bình luận/trả lời hàng loạt ngoài ngữ cảnh | UNSUPPORTED | Bị cấm trong thiết kế. |

## Facebook Pages (Meta Graph API v27.0)

| Thao tác | Trạng thái | Căn cứ và giới hạn |
|---|---|---|
| Adapter giao thức duyệt `/me/accounts`, kiểm tra task `CREATE_CONTENT`, lưu Page Token DPAPI, đăng `/{page-id}/feed` (text + link), chặn trùng & khóa `NEEDS-RECONCILIATION` | VERIFIED | T01 §4, §9 (`FacebookClient`, `Publication`). Kiểm chứng bằng HTTP giả lập và kho DPAPI thật trong `T01.Tests`. |
| OAuth thật, chọn Page thử được quản lý & lấy Page Token (`facebook-page`, `facebook-status`) | REQUIRES PERMISSION | T01 §4. `T01.exe facebook-status` báo `NotConnected`. Cần Meta App, quyền `pages_show_list`, `pages_read_engagement`, `pages_manage_posts` và Page có task `CREATE_CONTENT`. |
| Đăng bài thật (chữ / link) lên Facebook Page và lấy Post ID thật | BLOCKED | Chưa có Meta App và Page thử được cấp quyền; T01 CLI chưa mở đường đăng thật. |
| Lên lịch bài đăng Page (`published=false`, `scheduled_publish_time`) | SUPPORTED BUT NOT TESTED | Tài liệu Graph API hỗ trợ; ngoài phạm vi prototype T01. |
| Đọc bình luận và trả lời thay mặt Page quản lý | REQUIRES PERMISSION | Cần `pages_read_engagement`, `pages_read_user_content`, `pages_manage_engagement` và duyệt từng phản hồi. |
| Chỉ số Page và bài đăng (Insights) | SUPPORTED BUT NOT TESTED | Cần `read_insights`, `pages_read_engagement` và task `ANALYZE` (lưu ý chuyển dịch metric mới trên Graph API v27.0). |
| Quét feed cá nhân, đăng lên trang cá nhân hoặc Group bất kỳ, bình luận hàng loạt | UNSUPPORTED | Không được Pages API hỗ trợ và bị cấm trong thiết kế. |

## Opportunity Engine

| Thao tác | Trạng thái | Căn cứ và giới hạn |
|---|---|---|
| Phân loại nhu cầu (`shopping` / `other`), ghép sản phẩm thật & soạn nháp trả lời cần duyệt từ nguồn tự soạn (`IOpportunitySource`) | VERIFIED | T01 §5, §7, §9 (`Examples`, `Drafts`). Không gửi dữ liệu cá nhân bên thứ ba lên Gemini Free Tier. |
| Thu thập thảo luận thật từ Threads / bình luận Page quản lý | REQUIRES PERMISSION | Phụ thuộc App Review / quyền API tương ứng ở mục Threads và Facebook Pages. |
| Thu thập trái phép (scraping), vượt CAPTCHA, né giới hạn tài khoản | UNSUPPORTED | Bị cấm tuyệt đối. |
