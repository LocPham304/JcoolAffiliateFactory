# T08 · Chấm điểm sản phẩm và đánh giá Gemini

Ngày 13/12/2026 tại Việt Nam · **v0.8.0-t08** · Nền T07 `64cdfc69d38718671d03a941cc7744a0e73da350`

## Kết quả

D03 có thêm tab **Đánh giá sản phẩm**. Ứng viên mới, cần bổ sung hoặc sẵn sàng rà soát cùng sản phẩm chưa lưu trữ được chấm ngoại tuyến. Ứng viên trùng, bị từ chối, đã lưu trữ hoặc đã nhập không được tính hai lần. Người vận hành chọn lô bằng ô tích hoặc dùng dòng hiện tại. Có thể sắp xếp theo tiêu đề cột, lọc theo thuộc tính và hủy xử lý. Cuộn ngang để xem các cột còn lại. D01 đọc số liệu từ lịch sử. D06 chỉ nhận sản phẩm trong kho đã chấm còn hiệu lực, không tự sinh nháp.

[ProductScoringService](../src/AffiliateFactory.Application/Services/ProductScoringService.cs) đọc D03, Hunter và D04. [Migration 005](DATABASE.md) thêm ScoringProfiles và ScoringHistory, có khóa ngoại theo loại đối tượng. Lịch sử gồm từng tiêu chí, nguồn, thời điểm nếu có, xác minh, cảnh báo, fingerprint SHA-256, model và phiên bản prompt. Chuyển vào kho giữ lịch sử ứng viên và yêu cầu tính lại. Đổi dữ liệu, cấu hình hoặc vượt mốc thời gian làm điểm cũ mất hiệu lực khi tải lại. F5 để cập nhật nếu để màn hình mở qua mốc hết hạn.

## Cách tính

Mỗi tiêu chí đã biết nhận trọng số nhân hệ số trong đoạn 0–1, làm tròn tới số nguyên, nửa điểm làm tròn lên. Mục thiếu giữ `null`. **Điểm đã có** là tổng đóng góp đã biết trên 100, bao gồm cả các quy tắc ước lượng được ghi nhãn. **Độ phủ** bằng tổng trọng số các tiêu chí có điểm, kể cả 0. **Cận trên** bằng điểm đã có cộng 100 trừ độ phủ. Cận trên không tham gia xếp hạng.

| Tiêu chí | Trọng số | Quy tắc mặc định |
|---|---:|---|
| Hoa hồng | 30 | Ước tính gộp do nguồn xác minh cung cấp hoặc giá đã kiểm tra × tỷ lệ. Đạt tối đa tại 20.000 đ. Chỉ xét link còn hoạt động, Confirmed, ProviderVerified, có mốc còn hạn và không bị chặn attribution. Chọn một link, ưu tiên Confirmed rồi ProviderVerified rồi mới cập nhật. Không cộng gộp nhiều link. Muasam.pro chưa áp dụng cho đơn bên thứ ba. |
| Nhu cầu | 25 | Lấy mức cao nhất trong các tỷ lệ có dữ liệu so với mốc 100 đơn vị bán, 20 đánh giá hoặc 10 lượt hỏi mua. Cần nguồn, thời điểm và người vận hành xác minh. Sao chỉ để tham khảo. |
| Giá | 15 | Giá hiện tại dương đã rà soát trong khoảng mục tiêu nhận đủ điểm, ngoài khoảng nhận 0. Mặc định 50.000–500.000 đ. Giá thiếu, quá hạn hay sai giữ chưa biết. Chỉ hiển thị mức giảm khi giá gốc hợp lệ cao hơn giá hiện tại và đã rà soát. |
| Nội dung | 15 | Có tên mới xét. Mỗi trường tên, mô tả, thông số và tham chiếu ảnh đóng góp một phần tư. Tham chiếu không xác nhận quyền dùng ảnh. |
| Nhóm khách | 10 | Danh mục khớp từ khóa cấu hình nhận đủ điểm, không khớp nhận 0. Thiếu danh mục giữ chưa biết. |
| Metadata | 5 | Tỷ lệ trường có dữ liệu trong bốn trường nội dung, danh mục, giá dương và shop. |

