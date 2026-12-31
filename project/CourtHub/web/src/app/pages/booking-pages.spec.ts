import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Type, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { Booking, BookingStatus, ClubRole, Profile } from '../core/models';
import { addDays, toClock, todayIn } from '../core/time';
import { BookPage } from './book';
import { ClubBookingsPage } from './club-bookings';
import { MyBookingsPage } from './my-bookings';
import { SchedulePage } from './schedule';

const VN = 'Asia/Ho_Chi_Minh';
const HOUR = 3_600_000;
const clubs = [{ id: 'a', name: 'CLB A', timeZoneId: VN }];
const conflict = { status: 409, statusText: 'Conflict' };

let fixture: ComponentFixture<unknown>;
let server: HttpTestingController;
let navigate: ReturnType<typeof vi.spyOn>;

const page = () => fixture.nativeElement as HTMLElement;
const text = () => page().textContent ?? '';
const button = (label: string) =>
  [...page().querySelectorAll('button')].find((b) => b.textContent?.trim() === label);

async function settle() {
  await fixture.whenStable();
  fixture.detectChanges();
}

function open<T>(component: Type<T>, role: ClubRole | null, inputs: Record<string, unknown> = {}) {
  const profile = signal<Profile | null>(
    role && { id: 'u1', email: 'a@example.test', clubs: [{ clubId: 'a', name: 'CLB A', role }] },
  );
  TestBed.configureTestingModule({
    providers: [
      provideRouter([]),
      provideHttpClient(),
      provideHttpClientTesting(),
      { provide: AuthService, useValue: { profile } },
    ],
  });
  server = TestBed.inject(HttpTestingController);
  navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  vi.spyOn(TestBed.inject(Router), 'navigateByUrl').mockResolvedValue(true);
  fixture = TestBed.createComponent(component) as ComponentFixture<unknown>;
  for (const [name, value] of Object.entries(inputs)) fixture.componentRef.setInput(name, value);
  fixture.detectChanges();
}

const booking = (id: string, status: BookingStatus, startsInHours: number): Booking => ({
  id,
  clubId: 'a',
  clubName: 'CLB A',
  timeZoneId: VN,
  courtId: 'c1',
  courtName: 'Sân 1',
  startAt: new Date(Date.now() + startsInHours * HOUR).toISOString(),
  endAt: new Date(Date.now() + (startsInHours + 1) * HOUR).toISOString(),
  status,
  holdExpiresAt: status === 'Held' ? new Date(Date.now() + HOUR / 4).toISOString() : null,
  price: 240_000,
});

