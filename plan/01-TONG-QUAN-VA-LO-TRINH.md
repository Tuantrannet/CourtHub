# CourtHub — kế hoạch triển khai

> Đọc file này, 04-KE-HOACH-TRIEN-KHAI.md và 03-TIEN-DO.md trước mỗi phiên vibe code. Chỉ đánh dấu hoàn thành khi có mã, bản chạy và bằng chứng kiểm chứng.

## Mục tiêu

Xây SaaS đặt sân cầu lông cho nhiều câu lạc bộ (CLB). Chủ sân tạo CLB, sân và giá; nhân viên xử lý đơn; người chơi tìm và đặt sân. Một hệ thống phục vụ nhiều CLB nhưng cách ly dữ liệu. Dự án giúp học PostgreSQL, Angular, .NET/EF Core/LINQ, Azure hoặc AWS, Kotlin Android, rồi microservices và KMP/iOS.

## Quy tắc bắt buộc

- Backend ASP.NET Core Web API, EF Core + LINQ cho truy vấn/cập nhật nghiệp vụ. **Không dùng stored procedure.** Migration có thể dùng SQL để khai báo ràng buộc DDL đặc thù PostgreSQL, không dùng raw SQL thay LINQ nghiệp vụ.
- PostgreSQL là database chính; migration quản lý trong git. Chống đặt trùng tại database, không chỉ kiểm tra Any() rồi SaveChanges().
- Angular/TypeScript cho web quản trị; Kotlin cho Android. iOS là mốc riêng: phải build/run app iOS trên macOS/Xcode, có thể dùng KMP chia sẻ logic.
- Bắt đầu modular monolith với Identity/Tenancy, Catalog, Booking, Notification. Chỉ tách service sau khi luồng booking đúng và có lý do vận hành.
- Deploy bằng Docker: API và web Angular đóng gói thành image, cùng một image chạy ở local, staging và production; cấu hình và secret truyền qua biến môi trường, không nằm trong image.
- Chọn một cloud trước, ưu tiên Azure vì nền tảng .NET; AWS học sau. AI được hỗ trợ code nhưng người làm phải đọc diff, giải thích, tự sửa lỗi/đổi yêu cầu. Không commit secret hoặc dữ liệu thật.
- Sau mỗi chức năng độc lập đã hoàn thiện và kiểm chứng, review diff rồi tạo một commit riêng với thông điệp mô tả chức năng đó; không chờ hoàn thành cả module lớn hoặc gộp nhiều chức năng đã xong vào một commit. Push từng commit lên nhánh `main` của `https://github.com/Tuantrannet/CourtHub.git` để thể hiện tiến độ liên tục. Trước mỗi lần push, nêu repository/nhánh đích, nội dung commit và kết quả kiểm tra, rồi hỏi và chờ người dùng phê duyệt. Repository chứa toàn bộ workspace (`AGENTS.md`, `plan/`, `project/CourtHub/`); không commit phần đang dở như thể đã hoàn thành.

## Vai trò và tenant

| Vai trò | Quyền |
| --- | --- |
| Platform admin | Quản lý tenant/gói, có audit khi hỗ trợ. |
| Club owner | Quản lý sân, giá, nhân viên, booking, báo cáo CLB mình. |
| Club staff | Xem/xác nhận/hủy booking theo quyền được cấp. |
| Player | Tìm sân, đặt/hủy đơn của mình, xem lịch sử. |

ClubId là tenant ID. Một user có thể thuộc nhiều CLB qua ClubMembership. Tenant lấy từ route/subdomain và kiểm tra membership ở backend; không tin ClubId do client gửi để cấp quyền. Kiểm tra xuyên tenant cho list/detail/update/delete/báo cáo/file/background job. Ẩn nút UI không thay authorization.

## MVP và dữ liệu

