# CourtHub — kế hoạch triển khai chi tiết

> Đây là backlog thực thi. Đọc cùng `01-TONG-QUAN-VA-LO-TRINH.md` (mục tiêu và quy tắc), `02-TU-KIEM-CHUNG.md` (đánh giá kỹ năng), `03-TIEN-DO.md` (sự thật hiện tại). Bắt đầu ở việc chưa đạt đầu tiên; không nhảy tới microservices/cloud khi chưa có booking đúng.

## 0. Trạng thái hiện tại và cách làm việc

Backend .NET 8 đã có entity Club, Court, AppUser, ClubMembership, Booking; DbContext EF Core/Npgsql; API GET CLB/sân và health. Build thành công. **Chưa có migration chạy, PostgreSQL runtime, auth, write API, Angular, Android, cloud.** Docker và dotnet-ef không có trong môi trường khởi tạo vừa rồi; phải xác minh ở máy sẽ phát triển chính.

Quy tắc cho mỗi phiên: chọn **một lát cắt có thể chạy**, ghi acceptance criteria trước khi code, dùng EF Core + LINQ cho nghiệp vụ, chạy kiểm tra phù hợp, review diff, cập nhật `03-TIEN-DO.md`. Dùng AI để hỗ trợ nhưng phải tự giải thích quyết định, truy vấn SQL được EF sinh, lỗi và cách khắc phục.

## 1. Kiến trúc đích

```mermaid
flowchart TB
  P["Android Kotlin / iOS sau"] --> API["ASP.NET Core API"]
  A["Angular quản trị"] --> API
  API --> DB["PostgreSQL"]
  API --> O["Outbox trong PostgreSQL"]
  O --> N["Notification worker sau MVP"]
```

Ban đầu API là modular monolith. Catalog, Tenancy/Identity, Booking có ranh giới code riêng nhưng chung một process và một database. Khi đã có nhu cầu học phân tán và test lỗi, tách Notification thành service riêng, có queue và consumer idempotent. Không tách Booking/Identity chỉ để đủ số service.

Một database PostgreSQL dùng chung cho các CLB ở MVP; mọi bảng dữ liệu thuộc CLB có ClubId. Một user có thể là owner/staff nhiều CLB, nên quyền là membership theo từng ClubId. Player có thể đặt sân ở nhiều CLB. Backend lấy user từ auth, tra membership khi thao tác quản trị; kiểm tra ownership của booking khi người chơi hủy. Public catalog chỉ trả CLB/sân đang hoạt động. Không cho client tự quyết định quyền bằng body. Nếu sau này dùng PostgreSQL Row Level Security, coi là lớp bảo vệ bổ sung sau khi đã hiểu và test application authorization.

## 2. Thứ tự backlog và điều kiện hoàn thành

### M0 — Hạ tầng local và database (ưu tiên ngay)

- M0.1 Kiểm tra Docker/Compose và dotnet-ef trên máy phát triển; chạy PostgreSQL từ `compose.yaml`. Không phụ thuộc database SQL Server hiện có.
- M0.2 Rà lại entity/relationship: ClubId nhất quán, composite FK Court–Booking, UTC, enum status, giá decimal, delete behavior; sửa trước migration.
- M0.3 Tạo migration `Initial` bằng EF CLI; áp dụng vào database trống. Tạo seed **chỉ cho dev** gồm 2 CLB và vài sân. Không dùng `EnsureCreated`.
- M0.4 Chạy API, kiểm tra `/health/live`, `/health/ready`, GET clubs/courts; ghi lệnh setup Windows trong README.
- M0.5 Thử tạo database thứ hai từ migration; chứng minh chạy từ đầu lặp lại được. Không hardcode credential production.

**Gate M0:** một người khác clone repo, làm theo README và nhìn thấy hai CLB qua API; build sạch, migration apply sạch. Nếu thiếu Docker ở phiên hiện tại, ghi blocker rõ, không tự đánh dấu gate.

### M1 — Auth, tenant và catalog Angular

- M1.1 Chọn giải pháp auth và ghi ADR: ASP.NET Core Identity/EF Core với JWT cho API; password hashing bằng thư viện chuẩn, refresh/revocation theo phạm vi MVP. Không tự viết hash, không cho đăng ký tạo owner của CLB khác.
- M1.2 API đăng ký/đăng nhập, tạo CLB + owner membership trong transaction. Claims chỉ nhận diện user; tenant/role được xác minh từ DB hoặc cơ chế đáng tin cậy với chính sách làm mới.
- M1.3 API owner/staff CRUD sân; route có clubId; validate trùng tên sân trong CLB, trạng thái active; kiểm tra authorization cho list, detail, update, delete và ID đoán được.
- M1.4 Angular app: login, chọn CLB nếu user thuộc nhiều CLB, dashboard tối thiểu, danh sách/form sân. Có loading/empty/error, 401/403, validation; UI phân quyền nhưng backend là nguồn sự thật.
- M1.5 Integration test với PostgreSQL thật: user A không đọc/sửa CLB B; user owner A không được tạo membership owner B bằng cách sửa body; user thuộc cả A/B chỉ thao tác đúng context được chọn.

