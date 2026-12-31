import { Component, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterOutlet } from '@angular/router';
import { AuthService } from './core/auth.service';
import { errorMessage } from './core/errors';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, RouterLink],
  template: `
    <header class="topbar">
      <a routerLink="/clubs" class="brand">CourtHub</a>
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
