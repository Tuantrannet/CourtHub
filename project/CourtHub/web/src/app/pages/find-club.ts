import { HttpClient } from '@angular/common/http';
import { Component, DestroyRef, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Loader } from '../core/loader';
import { PublicClub } from '../core/models';

@Component({
  selector: 'app-find-club',
  imports: [RouterLink],
  template: `
    <h1>Đặt sân</h1>
    @switch (clubs.state()) {
      @case ('loading') {
        <p class="empty" role="status">Đang tải danh sách câu lạc bộ…</p>
      }
      @case ('error') {
        <p class="alert" role="alert">{{ clubs.error() }}</p>
        <button type="button" (click)="load()">Thử lại</button>
      }
      @case ('ready') {
        <p class="hint">Chọn câu lạc bộ để xem giờ còn trống.</p>
        <ul class="tiles">
          @for (club of clubs.value(); track club.id) {
            <li>
              <a class="card tile" [routerLink]="['/book', club.id]">
                <strong>{{ club.name }}</strong>
              </a>
            </li>
          } @empty {
            <li class="empty">Chưa có câu lạc bộ nào.</li>
          }
        </ul>
      }
    }
  `,
})
export class FindClubPage {
  private readonly http = inject(HttpClient);
  protected readonly clubs = new Loader<PublicClub[]>();

  constructor() {
    this.load();
    inject(DestroyRef).onDestroy(() => this.clubs.cancel());
  }

  protected load(): void {
    this.clubs.load(this.http.get<PublicClub[]>('/api/clubs'));
  }
}
