# CourtHub

SaaS đặt sân cầu lông cho nhiều CLB. Xem `plan/01-TONG-QUAN-VA-LO-TRINH.md` và `plan/04-KE-HOACH-TRIEN-KHAI.md` trong gói dự án.

## Hiện trạng

Backend .NET 8 có entity, EF Core/Npgsql và API đọc. Build thành công. Chưa có auth, migration chạy trên PostgreSQL, endpoint ghi booking, Angular hoặc mobile. Không dùng stored procedure; nghiệp vụ truy vấn/cập nhật bằng EF Core + LINQ. Chỉ mở API ghi khi tenant authorization và constraint chống lịch chồng nhau được kiểm chứng.

## Chạy local (khi có Docker và dotnet-ef)

1. `docker compose up -d`
2. Cài `dotnet-ef` tương ứng EF Core 8 nếu máy chưa có.
3. `dotnet ef migrations add Initial --project src/CourtHub.Api`
4. `dotnet ef database update --project src/CourtHub.Api`
5. `dotnet run --project src/CourtHub.Api`

Connection string mẫu chỉ dành cho local. Trên môi trường thật dùng secret hoặc biến môi trường `ConnectionStrings__CourtHub`. Chưa chạy được các bước database trong môi trường khởi tạo vì không có Docker/PostgreSQL và dotnet-ef.
