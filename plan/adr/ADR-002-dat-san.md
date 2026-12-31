# ADR-002: Quy tắc đặt sân, thời gian và chống trùng lịch

- Trạng thái: chấp nhận, 2027-01-01 (M2.1)

## Vấn đề

Nhiều người có thể đặt cùng một sân cùng lúc. Cần quy tắc rõ về thời gian, giữ chỗ, hủy, và một cơ chế bảo đảm không bao giờ có hai đơn chồng giờ.

## Quy tắc

| Quy tắc | Giá trị |
| --- | --- |
| Khoảng thời gian | `[StartAt, EndAt)`: tính giờ bắt đầu, không tính giờ kết thúc |
| Bước giờ và thời lượng | Bước 30 phút, từ 1 đến 4 giờ |
| Giờ mở cửa | Theo từng thứ trong tuần, theo múi giờ của CLB; thứ không khai báo là nghỉ |
| Qua nửa đêm | Không hỗ trợ; được kết thúc đúng 24:00 |
| Đặt trước | Tối đa 30 ngày |
| Giữ chỗ | Đơn mới ở trạng thái Held trong 15 phút, chờ chủ sân hoặc nhân viên xác nhận |
| Người chơi hủy | Đơn Held: bất kỳ lúc nào trước giờ chơi. Đơn Confirmed: trước giờ chơi ít nhất 2 giờ |
| CLB hủy | Trước giờ chơi |
| Giá | Theo khung giờ của từng thứ; chụp vào đơn **lúc giữ chỗ** để người chơi biết trước số tiền, xác nhận không tính lại |
| Ngừng sân, đổi giờ, đổi giá | Chỉ ảnh hưởng đơn mới; đơn đã có giữ nguyên |

Trạng thái: `Held → Confirmed → Completed`; `Held → Expired`; `Held/Confirmed → Cancelled`. Chỉ `Held` và `Confirmed` chiếm chỗ.

## Quyết định

1. **Lưu UTC**, tính giờ mở cửa và giá theo múi giờ của CLB. Khoảng đặt có đổi giờ mùa (DST) ở giữa bị từ chối.
2. **PostgreSQL exclusion constraint** trên `CourtId` và `tstzrange(StartAt, EndAt, '[)')`, chỉ áp dụng cho `Held` và `Confirmed`, là nơi quyết định cuối cùng. API đổi lỗi vi phạm thành HTTP 409.
3. **Đổi trạng thái bằng một lệnh UPDATE có điều kiện** (ví dụ chỉ xác nhận khi đơn còn Held và chưa hết hạn), không đọc rồi mới ghi.
4. **Đơn giữ chỗ quá hạn** được background worker chuyển sang Expired. Lúc có người đặt mới, API dọn ngay đơn quá hạn của sân đó, nên không phải chờ worker.
5. **Gửi lại an toàn**: client gửi kèm `requestId`. Gửi lại cùng `requestId` thì nhận lại đơn cũ thay vì tạo đơn mới.
6. **Đặt, xác nhận và hủy trên cùng một sân phải xếp hàng** bằng khóa dòng `Courts` trong transaction (bổ sung 2027-01-01). Constraint vẫn là nơi bảo đảm dữ liệu đúng; khóa chỉ để tránh deadlock. Trước khi có khóa, nhiều lệnh ghi chồng giờ chờ lẫn nhau thành vòng, PostgreSQL mất khoảng 1 giây để phát hiện mỗi vòng, và có lần cả 3 lần thử đều thất bại nên API trả 500 thay vì 409.

## Lựa chọn đã loại

- Chỉ kiểm tra `Any()` rồi `SaveChanges()`: hai request cùng thấy trống rồi cùng ghi.
- Unique index trên `(CourtId, StartAt)`: không chặn được 18:00–20:00 với 19:00–21:00.
- Chia sẵn từng ô 30 phút thành dòng dữ liệu và dùng unique index: chặn được trùng nhưng một đơn thành nhiều dòng, khó đổi quy tắc bước giờ.

## Hệ quả

- Ràng buộc cần extension `btree_gist`; PostgreSQL từ bản 13 cho phép chủ database tự bật.
- Test chống trùng phải chạy trên PostgreSQL thật.
- Chưa giới hạn số đơn giữ chỗ của một người, và chưa lưu ai đã xác nhận hay hủy đơn. Bổ sung khi làm BookingEvents/outbox (M5).
