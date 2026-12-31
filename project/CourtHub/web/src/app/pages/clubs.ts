import { HttpClient } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthService } from '../core/auth.service';
import { errorMessage } from '../core/errors';
import { toSlug } from '../core/slug';

@Component({
  selector: 'app-clubs',
  imports: [ReactiveFormsModule, RouterLink],
  template: `
    <h1>Câu lạc bộ của bạn</h1>
    @if (clubs().length) {
      <ul class="tiles">
        @for (club of clubs(); track club.clubId) {
          <li>
            <a class="card tile" [routerLink]="['/clubs', club.clubId]">
              <strong>{{ club.name }}</strong>
              <span class="tag">{{ club.role === 'Owner' ? 'Chủ sân' : 'Nhân viên' }}</span>
            </a>
          </li>
        }
      </ul>
    } @else {
      <p class="empty">
        Bạn chưa thuộc câu lạc bộ nào. Tạo câu lạc bộ bên dưới, hoặc nhờ chủ sân thêm bạn làm nhân
        viên.
      </p>
    }

    <section class="card narrow">
      <h2>Tạo câu lạc bộ</h2>
      <form [formGroup]="form" (ngSubmit)="create()">
        <label>
          Tên câu lạc bộ
          <input formControlName="name" (input)="suggestSlug()" />
        </label>
        @if (form.controls.name.touched && form.controls.name.invalid) {
          <p class="field-error">Nhập tên, tối đa 200 ký tự.</p>
        }
        <label>
          Đường dẫn
          <input formControlName="slug" />
        </label>
        @if (form.controls.slug.touched && form.controls.slug.invalid) {
          <p class="field-error">Từ 3 đến 100 ký tự: chữ thường không dấu, số và dấu gạch ngang.</p>
        }
        <label>
          Múi giờ
          <input formControlName="timeZoneId" />
        </label>
        @if (error()) {
          <p class="alert" role="alert">{{ error() }}</p>
        }
        <button type="submit" [disabled]="busy()">
          {{ busy() ? 'Đang tạo…' : 'Tạo câu lạc bộ' }}
        </button>
      </form>
    </section>
  `,
})
export class ClubsPage {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected readonly clubs = computed(() => this.auth.profile()?.clubs ?? []);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly form = inject(NonNullableFormBuilder).group({
    name: ['', [Validators.required, Validators.pattern(/\S/), Validators.maxLength(200)]],
    slug: [
      '',
      [
        Validators.required,
        Validators.minLength(3),
        Validators.maxLength(100),
        Validators.pattern(/^[a-z0-9]+(-[a-z0-9]+)*$/),
      ],
    ],
    timeZoneId: ['Asia/Ho_Chi_Minh', Validators.required],
  });

  /** Follows the name until the user edits the slug by hand. */
  protected suggestSlug(): void {
    const { name, slug } = this.form.controls;
    if (slug.pristine) slug.setValue(toSlug(name.value));
  }

  protected async create(): Promise<void> {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.busy()) return;

    this.busy.set(true);
    this.error.set('');
    try {
      const club = await firstValueFrom(
        this.http.post<{ id: string }>('/api/clubs', this.form.getRawValue()),
      );
      await this.auth.loadProfile();
      await this.router.navigate(['/clubs', club.id]);
    } catch (error) {
      this.error.set(
        errorMessage(error, {
          400: 'Kiểm tra lại tên, đường dẫn và múi giờ (ví dụ Asia/Ho_Chi_Minh).',
          409: 'Đường dẫn này đã có câu lạc bộ khác dùng. Hãy chọn đường dẫn khác.',
        }),
      );
    } finally {
      this.busy.set(false);
    }
  }
}
