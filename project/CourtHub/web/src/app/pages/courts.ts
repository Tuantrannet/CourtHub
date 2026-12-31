import { HttpClient } from '@angular/common/http';
import { Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { Observable, Subscription, firstValueFrom } from 'rxjs';
import { AuthService } from '../core/auth.service';
import { errorMessage } from '../core/errors';
import { Court } from '../core/models';

const nameForm = () =>
  new FormGroup({
    name: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(/\S/), Validators.maxLength(150)],
    }),
  });
type NameForm = ReturnType<typeof nameForm>;

@Component({
  selector: 'app-courts',
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    <p><a routerLink="/clubs">← Các câu lạc bộ</a></p>
    <h1>{{ club()?.name ?? 'Câu lạc bộ' }}</h1>

    @switch (state()) {
      @case ('loading') {
        <p class="empty" role="status">Đang tải danh sách sân…</p>
      }
      @case ('error') {
        <p class="alert" role="alert">{{ loadError() }}</p>
        <button type="button" (click)="reload()">Thử lại</button>
      }
      @case ('ready') {
        <dl class="stats">
          <div>
            <dt>Tổng số sân</dt>
            <dd>{{ courts().length }}</dd>
          </div>
          <div>
            <dt>Đang hoạt động</dt>
            <dd>{{ activeCount() }}</dd>
          </div>
          <div>
            <dt>Đã ngừng</dt>
            <dd>{{ courts().length - activeCount() }}</dd>
          </div>
        </dl>

        @if (isOwner()) {
          <form class="inline" [formGroup]="newCourt" (ngSubmit)="add()">
            <label>
              Tên sân mới
              <input formControlName="name" />
            </label>
            <button type="submit" [disabled]="busy()">Thêm sân</button>
          </form>
        } @else {
          <p class="hint">Bạn là nhân viên nên chỉ xem được danh sách sân.</p>
        }
        @if (actionError()) {
          <p class="alert" role="alert">{{ actionError() }}</p>
        }

        <ul class="rows">
          @for (court of courts(); track court.id) {
            <li class="card row">
              @if (editingId() === court.id) {
                <form class="inline" [formGroup]="editCourt" (ngSubmit)="rename(court)">
                  <label>
                    Tên sân
                    <input formControlName="name" />
                  </label>
                  <button type="submit" [disabled]="busy()">Lưu</button>
                  <button type="button" class="quiet" (click)="editingId.set(null)">Thôi</button>
                </form>
              } @else {
                <strong>{{ court.name }}</strong>
                <span class="tag" [class.off]="!court.isActive">
                  {{ court.isActive ? 'Đang hoạt động' : 'Đã ngừng' }}
                </span>
                @if (isOwner()) {
                  <span class="actions">
                    <button
                      type="button"
                      class="quiet"
                      [disabled]="busy()"
                      (click)="startEdit(court)"
                    >
                      Sửa tên
                    </button>
                    <button type="button" class="quiet" [disabled]="busy()" (click)="toggle(court)">
                      {{ court.isActive ? 'Ngừng' : 'Mở lại' }}
                    </button>
                    <button
                      type="button"
                      class="quiet danger"
                      [disabled]="busy()"
                      (click)="remove(court)"
                    >
                      Xóa
                    </button>
                  </span>
                }
              }
            </li>
          } @empty {
            <li class="empty">Câu lạc bộ chưa có sân nào.</li>
          }
        </ul>
      }
    }
  `,
})
export class CourtsPage {
  /** Filled from the route by the router. */
  readonly clubId = input.required<string>();

  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private loading?: Subscription;

  protected readonly club = computed(() =>
    this.auth.profile()?.clubs.find((c) => c.clubId === this.clubId()),
  );
  /** Only decides which buttons to show; the API checks the role again. */
  protected readonly isOwner = computed(() => this.club()?.role === 'Owner');
  protected readonly state = signal<'loading' | 'ready' | 'error'>('loading');
  protected readonly courts = signal<Court[]>([]);
  protected readonly activeCount = computed(() => this.courts().filter((c) => c.isActive).length);
  protected readonly loadError = signal('');
  protected readonly actionError = signal('');
  protected readonly busy = signal(false);
  protected readonly editingId = signal<string | null>(null);
  protected readonly newCourt = nameForm();
  protected readonly editCourt = nameForm();

  constructor() {
    effect((onCleanup) => {
      this.clubId();
      untracked(() => this.reload());
      // Moving to another club cancels the old request, so its answer cannot replace the new list.
      onCleanup(() => this.loading?.unsubscribe());
    });
  }

  protected reload(): void {
    this.loading?.unsubscribe();
    this.state.set('loading');
    this.editingId.set(null);
    this.actionError.set('');
    this.loading = this.http.get<Court[]>(this.url()).subscribe({
      next: (courts) => {
        this.courts.set(courts);
        this.state.set('ready');
      },
      error: (error: unknown) => {
        this.loadError.set(errorMessage(error));
        this.state.set('error');
      },
    });
  }

  protected startEdit(court: Court): void {
    this.editCourt.setValue({ name: court.name });
    this.actionError.set('');
    this.editingId.set(court.id);
  }

  protected async add(): Promise<void> {
    if (!this.checkName(this.newCourt)) return;
    const created = await this.run(this.http.post<Court>(this.url(), this.newCourt.getRawValue()));
    if (created) {
      this.courts.update((list) => sortByName([...list, created]));
      this.newCourt.reset();
    }
  }

  protected async rename(court: Court): Promise<void> {
    if (!this.checkName(this.editCourt)) return;
    if (await this.save(court, this.editCourt.getRawValue().name, court.isActive))
      this.editingId.set(null);
  }

  protected async toggle(court: Court): Promise<void> {
    await this.save(court, court.name, !court.isActive);
  }

  protected async remove(court: Court): Promise<void> {
    if (!confirm(`Xóa "${court.name}"? Không thể hoàn tác.`)) return;
    const done = await this.run(this.http.delete(this.url(court.id), { observe: 'response' }), {
      409: 'Sân này đã có đơn đặt nên không xóa được. Hãy chọn Ngừng để ẩn sân.',
    });
    if (done) this.courts.update((list) => list.filter((c) => c.id !== court.id));
  }

  private async save(court: Court, name: string, isActive: boolean): Promise<boolean> {
    const updated = await this.run(this.http.put<Court>(this.url(court.id), { name, isActive }));
    if (updated) {
      this.courts.update((list) =>
        sortByName(list.map((c) => (c.id === updated.id ? updated : c))),
      );
    }
    return updated !== null;
  }

  private async run<T>(
    request: Observable<T>,
    specific?: Record<number, string>,
  ): Promise<T | null> {
    if (this.busy()) return null;
    this.busy.set(true);
    this.actionError.set('');
    try {
      return await firstValueFrom(request);
    } catch (error) {
      this.actionError.set(
        errorMessage(
          error,
          specific ?? { 409: 'Câu lạc bộ đã có sân trùng tên. Hãy chọn tên khác.' },
        ),
      );
      return null;
    } finally {
      this.busy.set(false);
    }
  }

  private checkName(form: NameForm): boolean {
    if (form.valid) return true;
    this.actionError.set('Nhập tên sân, tối đa 150 ký tự.');
    return false;
  }

  private url(courtId?: string): string {
    const base = `/api/clubs/${this.clubId()}/manage/courts`;
    return courtId ? `${base}/${courtId}` : base;
  }
}

const sortByName = (courts: Court[]) => courts.sort((a, b) => a.name.localeCompare(b.name, 'vi'));
