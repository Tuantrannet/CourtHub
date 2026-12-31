import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { AuthService } from '../core/auth.service';
import { errorMessage } from '../core/errors';
import { Loader } from '../core/loader';
import { Availability, Booking, CourtSlots, PublicClub } from '../core/models';
import { lengthsFrom, priceOf } from '../core/slots';
import { addDays, formatMoney, isDate, toClock, toMinutes, todayIn } from '../core/time';
import { DayPicker } from '../shared/day-picker';

const DAYS_AHEAD = 30;

interface Selection {
  courtId: string;
  start: number;
  length: number;
  /** Stays the same when the same choice is sent again, so a lost answer never books twice. */
  requestId: string;
}

@Component({
  selector: 'app-book',
  imports: [RouterLink, DayPicker],
  template: `
    <p><a routerLink="/book">← Chọn câu lạc bộ khác</a></p>
    <h1>{{ club.value()?.name ?? 'Đặt sân' }}</h1>

    @if (club.state() === 'error') {
      <p class="alert" role="alert">{{ club.error() }}</p>
      <button type="button" (click)="loadClub()">Thử lại</button>
    } @else if (club.state() === 'ready' && !club.value()) {
      <p class="alert" role="alert">Không tìm thấy câu lạc bộ này.</p>
    } @else if (club.value()) {
      <app-day-picker [day]="day()" [min]="today()" [max]="lastDay()" (picked)="goTo($event)" />
      @if (message() && !messageCourt()) {
        <p class="alert" role="alert">{{ message() }}</p>
      }
      @switch (availability.state()) {
        @case ('loading') {
          <p class="empty" role="status">Đang tải giờ trống…</p>
        }
        @case ('error') {
          <p class="alert" role="alert">{{ availability.error() }}</p>
          <button type="button" (click)="loadDay()">Thử lại</button>
        }
        @case ('ready') {
          @if (closed()) {
            <p class="empty">Câu lạc bộ không mở cửa ngày này. Hãy chọn ngày khác.</p>
          } @else {
            <p class="hint">
              Chọn giờ bắt đầu. Mỗi lần đặt từ 1 đến 4 giờ, sân được giữ 15 phút để câu lạc bộ xác
              nhận.
            </p>
            @for (court of courts(); track court.id) {
              <section class="card court">
                <h2>{{ court.name }}</h2>
                <div class="slots">
                  @for (slot of court.slots; track slot.startAt; let i = $index) {
                    <button
                      type="button"
                      class="slot"
                      [class.taken]="!slot.isFree"
                      [class.chosen]="isChosen(court, i)"
                      [attr.aria-pressed]="isChosen(court, i)"
                      [disabled]="busy() || !canStart(court, i)"
                      [title]="hint(court, i)"
                      (click)="choose(court, i)"
                    >
                      {{ slot.time }}
                    </button>
                  }
                </div>
                @if (message() && messageCourt() === court.id) {
                  <p class="alert" role="alert">{{ message() }}</p>
                }
                @if (selection(); as chosen) {
                  @if (chosen.courtId === court.id) {
                    <div class="choice">
                      <label>
                        Từ {{ court.slots[chosen.start].time }} đến
                        <select [disabled]="busy()" (change)="setLength($event)">
                          @for (length of lengths(); track length) {
                            <option [value]="length" [selected]="length === chosen.length">
                              {{ endTime(court, chosen.start, length) }} ({{ hours(length) }} giờ)
                            </option>
                          }
                        </select>
                      </label>
                      <strong>{{ money(price(court, chosen)) }}</strong>
                      <button type="button" [disabled]="busy()" (click)="book(court)">
                        {{ busy() ? 'Đang giữ chỗ…' : signedIn() ? 'Giữ chỗ' : 'Đăng nhập để đặt' }}
                      </button>
                    </div>
                  }
                }
              </section>
            } @empty {
              <p class="empty">Câu lạc bộ chưa có sân nào đang hoạt động.</p>
            }
          }
        }
      }
    } @else {
      <p class="empty" role="status">Đang tải câu lạc bộ…</p>
    }
  `,
})
export class BookPage {
  /** Filled from the route and the query string by the router. */
  readonly clubId = input.required<string>();
  readonly date = input<string>();

  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly auth = inject(AuthService);

