import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { DOCUMENT, Injectable, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { Profile } from './models';

interface WebToken {
  accessToken: string;
  expiresIn: number;
}

export type RefreshResult = 'ok' | 'expired' | 'switched';

/**
 * Holds the session. The access token lives only in memory; the refresh token is an HttpOnly cookie
 * that this code can neither read nor write (ADR-001).
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly document = inject(DOCUMENT);
  private readonly currentProfile = signal<Profile | null>(null);
  private token: string | null = null;
  private refreshing: Promise<RefreshResult> | null = null;

  readonly profile = this.currentProfile.asReadonly();

  /** First page after signing in: people who run a club manage it, everyone else books. */
  get homeUrl(): string {
    return this.currentProfile()?.clubs.length ? '/clubs' : '/book';
  }

  get accessToken(): string | null {
    return this.token;
  }

  /** Runs before the first route: a page reload loses the token, so ask for a new one with the cookie. */
  async restore(): Promise<void> {
    try {
      if ((await this.refresh()) === 'ok') await this.loadProfile();
    } catch {
      this.clear();
    }
  }

  async login(email: string, password: string): Promise<void> {
    const token = await firstValueFrom(
      this.http.post<WebToken>('/api/auth/web/login', { email, password }),
    );
    this.token = token.accessToken;
    await this.loadProfile();
  }

  async register(email: string, password: string): Promise<void> {
    await firstValueFrom(this.http.post('/api/auth/register', { email, password }));
    await this.login(email, password);
  }

  /** Throws when the server cannot be reached: the cookie is then still valid, so do not pretend. */
  async logout(): Promise<void> {
    await firstValueFrom(this.http.post('/api/auth/web/logout', null));
    this.clear();
  }

  async loadProfile(): Promise<void> {
    this.currentProfile.set(await firstValueFrom(this.http.get<Profile>('/api/me')));
  }

  /** Every caller shares one request, because the server ends a session whose refresh token is used twice. */
  refresh(): Promise<RefreshResult> {
    this.refreshing ??= this.acrossTabs(() => this.requestToken()).finally(
      () => (this.refreshing = null),
    );
    return this.refreshing;
  }

  private async requestToken(): Promise<RefreshResult> {
    try {
      const token = await firstValueFrom(this.http.post<WebToken>('/api/auth/web/refresh', null));
      const profile = this.currentProfile();
      if (profile && subjectOf(token.accessToken) !== profile.id) {
        // Another tab signed in as someone else. Start over rather than act under the wrong account.
        this.clear();
        this.document.location.assign('/');
        return 'switched';
      }
      this.token = token.accessToken;
      return 'ok';
    } catch (error) {
      if (error instanceof HttpErrorResponse && error.status === 401) {
        this.clear();
        return 'expired';
      }
      throw error;
    }
  }

  /** Tabs share the cookie, so they must take turns too. */
  private async acrossTabs(action: () => Promise<RefreshResult>): Promise<RefreshResult> {
    const locks = this.document.defaultView?.navigator.locks;
    return locks ? await locks.request('courthub-refresh', action) : action();
  }

  private clear(): void {
    this.token = null;
    this.currentProfile.set(null);
  }
}

/** Reads the user id without verifying the token; only the API's verification counts for security. */
function subjectOf(jwt: string): string | undefined {
  try {
    return JSON.parse(atob(jwt.split('.')[1].replace(/-/g, '+').replace(/_/g, '/'))).sub;
  } catch {
    return undefined;
  }
}
