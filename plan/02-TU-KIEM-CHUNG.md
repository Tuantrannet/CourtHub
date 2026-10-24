# Bài tự kiểm chứng trước khi ghi kỹ năng vào CV

Làm sau khi hoàn thành từng phần, trên nhánh riêng, không xem đáp án AI trước. Được tra tài liệu chính thức. Tự dự đoán điểm sửa, giải thích, thay đổi yêu cầu và tìm lỗi. Lưu commit/lệnh/log đã loại secret.

Mức 0: AI làm/chạy demo, chưa tự giải thích/sửa được. Mức 1: hoàn thành thực hành, giải thích đúng và kiểm tra lỗi. Mức 2: tự xử lý yêu cầu bất ngờ, debug, nêu tradeoff và vận hành. Chỉ ghi đã làm việc với kỹ năng khi đạt ít nhất 1; lời mạnh hơn như “thiết kế/vận hành” cần bằng chứng mức 2.

| Kỹ năng | Bài thực hành và câu hỏi bắt buộc | Bằng chứng/mức |
| --- | --- | --- |
| PostgreSQL + EF Core/LINQ | Thêm migration; filter/sort/page bằng LINQ; xem SQL và EXPLAIN ANALYZE; 20 request cùng giờ chỉ 1 thành công; backup/restore. Vì sao Any() chưa đủ? Constraint/transaction/index làm gì? Lỗi DB thành 409 thế nào? | Chưa làm |
| SaaS/tenant | Tạo CLB A/B; user A sửa ID API để đọc/ghi sân, booking, báo cáo, file của B; tất cả bị chặn ở backend. User thuộc hai CLB chọn quyền thế nào? | Chưa làm |
| Angular | Thêm giá cuối tuần từ form đến màn hình; sửa lỗi validation/API; test component/service. Route/guard/loading/401/403 xử lý đâu? | Chưa làm |
| Azure hoặc AWS | Tự deploy, HTTPS/secrets; gây lỗi bản thử, đọc log, rollback; restore DB; dự tính chi phí. Request đi qua thành phần nào? | Chưa làm |
| Kotlin Android | Build/run emulator hoặc thiết bị; API đổi response thì tự sửa; thử mất mạng/token hết hạn. Giải thích state/lifecycle/UI → API. | Chưa làm |
| KMP/iOS | Build/run app iOS thật bằng macOS/Xcode; đổi shared logic, kiểm tra Android+iOS; debug tích hợp. Android/KMP skeleton không tính iOS. | Chưa làm |
| Microservices | Dừng Notification lúc tạo booking, khởi động lại; kiểm tra retry/duplicate, booking vẫn đúng. Vì sao tách, ai sở hữu dữ liệu? | Chưa làm |

## Đề bài bất ngờ cuối khóa

“CLB A chỉ cho đặt trước 14 ngày, CLB B là 30 ngày. Nhân viên chỉ được hủy trước giờ chơi 2 tiếng. Cuối tuần có giá khác ngày thường.” Trong 30 phút đầu, tự xác định bảng/migration/domain/API/Angular/Android/test cần sửa. Sau đó triển khai nhánh riêng; nhờ AI review sau khi có phương án.

| Ngày | Kỹ năng | Đề bài/commit | Lệnh/kết quả | Giải thích/lỗi đã sửa | Mức 0–2 |
| --- | --- | --- | --- | --- | --- |
| | | | | | |

**CV trung thực:** chỉ Android thì ghi Kotlin Android; chỉ Azure thì ghi Azure; PostgreSQL qua EF Core vẫn cần hiểu SQL/migration/index/concurrency; SaaS cần chứng minh tenant isolation. **SSAS** là SQL Server Analysis Services, khác SaaS; project này không chứng minh SSAS.
