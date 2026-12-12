# T01 · Báo cáo Integration Prototype

**12/12/2026 · Jcool Affiliate Factory · Dừng ở T01**

T01 hoàn thiện prototype tích hợp cho một người vận hành Windows (.NET 10), giữ nguyên nền tảng Gemini T00, định nghĩa các hợp đồng tích hợp tối thiểu, kiểm chứng giao thức Threads và Facebook Pages (Graph API v27.0) bằng kiểm thử tự động, kiểm chứng nhập tay sản phẩm thật (Shopee và TikTok Shop), xác thực bản nháp tiếng Việt kèm ảnh minh họa ràng buộc theo sản phẩm và quy trình duyệt **DRY RUN**. **Chưa thực hiện đăng bài thật lên Threads/Facebook do chưa có Meta App và token thử nghiệm; chưa xác nhận được API chính thức, quyền tự động hóa hay quyền hưởng hoa hồng bên thứ ba của `vyto.muasam.pro`. T02 chưa bắt đầu.**

- Xem thêm: [Ma trận tích hợp](INTEGRATION-MATRIX.md) · [Kiến trúc](ARCHITECTURE.md) · [Lộ trình](TASKS.md) · [Báo cáo T00](T00-REPORT.md) · [Bản xem trước Threads (Dry run)](T01-THREADS.html)

---

## 1. Bảo toàn T00 và bảo mật thông tin xác thực

### 1.1 Tái sử dụng T00

[T01.csproj](../prototypes/T01/T01.csproj) tham chiếu trực tiếp [T00.csproj](../prototypes/T00/T00.csproj) mà không viết lại các thành phần đang hoạt động:

- Giữ nguyên `IAIProvider`, `AiEngine`, `GeminiProvider`, structured JSON generation, bộ nhớ đệm 30 phút (SHA-256), bộ đếm quota theo ngày Pacific, xử lý HTTP 429/retry/backoff và dynamic model discovery (`ListModels`).
- Tách lớp dùng chung `ProtectedStore<T>` từ [LocalState.cs](../prototypes/T00/LocalState.cs) để T00 và T01 cùng dùng cơ chế khóa tệp độc quyền, mã hóa Windows DPAPI `CurrentUser`, xóa bộ nhớ đệm giải mã (`CryptographicOperations.ZeroMemory`) và ghi thay thế nguyên tử. Tệp kho T00 (`%LOCALAPPDATA%\JcoolAffiliateFactory\T00\state.dpapi`) giữ nguyên đường dẫn và định dạng.
- Bổ sung nhận diện lỗi khóa bị từ chối (`API_KEY_INVALID`, `API_KEY_EXPIRED`, `API_KEY_REVOKED`) trong [GeminiProvider.cs](../prototypes/T00/GeminiProvider.cs) với thông điệp cố định, không phản chiếu nội dung lỗi từ máy chủ.
- Khóa trần thử nghiệm nội bộ tại `Drafts.GenerateAsync` (`<= 20` lượt tạo và `<= 50.000` token/ngày). Không bật thanh toán trả phí (billing).

### 1.2 Bảo mật thông tin xác thực và xoay khóa Gemini

