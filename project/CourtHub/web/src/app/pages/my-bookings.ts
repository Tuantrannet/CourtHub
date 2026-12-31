import { HttpClient } from '@angular/common/http';
import { Component, effect, inject, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { errorMessage } from '../core/errors';
import { Loader } from '../core/loader';
import { Booking, BookingPage } from '../core/models';
import { formatDay, formatMoney, formatRange } from '../core/time';
import { StatusTag } from '../shared/status-tag';

const CANCEL_NOTICE_MS = 2 * 60 * 60 * 1000;

@Component({
  selector: 'app-my-bookings',
  imports: [RouterLink, StatusTag],
  template: `
    <h1>Đơn của tôi</h1>
    @switch (bookings.state()) {
      @case ('loading') {
        <p class="empty" role="status">Đang tải đơn đặt sân…</p>
      }
      @case ('error') {
        <p class="alert" role="alert">{{ bookings.error() }}</p>
        <button type="button" (click)="reload()">Thử lại</button>
      }
      @case ('ready') {
        <button type="button" class="quiet" [disabled]="busy()" (click)="reload(true)">
          Cập nhật
        </button>
        @if (message()) {
          <p class="alert" role="alert">{{ message() }}</p>
        }
        <ul class="rows">
          @for (booking of bookings.value()!.items; track booking.id) {
            <li class="card row">
              <div class="what">
                <strong>{{ range(booking) }} · {{ dayOf(booking) }}</strong>
                <span>{{ booking.courtName }}, {{ booking.clubName }}</span>
                <span>{{ money(booking.price) }}</span>
              </div>
              <app-status-tag [booking]="booking" />
              @if (canCancel(booking)) {
                <span class="actions">
                  <button
                    type="button"
                    class="quiet danger"
                    [disabled]="busy()"
                    (click)="cancel(booking)"
                  >
                    Hủy đơn
                  </button>
                </span>
              }
            </li>
          } @empty {
            <li class="empty">Bạn chưa có đơn nào. <a routerLink="/book">Đặt sân</a></li>
          }
        </ul>
        @if (page() > 1 || bookings.value()!.hasMore) {
          <p class="pager">
            <button type="button" class="quiet" [disabled]="page() === 1" (click)="turn(-1)">
              Trang trước
            </button>
            <span>Trang {{ page() }}</span>
            <button
              type="button"
              class="quiet"
              [disabled]="!bookings.value()!.hasMore"
              (click)="turn(1)"
            >
              Trang sau
            </button>
          </p>
        }
      }
    }
  `,
})
export class MyBookingsPage {
  private readonly http = inject(HttpClient);
  protected readonly bookings = new Loader<BookingPage>();
  protected readonly page = signal(1);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly money = formatMoney;

  constructor() {
    effect((onCleanup) => {
      this.page();
      untracked(() => this.reload());
      onCleanup(() => this.bookings.cancel());
    });
  }

  protected reload(keep = false): void {
    this.message.set('');
    this.load(keep);
  }

  protected turn(step: number): void {
    this.page.update((page) => page + step);
  }

  protected range = (b: Booking) => formatRange(b.startAt, b.endAt, b.timeZoneId);
  protected dayOf = (b: Booking) => formatDay(b.startAt, b.timeZoneId);

  /** Only decides whether to show the button; the API applies the same rule again. */
  protected canCancel(booking: Booking): boolean {
    const untilStart = Date.parse(booking.startAt) - Date.now();
    return (
      (booking.status === 'Held' && untilStart > 0) ||
      (booking.status === 'Confirmed' && untilStart >= CANCEL_NOTICE_MS)
    );
  }

  protected async cancel(booking: Booking): Promise<void> {
    if (this.busy() || !confirm(`Hủy đơn ${this.range(booking)} · ${this.dayOf(booking)}?`)) return;
    this.busy.set(true);
    this.message.set('');
    try {
      const updated = await firstValueFrom(
        this.http.post<Booking>(`/api/bookings/${booking.id}/cancel`, null),
      );
      this.bookings.value.update(
        (page) =>
          page && { ...page, items: page.items.map((b) => (b.id === updated.id ? updated : b)) },
      );
    } catch (error) {
      this.message.set(
        errorMessage(error, {
          409: 'Không hủy được đơn này nữa. Đơn đã xác nhận phải hủy trước giờ chơi ít nhất 2 giờ.',
        }),
      );
      this.load(true);
    } finally {
      this.busy.set(false);
    }
  }

  private load(keep: boolean): void {
    this.bookings.load(
      this.http.get<BookingPage>('/api/me/bookings', { params: { page: this.page() } }),
      keep,
    );
  }
}
