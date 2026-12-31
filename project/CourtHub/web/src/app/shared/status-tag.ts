import { Component, computed, input } from '@angular/core';
import { Booking, BookingStatus } from '../core/models';
import { formatClock } from '../core/time';

const LABELS: Record<BookingStatus, string> = {
  Held: 'Chờ xác nhận',
  Confirmed: 'Đã xác nhận',
  Cancelled: 'Đã hủy',
  Expired: 'Hết hạn giữ chỗ',
  Completed: 'Đã chơi xong',
};

@Component({
  selector: 'app-status-tag',
  template: `<span class="tag" [class.wait]="booking().status === 'Held'" [class.off]="over()">{{
    label()
  }}</span>`,
})
export class StatusTag {
  readonly booking = input.required<Booking>();
  protected readonly over = computed(() => !['Held', 'Confirmed'].includes(this.booking().status));
  protected readonly label = computed(() => {
    const { status, holdExpiresAt, timeZoneId } = this.booking();
    return holdExpiresAt
      ? `${LABELS[status]}, giữ đến ${formatClock(holdExpiresAt, timeZoneId)}`
      : LABELS[status];
  });
}
