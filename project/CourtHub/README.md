# CourtHub

SaaS đặt sân cầu lông cho nhiều CLB. Xem `plan/01-TONG-QUAN-VA-LO-TRINH.md` và `plan/04-KE-HOACH-TRIEN-KHAI.md` trong gói dự án.

## Hiện trạng

Backend .NET 8 có entity, EF Core/Npgsql và API đọc. Đã hoàn thiện:
- Thiết lập baseline Git và công cụ local `dotnet-ef` 8.0.11 tương thích chuẩn.
- Rà soát schema, cấu hình khóa ngoại `DeleteBehavior` (Restrict cho các thực thể bảo vệ dữ liệu nghiệp vụ, Cascade cho quan hệ phụ thuộc dọn dẹp) và alternate key bảo đảm tenant isolation giữa `Court` và `Booking`.
- Đã tạo migration `Initial` (`Migrations/20261024042825_Initial.cs`).
- Bộ seeder dev `DevDataSeeder` idempotent, transactional (tạo 2 CLB mẫu: "CLB Cầu Lông Ba Đình", "CLB Cầu Lông Cầu Giấy" cùng các sân) khi chạy ở môi trường `Development`.
- Đăng ký, đăng nhập, refresh token và đăng xuất bằng ASP.NET Core Identity + JWT (xem `plan/adr/ADR-001-xac-thuc.md`).
- Người dùng đã đăng nhập tạo được CLB và trở thành chủ sân của CLB đó.
- Chủ sân thêm/sửa/ngừng/xóa sân của CLB mình; nhân viên chỉ xem. Quyền được kiểm tra ở backend theo từng CLB.
- Chủ sân thêm và gỡ nhân viên của CLB mình.
- Web Angular: đăng ký, đăng nhập, chọn và tạo CLB, quản lý sân; nhân viên chỉ xem.
- API đặt sân: giờ mở cửa và bảng giá theo thứ, xem lịch trống, giữ chỗ 15 phút, nhân viên xác nhận, hủy (quy tắc ở `plan/adr/ADR-002-dat-san.md`). PostgreSQL từ chối hai đơn chồng giờ bằng exclusion constraint.
- Web đặt sân: khách xem giờ trống không cần đăng nhập, đăng nhập để giữ chỗ, xem và hủy đơn của mình. CLB xem đơn theo ngày, xác nhận, hủy; chủ sân sửa giờ mở cửa và giá.
- Chưa có màn hình web quản lý nhân viên (API đã có); chưa có mobile và thanh toán. Không dùng stored procedure; nghiệp vụ truy vấn/cập nhật bằng EF Core + LINQ.

## Hướng dẫn chạy Local trên Windows

Chạy mọi lệnh dưới đây từ **thư mục gốc repository** (nơi có `AGENTS.md`).

### 1. Khôi phục công cụ .NET CLI (dotnet-ef 8.x)
Dự án sử dụng manifest local tool để đảm bảo phiên bản `dotnet-ef` tương thích chính xác 8.0.11:
```powershell
dotnet tool restore
```

### 2. Khởi chạy cơ sở dữ liệu PostgreSQL
Có 2 phương án:
- **Phương án A (Docker Compose, chưa kiểm chứng trên máy dev hiện tại):**
  ```powershell
  docker compose -f project/CourtHub/compose.yaml up -d
  ```
- **Phương án B (PostgreSQL 16 cài trực tiếp trên Windows, đã kiểm chứng):**
  Cài PostgreSQL 16 ở cổng 5432, sau đó tạo tài khoản và database dev bằng tài khoản `postgres`:
  ```powershell
  winget install --id PostgreSQL.PostgreSQL.16 --exact --interactive
  & "C:\Program Files\PostgreSQL\16\bin\psql.exe" -h localhost -U postgres -c "CREATE ROLE courthub LOGIN CREATEDB PASSWORD 'local_dev_only'" -c "CREATE DATABASE courthub OWNER courthub"
  ```