**Gate M1:** chủ A và chủ B đăng nhập một bản web, mỗi người quản lý được sân mình; request sửa ID sang tenant kia trả 403/404 phù hợp và không đổi DB. Không làm booking write trước gate này.

### M2 — Booking đúng và chống tranh chấp

- M2.1 Chốt quy tắc: mỗi sân đặt theo khoảng `[StartAt, EndAt)`, thời lượng tối thiểu/tối đa, giờ mở cửa theo timezone CLB, chính sách hủy, thời gian hold, cách xử lý booking qua nửa đêm.
- M2.2 Model OpeningHours/PricingRules. Viết service tính giá thuần C# để test trường hợp ngày thường/cuối tuần và lưu PriceSnapshot.
- M2.3 API availability dùng EF Core LINQ, filter theo CLB/sân/ngày, phân trang nếu cần; index và xem SQL/EXPLAIN ANALYZE. Availability là gợi ý UI, **không phải khóa chống trùng**.
- M2.4 Migration PostgreSQL: check `StartAt < EndAt`, GiST exclusion constraint theo `CourtId` và `tstzrange(StartAt, EndAt, '[)')` cho Held/Confirmed (cân nhắc extension `btree_gist`). Không cho hai khoảng đang chiếm chỗ overlap. Chuyển unique/exclusion violation liên quan thành HTTP 409. DDL raw SQL trong EF migration được phép; nghiệp vụ đọc/ghi vẫn EF/LINQ.
- M2.5 POST hold, confirm, cancel; background worker expire hold, đảm bảo trạng thái chuyển hợp lệ, idempotent request/command khi cần. Không tích hợp payment thật.
- M2.6 Angular lịch sân/đơn; Android làm sau khi API ổn.
- M2.7 Integration test với PostgreSQL thật: 20 tác vụ đồng thời tranh một sân/giờ; booking kề nhau được; khác sân được; cancel/expire giải phóng; không xem/hủy booking tenant hoặc player khác.

**Gate M2:** demo hai trình duyệt đặt cùng lúc, đúng một đơn được nhận, đơn còn lại HTTP 409; test concurrency lặp lại ổn. Có giải thích được vì sao kiểm tra `Any()` đơn lẻ gây race.

### M3 — App Android Kotlin

- M3.1 UI đăng nhập, danh sách CLB/sân, availability, đặt/hủy, lịch sử. Gọi API thật từ emulator/thiết bị.
- M3.2 Tách UI state, repository/network, xử lý timeout/mất mạng/401/409, lưu token phù hợp; có loading/error/empty và không báo đặt thành công trước khi server xác nhận.
- M3.3 Test logic mapping/state và một luồng UI hoặc API quan trọng. Dùng dữ liệu dev không nhạy cảm.

**Gate M3:** player đặt/hủy từ Android; web staff thấy cùng booking; lỗi mạng và booking 409 hiển thị dễ hiểu. Lúc này chỉ ghi **Android Kotlin** trong CV.

### M4 — Docker và deploy lên một cloud

- M4.0 Đóng gói Docker, chạy trọn bộ ở local trước khi lên cloud:
  - Dockerfile multi-stage cho API (build bằng SDK, chạy bằng ASP.NET runtime, user không phải root) và cho Angular (build bằng Node, phục vụ file tĩnh); có `.dockerignore`.
  - Compose chạy PostgreSQL + API + web, có health check và thứ tự khởi động. Migration là bước riêng, không tự chạy khi API khởi động.
  - Kiểm chứng: máy chỉ có Docker vẫn chạy được trọn luồng đặt sân; image không chứa secret; xóa và tạo lại container API không mất dữ liệu.
- M4.1 Chọn Azure trước: container registry và dịch vụ chạy container cho API (dùng image ở M4.0), PostgreSQL managed hoặc phương án đã định giá, static Angular, object storage cho ảnh; secrets, HTTPS, domain, log/metrics. Nếu chọn AWS thì lập mapping dịch vụ tương ứng và cập nhật ADR; không triển khai hai cloud cùng lúc.
- M4.2 Pipeline build/test/image/push/deploy, image gắn tag theo commit để rollback được, migration có quy trình rõ, không tự động phá DB; staging tối thiểu. Health checks và rollback một bản lỗi.
- M4.3 Backup/restore vào môi trường thử, kiểm tra database không public nếu không cần, quyền tối thiểu, đặt cảnh báo chi phí/budget và tắt tài nguyên thử khi không dùng.
- M4.4 README sơ đồ đường đi request, biến cấu hình, quy trình khôi phục và chi phí ước tính.

