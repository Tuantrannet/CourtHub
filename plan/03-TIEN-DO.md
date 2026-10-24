# Nhật ký tiến độ CourtHub

- Mốc hiện tại: **0 — nền tảng** (Đang triển khai M0.1–M0.3).
- Đã thiết lập baseline Git cho toàn bộ workspace; cài đặt dotnet-ef 8.0.11 qua local tool manifest.
- Đã rà soát entity, thiết lập rõ ràng DeleteBehavior (Restrict cho các thực thể chứa dữ liệu kinh doanh/lịch sử, Cascade dọn dẹp quan hệ thành viên khi xóa CLB), bảo đảm composite FK Court(ClubId, Id) <-> Booking(ClubId, CourtId) phục vụ tenant isolation.
- Đã tạo migration `Initial` thành công bằng `dotnet tool run dotnet-ef`.
- Đã xây dựng `DevDataSeeder` transactional và idempotent (tạo 2 CLB mẫu cùng các sân trong môi trường Development).
- Đã kiểm chứng API: build sạch 0 lỗi 0 cảnh báo; `/health/live` trả về 200 OK; `/health/ready` trả về đúng 503 khi chưa kết nối database; xử lý khởi động an toàn khi DB chưa online.
- Chưa hoàn thành: Gate M0 do thiếu PostgreSQL runtime tại local (chưa có Docker/PostgreSQL service chạy trên cổng 5432).

## Tiếp theo

1. Chạy PostgreSQL dev (qua Docker Compose hoặc cài đặt PostgreSQL 16 Windows).
2. Chạy `dotnet tool run dotnet-ef database update` để apply migration vào DB thật (sau khi người dùng phê duyệt).
3. Chạy API, kích hoạt seed dev 2 CLB, kiểm tra `/health/ready` (200 OK), GET `/api/clubs` và GET `/api/clubs/{id}/courts`.
4. Sau khi hoàn thành Gate M0, chuyển sang M1: Auth + membership + tenant authorization.

| Ngày | Lát cắt | Kiểm tra | Rủi ro/việc còn lại |
| --- | --- | --- | --- |
| 2026-10-24 | Baseline Git & local tool dotnet-ef 8.x | `git ls-remote` xác nhận remote trống; `git init`; cài local tool manifest `dotnet-ef 8.0.11`; commit baseline `1a7fa30`. | Chờ người dùng phê duyệt trước khi push lên remote. |
| 2026-10-24 | Schema review & Migration Initial | Rà soát DeleteBehavior, UTC timestamptz, decimal precision, alternate key; chạy `dotnet tool run dotnet-ef migrations add Initial`; commit `f0fe5fc`. | Chưa apply migration vào DB thật do thiếu môi trường PostgreSQL. |
| 2026-10-24 | Dev data seeder (2 CLB + sân) | Tạo `DevDataSeeder` transactional + idempotent; tích hợp vào `Program.cs` cho dev; commit `0320538`. | Cần DB online để verify dữ liệu được ghi thật. |
| 2026-10-24 | Build, Health check & Docs | `dotnet build` 0 error 0 warning; chạy API test `/health/live` (200 OK) và `/health/ready` (503 Service Unavailable đúng mong đợi); cập nhật README. | **Blocker:** Máy dev chưa có Docker/Docker Compose và PostgreSQL port 5432 chưa mở. Không thể chạy `database update` hay GET clubs nếu chưa có DB. |
