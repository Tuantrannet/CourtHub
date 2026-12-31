export type ClubRole = 'Owner' | 'Staff';

export interface ClubMembership {
  clubId: string;
  name: string;
  role: ClubRole;
}

export interface Profile {
  id: string;
  email: string;
  clubs: ClubMembership[];
}

export interface Court {
  id: string;
  clubId: string;
  name: string;
  isActive: boolean;
}

/** A club as anyone can see it. */
export interface PublicClub {
  id: string;
  name: string;
  timeZoneId: string;
}

export interface Slot {
  time: string;
  startAt: string;
  endAt: string;
  price: number;
  isFree: boolean;
}

export interface CourtSlots {
  id: string;
  name: string;
  slots: Slot[];
}

export interface Availability {
  date: string;
  timeZoneId: string;
  courts: CourtSlots[];
}

export type BookingStatus = 'Held' | 'Confirmed' | 'Cancelled' | 'Expired' | 'Completed';

export interface Booking {
  id: string;
  clubId: string;
  clubName: string;
  timeZoneId: string;
  courtId: string;
  courtName: string;
  startAt: string;
  endAt: string;
  status: BookingStatus;
  holdExpiresAt: string | null;
  price: number;
}

export interface BookingPage {
  items: Booking[];
  page: number;
  hasMore: boolean;
}

export interface ClubBooking {
  booking: Booking;
  playerEmail: string;
}