Quyền `CREATEDB` chỉ để chạy test ở máy dev. `local_dev_only` chỉ dùng cho máy local. Muốn trỏ sang database khác, đặt biến môi trường `ConnectionStrings__CourtHub`.

### 3. Áp dụng Migration vào Database
Sau khi PostgreSQL đã sẵn sàng (chạy trước API, vì seeder cần có bảng):
```powershell
dotnet tool run dotnet-ef database update --project project/CourtHub/src/CourtHub.Api/CourtHub.Api.csproj --startup-project project/CourtHub/src/CourtHub.Api/CourtHub.Api.csproj
```

### 4. Khởi chạy API
```powershell
dotnet run --project project/CourtHub/src/CourtHub.Api/CourtHub.Api.csproj --urls http://localhost:5209
```
Khi chạy với profile `Development`, `DevDataSeeder` sẽ tự động kiểm tra và seed 2 CLB mẫu cùng các sân vào PostgreSQL nếu chưa tồn tại.

### 5. Kiểm tra Endpoints
- **Liveness Health:**
  ```powershell
  curl http://localhost:5209/health/live
  # Kết quả: 200 OK {"status":"live"}
  ```
- **Readiness Health (kiểm tra kết nối DB):**
  ```powershell
  curl http://localhost:5209/health/ready
  # Kết quả: 200 OK {"status":"ready"} (nếu DB đã kết nối) hoặc 503 Service Unavailable
  ```
- **Danh sách CLB:**
  ```powershell
  curl http://localhost:5209/api/clubs
  ```
- **Danh sách sân theo CLB:**
  ```powershell
  curl http://localhost:5209/api/clubs/11111111-1111-1111-1111-111111111111/courts
  ```

### 6. Đăng ký và đăng nhập
```powershell
$body = @{ email = "ban@example.test"; password = "mat-khau-dai-hon-10" } | ConvertTo-Json
Invoke-RestMethod http://localhost:5209/api/auth/register -Method Post -ContentType application/json -Body $body
$token = Invoke-RestMethod http://localhost:5209/api/auth/login -Method Post -ContentType application/json -Body $body
Invoke-RestMethod http://localhost:5209/api/me -Headers @{ Authorization = "Bearer $($token.accessToken)" }
```

| Endpoint | Tác dụng |
| --- | --- |
| `POST /api/auth/register` | Tạo tài khoản, mật khẩu từ 10 ký tự |
| `POST /api/auth/login` | Trả access token (15 phút) và refresh token (14 ngày) |
| `POST /api/auth/refresh` | Đổi refresh token lấy cặp token mới; mỗi token chỉ dùng một lần |
| `POST /api/auth/logout` | Thu hồi refresh token của lần đăng nhập đó |
| `POST /api/auth/web/login`, `/refresh`, `/logout` | Bản dành cho web: refresh token nằm trong cookie `HttpOnly` thay vì trong body |
| `GET /api/me` | Thông tin người dùng và các CLB họ quản lý |
| `POST /api/clubs` | Tạo CLB (`name`, `slug`, `timeZoneId`), người gọi thành chủ sân |
| `GET /api/clubs/{clubId}/manage/courts` | Danh sách sân, gồm cả sân đã ngừng (chủ sân, nhân viên) |
| `GET /api/clubs/{clubId}/manage/courts/{courtId}` | Chi tiết một sân (chủ sân, nhân viên) |
| `POST /api/clubs/{clubId}/manage/courts` | Thêm sân: `name` (chủ sân) |
| `PUT /api/clubs/{clubId}/manage/courts/{courtId}` | Sửa sân: `name`, `isActive` (chủ sân) |
| `DELETE /api/clubs/{clubId}/manage/courts/{courtId}` | Xóa sân chưa có đơn đặt (chủ sân) |
| `GET /api/clubs/{clubId}/manage/members` | Danh sách chủ sân và nhân viên (chủ sân) |
| `POST /api/clubs/{clubId}/manage/members` | Thêm nhân viên bằng `email` của tài khoản đã đăng ký (chủ sân) |
| `DELETE /api/clubs/{clubId}/manage/members/{userId}` | Gỡ nhân viên; không gỡ được chủ sân (chủ sân) |
| `GET /api/clubs/{clubId}/manage/schedule` | Giờ mở cửa và bảng giá cả tuần (chủ sân, nhân viên) |
| `PUT /api/clubs/{clubId}/manage/schedule` | Thay toàn bộ giờ mở cửa và bảng giá; giá phải phủ kín giờ mở cửa (chủ sân) |
| `GET /api/clubs/{clubId}/availability?date=yyyy-MM-dd` | Các ô 30 phút còn trống và giá, không cần đăng nhập |
| `POST /api/bookings` | Giữ chỗ 15 phút: `courtId`, `startAt`, `endAt` (kèm múi giờ), `requestId` tùy chọn để gửi lại an toàn |
| `POST /api/bookings/{bookingId}/cancel` | Người chơi hủy đơn của mình; đơn đã xác nhận phải hủy trước ít nhất 2 giờ |
| `GET /api/me/bookings?page=1` | Đơn của người đang đăng nhập |
| `GET /api/clubs/{clubId}/manage/bookings?date=yyyy-MM-dd` | Đơn trong một ngày của CLB (chủ sân, nhân viên) |
| `POST /api/clubs/{clubId}/manage/bookings/{bookingId}/confirm` | Xác nhận đơn còn hạn giữ chỗ (chủ sân, nhân viên) |
| `POST /api/clubs/{clubId}/manage/bookings/{bookingId}/cancel` | Hủy đơn chưa diễn ra (chủ sân, nhân viên) |

