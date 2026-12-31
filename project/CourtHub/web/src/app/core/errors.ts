import { HttpErrorResponse } from '@angular/common/http';

const DEFAULTS: Record<number, string> = {
  0: 'Không kết nối được máy chủ. Kiểm tra mạng rồi thử lại.',
  400: 'Thông tin chưa hợp lệ. Kiểm tra lại các ô đã nhập.',
  401: 'Phiên đăng nhập đã hết hạn. Hãy đăng nhập lại.',
  403: 'Bạn không có quyền thực hiện việc này ở câu lạc bộ này.',
  404: 'Không tìm thấy dữ liệu. Có thể nó đã bị xóa.',
};

/** Text for the user. Callers pass the statuses that mean something specific to their action. */
export function errorMessage(error: unknown, specific: Record<number, string> = {}): string {
  const status = error instanceof HttpErrorResponse ? error.status : -1;
  return specific[status] ?? DEFAULTS[status] ?? 'Hệ thống đang gặp lỗi. Hãy thử lại sau.';
}
