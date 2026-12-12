# Ma trận tích hợp · T00

Ngày kiểm tra 12/12/2026. E1–E7 là bằng chứng trong [báo cáo T00](T00-REPORT.md). VERIFIED chỉ áp dụng cho thao tác trong dòng tương ứng. Các dòng về tài liệu Meta mô tả khả năng của nền tảng, chưa cấp quyền cho ứng dụng này.

## Gemini và tài khoản

| Thao tác | Trạng thái | Căn cứ và giới hạn |
|---|---|---|
| Kiểm tra gói, RPM, TPM, RPD JcoolAff | VERIFIED | E2. Đọc [Rate Limit](https://aistudio.google.com/rate-limit) đúng dự án ở Free tier. |
| Test Connection và tìm model | VERIFIED | E3. [ListModels](https://aistudio.google.com/api-reference/models/list-models) trả 9 ứng viên sau lọc. Phân trang được thử riêng bằng HTTP giả ở E5. |
| Thử JSON, đếm token, chọn model | VERIFIED | E3–E4. [countTokens](https://aistudio.google.com/api-reference/tokens/count-tokens) và [generateContent](https://aistudio.google.com/api-reference/generate-content/generate-content) chạy trên 3.5 Flash-Lite. Không suy ra mọi ứng viên đều miễn phí. |
| Phân tích, ý định, ghép hàng và viết bản nháp kèm disclosure | VERIFIED | E4. Một ca tiếng Việt với hai sản phẩm giả. Không đo độ chính xác trên dữ liệu thật. |
| Khôi phục DPAPI, lưu hạn mức, cache qua tiến trình | VERIFIED | E3–E5. Tên model và bộ đếm phục hồi được. Chạy lại không làm tăng HTTP hoặc token. |
| HTTP 429, hết ngày, lỗi tạm thời, hủy tác vụ | VERIFIED | E5. Chỉ kiểm thử HTTP mô phỏng và đồng hồ thử. Không cố làm cạn quota thật. |
| Khôi phục, hết hạn, thu hồi phiên OAuth mô phỏng | VERIFIED | E5. Authority giả và DPAPI thật. OAuth sản xuất còn cần quyền. |
| Dùng OAuth thật, hủy quyền từ xa trên Meta | REQUIRES PERMISSION | Cần ứng dụng, redirect, tài khoản thử, phạm vi và cách trao đổi token hợp lệ. |
| Thu hồi API key Google | MANUAL ONLY | Xóa tại [AI Studio](https://aistudio.google.com/api-keys) sau khi chuyển khóa. Logout của T00 chỉ xóa bản cục bộ. |
| OpenAI-compatible, Ollama | BLOCKED | Chưa có adapter. Giữ IAIProvider để bổ sung khi cần. |
| Tự nâng billing hoặc đổi key để vượt hạn mức | UNSUPPORTED | Loại khỏi thiết kế. |

## muasam.pro

| Thao tác | Trạng thái | Căn cứ và giới hạn |
|---|---|---|
| Xem giao diện dán một hoặc nhiều URL | VERIFIED | E6. [Trang Vy Tô](https://vyto.muasam.pro/) có nút chuyển đổi và hướng dẫn mỗi dòng một URL. Không thử gửi. |
| Đổi link đơn hoặc theo lô, lấy link rút gọn | MANUAL ONLY | Người vận hành thực hiện trên web. Chưa kiểm tra kết quả chuyển đổi trong T00. |
| Nhập thủ công URL, tên, ước tính vào bộ nhớ | VERIFIED | E7. Kiểm tra định dạng và số, dùng dữ liệu giả. Không xác thực tracking hoặc doanh thu. |
| Tên, ảnh, hoa hồng dự kiến từ nhà cung cấp | MANUAL ONLY | Người vận hành đã mô tả giao diện. Chưa có hợp đồng lấy dữ liệu tự động hay quyền dùng lại ảnh. |
| API chính thức, đồng bộ click, đơn, hoa hồng, sub-ID chiến dịch | BLOCKED | Chưa tìm được tài liệu công khai đủ xác nhận endpoint, quyền, quota, trường dữ liệu hoặc attribution. |
| Chuyển tự động bằng trình duyệt hoặc API | REQUIRES PERMISSION | Cần nhà cung cấp xác nhận phương thức được phép. Không khai thác API nội bộ. |
| Quảng bá công khai, tiền từ đơn của người khác | BLOCKED | Cần điều khoản áp dụng cho từng sàn và tài khoản này. Giao dịch tự mua và rút tiền không chứng minh quyền hưởng hoa hồng trên đơn bên thứ ba. |
| Tự động rút tiền | UNSUPPORTED | Ngoài phạm vi sản phẩm. |

## Facebook Pages

| Thao tác | Trạng thái | Căn cứ và giới hạn |
|---|---|---|
| Facebook Login, liệt kê Page | REQUIRES PERMISSION | [User token, Page token](https://developers.facebook.com/docs/facebook-login/guides/access-tokens/) và [quyền](https://developers.facebook.com/docs/permissions/). Dùng pages_show_list, /me/accounts, kiểm tra tasks của Page. |
| Đăng chữ hoặc link, ảnh | SUPPORTED BUT NOT TESTED | [Pages Posts](https://developers.facebook.com/docs/pages-api/posts/). POST /{page-id}/feed với message, link hoặc /photos với ảnh có quyền. Cần Page token, quyền tạo nội dung, pages_manage_posts và các phụ thuộc như pages_read_engagement. |
| Lên lịch bài feed | SUPPORTED BUT NOT TESTED | [Lên lịch](https://developers.facebook.com/docs/pages-api/posts/). published=false, scheduled_publish_time trong khoảng 10 phút đến 30 ngày theo tài liệu đã đọc. Không lên lịch trùng ở máy và Page. |
| Đọc bình luận, trả lời thay mặt Page | REQUIRES PERMISSION | [Feed](https://developers.facebook.com/docs/graph-api/reference/page/feed/) và [danh mục quyền](https://developers.facebook.com/docs/permissions/). Kiểm tra pages_read_engagement, pages_read_user_content, pages_manage_engagement và nhiệm vụ được giao. Duyệt từng phản hồi. |
| Chỉ số Page và bài đăng | SUPPORTED BUT NOT TESTED | [Insights](https://developers.facebook.com/docs/insights/get-started). read_insights, pages_read_engagement và task ANALYZE. Đọc metric còn hỗ trợ trên đối tượng được cấp quyền. |
| Quét feed cá nhân, đăng thay tài khoản cá nhân bất kỳ, bình luận hàng loạt | UNSUPPORTED | Không có luồng hợp lệ trong phạm vi Pages đã chọn. |

Cần đối chiếu phiên bản Graph và quyền thực cấp trước mỗi thử nghiệm. Kiểm tra [App Review](https://developers.facebook.com/docs/development/release/tech-providers/) khi mở rộng khỏi vai trò thử và [rate limiting](https://developers.facebook.com/docs/graph-api/overview/rate-limiting/) theo ngữ cảnh app/Page. Khi bị giới hạn, đọc tín hiệu sử dụng và hoãn công việc.

## Threads

| Thao tác | Trạng thái | Căn cứ và giới hạn |
|---|---|---|
| OAuth cho hồ sơ được chọn | REQUIRES PERMISSION | [Cửa sổ cấp quyền](https://developers.facebook.com/docs/threads/get-started/get-access-tokens-and-permissions/). threads_basic, state, redirect khớp, đổi code và quản lý hạn token. |
| Đăng chữ, ảnh, link | SUPPORTED BUT NOT TESTED | [Publishing](https://developers.facebook.com/docs/threads/posts/), [tham số](https://developers.facebook.com/documentation/threads/reference/publishing). threads_content_publish. Tạo container /threads, đợi sẵn sàng, /threads_publish. Dùng link_attachment hoặc URL trong text. Ảnh phải có URL mà Meta truy cập được. Chỉ tester tới khi duyệt Advanced Access phù hợp. |
| Khám phá theo từ khóa hoặc chủ đề | REQUIRES PERMISSION | [Keyword Search](https://developers.facebook.com/docs/threads/keyword-search/) và [quyền cho business app](https://developers.facebook.com/docs/permissions/). threads_keyword_search, chưa duyệt chỉ tìm bài của chính người dùng. Sau duyệt mới tìm công khai, không tự động được phép khai thác để quảng bá. |
| Đọc, quản lý và gửi phản hồi | REQUIRES PERMISSION | [Scopes](https://www.postman.com/meta/threads/documentation/dht3nzz/threads-api), [quản lý](https://developers.facebook.com/docs/threads/reply-management/) và [reply_to_id](https://developers.facebook.com/documentation/threads/reference/publishing). Tùy thao tác cần threads_read_replies, threads_manage_replies và threads_content_publish. Phân biệt ẩn phản hồi trên bài của mình với đăng trả lời. Kiểm quyền mục tiêu trước khi duyệt. |
| Insights | SUPPORTED BUT NOT TESTED | [Threads Insights](https://developers.facebook.com/documentation/threads/insights). threads_manage_insights và threads_basic cho metric hợp lệ của hồ sơ hoặc bài. |
| Đăng trả lời hàng loạt ngoài ngữ cảnh | UNSUPPORTED | Không có tác vụ tự động tương tác hàng loạt. |

[Hạn mức Threads](https://developers.facebook.com/docs/threads/rate-limits/) tại ngày tra cứu là 250 bài và 1.000 phản hồi theo cửa sổ trượt 24 giờ. Đọc threads_publishing_limit và cấu hình trả về trước khi gửi. [Keyword Search](https://developers.facebook.com/docs/threads/keyword-search/) có giới hạn riêng 2.200 truy vấn có kết quả cho mỗi người dùng trong 24 giờ trượt, dùng chung giữa các app. Đây là trần kỹ thuật. Cần xem lại quyền sử dụng nội dung, đối tượng được phép và giới hạn thực tế của tài khoản.