describe('BookPage', () => {
  const tomorrow = addDays(todayIn(VN), 1);
  const availabilityUrl = (date: string) => `/api/clubs/a/availability?date=${date}`;
  const day = (pattern: string) => ({
    date: tomorrow,
    timeZoneId: VN,
    courts: [
      {
        id: 'c1',
        name: 'Sân 1',
        slots: [...pattern].map((c, i) => ({
          time: toClock(1080 + i * 30),
          startAt: `${tomorrow}T${toClock(660 + i * 30)}:00Z`,
          endAt: `${tomorrow}T${toClock(690 + i * 30)}:00Z`,
          price: 60_000,
          isFree: c === '.',
        })),
      },
    ],
  });

  async function openDay(role: ClubRole | null, pattern: string) {
    open(BookPage, role, { clubId: 'a', date: tomorrow });
    server.expectOne('/api/clubs').flush(clubs);
    await settle();
    server.expectOne(availabilityUrl(tomorrow)).flush(day(pattern));
    await settle();
  }

  it('only lets people start where at least an hour is free', async () => {
    await openDay(null, '...x.');
    expect([...page().querySelectorAll<HTMLButtonElement>('.slot')].map((b) => b.disabled)).toEqual(
      [false, false, true, true, true],
    );
  });

  it('books the chosen time once and opens the booking list', async () => {
    await openDay('Staff', '......');
    button('18:00')!.click();
    await settle();
    const select = page().querySelector('select')!;
    select.value = '3';
    select.dispatchEvent(new Event('change'));
    await settle();
    expect(text()).toContain('180.000 đ');
    expect(text()).toContain('1,5 giờ');

    button('Giữ chỗ')!.click();
    const request = server.expectOne('/api/bookings');
    expect(request.request.body).toMatchObject({
      courtId: 'c1',
      startAt: `${tomorrow}T11:00:00Z`,
      endAt: `${tomorrow}T12:30:00Z`,
    });
    request.flush(booking('b1', 'Held', 5));
    await settle();
    expect(TestBed.inject(Router).navigateByUrl).toHaveBeenCalledWith('/bookings');
  });

  it('explains a conflict and shows what is free now', async () => {
    await openDay('Staff', '......');
    button('18:00')!.click();
    await settle();
    button('Giữ chỗ')!.click();
    server.expectOne('/api/bookings').flush(null, conflict);
    await settle();
    server.expectOne(availabilityUrl(tomorrow)).flush(day('xx....'));
    await settle();
    // Inside the court's own card, where the person is looking.
    expect(page().querySelector('.court [role=alert]')?.textContent).toContain(
      'Vừa có người đặt giờ này',
    );
    expect(button('18:00')!.disabled).toBe(true);
    expect(button('Giữ chỗ')).toBeUndefined();
  });

  it('retries a lost request with the same id, and uses a new id for a new choice', async () => {
    await openDay('Staff', '......');
    const send = async () => {
      button('Giữ chỗ')!.click();
      const request = server.expectOne('/api/bookings');
      request.error(new ProgressEvent('error'));
      await settle();
      return request.request.body.requestId as string;
    };
    button('18:00')!.click();
    await settle();
    const first = await send();
    expect(first).toBeTruthy();
    expect(await send()).toBe(first);
    button('19:00')!.click();
    await settle();
    expect(await send()).not.toBe(first);
  });

  it('asks visitors to sign in and comes back to the same page', async () => {
    await openDay(null, '......');
    button('18:00')!.click();
    await settle();
    button('Đăng nhập để đặt')!.click();
    server.expectNone('/api/bookings');
    expect(navigate).toHaveBeenCalledWith(['/login'], { queryParams: { returnUrl: '/' } });
  });

  it('falls back to today for a date that cannot be booked', async () => {
    open(BookPage, null, { clubId: 'a', date: '2020-01-01' });
    server.expectOne('/api/clubs').flush(clubs);
    await settle();
    server.expectOne(availabilityUrl(todayIn(VN)));
  });
});

describe('MyBookingsPage', () => {
  const url = '/api/me/bookings?page=1';

  it('offers cancelling only while the rules allow it', async () => {
    open(MyBookingsPage, 'Staff');
    const items = [
      booking('1', 'Held', 1),
      booking('2', 'Confirmed', 3),
      booking('3', 'Confirmed', 1),
      booking('4', 'Cancelled', 5),
      booking('5', 'Expired', 5),
    ];
    server.expectOne(url).flush({ items, page: 1, hasMore: false });
    await settle();
    const rows = [...page().querySelectorAll('.rows > li')];
    expect(rows.map((r) => !!r.querySelector('button'))).toEqual([true, true, false, false, false]);
    expect(rows[0].textContent).toContain('Chờ xác nhận, giữ đến');
  });

  it('explains a refused cancellation and reloads', async () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    open(MyBookingsPage, 'Staff');
    server.expectOne(url).flush({ items: [booking('1', 'Confirmed', 3)], page: 1, hasMore: false });
    await settle();
    button('Hủy đơn')!.click();
    server.expectOne('/api/bookings/1/cancel').flush(null, conflict);
    await settle();
    server
      .expectOne(url)
      .flush({ items: [booking('1', 'Completed', -3)], page: 1, hasMore: false });
    await settle();
    expect(text()).toContain('Không hủy được');
    expect(text()).toContain('Đã chơi xong');
  });
});