Trọng số không âm, tổng đúng 100. Có nút khôi phục trọng số, mỗi lần lưu sinh phiên bản kế tiếp. Các mốc và khoảng giá trên là lựa chọn kinh doanh ban đầu, chưa được hiệu chuẩn từ dữ liệu chuyển đổi. Hạn mặc định 30 ngày. Thiếu tên hoặc phủ dưới 60% được xếp thiếu dữ liệu. Từ 45 điểm là tiềm năng, thấp hơn là thấp. Mức cao cần ít nhất 75 điểm, độ phủ ít nhất 80%, giá và nhu cầu có căn cứ. Có thể sửa ngưỡng, nhãn và quy tắc. Với trọng số mặc định, khi chưa xác nhận hoa hồng thì độ phủ tối đa 70%, chưa đủ để xếp cao. Không có điểm nào mở quyền quảng bá, duyệt bài hoặc chứng minh thu nhập.

## Kiểm chứng WPF

Đã khởi chạy EXE Release bình thường, cửa sổ Jcool Affiliate Factory phản hồi và đóng bình thường. Để tránh ghi mẫu vào kho thật, dùng thêm bản build cùng nguồn có mã đo QA tạm thời. Mở cửa sổ WPF thật, điều khiển ViewModel và bảng WPF, chụp bằng RenderTargetBitmap. SQLite riêng, sản phẩm, nhu cầu và liên kết giả lập. Chỉ phần Gemini dùng khóa DPAPI và bộ đếm thật theo xác nhận của người vận hành. D01 của kho mẫu có bản ghi tài khoản riêng, không phản ánh trạng thái kết nối D02 của kho thật.

| Mẫu QA | Điểm | Khoảng | Phủ | Kết luận |
|---|---:|---:|---:|---|
| Đèn bàn LED QA | 60 | 60–90 | 70% | Tiềm năng, affiliate Blocked. Nhu cầu 20, giá 15, nội dung 11, nhóm khách 10, metadata 4. |
| Bình nước QA | 40 | 40–95 | 45% | Thiếu nhu cầu và hoa hồng |
| Túi vải QA | 5 | 5–85 | 20% | Thiếu dữ liệu, ứng viên Hunter |

Đã kiểm tra 3 sản phẩm và 3 ứng viên, sửa giá làm cũ 1 điểm, chấm lại mục chọn, đổi trọng số làm cũ 6 điểm rồi khôi phục ở v3. Sắp xếp theo độ phủ, lọc Blocked còn đúng 1 dòng, mở kho và chuyển đúng đèn bàn sang D06 với 0 nháp. Sau khi mở lại, D01 có 6 mục đã chấm, 0 cao, 5 thiếu, 0 cần tính lại, 1 bị chặn, 1 kết quả AI mới và 1 lần dùng cache. Các ảnh nhỏ dùng khung cuộn cho chi tiết.

| Màn hình | Chuẩn | Tối thiểu |
|---|---|---|
| D03 trống | [1440 × 900](../design_UI/screenshots/t08-d03-empty-1440x900.png) | [1024 × 640](../design_UI/screenshots/t08-d03-empty-1024x640.png) |
| Danh sách | [1440 × 900](../design_UI/screenshots/t08-d03-list-1440x900.png) | [1024 × 640](../design_UI/screenshots/t08-d03-list-1024x640.png) |
| Chi tiết | [1440 × 900](../design_UI/screenshots/t08-d03-breakdown-1440x900.png) | [1024 × 640](../design_UI/screenshots/t08-d03-breakdown-1024x640.png) |
| Thiếu dữ liệu | [1440 × 900](../design_UI/screenshots/t08-d03-missing-1440x900.png) | [1024 × 640](../design_UI/screenshots/t08-d03-missing-1024x640.png) |
| Hồ sơ | [1440 × 900](../design_UI/screenshots/t08-d03-profile-1440x900.png) | [1024 × 640](../design_UI/screenshots/t08-d03-profile-1024x640.png) |
| Lọc Blocked | [1440 × 900](../design_UI/screenshots/t08-d03-blocked-1440x900.png) | [1024 × 640](../design_UI/screenshots/t08-d03-blocked-1024x640.png) |
| Gợi ý Gemini | [1440 × 900](../design_UI/screenshots/t08-d03-gemini-1440x900.png) | [1024 × 640](../design_UI/screenshots/t08-d03-gemini-1024x640.png) |
| Lịch sử | [1440 × 900](../design_UI/screenshots/t08-d03-history-1440x900.png) | [1024 × 640](../design_UI/screenshots/t08-d03-history-1024x640.png) |
| Chuyển D06 | [1440 × 900](../design_UI/screenshots/t08-d06-handoff-1440x900.png) | [1024 × 640](../design_UI/screenshots/t08-d06-handoff-1024x640.png) |
| D01 | [1440 × 900](../design_UI/screenshots/t08-d01-1440x900.png) | [1024 × 640](../design_UI/screenshots/t08-d01-1024x640.png) |

