import { Component, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AuthService } from './core/auth.service';
import { errorMessage } from './core/errors';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  template: `
    <header class="topbar">
      <a routerLink="/" class="brand">CourtHub</a>
      <nav aria-label="Chính">
        <a routerLink="/book" routerLinkActive="current" ariaCurrentWhenActive="page">Đặt sân</a>
        @if (auth.profile()) {
          <a routerLink="/bookings" routerLinkActive="current" ariaCurrentWhenActive="page"
            >Đơn của tôi</a
          >
          <a routerLink="/clubs" routerLinkActive="current" ariaCurrentWhenActive="page"
            >Quản lý CLB</a
          >
        } @else {
          <a routerLink="/login" routerLinkActive="current" ariaCurrentWhenActive="page"
            >Đăng nhập</a
          >
        }
      </nav>
      @if (auth.profile(); as profile) {
        <span class="who">{{ profile.email }}</span>
        <button type="button" class="quiet" (click)="logout()">Đăng xuất</button>
      }
    </header>
    <main>
      @if (error()) {
        <p class="alert" role="alert">{{ error() }}</p>
      }
      <router-outlet />
    </main>
  `,
})
export class App {
  protected readonly auth = inject(AuthService);
  protected readonly error = signal('');
  private readonly router = inject(Router);

  protected async logout(): Promise<void> {
    this.error.set('');
    try {
      await this.auth.logout();
      await this.router.navigateByUrl('/login');
    } catch (error) {
      this.error.set('Chưa đăng xuất được. ' + errorMessage(error));
    }
  }
}
