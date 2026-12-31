# Nhật ký tiến độ CourtHub

- Mốc hiện tại: **2 — Booking**. Mốc 0 và mốc 1 đã đạt gate. Backend của mốc 2 đã xong (M2.1–M2.5, M2.7); việc kế tiếp là M2.6 (màn hình web), sau đó mới xét gate M2.
- Đã thiết lập baseline Git cho toàn bộ workspace; cài đặt dotnet-ef 8.0.11 qua local tool manifest.
- Đã rà soát entity, thiết lập rõ ràng DeleteBehavior (Restrict cho các thực thể chứa dữ liệu kinh doanh/lịch sử, Cascade dọn dẹp quan hệ thành viên khi xóa CLB), bảo đảm composite FK Court(ClubId, Id) <-> Booking(ClubId, CourtId) phục vụ tenant isolation.
- Đã tạo migration `Initial` thành công bằng `dotnet tool run dotnet-ef`.
- Đã xây dựng `DevDataSeeder` transactional và idempotent (tạo 2 CLB mẫu cùng các sân trong môi trường Development).
- Đã áp migration `Initial` vào hai database trống; schema dump giống hệt nhau; EF báo không có thay đổi model chưa tạo migration.
- Đã kiểm chứng API với DB thật: `/health/live` và `/health/ready` trả 200; GET clubs trả 2 CLB; GET courts trả 3 và 2 sân. Khởi động lại API không tạo trùng dữ liệu (vẫn 2 CLB, 5 sân).
- Composite FK đã từ chối booking của CLB Ba Đình trỏ tới sân của CLB Cầu Giấy (thử bằng SQL trong transaction đã rollback).
- M1.1: chốt Identity + JWT + refresh token, vai trò theo CLB đọc từ database ([ADR-001](adr/ADR-001-xac-thuc.md)).
- M1.2: đăng ký, đăng nhập, refresh (dùng một lần, phát hiện dùng lại), đăng xuất, `/api/me`, tạo CLB kèm quyền chủ sân trong một transaction.
- M1.3 (sân): chủ sân thêm/sửa/ngừng/xóa sân, nhân viên chỉ xem. Policy `club-owner`/`club-member` tra `ClubMemberships` theo `clubId` trên route; mọi truy vấn sân lọc theo CLB.
- M1.3 (nhân viên): chủ sân thêm nhân viên bằng email đã đăng ký và gỡ nhân viên; vai trò và CLB không lấy từ body; không gỡ được chủ sân.
- M1.4: web Angular 21 (LTS) có đăng ký, đăng nhập, tạo/chọn CLB, quản lý sân, đủ trạng thái đang tải/rỗng/lỗi. Refresh token nằm trong cookie `HttpOnly`, access token chỉ ở bộ nhớ.
- M2.1: quy tắc đặt sân ([ADR-002](adr/ADR-002-dat-san.md)): 1–4 giờ theo bước 30 phút, giữ chỗ 15 phút, người chơi hủy trước 2 giờ, đặt trước tối đa 30 ngày, không qua nửa đêm.
- M2.2: giờ mở cửa và bảng giá theo thứ; hàm tính giá thuần C# có unit test; giá được chụp lại vào đơn lúc đặt.
- M2.3: API lịch trống công khai, không lộ người đặt; chỉ là gợi ý, không phải khóa.
- M2.4: exclusion constraint `EX_Bookings_NoOverlap` (GiST, `btree_gist`) cho đơn Held/Confirmed cùng sân.
- M2.5: giữ chỗ, xác nhận, hủy; `requestId` để gửi lại an toàn; worker 30 giây một lần cho hết hạn đơn giữ chỗ và hoàn tất đơn đã chơi.
- Có 17 unit test web và 126 test backend, phần lớn chạy trên PostgreSQL thật; mỗi lớp test tự tạo database từ migration rồi xóa.
- Chưa có: màn hình web cho lịch/giá, đặt sân, đơn của CLB và quản lý nhân viên (API đã có), Android, xác minh email, quên mật khẩu, giới hạn tần suất theo IP. Phương án Docker Compose chưa được thử.

## Tiếp theo

1. M2.6 cho người chơi: xem lịch trống theo ngày, đặt sân, xem và hủy đơn của mình.
2. M2.6 cho CLB: sửa giờ mở cửa và giá, xem đơn theo ngày, xác nhận/hủy.
3. Gate M2: hai trình duyệt đặt cùng lúc, một đơn được nhận, đơn kia nhận 409.