**Gate M4:** URL demo qua HTTPS, commit mới đi qua pipeline; tự tạo deploy lỗi rồi rollback, restore DB thử và xem log tìm nguyên nhân. Ghi đúng cloud đã dùng.

### M5 — Microservices và SaaS nâng cao

- M5.1 Tạo outbox event BookingConfirmed/Cancelled trong cùng transaction với booking; worker publish. Thêm Notification service/queue, event ID và idempotent consumer.
- M5.2 Test khi notification chết, queue gửi lặp, restart; booking vẫn đúng và không gửi thông báo trùng. Có dashboard/log cho pending/dead-letter.
- M5.3 Gói Basic/Pro **giả lập**, giới hạn sân/nhân viên theo CLB và test bypass giới hạn qua API. Báo cáo dữ liệu chỉ của tenant.
- M5.4 Ghi ADR: vì sao tách, sở hữu bảng nào, giao tiếp/eventual consistency, cách deploy và rollback hai phiên bản.

**Gate M5:** tắt Notification không làm hỏng booking; khôi phục và xử lý retry/duplicate đúng. Chỉ khi đó mô tả kinh nghiệm microservices.

### M6 — iOS/KMP và AI (tùy điều kiện)

- M6.1 Nếu có macOS/Xcode: tạo shared Kotlin module cho API/model/business logic, app iOS chạy thực sự; thay đổi shared rule và xác minh trên cả hai nền tảng. Không có Mac/Xcode thì dừng ở Android; không ghi iOS.
- M6.2 Chỉ thêm dự đoán giờ cao điểm/gợi ý khi có dữ liệu đủ, baseline đơn giản và phép đo. Không để AI quyết định chỗ trống hoặc xác nhận booking.

## 3. Các quyết định phải ghi ADR trước khi triển khai

1. Tenant model: chung DB/chung schema với ClubId; quyền membership; test isolation.
2. Auth: Identity/JWT, vòng đời token, role theo CLB.
3. Thời gian: UTC lưu DB, timezone CLB, biên khoảng `[start,end)`, DST nếu mở rộng thị trường.
4. Concurrency: exclusion constraint, trạng thái nào chiếm chỗ, xử lý hold hết hạn và lỗi 409.
5. Cloud: dịch vụ chọn, chi phí, backup và secret.
6. Microservices: outbox, queue, idempotency, ranh giới dữ liệu.

Mỗi ADR chỉ cần: vấn đề → các lựa chọn → lựa chọn và lý do → hệ quả.

## 4. Định nghĩa hoàn thành cho mỗi task

- Có thay đổi chạy được và migration nếu đổi schema; không để endpoint viết thiếu quyền.
- Có kiểm tra hành vi chính và trường hợp lỗi thực tế. Với tenant/concurrency phải có integration test trên PostgreSQL, không chỉ mock.
- README/API contract cập nhật; không có secret trong commit; diff được review.
- `03-TIEN-DO.md` ghi lệnh, kết quả, commit, blocker và task kế tiếp.
- Không ghi kỹ năng vào CV trước khi hoàn thành bài tương ứng trong `02-TU-KIEM-CHUNG.md`.

## 5. Việc đầu tiên của phiên triển khai tiếp theo

Làm **M0.1–M0.3**: xác minh Docker/PostgreSQL và dotnet-ef, rà schema, tạo `Initial` migration rồi chạy vào DB trống. Sau đó seed dev hai CLB; chạy GET API và cập nhật tiến độ. Nếu máy không có Docker, có thể dùng PostgreSQL local hoặc tạm dừng bước DB với blocker rõ; không giả định migration đã chạy.

### Prompt giao việc cho Codex

> Hãy đọc toàn bộ `plan/01-TONG-QUAN-VA-LO-TRINH.md`, `plan/04-KE-HOACH-TRIEN-KHAI.md`, `plan/03-TIEN-DO.md` và source `project/CourtHub`. Thực hiện task chưa đạt đầu tiên trong M0, không nhảy mốc. Backend bắt buộc EF Core + LINQ với PostgreSQL, không stored procedure. Chạy kiểm chứng thực tế, cập nhật tiến độ và chỉ nêu rõ phần đã chứng minh; nếu thiếu môi trường, ghi blocker cùng lệnh tôi cần chạy.
