# ADR-001: Xác thực và quyền theo CLB

- Trạng thái: chấp nhận, 2027-01-01 (M1.1)

## Vấn đề

Web Angular và app Android cùng gọi một API. Cần biết người gọi là ai, và quyền của họ ở từng CLB. Một người có thể là chủ CLB A và nhân viên CLB B.

## Các lựa chọn

| Lựa chọn | Ưu điểm | Nhược điểm |
| --- | --- | --- |
| Cookie phiên | Dễ thu hồi; JavaScript không đọc được cookie HttpOnly | Phải chống CSRF; kém tiện cho app Android |
| Endpoint có sẵn của Identity (`MapIdentityApi`) | Rất ít code | Token riêng của ASP.NET, không phải JWT; khó tùy chỉnh việc thu hồi |
| **Identity + JWT + refresh token** | Dùng chung cho web và Android; kiểm soát được vòng đời token | Phải tự viết và test phần refresh token |
| Dịch vụ ngoài (Entra ID, Auth0) | Không phải giữ mật khẩu | Phụ thuộc bên ngoài, che mất phần cần học |

## Quyết định

1. **ASP.NET Core Identity** quản lý user, băm mật khẩu và khóa tạm khi nhập sai nhiều lần. Không tự viết thuật toán băm.
2. **Access token** là JWT ký HS256, sống 15 phút, chỉ chứa ID người dùng. **Không chứa vai trò.**
3. **Quyền theo CLB** luôn đọc từ bảng `ClubMemberships` lúc thao tác. Không dùng role toàn cục của Identity.
4. **Refresh token** là chuỗi ngẫu nhiên, sống 14 ngày, database chỉ lưu bản băm SHA-256. Mỗi token dùng một lần rồi đổi token mới (rotation).
5. Refresh token đã dùng mà xuất hiện lại thì coi như bị lộ: thu hồi mọi token của lần đăng nhập đó.
6. Khóa ký nằm ở cấu hình `Jwt:SigningKey`, không nằm trong Git. Riêng môi trường Development, nếu thiếu khóa thì API tự sinh khóa tạm khi khởi động.
7. **Web (bổ sung ở M1.4):** access token chỉ nằm trong bộ nhớ của trang; refresh token nằm trong cookie `HttpOnly`, `Secure`, `SameSite=Strict`, chỉ gửi tới `/api/auth/web`. Không dùng `localStorage`, vì script chạy được trong trang là đọc được token. App Android dùng `/api/auth/*` và nhận refresh token trong body.

## Hệ quả

- Gỡ nhân viên khỏi CLB có hiệu lực ngay, đổi lại mỗi thao tác quản trị tốn thêm một truy vấn.
- Đăng xuất thu hồi refresh token, nhưng access token đã phát vẫn dùng được tối đa 15 phút.
- Client gửi hai yêu cầu refresh song song bằng cùng một token sẽ bị đăng xuất. Client phải gộp thành một yêu cầu.
- Dùng khóa tạm ở Development thì khởi động lại API là access token cũ hết hiệu lực.
- Đăng ký trả lỗi khi email đã tồn tại, nên người ngoài có thể dò email. Chấp nhận ở MVP; xử lý khi có xác minh email.
- Chưa có xác minh email, quên mật khẩu và giới hạn tần suất theo IP. Phải bổ sung trước khi mở công khai (M4).
- Web và API phải cùng site: lúc dev dùng proxy của Angular, khi deploy dùng chung domain qua reverse proxy. Nhờ vậy không cần mở CORS.
- Tải lại trang là mất access token, nên web gọi refresh khi khởi động. Nhiều tab dùng chung cookie nên phải lần lượt refresh (Web Locks), nếu không sẽ bị coi là dùng lại token.
- Cookie `HttpOnly` không chống được XSS hoàn toàn: script độc vẫn gọi được API khi trang đang mở, nhưng không mang refresh token đi nơi khác được.
