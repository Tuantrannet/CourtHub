import { inject } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { AuthService } from './auth.service';

// Guards only choose which page to show. The API decides what the user may read or change.

export const signedInGuard: CanActivateFn = (_route, state) =>
  inject(AuthService).profile() !== null ||
  inject(Router).createUrlTree(['/login'], { queryParams: { returnUrl: state.url } });

export const signedOutGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  return auth.profile() === null || inject(Router).createUrlTree([auth.homeUrl]);
};
