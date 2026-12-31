# Nhật ký tiến độ CourtHub

- Mốc hiện tại: **0 — nền tảng**: M0.1–M0.5 đã kiểm chứng trên PostgreSQL 16.16 cài trực tiếp trên Windows. Việc kế tiếp là M1.1.
- Đã thiết lập baseline Git cho toàn bộ workspace; cài đặt dotnet-ef 8.0.11 qua local tool manifest.
- Đã rà soát entity, thiết lập rõ ràng DeleteBehavior (Restrict cho các thực thể chứa dữ liệu kinh doanh/lịch sử, Cascade dọn dẹp quan hệ thành viên khi xóa CLB), bảo đảm composite FK Court(ClubId, Id) <-> Booking(ClubId, CourtId) phục vụ tenant isolation.
- Đã tạo migration `Initial` thành công bằng `dotnet tool run dotnet-ef`.
- Đã xây dựng `DevDataSeeder` transactional và idempotent (tạo 2 CLB mẫu cùng các sân trong môi trường Development).
- Đã áp migration `Initial` vào hai database trống; schema dump giống hệt nhau; EF báo không có thay đổi model chưa tạo migration.
- Đã kiểm chứng API với DB thật: `/health/live` và `/health/ready` trả 200; GET clubs trả 2 CLB; GET courts trả 3 và 2 sân. Khởi động lại API không tạo trùng dữ liệu (vẫn 2 CLB, 5 sân).
- Composite FK đã từ chối booking của CLB Ba Đình trỏ tới sân của CLB Cầu Giấy (thử bằng SQL trong transaction đã rollback).
- Chưa có: project test tự động, auth, tenant authorization, exclusion constraint chống trùng lịch, Angular, Android. Phương án Docker Compose chưa được thử.

## Tiếp theo

1. M1.1: viết ADR chọn giải pháp auth (ASP.NET Core Identity + JWT), vòng đời token, role theo CLB.
2. M1.2: đăng ký/đăng nhập, tạo CLB + owner membership trong một transaction; tạo project integration test chạy với PostgreSQL thật.

| Ngày | Lát cắt | Kiểm tra | Rủi ro/việc còn lại |
| --- | --- | --- | --- |
| 2026-10-24 | Baseline Git & local tool dotnet-ef 8.x | `git ls-remote` xác nhận remote trống; `git init`; cài local tool manifest `dotnet-ef 8.0.11`; commit baseline `1a7fa30`. | Chờ người dùng phê duyệt trước khi push lên remote. |
| 2026-10-24 | Schema review & Migration Initial | Rà soát DeleteBehavior, UTC timestamptz, decimal precision, alternate key; chạy `dotnet tool run dotnet-ef migrations add Initial`; commit `f0fe5fc`. | Chưa apply migration vào DB thật do thiếu môi trường PostgreSQL. |
| 2026-10-24 | Dev data seeder (2 CLB + sân) | Tạo `DevDataSeeder` transactional + idempotent; tích hợp vào `Program.cs` cho dev; commit `0320538`. | Cần DB online để verify dữ liệu được ghi thật. |
| 2026-10-24 | Build, Health check & Docs | `dotnet build` 0 error 0 warning; chạy API test `/health/live` (200 OK) và `/health/ready` (503 Service Unavailable đúng mong đợi); cập nhật README. | **Blocker:** Máy dev chưa có Docker/Docker Compose và PostgreSQL port 5432 chưa mở. Không thể chạy `database update` hay GET clubs nếu chưa có DB. |
| 2026-12-31 | M0.1–M0.5: PostgreSQL thật, migration, seed | Cài PostgreSQL 16.16 qua winget; `dotnet build` 0 error 0 warning; `dotnet-ef database update` trên `courthub` và `courthub_verify`; `pg_dump -s` hai DB giống nhau; chạy API 2 lần, health/clubs/courts đều 200, số bản ghi không đổi. Đổi múi giờ seed sang IANA `Asia/Ho_Chi_Minh`; sửa đường dẫn trong README. | Không chạy hai lệnh `dotnet-ef` song song trên cùng project (tranh file trong `obj`). Kiểm tra mới làm thủ công, chưa có test tự động. |
