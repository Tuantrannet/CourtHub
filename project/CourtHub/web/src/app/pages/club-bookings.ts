import { HttpClient } from '@angular/common/http';
import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom, map, switchMap } from 'rxjs';
import { errorMessage } from '../core/errors';
import { Loader } from '../core/loader';
import { Booking, ClubBooking, PublicClub } from '../core/models';
import { formatMoney, formatRange, isDate, todayIn } from '../core/time';
import { ClubHeader } from '../shared/club-header';
import { DayPicker } from '../shared/day-picker';
import { StatusTag } from '../shared/status-tag';

interface ClubDay {
  day: string;
  bookings: ClubBooking[];
}

@Component({
  selector: 'app-club-bookings',
  imports: [ClubHeader, DayPicker, StatusTag],
  template: `
    <app-club-header [clubId]="clubId()" />
    @switch (data.state()) {
      @case ('loading') {
        <p class="empty" role="status">Đang tải đơn đặt sân…</p>
      }
      @case ('error') {
        <p class="alert" role="alert">{{ data.error() }}</p>
        <button type="button" (click)="reload()">Thử lại</button>
      }
      @case ('ready') {
        <app-day-picker [day]="data.value()!.day" (picked)="goTo($event)" />
        <dl class="stats">
          <div>
            <dt>Chờ xác nhận</dt>
            <dd>{{ count('Held') }}</dd>
          </div>
          <div>
            <dt>Đã xác nhận</dt>
            <dd>{{ count('Confirmed') }}</dd>
          </div>
        </dl>
        <button type="button" class="quiet" [disabled]="busy()" (click)="reload(true)">
          Cập nhật
        </button>
        @if (message()) {
          <p class="alert" role="alert">{{ message() }}</p>
        }
        <ul class="rows">
          @for (item of data.value()!.bookings; track item.booking.id) {
            <li class="card row">
              <div class="what">
                <strong>{{ range(item.booking) }} · {{ item.booking.courtName }}</strong>
                <span>{{ item.playerEmail }}</span>
                <span>{{ money(item.booking.price) }}</span>
              </div>
              <app-status-tag [booking]="item.booking" />
              @if (canChange(item.booking)) {
                <span class="actions">
                  @if (item.booking.status === 'Held') {
                    <button type="button" [disabled]="busy()" (click)="change(item, 'confirm')">
                      Xác nhận
                    </button>
                  }
                  <button
                    type="button"
                    class="quiet danger"
                    [disabled]="busy()"
                    (click)="change(item, 'cancel')"
                  >
                    Hủy đơn
                  </button>
                </span>
              }
            </li>
          } @empty {
            <li class="empty">Ngày này chưa có đơn nào.</li>
          }
        </ul>
      }
    }
  `,
})
export class ClubBookingsPage {
  /** Filled from the route and the query string by the router. */
  readonly clubId = input.required<string>();
  readonly date = input<string>();

  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  protected readonly data = new Loader<ClubDay>();
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly money = formatMoney;
  private readonly statuses = computed(
    () => this.data.value()?.bookings.map((b) => b.booking.status) ?? [],
  );

  constructor() {
    effect((onCleanup) => {
      this.clubId();
      this.date();
      untracked(() => this.reload());
      onCleanup(() => this.data.cancel());
    });
  }

  protected reload(keep = false): void {
    this.message.set('');
    this.load(keep);
  }

  protected goTo(date: string): void {
    void this.router.navigate([], { queryParams: { date }, replaceUrl: true });
  }

  protected count(status: Booking['status']): number {
    return this.statuses().filter((s) => s === status).length;
  }

  protected range = (b: Booking) => formatRange(b.startAt, b.endAt, b.timeZoneId);

  /** Only decides which buttons to show; the API applies the same rule again. */
  protected canChange(booking: Booking): boolean {
    return (
      (booking.status === 'Held' || booking.status === 'Confirmed') &&
      Date.parse(booking.startAt) > Date.now()
    );
  }

  protected async change(item: ClubBooking, action: 'confirm' | 'cancel'): Promise<void> {
    if (this.busy()) return;
    const { booking } = item;
    if (
      action === 'cancel' &&
      !confirm(`Hủy đơn ${this.range(booking)} · ${booking.courtName} của ${item.playerEmail}?`)
    )
      return;

    this.busy.set(true);
    this.message.set('');
    try {
      const updated = await firstValueFrom(
        this.http.post<Booking>(`${this.url()}/${booking.id}/${action}`, null),
      );
      this.data.value.update(
        (data) =>
          data && {
            ...data,
            bookings: data.bookings.map((b) =>
              b.booking.id === updated.id ? { ...b, booking: updated } : b,
            ),
          },
      );
    } catch (error) {
      this.message.set(
        errorMessage(error, {
          409:
            action === 'confirm'
              ? 'Không xác nhận được: đơn đã hết hạn giữ chỗ hoặc đã bị hủy.'
              : 'Không hủy được: đơn đã bắt đầu hoặc không còn hiệu lực.',
        }),
      );
      this.load(true);
    } finally {
      this.busy.set(false);
    }
  }

  private load(keep: boolean): void {
    const wanted = this.date();
    const list = (day: string) =>
      this.http
        .get<ClubBooking[]>(this.url(), { params: { date: day } })
        .pipe(map((bookings) => ({ day, bookings })));

    if (isDate(wanted)) {
      this.data.load(list(wanted), keep);
      return;
    }
    // Without a day in the address, "today" is today at the club, wherever the owner is.
    const id = this.clubId();
    this.data.load(
      this.http
        .get<PublicClub[]>('/api/clubs')
        .pipe(
          switchMap((clubs) =>
            list(todayIn(clubs.find((c) => c.id === id)?.timeZoneId ?? 'Asia/Ho_Chi_Minh')),
          ),
        ),
      keep,
    );
  }

  private url(): string {
    return `/api/clubs/${this.clubId()}/manage/bookings`;
  }
}
