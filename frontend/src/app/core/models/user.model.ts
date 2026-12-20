/** 'Guest' = throwaway session minted for anonymous Solitary practice; practice-only. */
export type UserRole = 'Player' | 'Admin' | 'Guest';

export interface AuthResponse {
  token: string;
  userId: string;
  displayName: string;
  role: UserRole;
}

/** Which extra sign-in methods the server has switched on (ids are public by design). */
export interface AuthProviders {
  googleClientId: string | null;
  facebookAppId: string | null;
  phone: boolean;
}