Mã lỗi khi quản lý sân: `401` chưa đăng nhập, `403` không có quyền ở CLB đó, `404` sân không thuộc CLB, `409` trùng tên hoặc sân đã có đơn đặt.

Mã lỗi khi đặt sân: `400` sai quy tắc (thời lượng, giờ mở cửa, thiếu múi giờ), `404` sân không tồn tại hoặc đơn không phải của mình, `409` giờ đó vừa có người đặt hoặc đơn không còn ở trạng thái cho phép.

Ngoài môi trường `Development`, bắt buộc đặt biến môi trường `Jwt__SigningKey` (tối thiểu 32 byte), nếu thiếu API sẽ không khởi động.

### 7. Chạy web Angular
Cần Node 24 (hoặc 22.12 trở lên). Giữ API đang chạy ở cổng 5209, mở cửa sổ lệnh khác:
```powershell
cd project/CourtHub/web
npm ci
npm start
```
Mở http://localhost:4200. Web gọi `/api` qua proxy trong `proxy.conf.json`, nên trình duyệt thấy web và API cùng một địa chỉ.

| Trang | Ai dùng |
| --- | --- |
| `/book`, `/book/{clubId}?date=yyyy-MM-dd` | Mọi người: tìm giờ trống; cần đăng nhập khi giữ chỗ |
| `/bookings` | Người chơi: đơn của mình |
| `/clubs`, `/clubs/{clubId}` | Chủ sân, nhân viên: CLB và danh sách sân |
| `/clubs/{clubId}/bookings` | Chủ sân, nhân viên: đơn theo ngày, xác nhận, hủy |
| `/clubs/{clubId}/schedule` | Chủ sân sửa giờ mở cửa và giá; nhân viên chỉ xem |

Khi thêm package, nếu npm 11.5 báo `Cannot read properties of null (reading 'edgesOut')` thì dùng `npx npm@11 install <tên-package>`.

## Chạy test
Test web: `npm test -- --watch=false` trong `project/CourtHub/web`.

Test tạo database PostgreSQL tạm từ migration thật rồi tự xóa khi xong:
```powershell
dotnet test project/CourtHub/CourtHub.sln
```
Dùng server khác thì đặt `COURTHUB_TEST_CONNECTION`; tài khoản cần quyền tạo database.
