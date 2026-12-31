import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { authInterceptor } from './auth.interceptor';
import { AuthService } from './auth.service';

const settle = () => new Promise((resolve) => setTimeout(resolve));
const jwtFor = (sub: string, salt: string) => `h.${btoa(JSON.stringify({ sub, salt }))}.s`;
const unauthorized = { status: 401, statusText: 'Unauthorized' };

describe('session handling', () => {
  let http: HttpClient;
  let server: HttpTestingController;
  let auth: AuthService;
  const first = jwtFor('u1', 'first');
  const second = jwtFor('u1', 'second');

  beforeEach(async () => {
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpClient);
    server = TestBed.inject(HttpTestingController);
    auth = TestBed.inject(AuthService);

    const login = auth.login('a@example.test', 'a long password');
    server.expectOne('/api/auth/web/login').flush({ accessToken: first, expiresIn: 900 });
    await settle();
    server.expectOne('/api/me').flush({ id: 'u1', email: 'a@example.test', clubs: [] });
    await login;
  });

  afterEach(() => server.verify());

  const bearer = (token: string) => `Bearer ${token}`;

  it('sends the token to our API and to nobody else', () => {
    http.get('/api/clubs').subscribe();
    http.get('https://other.example/api/clubs').subscribe();

    expect(server.expectOne('/api/clubs').request.headers.get('Authorization')).toBe(bearer(first));
    expect(
      server.expectOne('https://other.example/api/clubs').request.headers.has('Authorization'),
    ).toBe(false);
  });

  it('never writes a token to browser storage', () => {
    expect(localStorage.length + sessionStorage.length).toBe(0);
  });

  it('renews the token once for several failing requests, then repeats them', async () => {
    const results = Promise.all([
      firstValueFrom(http.get('/api/one')),
      firstValueFrom(http.get('/api/two')),
    ]);
    server.expectOne('/api/one').flush(null, unauthorized);
    server.expectOne('/api/two').flush(null, unauthorized);
    server.expectOne('/api/auth/web/refresh').flush({ accessToken: second, expiresIn: 900 });
    await settle();

    for (const [url, body] of [
      ['/api/one', 1],
      ['/api/two', 2],
    ] as const) {
      const retry = server.expectOne(url);
      expect(retry.request.headers.get('Authorization')).toBe(bearer(second));
      retry.flush(body);
    }
    expect(await results).toEqual([1, 2]);
  });

  it('gives up after one renewal instead of looping', async () => {
    const result = firstValueFrom(http.get('/api/one')).catch((e) => e.status);
    server.expectOne('/api/one').flush(null, unauthorized);
    server.expectOne('/api/auth/web/refresh').flush({ accessToken: second, expiresIn: 900 });
    await settle();
    server.expectOne('/api/one').flush(null, unauthorized);
    expect(await result).toBe(401);
  });

  it('signs out and goes to the login page when the session has ended', async () => {
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const result = firstValueFrom(http.get('/api/one')).catch((e) => e.status);
    server.expectOne('/api/one').flush(null, unauthorized);
    server.expectOne('/api/auth/web/refresh').flush(null, unauthorized);

    expect(await result).toBe(401);
    expect(auth.profile()).toBeNull();
    expect(auth.accessToken).toBeNull();
    expect(navigate).toHaveBeenCalledWith(['/login'], { queryParams: { returnUrl: '/' } });
  });

  it('keeps the session when renewal fails only because the server is unreachable', async () => {
    const result = firstValueFrom(http.get('/api/one')).catch((e) => e.status);
    server.expectOne('/api/one').flush(null, unauthorized);
    server.expectOne('/api/auth/web/refresh').error(new ProgressEvent('error'));

    expect(await result).toBe(0);
    expect(auth.profile()?.id).toBe('u1');
  });

  it('does not renew on 403', async () => {
    const result = firstValueFrom(http.get('/api/one')).catch((e) => e.status);
    server.expectOne('/api/one').flush(null, { status: 403, statusText: 'Forbidden' });
    expect(await result).toBe(403);
  });

  it('stays signed in when logout does not reach the server', async () => {
    const result = auth.logout().catch((e) => e.status);
    server.expectOne('/api/auth/web/logout').error(new ProgressEvent('error'));
    expect(await result).toBe(0);
    expect(auth.profile()?.id).toBe('u1');
  });
});