  protected readonly club = new Loader<PublicClub | null>();
  protected readonly availability = new Loader<Availability>();
  protected readonly signedIn = computed(() => this.auth.profile() !== null);
  protected readonly today = computed(() => todayIn(this.club.value()?.timeZoneId ?? 'UTC'));
  protected readonly lastDay = computed(() => addDays(this.today(), DAYS_AHEAD));
  protected readonly day = computed(() => {
    const date = this.date();
    return isDate(date) && date >= this.today() && date <= this.lastDay() ? date : this.today();
  });
  protected readonly courts = computed(() => this.availability.value()?.courts ?? []);
  protected readonly closed = computed(
    () => this.courts().length > 0 && this.courts().every((c) => c.slots.length === 0),
  );
  protected readonly selection = signal<Selection | null>(null);
  protected readonly lengths = computed(() => {
    const chosen = this.selection();
    const court = this.courts().find((c) => c.id === chosen?.courtId);
    return chosen && court ? lengthsFrom(court.slots, chosen.start) : [];
  });
  protected readonly message = signal('');
  /** Shown next to the button that was pressed: on a phone, the top of the page is out of sight. */
  private readonly attemptedCourt = signal<string | null>(null);
  protected readonly messageCourt = computed(
    () => this.courts().find((c) => c.id === this.attemptedCourt())?.id ?? null,
  );
  protected readonly busy = signal(false);
  protected readonly money = formatMoney;
  protected readonly hours = (length: number) => (length / 2).toLocaleString('vi-VN');

  constructor() {
    effect((onCleanup) => {
      this.clubId();
      untracked(() => this.loadClub());
      onCleanup(() => this.club.cancel());
    });
    effect((onCleanup) => {
      const club = this.club.value();
      this.day();
      if (club) {
        untracked(() => {
          this.message.set('');
          this.loadDay();
        });
      }
      onCleanup(() => this.availability.cancel());
    });
  }

  protected loadClub(): void {
    const id = this.clubId();
    this.club.load(
      this.http
        .get<PublicClub[]>('/api/clubs')
        .pipe(map((clubs) => clubs.find((c) => c.id === id) ?? null)),
    );
  }

  protected loadDay(keep = false): void {
    this.selection.set(null);
    this.availability.load(
      this.http.get<Availability>(`/api/clubs/${this.clubId()}/availability`, {
        params: { date: this.day() },
      }),
      keep,
    );
  }

  /** The day lives in the address, so reload, back and signing in all return to it. */
  protected goTo(date: string): void {
    void this.router.navigate([], { queryParams: { date }, replaceUrl: true });
  }

  protected canStart(court: CourtSlots, index: number): boolean {
    return lengthsFrom(court.slots, index).length > 0;
  }

  protected hint(court: CourtSlots, index: number): string {
    if (!court.slots[index].isFree) return 'Không còn trống';
    return this.canStart(court, index) ? '' : 'Không đủ 1 giờ trống liền nhau từ giờ này';
  }

  protected isChosen(court: CourtSlots, index: number): boolean {
    const chosen = this.selection();
    return (
      chosen?.courtId === court.id && index >= chosen.start && index < chosen.start + chosen.length
    );
  }

  protected choose(court: CourtSlots, start: number): void {
    this.message.set('');
    this.select(court.id, start, lengthsFrom(court.slots, start)[0]);
  }

  protected setLength(event: Event): void {
    const chosen = this.selection();
    if (chosen)
      this.select(chosen.courtId, chosen.start, Number((event.target as HTMLSelectElement).value));
  }

  protected endTime(court: CourtSlots, start: number, length: number): string {
    return toClock(toMinutes(court.slots[start + length - 1].time) + 30);
  }

  protected price(court: CourtSlots, chosen: Selection): number {
    return priceOf(court.slots, chosen.start, chosen.length);
  }

  protected async book(court: CourtSlots): Promise<void> {
    const chosen = this.selection();
    if (!chosen || this.busy()) return;
    if (!this.signedIn()) {
      await this.router.navigate(['/login'], { queryParams: { returnUrl: this.router.url } });
      return;
    }

    this.busy.set(true);
    this.message.set('');
    this.attemptedCourt.set(court.id);
    try {
      await firstValueFrom(
        this.http.post<Booking>('/api/bookings', {
          courtId: court.id,
          startAt: court.slots[chosen.start].startAt,
          endAt: court.slots[chosen.start + chosen.length - 1].endAt,
          requestId: chosen.requestId,
        }),
      );
      await this.router.navigateByUrl('/bookings');
    } catch (error) {
      this.message.set(
        errorMessage(error, {
          400: 'Không đặt được giờ này nữa. Giờ mở cửa có thể vừa thay đổi, hãy chọn lại.',
          404: 'Sân này không còn nhận đặt. Hãy chọn sân khác.',
          409: 'Vừa có người đặt giờ này trước bạn. Hãy chọn giờ khác.',
        }),
      );
      // These answers mean the screen is out of date. After a network error, keep the choice for a retry.
      if (error instanceof HttpErrorResponse && [400, 404, 409].includes(error.status))
        this.loadDay(true);
    } finally {
      this.busy.set(false);
    }
  }

  private select(courtId: string, start: number, length: number): void {
    this.selection.set({ courtId, start, length, requestId: crypto.randomUUID() });
  }
}