1. Chủ sân đăng ký CLB, quản lý sân/ảnh, giờ mở cửa và bảng giá.
2. Người chơi xem khung giờ trống, đặt/hủy sân; nhân viên xác nhận lịch.
3. Booking có Held, Confirmed, Cancelled, Expired, Completed; hold có hạn; 20 request cạnh tranh một sân/giờ chỉ tối đa một đơn chiếm chỗ. Xung đột trả HTTP 409.
4. Hai CLB chạy trên cùng ứng dụng nhưng không xem/sửa dữ liệu của nhau.
5. Thanh toán chỉ ghi nhận thủ công/giả lập trong MVP.

Bảng dự kiến: Users, Clubs, ClubMemberships, Courts, OpeningHours, PricingRules, Bookings, BookingEvents, Plans, Subscriptions, OutboxMessages. UUID cho ID; timestamp UTC (timestamptz), chuyển theo múi giờ CLB khi hiển thị. Booking có ClubId/CourtId/PlayerId/StartAt/EndAt/Status/HoldExpiresAt/PriceSnapshot/CreatedAt. StartAt < EndAt; index CLB/sân/thời gian; PostgreSQL exclusion constraint ngăn khoảng thời gian chồng lấn của booking còn hiệu lực. Booking hủy/hết hạn không chặn lịch. Giá được chụp lại khi xác nhận.

## API và luồng

Public: GET /api/clubs, GET /api/clubs/{clubId}/courts, GET /api/clubs/{clubId}/availability. Player: POST /api/bookings, GET /api/me/bookings, POST /api/bookings/{id}/cancel. Staff: GET /api/clubs/{clubId}/bookings, POST /api/clubs/{clubId}/bookings/{id}/confirm. Owner: sân/giá/membership/dashboard.

Luồng đặt sân: xác thực → kiểm tra sân/CLB/quyền → tính giá → transaction tạo hold → constraint DB từ chối xung đột → 409 → xác nhận/hủy/hết hạn → outbox event. Cần chốt múi giờ, lịch qua nửa đêm, chính sách hủy/đổi lịch.

## Mốc triển khai và bằng chứng

| Mốc | Bản chạy | Bằng chứng |
| --- | --- | --- |
| 0 Nền tảng | API, EF Core/Npgsql, PostgreSQL dev, health | Build, kết nối DB, migration chạy được. |
| 1 SaaS/catalog | Auth, membership, CLB/sân, Angular | Test user A không đọc/sửa dữ liệu CLB B; CRUD web. |
| 2 Booking | Availability, hold/confirm/cancel/expire, giá | Test đồng thời, timezone, HTTP 409. |
| 3 Android | Kotlin tìm/đặt/hủy sân | Demo emulator/thiết bị, lỗi mạng/token hết hạn. |
| 4 Docker + Cloud | Docker image cho API/web, CI/CD, HTTPS, secret/log/backup trên một cloud | URL demo, rollback, restore thử, chi phí. |
| 5 Microservices | Notification service + outbox + queue | Booking vẫn đúng khi notification dừng; retry không gửi trùng. |
| 6 Mở rộng | Gói giả lập, KMP/iOS nếu có Mac, AI nếu đủ dữ liệu | Bài tự kiểm chứng riêng. |

Integration test PostgreSQL thật cho tenant isolation, concurrency và migration; unit test giá/trạng thái; test web/mobile luồng chính. README chạy local/deploy, sơ đồ kiến trúc và ghi quyết định thiết kế. Mỗi mốc tự gây lỗi, đọc log và giải thích cách sửa.

## Prompt cho AI ở phiên sau

> Đọc plan/01-TONG-QUAN-VA-LO-TRINH.md, plan/02-TU-KIEM-CHUNG.md, plan/03-TIEN-DO.md, plan/04-KE-HOACH-TRIEN-KHAI.md và code. Nêu mốc hiện tại và bằng chứng, rồi triển khai một lát cắt chạy/kiểm thử được. Backend dùng EF Core + LINQ/PostgreSQL, không stored procedure. Bảo vệ tenant isolation và concurrency ở backend/database. Cập nhật 03-TIEN-DO.md: thay đổi, lệnh kiểm tra, kết quả, rủi ro, bước tiếp theo. Không tự đánh dấu kỹ năng đạt CV.
