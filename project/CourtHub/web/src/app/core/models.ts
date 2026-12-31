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