| Ngày | Lát cắt | Kiểm tra | Rủi ro/việc còn lại |
| --- | --- | --- | --- |
| 2026-10-24 | Baseline Git & local tool dotnet-ef 8.x | `git ls-remote` xác nhận remote trống; `git init`; cài local tool manifest `dotnet-ef 8.0.11`; commit baseline `1a7fa30`. | Chờ người dùng phê duyệt trước khi push lên remote. |
| 2026-10-24 | Schema review & Migration Initial | Rà soát DeleteBehavior, UTC timestamptz, decimal precision, alternate key; chạy `dotnet tool run dotnet-ef migrations add Initial`; commit `f0fe5fc`. | Chưa apply migration vào DB thật do thiếu môi trường PostgreSQL. |
| 2026-10-24 | Dev data seeder (2 CLB + sân) | Tạo `DevDataSeeder` transactional + idempotent; tích hợp vào `Program.cs` cho dev; commit `0320538`. | Cần DB online để verify dữ liệu được ghi thật. |
| 2026-10-24 | Build, Health check & Docs | `dotnet build` 0 error 0 warning; chạy API test `/health/live` (200 OK) và `/health/ready` (503 Service Unavailable đúng mong đợi); cập nhật README. | **Blocker:** Máy dev chưa có Docker/Docker Compose và PostgreSQL port 5432 chưa mở. Không thể chạy `database update` hay GET clubs nếu chưa có DB. |
| 2026-12-31 | M0.1–M0.5: PostgreSQL thật, migration, seed | Cài PostgreSQL 16.16 qua winget; `dotnet build` 0 error 0 warning; `dotnet-ef database update` trên `courthub` và `courthub_verify`; `pg_dump -s` hai DB giống nhau; chạy API 2 lần, health/clubs/courts đều 200, số bản ghi không đổi. Đổi múi giờ seed sang IANA `Asia/Ho_Chi_Minh`; sửa đường dẫn trong README. | Không chạy hai lệnh `dotnet-ef` song song trên cùng project (tranh file trong `obj`). Kiểm tra mới làm thủ công, chưa có test tự động. |
| 2027-01-01 | M1.1–M1.2: đăng nhập và tạo CLB | `dotnet test`: 30/30 đạt, gồm 10 đăng ký đồng thời cùng email, 10 refresh đồng thời cùng token, 5 người tạo cùng slug. Cố tình bỏ điều kiện dùng một lần của refresh token thì test báo lỗi. Migration `IdentityAndRefreshTokens` đã áp vào DB dev; thử register/login/tạo CLB/me bằng curl trên API chạy thật. | Access token còn hiệu lực tối đa 15 phút sau khi đăng xuất. Chưa có xác minh email và giới hạn tần suất theo IP. |
| 2027-01-01 | M1.3: quản lý sân theo quyền | `dotnet test`: 42/42 đạt. Chủ CLB A gọi vào CLB B nhận 403, dùng ID sân của B qua đường dẫn của A nhận 404, dữ liệu B không đổi; gỡ membership có hiệu lực ngay với token cũ. Phá thử 3 kiểu trên bản sao (bỏ lọc ClubId, bỏ kiểm tra CLB, cho nhân viên quyền chủ) đều bị test phát hiện. | Tên sân phân biệt hoa thường ("Sân 1" khác "sân 1"). Ngừng một sân chưa xử lý đơn sắp tới; chốt ở M2. |
| 2027-01-01 | M1.3, M1.5: quản lý nhân viên | `dotnet test`: 49/49 đạt. Chủ CLB A không xem, thêm hay gỡ được thành viên CLB B; gửi `role=Owner` hoặc `clubId` khác trong body không có tác dụng; 5 lần thêm đồng thời chỉ tạo một membership. Phá thử 3 kiểu trên bản sao (cho nhân viên quản lý thành viên, bỏ lọc CLB khi gỡ, cho gỡ chủ sân) đều bị test phát hiện. | Thêm nhân viên chưa cần người đó đồng ý. Chưa chuyển được quyền chủ sân cho người khác. |
| 2027-01-01 | M1.4 và gate M1: web Angular | `dotnet test` 53/53; `npm test` 17/17; `ng build` đạt. Chạy Edge thật với API và PostgreSQL thật: hai chủ sân dùng chung một bản web, mỗi người quản lý sân mình; chủ B mở CLB A thì nhận 403 và không thấy dữ liệu; tải lại trang và mở 3 tab cùng lúc vẫn giữ đăng nhập; token hỏng được gia hạn ngầm. Bỏ khóa giữa các tab thì bước 3 tab hỏng đúng như dự đoán. | Kịch bản trình duyệt chưa nằm trong repo. Angular 22 cần Node 24.15 nên dùng bản 21 LTS. Chưa có màn hình quản lý nhân viên. |
| 2027-01-01 | M2.1–M2.5, M2.7: backend đặt sân | `dotnet test` 126/126. 20 yêu cầu đồng thời qua API, lặp 3 vòng: mỗi vòng một đơn 201 và 19 đơn 409. Thay constraint bằng kiểm tra `Any()` trên bản sao thì chính test này hỏng: nhiều yêu cầu cùng thấy "còn trống" trước khi có đơn nào được ghi. Phá thử thêm 3 kiểu (bỏ kiểm tra người đặt khi hủy, dùng khoảng `[]`, không giải phóng đơn quá hạn) đều bị test phát hiện. Chạy API thật trên database tạm: hai người đặt cùng lúc nhận 201 và 409, nhân viên xác nhận, hủy xong người kia đặt lại được. `EXPLAIN ANALYZE` với 200.000 đơn: truy vấn lịch trống dùng index `ClubId, CourtId, StartAt`; thêm cận dưới cho `StartAt` thì số dòng đọc từ index giảm từ 2.392 xuống 224, thời gian từ 3,4 ms xuống 0,6 ms. Đã áp 3 migration mới vào DB dev. | Gate M2 chưa đạt vì chưa có màn hình web. Chưa giới hạn số đơn giữ chỗ của một người. Chưa lưu ai xác nhận/hủy. Ngừng sân hoặc đổi giờ mở cửa không tự hủy đơn sắp tới. Mỗi lần trùng giờ, EF ghi một dòng `fail` vào log dù API đã xử lý thành 409. Hai yêu cầu cùng lúc có thể gây deadlock; API thử lại tối đa 3 lần. |
