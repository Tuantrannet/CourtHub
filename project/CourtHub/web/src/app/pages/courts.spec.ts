import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { ClubRole, Profile } from '../core/models';
import { CourtsPage } from './courts';

const url = (club: string) => `/api/clubs/${club}/manage/courts`;
const court = (id: string, name: string, clubId = 'a') => ({ id, clubId, name, isActive: true });

describe('CourtsPage', () => {
  let fixture: ComponentFixture<CourtsPage>;
  let server: HttpTestingController;
  const text = () => (fixture.nativeElement as HTMLElement).textContent ?? '';
  const button = (label: string) =>
    [...(fixture.nativeElement as HTMLElement).querySelectorAll('button')].find(
      (b) => b.textContent?.trim() === label,
    );

  async function open(role: ClubRole | null) {
    const profile = signal<Profile>({
      id: 'u1',
      email: 'a@example.test',
      clubs: role ? [{ clubId: 'a', name: 'CLB A', role }] : [],
    });
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: AuthService, useValue: { profile } },
      ],
    });
    server = TestBed.inject(HttpTestingController);
    fixture = TestBed.createComponent(CourtsPage);
    fixture.componentRef.setInput('clubId', 'a');
    fixture.detectChanges();
  }

  async function answer(body: unknown, options?: { status: number; statusText: string }) {
    server.expectOne(url('a')).flush(body as never, options);
    await fixture.whenStable();
    fixture.detectChanges();
  }

  it('shows loading, then the courts with owner actions', async () => {
    await open('Owner');
    expect(text()).toContain('Đang tải');
    await answer([court('1', 'Sân 1')]);
    expect(text()).toContain('Sân 1');
    expect(button('Thêm sân')).toBeTruthy();
    expect(button('Xóa')).toBeTruthy();
  });

  it('hides every changing action from staff', async () => {
    await open('Staff');
    await answer([court('1', 'Sân 1')]);
    expect(text()).toContain('Sân 1');
    for (const label of ['Thêm sân', 'Sửa tên', 'Ngừng', 'Xóa'])
      expect(button(label)).toBeUndefined();
  });

  it('tells an empty club apart from a failed request', async () => {
    await open('Owner');
    await answer([]);
    expect(text()).toContain('chưa có sân nào');
    expect(button('Thử lại')).toBeUndefined();
  });

  it('explains 403 and can try again', async () => {
    await open(null);
    await answer(null, { status: 403, statusText: 'Forbidden' });
    expect(text()).toContain('không có quyền');
    button('Thử lại')!.click();
    server.expectOne(url('a'));
  });

  it('keeps the list and explains a duplicate name', async () => {
    await open('Owner');
    await answer([court('1', 'Sân 1')]);
    const input = (fixture.nativeElement as HTMLElement).querySelector<HTMLInputElement>(
      'form input',
    )!;
    input.value = 'Sân 1';
    input.dispatchEvent(new Event('input'));
    button('Thêm sân')!.click();
    const request = server.expectOne({ method: 'POST', url: url('a') });
    expect(request.request.body).toEqual({ name: 'Sân 1' });
    request.flush(null, { status: 409, statusText: 'Conflict' });
    await fixture.whenStable();
    fixture.detectChanges();

    expect(text()).toContain('trùng tên');
    expect((fixture.nativeElement as HTMLElement).querySelectorAll('.row')).toHaveLength(1);
  });

  it('drops the answer of the previous club after switching', async () => {
    await open('Owner');
    const old = server.expectOne(url('a'));
    fixture.componentRef.setInput('clubId', 'b');
    fixture.detectChanges();
    expect(old.cancelled).toBe(true);
    server.expectOne(url('b')).flush([court('2', 'Sân B', 'b')]);
    await fixture.whenStable();
    fixture.detectChanges();
    expect(text()).toContain('Sân B');
  });
});