describe('ClubBookingsPage', () => {
  const url = '/api/clubs/a/manage/bookings';

  it('starts with today at the club and confirms a held booking', async () => {
    open(ClubBookingsPage, 'Staff', { clubId: 'a' });
    server.expectOne('/api/clubs').flush(clubs);
    server.expectOne(`${url}?date=${todayIn(VN)}`).flush([
      { booking: booking('1', 'Held', 2), playerEmail: 'khach@example.test' },
      { booking: booking('2', 'Cancelled', 2), playerEmail: 'khac@example.test' },
    ]);
    await settle();
    expect(text()).toContain('khach@example.test');
    expect(page().querySelectorAll('.rows .actions')).toHaveLength(1);

    button('Xác nhận')!.click();
    server.expectOne(`${url}/1/confirm`).flush(booking('1', 'Confirmed', 2));
    await settle();
    expect(button('Xác nhận')).toBeUndefined();
    expect(text()).toContain('khach@example.test');
  });

  it('explains an expired hold and reloads the day', async () => {
    open(ClubBookingsPage, 'Owner', { clubId: 'a', date: '2027-02-01' });
    const list = `${url}?date=2027-02-01`;
    server.expectOne(list).flush([{ booking: booking('1', 'Held', 2), playerEmail: 'k@x.test' }]);
    await settle();
    button('Xác nhận')!.click();
    server.expectOne(`${url}/1/confirm`).flush(null, conflict);
    await settle();
    server
      .expectOne(list)
      .flush([{ booking: booking('1', 'Expired', 2), playerEmail: 'k@x.test' }]);
    await settle();
    expect(text()).toContain('đã hết hạn giữ chỗ hoặc đã bị hủy');
    expect(button('Xác nhận')).toBeUndefined();
  });
});

describe('SchedulePage', () => {
  const url = '/api/clubs/a/manage/schedule';
  const prices = [{ from: '06:00', to: '22:00', pricePerHour: 80_000 }];
  const saved = { days: [{ day: 'Monday', opensAt: '06:00', closesAt: '22:00', prices }] };

  async function openSaved(role: ClubRole) {
    open(SchedulePage, role, { clubId: 'a' });
    server.expectOne(url).flush(saved);
    await settle();
  }

  it('shows staff the prices without anything to change', async () => {
    await openSaved('Staff');
    expect(text()).toContain('80.000 đ/giờ');
    expect(page().querySelectorAll('input, select, button')).toHaveLength(0);
  });

  it('copies a day to the week and saves everything at once', async () => {
    await openSaved('Owner');
    expect(button('Lưu cả tuần')!.disabled).toBe(true);
    button('Thêm khung giá sau 22:00')!.click();
    await settle();
    button('Chép sang cả tuần')!.click();
    await settle();
    button('Lưu cả tuần')!.click();
    const request = server.expectOne({ method: 'PUT', url });
    expect(request.request.body.days).toHaveLength(7);
    expect(request.request.body.days[6]).toEqual({
      day: 'Sunday',
      opensAt: '06:00',
      closesAt: '23:00',
      prices: [...prices, { from: '22:00', to: '23:00', pricePerHour: 80_000 }],
    });
    request.flush(request.request.body);
    await settle();
    expect(text()).toContain('Đã lưu.');
  });

  it('does not send a day without a price, and keeps edits when saving fails', async () => {
    await openSaved('Owner');
    const field = page().querySelector<HTMLInputElement>('input[type=number]')!;
    const type = async (value: string) => {
      field.value = value;
      field.dispatchEvent(new Event('input'));
      await settle();
      button('Lưu cả tuần')!.click();
      await settle();
    };
    await type('');
    server.expectNone({ method: 'PUT', url });
    expect(text()).toContain('Thứ Hai: nhập giá');

    await type('90000');
    server.expectOne({ method: 'PUT', url }).flush(null, conflict);
    await settle();
    expect(text()).toContain('Có người khác vừa sửa');
    expect(page().querySelector<HTMLInputElement>('input[type=number]')!.value).toBe('90000');
  });
});
