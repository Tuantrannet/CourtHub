import { Component, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { errorMessage } from '../core/errors';

@Component({
  selector: 'app-login',
  imports: [ReactiveFormsModule],
  template: `
    <section class="card narrow">
      <h1>{{ registering() ? 'Tạo tài khoản' : 'Đăng nhập' }}</h1>
      <form [formGroup]="form" (ngSubmit)="submit()">
        <label>
          Email
          <input type="email" formControlName="email" autocomplete="email" />
        </label>
        @if (form.controls.email.touched && form.controls.email.invalid) {
          <p class="field-error">Nhập email hợp lệ.</p>
        }
        <label>
          Mật khẩu
          <input
            type="password"
            formControlName="password"
            [autocomplete]="registering() ? 'new-password' : 'current-password'"
          />
        </label>
        @if (form.controls.password.touched && form.controls.password.invalid) {
          <p class="field-error">Mật khẩu cần từ 10 đến 128 ký tự.</p>
        }
        @if (error()) {
          <p class="alert" role="alert">{{ error() }}</p>
        }
        <button type="submit" [disabled]="busy()">
          {{ busy() ? 'Đang xử lý…' : registering() ? 'Tạo tài khoản' : 'Đăng nhập' }}
        </button>
      </form>
      <button type="button" class="link" (click)="toggle()">
        {{ registering() ? 'Đã có tài khoản? Đăng nhập' : 'Chưa có tài khoản? Đăng ký' }}
      </button>
    </section>
  `,
})
export class LoginPage {
  /** Filled from the query string by the router. */
  readonly returnUrl = input<string>();

  protected readonly registering = signal(false);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.minLength(10), Validators.maxLength(128)]],
  });

  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);

  protected toggle(): void {
    this.registering.update((value) => !value);
    this.error.set('');
  }

  protected async submit(): Promise<void> {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.busy()) return;

    this.busy.set(true);
    this.error.set('');
    const { email, password } = this.form.getRawValue();
    try {
      await (this.registering()
        ? this.auth.register(email, password)
        : this.auth.login(email, password));
      await this.router.navigateByUrl(this.returnUrl() ?? this.auth.homeUrl);
    } catch (error) {
      this.error.set(
        errorMessage(error, {
          401: 'Email hoặc mật khẩu không đúng. Nhập sai nhiều lần thì tài khoản bị khóa 5 phút.',
          409: 'Email này đã được đăng ký. Hãy đăng nhập.',
        }),
      );
    } finally {
      this.busy.set(false);
    }
  }
}
