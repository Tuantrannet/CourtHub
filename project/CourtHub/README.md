# CourtHub

SaaS đặt sân cầu lông cho nhiều CLB. Xem `plan/01-TONG-QUAN-VA-LO-TRINH.md` và `plan/04-KE-HOACH-TRIEN-KHAI.md` trong gói dự án.

## Hiện trạng

Backend .NET 8 có entity, EF Core/Npgsql và API đọc. Đã hoàn thiện:
- Thiết lập baseline Git và công cụ local `dotnet-ef` 8.0.11 tương thích chuẩn.
- Rà soát schema, cấu hình khóa ngoại `DeleteBehavior` (Restrict cho các thực thể bảo vệ dữ liệu nghiệp vụ, Cascade cho quan hệ phụ thuộc dọn dẹp) và alternate key bảo đảm tenant isolation giữa `Court` và `Booking`.
- Đã tạo migration `Initial` (`Migrations/20261024042825_Initial.cs`).
- Bộ seeder dev `DevDataSeeder` idempotent, transactional (tạo 2 CLB mẫu: "CLB Cầu Lông Ba Đình", "CLB Cầu Lông Cầu Giấy" cùng các sân) khi chạy ở môi trường `Development`.
- Chưa có auth, endpoint ghi booking, Angular hoặc mobile. Không dùng stored procedure; nghiệp vụ truy vấn/cập nhật bằng EF Core + LINQ. Chỉ mở API ghi khi tenant authorization và constraint chống lịch chồng nhau được kiểm chứng.

## Hướng dẫn chạy Local trên Windows

### 1. Khôi phục công cụ .NET CLI (dotnet-ef 8.x)
Dự án sử dụng manifest local tool để đảm bảo phiên bản `dotnet-ef` tương thích chính xác 8.0.11:
```powershell
dotnet tool restore
```

### 2. Khởi chạy cơ sở dữ liệu PostgreSQL
Có 2 phương án:
- **Phương án A (Docker Compose):**
  ```powershell
  cd project/CourtHub
  docker compose up -d
  ```
- **Phương án B (PostgreSQL cài trực tiếp trên Windows):**
  Cài đặt PostgreSQL 16, tạo database `courthub` với tài khoản `courthub` / mật khẩu `local_dev_only` tại `127.0.0.1:5432` (hoặc điều chỉnh trong `appsettings.Development.json`).

> **Lưu ý blocker máy dev:** Nếu máy chưa cài Docker Desktop hoặc PostgreSQL service chưa khởi chạy, cổng 5432 sẽ không kết nối được và cần cài đặt/bật service trước khi thực hiện bước tiếp theo.

### 3. Áp dụng Migration vào Database
Sau khi PostgreSQL đã sẵn sàng:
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
