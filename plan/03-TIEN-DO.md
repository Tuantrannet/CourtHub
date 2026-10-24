# Nhật ký tiến độ CourtHub

- Mốc hiện tại: **0 — nền tảng**.
- Đã viết tổng quan, kế hoạch triển khai chi tiết và bài tự kiểm chứng; backend .NET 8/EF Core/Npgsql ở work/courthub. Build thành công.
- Chưa hoàn thành Angular, mobile, auth, booking concurrency, cloud hay microservices.

## Tiếp theo

1. Chạy PostgreSQL dev, tạo EF migration đầu tiên, apply và seed 2 CLB.
2. Auth + membership + tenant authorization, test xuyên tenant.
3. Angular quản trị CLB/sân; booking concurrency và integration test.

| Ngày | Lát cắt | Kiểm tra | Rủi ro/việc còn lại |
| --- | --- | --- | --- |
| 2026-10-24 | Kế hoạch + backend scaffold | dotnet restore từ cache và dotnet build thành công (1 cảnh báo analyzer cache) | Chưa có Docker/PostgreSQL hoặc dotnet-ef; chưa chạy DB/migration. |
