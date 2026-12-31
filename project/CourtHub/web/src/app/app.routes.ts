import { Routes } from '@angular/router';
import { signedInGuard, signedOutGuard } from './core/auth.guard';

export const routes: Routes = [
  {
    path: 'login',
    title: 'Đăng nhập · CourtHub',
    canActivate: [signedOutGuard],
    loadComponent: () => import('./pages/login').then((m) => m.LoginPage),
  },
  {
    path: 'clubs',
    title: 'Câu lạc bộ · CourtHub',
    canActivate: [signedInGuard],
    loadComponent: () => import('./pages/clubs').then((m) => m.ClubsPage),
  },
  {
    path: 'clubs/:clubId',
    title: 'Quản lý sân · CourtHub',
    canActivate: [signedInGuard],
    loadComponent: () => import('./pages/courts').then((m) => m.CourtsPage),
  },
  { path: '**', redirectTo: 'clubs' },
];