- **Thay khóa Gemini cũ đã xuất hiện trong hội thoại trước T00:** Người vận hành cần tạo khóa mới tại [Google AI Studio](https://aistudio.google.com/api-keys), chạy `T00.exe key` để nhập qua ô ẩn (`Console.ReadKey(intercept: true)`), xác minh bằng `T00.exe test` và `T00.exe setup`, sau đó **thu hồi thủ công khóa cũ** trên AI Studio và kiểm tra usage theo [hướng dẫn ứng phó rò rỉ khóa của Google](https://ai.google.dev/gemini-api/docs/api-key#leak-response).
- **Kho T01 riêng:** Lưu tại `%LOCALAPPDATA%\JcoolAffiliateFactory\T01\state.dpapi` (ngoài Git, mã hóa DPAPI `CurrentUser`). CLI từ chối đọc bí mật nếu stdin/stdout bị chuyển hướng (`RequireTerminal()`), không nhận khóa/token qua tham số dòng lệnh, không lưu Threads App Secret, URL callback hay Facebook User Token.
- **Vệ sinh Git:** [.gitignore](../.gitignore) áp dụng danh sách cho phép tường minh (allowlist) và chặn `**/.env*`, `**/*.dpapi`, `**/*.log`, `**/*.local.*`, `**/secrets.*`, `**/User Data/`, `**/profiles/`, `**/playwright-report/`, `**/bin/`, `**/obj/`.

---

## 2. Khảo sát và thử nghiệm Muasam.pro (`https://vyto.muasam.pro`)

### 2.1 Thứ tự ưu tiên và kết luận khả thi

1. **API chính thức:** **`BLOCKED`** — Tìm kiếm công khai không ghi nhận tài liệu REST API chính thức, cơ chế xác thực API, hạn mức hoặc hợp đồng dữ liệu công khai cho `vyto.muasam.pro`. Không dò tìm hay khai thác API nội bộ.
2. **Tự động hóa trình duyệt được cấp phép (Microsoft Playwright):** **`REQUIRES PERMISSION`** — Chưa có xác nhận bằng văn bản hoặc điều khoản công khai cho phép tự động đăng nhập/chuyển link bằng Playwright trên `vyto.muasam.pro`. Theo chính sách tuân thủ, chưa triển khai kịch bản Playwright chạy trên site thật, không tạo click giả, đơn hàng giả hay giao dịch tự động.
3. **Phương án dự phòng nhập tay (`ManualAffiliate`):** **`VERIFIED`** — Triển khai trong [Products.cs](../prototypes/T01/Products.cs) (`IAffiliateProvider`) và kiểm chứng qua `T01.exe import` lẫn `T01.Tests`.

### 2.2 Đối chiếu từng năng lực trên Muasam.pro

| Năng lực yêu cầu | Trạng thái | Kết quả và bằng chứng |
|---|---|---|
| Trạng thái xác thực trên `vyto.muasam.pro` | `BLOCKED` | Không có API chính thức hay quyền tự động hóa để kiểm tra phiên từ ứng dụng. |
| Khôi phục phiên đăng nhập `vyto.muasam.pro` | `BLOCKED` | Chỉ duy trì thủ công trên trình duyệt của người vận hành (`MANUAL ONLY` trên web); không trích xuất cookie/hồ sơ trình duyệt. |
| Nhập URL sản phẩm (Shopee, TikTok Shop, Lazada) | `VERIFIED` | `ManualAffiliate.Import` xác thực URL HTTPS, tên miền chuẩn và định dạng đường dẫn sản phẩm; kiểm chứng trên URL Shopee thật và TikTok Shop thật. |
| Chuyển đổi link tiếp thị liên kết | `MANUAL ONLY` | Người vận hành chuyển link trên web `vyto.muasam.pro` rồi dán kết quả; `ManualAffiliate` kiểm tra URL đã chuyển phải là HTTPS hợp lệ và khác URL gốc. |
| Lấy tiêu đề sản phẩm | `MANUAL ONLY` | Không lấy tự động từ `vyto.muasam.pro`; nhập tay được chuẩn hóa và giữ `null` (chưa rõ) khi bỏ trống. |
| Lấy ảnh sản phẩm | `MANUAL ONLY` | Không tự tải ảnh từ sàn/nhà cung cấp khi chưa có quyền dùng lại. [ProductMedia.cs](../prototypes/T01/ProductMedia.cs) chỉ chấp nhận thư mục ảnh có `source.json` với `ApprovedForUse = true` khớp đúng ID sản phẩm, hoặc dùng bộ minh họa AI gắn nhãn rõ ràng. |
| Phần trăm hoa hồng (%) | `MANUAL ONLY` | Nhập tay tùy chọn; xác thực cục bộ trong khoảng `0..100`, để trống là chưa rõ. |
| Hoa hồng ước tính (VND) | `MANUAL ONLY` | Nhập tay tùy chọn; xác thực cục bộ `>= 0`, tách biệt hoàn toàn với doanh thu đã xác nhận. |
| URL sau chuyển đổi | `MANUAL ONLY` | Nhập tay tùy chọn; xác thực HTTPS hợp lệ, không loopback, không userinfo, khác URL gốc. |
| Xử lý URL không hợp lệ | `VERIFIED` | Từ chối miền giả mạo (`shopee.vn.evil.test`), URL tìm kiếm (`/search`), `file:///`, HTTP thường, đường dẫn TikTok sai, URL đích trùng URL gốc, `% > 100`, tiền âm. |
| Xử lý phiên hết hạn | `BLOCKED` | Chưa kiểm chứng trực tiếp trên `vyto.muasam.pro` vì chưa được phép tự động hóa; cơ chế phát hiện phiên hết hạn đã kiểm chứng trên lớp lưu trữ phiên cục bộ (`T00.Tests` & `T01.Tests`). |
| **Quảng bá affiliate công khai & hoa hồng từ đơn người khác** | **`BLOCKED`** | **Chưa xác nhận.** Việc tự mua và rút tiền cá nhân không chứng minh điều khoản cho phép phân phối link công khai hay ghi nhận hoa hồng từ bên thứ ba cho Shopee/TikTok Shop trên `vyto.muasam.pro`. |

### 2.3 Bằng chứng kiểm thử CLI nhập tay với sản phẩm thật

Chạy `T01.exe import` ngày 12/12/2026:

- **Shopee thật** (`shopee.vn/...Inochi...i.315371027.9960132690`, chỉ nhập tên):
  `MANUAL ONLY | shopee.vn | tên đã nhập | ảnh chưa rõ | URL chuyển chưa rõ | % chưa rõ | VND chưa rõ`
- **TikTok Shop thật** (`shop.tiktok.com/us/pdp/tune-500ml.../1732524914428318636`, kèm URL chuyển giả định `example.invalid`, 5.5%, 12.500 VND):
  `MANUAL ONLY | shop.tiktok.com | tên đã nhập | ảnh chưa rõ | URL chuyển đã nhập | % đã nhập | VND đã nhập`
- **URL không hợp lệ** (`https://shopee.vn/search?q=invalid`):
  `Dữ liệu hoặc bản nháp không đạt kiểm tra. Không đăng.`

---

## 3. Prototype tích hợp Threads (Official Threads API)

### 3.1 Phạm vi đã triển khai trong [Meta.cs](../prototypes/T01/Meta.cs)

- `ThreadsLogin`: Sinh URL OAuth chuẩn `https://threads.com/oauth/authorize` với `state` ngẫu nhiên 256-bit, phạm vi tối thiểu `threads_basic,threads_content_publish`, kiểm tra khớp tuyệt đối `redirect_uri` HTTPS và `state`, chỉ cho phép đổi `code` một lần trong 10 phút qua `POST https://graph.threads.com/oauth/access_token`.
- `ThreadsClient` (`ISocialPublisher`):
  - Lưu token mã hóa DPAPI thông qua `ICredentialStore` (`SocialStore`), chỉ ghi sau khi xác minh danh tính `GET v1.0/me?fields=id,username` khớp `user_id`.
  - Chặn redirect tự động, không truyền token qua query string (chỉ dùng `Authorization: Bearer`), phát hiện hết hạn cục bộ và lỗi máy chủ (`HTTP 401`, mã Meta `190` → `MetaIssue.Expired`).
  - Xuất bản 2 bước chuẩn Threads API: kiểm tra `GET v1.0/me/threads_publishing_limit?fields=quota_usage,config`, tạo media container `POST v1.0/me/threads` (`media_type=TEXT`, hỗ trợ `link_attachment`), chờ 30 giây, kiểm tra trạng thái `FINISHED` trước khi gọi `POST v1.0/me/threads_publish` và trả về **Post ID cuối cùng** (không nhầm với container ID).
  - CLI `T01.exe` cố ý chỉ mở các lệnh kiểm tra kết nối (`threads-auth`, `threads-status`, `threads-logout`), **không mở đường gọi `Publication.SendAsync`** trong T01 để ngăn đăng nhầm khi chưa hoàn tất duyệt và cấp quyền.

### 3.2 Trạng thái kiểm chứng và Blocker thật

- **Kiểm thử giao thức (giả lập HTTP + DPAPI thật):** **`VERIFIED`** trong [IntegrationTests.cs](../prototypes/T01.Tests/IntegrationTests.cs) (OAuth callback/state, đổi code 1 lần, lưu DPAPI, token hết hạn/mã 190, đăng chữ và đăng kèm `link_attachment`, kiểm tra hạn mức, container chưa `FINISHED`, chặn đăng trùng).
- **Kết nối thật trên máy:** Chạy `T01.exe threads-status` trả `Meta | NotConnected | chưa xác nhận kết nối.`
- **Trạng thái tích hợp thật:** **`REQUIRES PERMISSION` / `BLOCKED`** — Chưa có Meta Developer App, Redirect URI HTTPS hợp lệ và tài khoản Threads Tester được cấp quyền nên **chưa thể thực hiện OAuth thật hoặc đăng bài thật**.

### 3.3 Hướng dẫn thiết lập Meta App cho Threads (để kiểm chứng thật)

1. Tạo Meta App tại [Meta for Developers](https://developers.facebook.com/apps/), chọn use case **Access the Threads API**.
2. Trong mục **Use cases → Customize → Permissions**, thêm `threads_basic` và `threads_content_publish`.
3. Trong **Settings**, cấu hình **Redirect Callback URLs** bằng URL HTTPS mà người vận hành kiểm soát (trùng khớp tuyệt đối khi chạy `threads-auth`).
4. Trong **App Roles → Roles → Threads Testers**, mời tài khoản Threads thử nghiệm; đăng nhập tài khoản đó trên ứng dụng Threads → *Settings → Account → Website permissions → Invitations* để chấp nhận lời mời.
5. Chạy `T01.exe threads-auth` từ cửa sổ PowerShell tương tác (không redirect I/O), nhập App ID, Redirect HTTPS, mở URL OAuth trên trình duyệt, đăng nhập thủ công, dán URL callback và App Secret tại ô ẩn (App Secret không được lưu xuống ổ đĩa).
6. Xác minh lại bằng `T01.exe threads-status` (chỉ đọc). Hạn mức kỹ thuật theo tài liệu Meta: 250 bài đăng và 1.000 phản hồi trong cửa sổ trượt 24 giờ. Để sử dụng ngoài nhóm Tester/Developer, cần trải qua **App Review** để xin Advanced Access (và hoàn tất Business Verification nếu áp dụng).

---

## 4. Prototype tích hợp Facebook Pages (Meta Graph API v27.0)

### 4.1 Phạm vi đã triển khai trong [Meta.cs](../prototypes/T01/Meta.cs)

- `FacebookClient` (`ISocialPublisher`) dùng endpoint chính thức `https://graph.facebook.com/v27.0/` (phiên bản Graph API hiện hành phát hành tháng 11/2026):
  - `SelectPageAsync`: Nhận User Access Token ngắn hạn do người vận hành lấy qua Meta OAuth / Graph API Explorer, duyệt `GET v27.0/me/accounts?fields=id,name,access_token,tasks&limit=50` bằng cursor `after` (tuyệt đối không đi theo URL `paging.next` có thể chứa token), xác minh quyền `CREATE_CONTENT` hoặc `PROFILE_PLUS_CREATE_CONTENT`, xác thực Page qua `GET v27.0/me?fields=id,name` rồi chỉ lưu **Page Access Token** vào DPAPI (không lưu User Token).
  - `PublishAsync`: Gửi `POST v27.0/{page-id}/feed` với `message` và tùy chọn `link`, trả về Post ID dạng `{page_id}_{post_id}`.
- **Hồ sơ cá nhân và Group bất kỳ:** **`UNSUPPORTED`** — Không xây dựng luồng tự động hóa đăng bài lên trang cá nhân hoặc hội nhóm vì Pages API không hỗ trợ.

### 4.2 Trạng thái kiểm chứng và Blocker thật

- **Kiểm thử giao thức (giả lập HTTP + DPAPI thật):** **`VERIFIED`** trong `T01.Tests` (phân trang `me/accounts`, dùng Page Token thay vì User Token, từ chối User Token hết hạn, từ chối Page thiếu `CREATE_CONTENT`, báo `NoPage` khi không tìm thấy Page, đăng text + link, chặn trùng và khóa `NEEDS-RECONCILIATION` qua lần khởi động lại sau HTTP 429).
- **Kết nối thật trên máy:** Chạy `T01.exe facebook-status` trả `Meta | NotConnected | chưa xác nhận kết nối.`
- **Trạng thái tích hợp thật:** **`REQUIRES PERMISSION` / `BLOCKED`** — Chưa có Meta App và Facebook Page thử nghiệm được cấp quyền nên **chưa thực hiện OAuth/đăng bài thật**.

### 4.3 Hướng dẫn thiết lập Facebook Pages API

1. Tạo hoặc mở Meta App có tính năng **Manage everything on your Page** (Facebook Login for Business / Graph API Explorer cho vai trò Developer/Tester).
2. Cấp các quyền `pages_show_list`, `pages_read_engagement`, `pages_manage_posts` cho tài khoản quản trị Page thử nghiệm có tác vụ `CREATE_CONTENT`.
3. Lấy User Token ngắn hạn tại Graph API Explorer, chạy `T01.exe facebook-page`, nhập ID Page thử, thời hạn còn lại (tối đa 60 phút) và dán User Token ở ô ẩn.
4. Kiểm tra lại bằng `T01.exe facebook-status`. Để mở rộng ngoài vai trò Developer/Tester, Meta yêu cầu **App Review** và **Business Verification**.

---

## 5. Kiểm chứng AI với sản phẩm thật

### 5.1 Tập sản phẩm thật được chuẩn bị

[Products.cs](../prototypes/T01/Products.cs) và [Fashion.cs](../prototypes/T01/Fashion.cs) sử dụng các bản ghi sản phẩm công khai (không chứa tracking/ref), chỉ đưa tiêu đề đã kiểm duyệt vào prompt — không gửi URL affiliate hay ước tính hoa hồng cho Gemini:

| STT | Danh mục | Sàn | Tiêu đề đã rà soát | Trường chưa biết giữ `null` |
|---|---|---|---|---|
| 1 | Phụ kiện nhà cửa | Shopee VN | `móc treo quần áo Inochi` | URL chuyển, ảnh gốc, %, VND |
| 2 | Phụ kiện công nghệ | Shopee VN | `chuột không dây Logitech M331` | URL chuyển, ảnh gốc, %, VND |
| 3 | Đời sống | TikTok Shop | `bình nước Tune 500 ml bằng thép không gỉ` | URL chuyển, ảnh gốc, %, VND |
| 4 | Thời trang (thử nghiệm Threads) | Shopee VN | `quần jean trắng lưng cao ống suông rộng` | URL chuyển, ảnh gốc, %, VND |

### 5.2 Bằng chứng Gemini thật và bộ đếm thực tế

Trên máy vận hành ngày `2026-12-12 PT`, kho T00 (`gemini-3.5-flash-lite`, giới hạn `20` lượt / `50.000` token/ngày) ghi nhận bước nhảy từ cuối T00 sang T01:

| Mốc (`2026-12-12 PT`) | HTTP lũy kế | Lượt tạo (`generations`) | Input tokens | Output tokens | Tổng token | Dự phòng | Cache hits |
|---|---:|---:|---:|---:|---:|---:|---:|
| Kết thúc T00 (`docs/T00-REPORT.md`) | 11 | 5 | 605 | 555 | 1.160 | 523 | 3 |
| Trạng thái đầu phiên hoàn tất T01 (sau các lần chạy T01 trước đó) | 25 | 10 | 2.901 | 1.999 | 4.900 | 523 | 4 |
| Sau khi chạy lại `T01.exe fashion` (cache hit) + kiểm chứng retry tạm thời | 34 | 10 | 2.901 | 1.999 | 4.900 | 523 | 5 |

- **Kết quả Gemini thật đã quan sát và xác thực trực tiếp (`T01.exe fashion`, phục vụ từ cache DPAPI trong 30 phút với 0 HTTP mới, xác thực qua `Fashion.Validate`):**
  - **Threads:**
    `mấy bà có nguyên tủ áo basic mà sáng nào cũng “mặc gì giờ” không 😭`
    `cùng một chiếc jean trắng ống suông, thử áo vàng bơ đi cà phê, sơ mi sọc xanh đi làm, tối đổi sang áo đen là có 3 set rồi á. mấy bà chấm set mấy?`
  - **Facebook:** `Một chiếc quần jean trắng ống suông, ba cách phối. Bạn thích áo vàng bơ, sơ mi sọc xanh hay áo thun đen?`
  - **Giới thiệu:** `Gợi ý phối đồ với quần jean trắng lưng cao ống suông rộng.`
  - **Disclosure:** `Link tiếp thị liên kết. Mình có thể nhận hoa hồng nếu bạn mua qua link.`
  - **Phản hồi cần duyệt:** `Nếu thích quần suông thì bạn thử xem mẫu jean trắng lưng cao này nha. Bạn hay phối với áo thun hay sơ mi?`
  - **Bộ ảnh đi kèm:** `shopee-vn-1564590253-27989187101 | 3 ảnh | minh họa AI, chưa xác minh ngoại hình hàng thật`
- **Ghi nhận trung thực về lần chạy lại trực tiếp `T01.exe dry-run` (bộ 3 sản phẩm) trong phiên hoàn tất này:**
  - Bộ 3 sản phẩm (`Catalog.Products` + câu hỏi thứ 4 không mua sắm) đã có đầy đủ `Drafts.Request` và `Drafts.Validate`, và kiểm thử tự động trong `T01.Tests` xác nhận phân loại 3 câu `shopping` khớp đúng ID `1..3`, lọc câu 4 thành `other`, tạo đủ 5 phần nội dung (Threads, Facebook, Giới thiệu, Disclosure, Phản hồi) và chặn mọi tuyên bố bịa đặt.
  - Khi chạy trực tiếp `T01.exe dry-run` và `T00.exe test` trong khung giờ `08:33Z–08:35Z` ngày 12/12/2026 để lấy lại stdout mới của bộ 3 sản phẩm, yêu cầu mạng tới Gemini gặp `Temporary failure` (lỗi mạng/tạm thời). Cơ chế retry và tạm dừng (`RetryAt`) đã hoạt động chính xác: không tiêu thụ thêm `generations` (giữ ở `10/20`) hay `tokens` (giữ ở `4.900/50.000`), và từ chối gọi mạng trong thời gian tạm dừng. Vì vậy báo cáo chỉ trích nguyên văn kết quả Gemini thật đã quan sát được từ `T01.exe fashion`; người vận hành có thể chạy lại `T01.exe dry-run` khi đường truyền ổn định để xem trực tiếp bản sinh mới cho cả 3 sản phẩm.

### 5.3 Kiểm soát chống bịa đặt (Anti-fabrication)

- Cả [Drafts.cs](../prototypes/T01/Drafts.cs) và [Fashion.cs](../prototypes/T01/Fashion.cs) khóa đầu ra Gemini theo JSON schema nghiêm ngặt (`additionalProperties: false`, enum câu khung đã rà soát, chèn tên sản phẩm `[SP]` cục bộ từ danh mục đã duyệt).
- Kiểm thử hồi quy trong `T01.Tests` xác minh từ chối hoàn toàn các nội dung bịa đặt: tính chính hãng (`chính hãng`), trải nghiệm mua hàng giả (`mình đã mua`), khuyến mãi (`giảm 50%`), tình trạng tồn kho (`có sẵn`), công dụng sức khỏe (`trị bệnh`), thông số không có căn cứ (`vải 100% cotton`) và ghép nhầm câu mở đầu giữa các sản phẩm.
- Mọi trường sản phẩm bị thiếu (URL chuyển, ảnh gốc, %, VND) đều giữ nguyên `null` / "chưa rõ" và không được suy diễn.

---

## 6. Kết quả End-to-End Prototype (DRY RUN)

Quy trình đầu-cuối đã chạy thực tế trên Windows:

`URL sản phẩm thật (Shopee / TikTok Shop)` → `Nhập tay & xác thực (ManualAffiliate)` → `Ràng buộc media theo ID sản phẩm (ProductMedia)` → `Sinh nội dung tiếng Việt có schema qua Gemini (AiEngine/GeminiProvider)` → `Lưu trạng thái chờ duyệt kèm SHA-256 (SocialStore)` → `Người vận hành kiểm tra & duyệt thử (T01.exe review)` → `Ghi nhật ký DRY RUN (không đăng thật)`.

- **Bản xem trước đã duyệt thử (lưu riêng):** [T01-THREADS.html](T01-THREADS.html) cùng [t01-outfits.png](t01-outfits.png). Trước khi gắn hash ảnh vào `DigestOf`, người vận hành đã duyệt `APPROVED-DRY-ONLY` lúc `2026-12-12 08:21:18Z` (SHA-256 `3D66C41E5791FB2204188990E57DBC62431FCB001A38C75ECE3F43446D116FD4`, không có Post ID, ô link để trống).
- **Xác minh vô hiệu hóa duyệt khi đổi media:** Khi chạy lại `T01.exe fashion` sau khi bổ sung [ProductMedia.cs](../prototypes/T01/ProductMedia.cs), hệ thống tách 3 khung hình minh họa cho `shopee-vn-1564590253-27989187101`, tính lại mã SHA-256 bao gồm cả ảnh (`CE62B9295AD8E1AECA1FB75510C93E609FA5F4C0AFC67367632F7B1F5ABD0CFF`) và tự động chuyển trạng thái về `PENDING` (`2026-12-12 08:35:10Z`), buộc duyệt lại.
- **Tách biệt rạch ròi Dry Run và Live Publish:** Nhãn `APPROVED-DRY-ONLY` không thể dùng để gửi bài thật. Lớp `Publication.SendAsync` yêu cầu xác nhận riêng cho từng lần gửi thật, kiểm tra khóa chống trùng SHA-256 theo `(kênh, target ID, văn bản chuẩn hóa, URL)` và chuyển sang `NEEDS-RECONCILIATION` nếu phát sinh lỗi sau khi gửi.

---

## 7. Đánh giá khả thi Opportunity Engine

| Kênh | Khả năng chính thức | Giới hạn & điều kiện tuân thủ | Trạng thái |
|---|---|---|---|
| **Threads — Tìm theo từ khóa** | `GET /keyword_search` (`threads_keyword_search`) | Standard Access chỉ tìm bài của chính người dùng; tìm bài công khai cần **App Review / Advanced Access**. Hạn mức 2.200 truy vấn có kết quả / 24h trượt cho mỗi người dùng (dùng chung giữa các app). Không tự động được phép dùng để spam quảng bá. | `REQUIRES PERMISSION` |
| **Threads — Đọc & trả lời** | `threads_read_replies`, `threads_manage_replies`, `threads_content_publish` (`reply_to_id`) | Giới hạn 1.000 phản hồi / 24h trượt. Mọi phản hồi đều phải có quyền mục tiêu và duyệt thủ công từng câu. | `REQUIRES PERMISSION` |
| **Facebook Pages — Bình luận trên Page quản lý** | `pages_read_engagement`, `pages_read_user_content`, `pages_manage_engagement` | Chỉ áp dụng cho bài viết/bình luận thuộc Page mà người vận hành quản lý; không tìm kiếm/quét bài trên trang cá nhân hoặc Group công khai. | `REQUIRES PERMISSION` |
| **Quét nội dung trái phép, bình luận hàng loạt, vượt CAPTCHA** | Không có | Vi phạm chính sách nền tảng và quy tắc dự án. Loại bỏ khỏi thiết kế. | `UNSUPPORTED` |
| **Phân loại nhu cầu & soạn nháp trả lời cục bộ** | `IOpportunitySource` (`Examples`) + `Drafts` | Dùng câu hỏi do nhóm thử tự soạn (không gửi dữ liệu cá nhân bên thứ ba lên Gemini Free Tier), tách `shopping` vs `other`, ghép đúng sản phẩm và sinh phản hồi cần duyệt. | `VERIFIED` |

---

## 8. Hợp đồng tích hợp đã định nghĩa

| Hợp đồng | Tệp | Vai trò Lean MVP |
|---|---|---|
| `IAIProvider` | [AiEngine.cs](../prototypes/T00/AiEngine.cs) | Tái sử dụng nguyên vẹn từ T00 (`ListModelsAsync`, `GenerateJsonAsync`). |
| `IAffiliateProvider` | [Products.cs](../prototypes/T01/Products.cs) | Chuẩn hóa đầu vào sản phẩm & thông tin tiếp thị (`Import`), hiện triển khai bằng `ManualAffiliate`. |
| `ISocialPublisher` | [Publishing.cs](../prototypes/T01/Publishing.cs) | Tách biệt xác minh tài khoản (`AccountAsync`) và xuất bản (`PublishAsync`) cho `ThreadsClient` và `FacebookClient`. |
| `IOpportunitySource` | [Products.cs](../prototypes/T01/Products.cs) | Cung cấp danh sách câu hỏi/nhu cầu hợp lệ (`Questions`), hiện triển khai bằng `Examples`. |
| `ICredentialStore` | [Publishing.cs](../prototypes/T01/Publishing.cs) | Đọc/ghi token mã hóa DPAPI theo kênh (`Read`, `Write`), triển khai bởi `SocialStore`. |

---

## 9. Kết quả kiểm thử

Chạy trong cấu hình `Release` trên Windows với .NET 10 SDK (`TreatWarningsAsErrors=true`):

- `dotnet build .\prototypes\T00 -c Release` → Thành công (0 cảnh báo, 0 lỗi).
- `dotnet test .\prototypes\T00.Tests -c Release` → **29 đạt, 0 lỗi, 0 bỏ qua**.
- `dotnet build .\prototypes\T01 -c Release` → Thành công (0 cảnh báo, 0 lỗi).
- `dotnet test .\prototypes\T01.Tests -c Release -m:1` → **12 đạt, 0 lỗi, 0 bỏ qua**.

Phạm vi bao phủ các ca kiểm thử bắt buộc trong [IntegrationTests.cs](../prototypes/T01.Tests/IntegrationTests.cs):

1. Xác thực thành công và thất bại (Threads OAuth callback/state/code 1 lần, lỗi mã 190; Facebook Page discovery phân trang, thiếu task `CREATE_CONTENT`, không tìm thấy Page; Gemini từ chối API key `API_KEY_REVOKED` không lộ bí mật).
2. Thông tin xác thực hết hạn (Threads token hết hạn cục bộ & mã 190; Facebook User Token hết hạn).
3. URL sản phẩm và dữ liệu tiếp thị không hợp lệ (miền giả, `/search`, đường dẫn TikTok sai, `file:///`, URL đích trùng gốc, `% > 100`, tiền âm).
4. Thiếu metadata sản phẩm (`ManualAffiliate` giữ `null`, `Fashion.Request` và `Drafts.Request` từ chối bản ghi thiếu/chưa rà soát).
5. Cạn kiệt quota AI và trần thử nghiệm (`DailyCalls > 20` bị chặn; trạng thái `Exhausted` chặn gọi mạng với 0 HTTP).
6. Chống đăng trùng (Threads chuẩn hóa khoảng trắng, khóa theo SHA-256; không gửi POST lần 2).
7. Lỗi xuất bản (Facebook HTTP 429 chuyển `NEEDS-RECONCILIATION` và giữ nguyên qua lần mở lại kho; Threads đầy quota `RateLimited` hoặc container chưa `FINISHED` trả `NotReady` không gọi `threads_publish`).
8. Hủy tác vụ (`CancellationToken` hủy trước khi gửi và từ chối xác nhận thủ công).
9. Lưu trữ bí mật an toàn (DPAPI `CurrentUser`, ciphertext không chứa plaintext token, khôi phục và xóa khi logout) và ràng buộc quyền sử dụng ảnh (`ProductMedia` từ chối ảnh sai sản phẩm hoặc chưa duyệt).

---

## 10. Hành động cần người vận hành thực hiện và Blocker còn lại

1. **Xoay và thu hồi khóa Gemini cũ:** Tạo khóa mới trên Google AI Studio, nhập qua `T00.exe key`, chạy `test` + `setup`, rồi thu hồi khóa đã xuất hiện trong hội thoại trước đây.
2. **Xác nhận điều khoản `vyto.muasam.pro`:** Làm rõ với nhà cung cấp về (a) quyền quảng bá công khai và nhận hoa hồng từ đơn hàng bên thứ ba trên Shopee/TikTok Shop, và (b) có API chính thức hoặc văn bản cho phép tự động hóa hay tiếp tục dùng quy trình nhập tay.
3. **Thiết lập Meta App & tài khoản thử nghiệm:** Tạo Meta App cho Threads và/hoặc Facebook Pages theo hướng dẫn mục 3.3 và 4.3, sau đó chạy `T01.exe threads-auth` / `T01.exe facebook-page` để lấy bằng chứng kết nối và thử nghiệm thật trước khi chuyển sang xuất bản thực tế ở giai đoạn sau.
4. **Chạy lại `T01.exe dry-run` khi mạng tới Gemini ổn định:** Để kiểm tra trực tiếp đầu ra tươi của cả 3 sản phẩm `Catalog.Products` và duyệt thử nếu cần.
