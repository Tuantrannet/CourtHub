import { Component, computed, inject, input } from '@angular/core';
import { RouterLink, RouterLinkActive } from '@angular/router';
import { AuthService } from '../core/auth.service';

/** Name of the club and links between its management pages. */
@Component({
  selector: 'app-club-header',
  imports: [RouterLink, RouterLinkActive],
  template: `
    <p><a routerLink="/clubs">← Các câu lạc bộ</a></p>
    <h1>{{ name() }}</h1>
    <nav class="tabs" aria-label="Quản lý câu lạc bộ">
      <a
        [routerLink]="['/clubs', clubId()]"
        routerLinkActive="current"
        ariaCurrentWhenActive="page"
        [routerLinkActiveOptions]="{ exact: true }"
        >Sân</a
      >
      <a
        [routerLink]="['/clubs', clubId(), 'bookings']"
        routerLinkActive="current"
        ariaCurrentWhenActive="page"
        >Đơn đặt</a
      >
      <a
        [routerLink]="['/clubs', clubId(), 'schedule']"
        routerLinkActive="current"
        ariaCurrentWhenActive="page"
        >Giờ mở cửa và giá</a
      >
    </nav>
  `,
})
export class ClubHeader {
  readonly clubId = input.required<string>();
  private readonly auth = inject(AuthService);
  protected readonly name = computed(
    () => this.auth.profile()?.clubs.find((c) => c.clubId === this.clubId())?.name ?? 'Câu lạc bộ',
  );
}
