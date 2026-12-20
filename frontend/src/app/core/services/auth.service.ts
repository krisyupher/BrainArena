import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, tap } from 'rxjs';
import { AuthProviders, AuthResponse } from '../models/user.model';

const STORAGE_KEY = 'brainarena.auth';

interface StoredAuth {
  token: string;
  userId: string;
  displayName: string;
  role: string;
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  private readonly authState = signal<StoredAuth | null>(readStoredAuth());

  readonly currentUser = computed(() => this.authState());
  readonly isAuthenticated = computed(() => this.authState() !== null);
  readonly isAdmin = computed(() => this.authState()?.role === 'Admin');
  /** A guest session can play its own Solitary practice rooms and nothing shared (server-enforced). */
  readonly isGuest = computed(() => this.authState()?.role === 'Guest');
  readonly isRegistered = computed(() => this.isAuthenticated() && !this.isGuest());
  readonly token = computed(() => this.authState()?.token ?? null);

  register(email: string, password: string, displayName: string): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>('/api/auth/register', { email, password, displayName })
      .pipe(tap((response) => this.applyAuth(response)));
  }

  login(email: string, password: string): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>('/api/auth/login', { email, password })
      .pipe(tap((response) => this.applyAuth(response)));
  }

  getProviders(): Observable<AuthProviders> {
    return this.http.get<AuthProviders>('/api/auth/providers');
  }

  /** `idToken` is the credential Google Identity Services hands the page; the server verifies it. */
  loginWithGoogle(idToken: string): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>('/api/auth/google', { token: idToken })
      .pipe(tap((response) => this.applyAuth(response)));
  }

  loginWithFacebook(accessToken: string): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>('/api/auth/facebook', { token: accessToken })
      .pipe(tap((response) => this.applyAuth(response)));
  }

  /** Texts a 6-digit code to the number. */
  startPhoneLogin(phoneNumber: string): Observable<void> {
    return this.http.post<void>('/api/auth/phone/start', { phoneNumber });
  }

  /** `displayName` is only needed the first time a number signs in (it creates the account). */
  verifyPhoneLogin(phoneNumber: string, code: string, displayName: string | null): Observable<AuthResponse> {
    return this.http
      .post<AuthResponse>('/api/auth/phone/verify', { phoneNumber, code, displayName })
      .pipe(tap((response) => this.applyAuth(response)));
  }

  logout(): void {
    localStorage.removeItem(STORAGE_KEY);
    this.authState.set(null);
    this.router.navigateByUrl('/login');
  }

  /**
   * Public because it's also called after an anonymous Solitary room creation returns a
   * freshly-minted guest account's auth — "store token+user, update signal" applies identically
   * whether the account came from register/login or was auto-created server-side.
   */
  applyAuth(response: AuthResponse): void {
    const stored: StoredAuth = {
      token: response.token,
      userId: response.userId,
      displayName: response.displayName,
      role: response.role
    };
    localStorage.setItem(STORAGE_KEY, JSON.stringify(stored));
    this.authState.set(stored);
  }
}

function readStoredAuth(): StoredAuth | null {
  try {
    const raw = localStorage.getItem(STORAGE_KEY);
    return raw ? (JSON.parse(raw) as StoredAuth) : null;
  } catch {
    return null;
  }
}
