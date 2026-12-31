import { Routes } from '@angular/router';
import { signedInGuard, signedOutGuard } from './core/auth.guard';

export const routes: Routes = [
  {
    path: 'login',
    title: 'Đăng nhập · CourtHub',
    canActivate: [signedOutGuard],
    loadComponent: () => import('./pages/login').then((m) => m.LoginPage),
  },
  // Anyone may look for a free time; signing in is only needed to book it.
  {
    path: 'book',
    title: 'Đặt sân · CourtHub',
    loadComponent: () => import('./pages/find-club').then((m) => m.FindClubPage),
  },
  {
    path: 'book/:clubId',
    title: 'Đặt sân · CourtHub',
    loadComponent: () => import('./pages/book').then((m) => m.BookPage),
  },
  {
    path: 'bookings',
    title: 'Đơn của tôi · CourtHub',
    canActivate: [signedInGuard],
    loadComponent: () => import('./pages/my-bookings').then((m) => m.MyBookingsPage),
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
  {
    path: 'clubs/:clubId/bookings',
    title: 'Đơn đặt sân · CourtHub',
    canActivate: [signedInGuard],
    loadComponent: () => import('./pages/club-bookings').then((m) => m.ClubBookingsPage),
  },
  {
    path: 'clubs/:clubId/schedule',
    title: 'Giờ mở cửa và giá · CourtHub',
    canActivate: [signedInGuard],
    loadComponent: () => import('./pages/schedule').then((m) => m.SchedulePage),
  },
  { path: '**', redirectTo: 'book' },
];
