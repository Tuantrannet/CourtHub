import { HttpClient } from '@angular/common/http';
import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AuthService } from '../core/auth.service';
import { errorMessage } from '../core/errors';
import { Loader } from '../core/loader';
import {
  DayDraft,
  Schedule,
  findProblem,
  startOfBand,
  toDrafts,
  toSchedule,
} from '../core/schedule';
import { formatMoney, toClock, toMinutes } from '../core/time';
import { ClubHeader } from '../shared/club-header';

const END_OF_DAY = 24 * 60;
const TIMES = Array.from({ length: 49 }, (_, i) => toClock(i * 30));

@Component({
  selector: 'app-schedule',
  imports: [ClubHeader],
  template: `
    <app-club-header [clubId]="clubId()" />
    @switch (saved.state()) {
      @case ('loading') {
        <p class="empty" role="status">Đang tải giờ mở cửa…</p>
      }
      @case ('error') {
        <p class="alert" role="alert">{{ saved.error() }}</p>
        <button type="button" (click)="reload()">Thử lại</button>
      }
      @case ('ready') {
        @if (isOwner()) {
          <p class="hint">Thay đổi chỉ áp dụng cho đơn mới. Đơn đã đặt giữ nguyên giờ và giá.</p>
          <ul class="rows">
            @for (day of days(); track day.day; let d = $index) {
              <li class="card">
                <div class="row">
                  <label class="check">
                    <input
                      type="checkbox"
                      [checked]="day.open"
                      (change)="edit(d, { open: checked($event) })"
                    />
                    {{ day.label }}
                  </label>
                  @if (day.open) {
                    <label class="inline">
                      Mở cửa lúc
                      <select (change)="edit(d, { opensAt: text($event) })">
                        @for (time of times.slice(0, -1); track time) {
                          <option [value]="time" [selected]="time === day.opensAt">
                            {{ time }}
                          </option>
                        }
                      </select>
                    </label>
                    <span class="actions">
                      <button type="button" class="quiet" (click)="copyToWeek(day)">
                        Chép sang cả tuần
                      </button>
                    </span>
                  } @else {
                    <span class="tag off">Nghỉ</span>
                  }
                </div>
                @if (day.open) {
                  <ul class="bands">
                    @for (band of day.bands; track $index; let b = $index) {
                      <li class="row">
                        <label class="inline">
                          Từ {{ startOfBand(day, b) }} đến
                          <select (change)="editBand(d, b, { to: text($event) })">
                            @for (time of times.slice(1); track time) {
                              <option [value]="time" [selected]="time === band.to">
                                {{ time }}
                              </option>
                            }
                          </select>
                        </label>
                        <label class="inline">
                          Giá mỗi giờ (đ)
                          <input
                            type="number"
                            min="0"
                            step="1000"
                            [value]="band.pricePerHour ?? ''"
                            (input)="editBand(d, b, { pricePerHour: price($event) })"
                          />
                        </label>
                        @if (day.bands.length > 1) {
                          <button type="button" class="quiet danger" (click)="removeBand(d, b)">
                            Bỏ khung
                          </button>
                        }
                      </li>
                    }
                  </ul>
                  <button
                    type="button"
                    class="quiet"
                    [disabled]="closesAt(day) === '24:00'"
                    (click)="addBand(d)"
                  >
                    Thêm khung giá sau {{ closesAt(day) }}
                  </button>
                }
              </li>
            }
          </ul>
          @if (message()) {
            <p class="alert" role="alert">{{ message() }}</p>
          }
          <p class="save">
            <button type="button" [disabled]="busy() || !changed()" (click)="save()">
              {{ busy() ? 'Đang lưu…' : 'Lưu cả tuần' }}
            </button>
            <span role="status">{{ changed() ? 'Có thay đổi chưa lưu.' : done() }}</span>
          </p>
        } @else {
          <p class="hint">Bạn là nhân viên nên chỉ xem được giờ mở cửa và giá.</p>
          <ul class="rows">
            @for (day of days(); track day.day) {
              <li class="card row">
                <strong>{{ day.label }}</strong>
                @if (day.open) {
                  <ul>
                    @for (band of day.bands; track $index; let b = $index) {
                      <li>
                        {{ startOfBand(day, b) }}–{{ band.to }}:
                        {{ money(band.pricePerHour ?? 0) }}/giờ
                      </li>
                    }
                  </ul>
                } @else {
                  <span class="tag off">Nghỉ</span>
                }
              </li>
            }
          </ul>
        }
      }
    }
  `,
})
export class SchedulePage {
  /** Filled from the route by the router. */
  readonly clubId = input.required<string>();

  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);

  protected readonly saved = new Loader<Schedule>();
  protected readonly days = signal<DayDraft[]>([]);
  protected readonly changed = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly done = signal('');
  /** Only decides what to show; the API checks the role again. */
  protected readonly isOwner = computed(
    () => this.auth.profile()?.clubs.find((c) => c.clubId === this.clubId())?.role === 'Owner',
  );
  protected readonly times = TIMES;
  protected readonly startOfBand = startOfBand;
  protected readonly money = formatMoney;

  constructor() {
    effect((onCleanup) => {
      this.clubId();
      untracked(() => this.reload());
      onCleanup(() => this.saved.cancel());
    });
    effect(() => {
      const schedule = this.saved.value();
      if (schedule) this.days.set(toDrafts(schedule));
      this.changed.set(false);
    });
  }

  protected reload(): void {
    this.message.set('');
    this.done.set('');
    this.saved.load(this.http.get<Schedule>(this.url()));
  }

  protected closesAt = (day: DayDraft) => day.bands[day.bands.length - 1].to;
  protected text = (event: Event) => (event.target as HTMLSelectElement).value;
  protected checked = (event: Event) => (event.target as HTMLInputElement).checked;
  protected price(event: Event): number | null {
    const value = (event.target as HTMLInputElement).valueAsNumber;
    return Number.isNaN(value) ? null : value;
  }

  protected edit(index: number, change: Partial<DayDraft>): void {
    this.days.update((days) => days.map((day, i) => (i === index ? { ...day, ...change } : day)));
    this.changed.set(true);
    this.message.set('');
  }

  protected editBand(day: number, index: number, change: Partial<DayDraft['bands'][0]>): void {
    this.edit(day, {
      bands: this.days()[day].bands.map((b, i) => (i === index ? { ...b, ...change } : b)),
    });
  }

  protected addBand(day: number): void {
    const { bands } = this.days()[day];
    const last = bands[bands.length - 1];
    const to = toClock(Math.min(toMinutes(last.to) + 60, END_OF_DAY));
    this.edit(day, { bands: [...bands, { to, pricePerHour: last.pricePerHour }] });
  }

  protected removeBand(day: number, index: number): void {
    this.edit(day, { bands: this.days()[day].bands.filter((_, i) => i !== index) });
  }

  protected copyToWeek({ opensAt, bands }: DayDraft): void {
    this.days.update((days) => days.map((day) => ({ ...day, open: true, opensAt, bands })));
    this.changed.set(true);
    this.message.set('');
  }

  protected async save(): Promise<void> {
    const problem = this.days().map(findProblem).find(Boolean);
    this.message.set(problem ?? '');
    if (problem || this.busy()) return;

    this.busy.set(true);
    try {
      const sent = this.days();
      const saved = await firstValueFrom(this.http.put<Schedule>(this.url(), toSchedule(sent)));
      // Keep edits made while the answer was on its way.
      if (this.days() === sent) {
        this.saved.value.set(saved);
        this.done.set('Đã lưu.');
      }
    } catch (error) {
      this.message.set(
        errorMessage(error, {
          409: 'Có người khác vừa sửa giờ mở cửa. Tải lại trang rồi sửa lại.',
        }),
      );
    } finally {
      this.busy.set(false);
    }
  }

  private url(): string {
    return `/api/clubs/${this.clubId()}/manage/schedule`;
  }
}
