import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { Router } from '@angular/router';
import { catchError, from, switchMap, throwError } from 'rxjs';
import { AuthService } from './auth.service';

/** Adds the access token to our own API only, and renews it once when the API answers 401. */
export const authInterceptor: HttpInterceptorFn = (request, next) => {
  if (!request.url.startsWith('/api/') || request.url.startsWith('/api/auth/'))
    return next(request);

  const auth = inject(AuthService);
  const router = inject(Router);
  const sentToken = auth.accessToken;
  const send = () =>
    next(
      auth.accessToken
        ? request.clone({ setHeaders: { Authorization: `Bearer ${auth.accessToken}` } })
        : request,
    );

  return send().pipe(
    catchError((error: unknown) => {
      if (!(error instanceof HttpErrorResponse) || error.status !== 401)
        return throwError(() => error);
      // Another request renewed the token while this one was on its way.
      if (auth.accessToken && auth.accessToken !== sentToken) return send();

      return from(auth.refresh()).pipe(
        switchMap((result) => {
          if (result === 'ok') return send();
          if (result === 'expired') {
            void router.navigate(['/login'], { queryParams: { returnUrl: router.url } });
          }
          return throwError(() => error);
        }),
      );
    }),
  );
};