## Gemini thật và kiểm thử mô phỏng

Người vận hành xác nhận Free Tier và quota dự án còn dương. Kiểm tra D02 và khám phá 9 model, dùng đúng `gemini-3.5-flash-lite`. Một yêu cầu tạo cho đèn mẫu trả JSON theo [product-evaluation/v1.0.0](../src/AffiliateFactory.Application/Prompts/product-evaluation-v1.0.json). Gợi ý sinh viên và nhân viên văn phòng, góc giải thích thông số, đề nghị bổ sung thông số từ nguồn được phép. Đây là giả thuyết cần rà soát. Model chỉ chọn trong danh sách gợi ý có kiểm định. Không gửi URL, nội dung ghi chú, tên shop, mô tả tự do hay nguồn quan sát. Cần rà soát tên và danh mục không chứa thông tin cá nhân trước khi xác nhận.

Ngày bộ đếm Pacific 12/12/2026. HTTP 9 → 12 gồm danh sách model, đếm token và sinh JSON. Lượt tạo 3 → 4/20. Đầu vào tăng 247, đầu ra tăng 223, suy nghĩ 0, tổng 3.668 → 4.138/50.000. Dự trữ cũ 2.732 token không đổi. Yêu cầu lặp tăng cache hit 1 → 2, không tăng HTTP hoặc token. Cache 30 phút dùng chung với D06, khóa gồm model, phiên bản hồ sơ, dữ liệu, prompt và schema. Không bật billing. Chỉ một lượt tạo thật, không thử tải lô trên dịch vụ.

## Build và kiểm thử

Release x64 thành công, 0 cảnh báo và 0 lỗi. Chạy theo [README](../README.md) với MSBuild một nút. **77/77** gồm Core 5, Application 2, Integration 29, T00 29 và T01 12. [Sáu kiểm thử mới](../tests/AffiliateFactory.Integration.Tests/ProductScoringTests.cs) bao phủ điểm tái lập, khoảng, thiếu dữ liệu, điều kiện affiliate độc lập, dữ liệu cũ, phiên bản, hủy, chuyển kho, lịch sử, nâng cấp từ 004, quota chung, cache, JSON sai và nhận định ngoài danh sách. HTTP 429 được mô phỏng bằng handler để xác minh D06 và T08 cùng dừng. Trong lần đo riêng, chấm, ghi và tải lại 1.000 ứng viên mất **438 ms** trên máy thử, không gồm nhập CSV. Chấm lại không có thay đổi ghi 0 điểm mới.

```powershell
& 'C:\Project\JcoolAffiliateFactory\src\AffiliateFactory.Desktop\bin\x64\Release\net10.0-windows\JcoolAffiliateFactory.exe'
```

## Giới hạn và điểm dừng

Chưa xác nhận quyền hoa hồng công khai của Muasam.pro. Không lấy dữ liệu sàn tự động, không đăng Meta. Gợi ý T09 là Opportunity Engine tại D07 từ nhu cầu nhập tay đã ẩn danh. **Chưa bắt đầu T09.**
