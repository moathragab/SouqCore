import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, catchError, finalize, firstValueFrom, map, of, shareReplay, tap } from 'rxjs';
import {
  AuthSessionResponse,
  AuthUser,
  DemoAccount,
  UserRole
} from '../models/api.models';

export interface RegisterCustomerPayload {
  email: string;
  fullName: string;
  password: string;
}

export interface RegisterVendorPayload {
  email: string;
  fullName: string;
  password: string;
  storeSlug: string;
  storeNameEn: string;
  storeNameAr: string;
  descriptionEn: string;
  descriptionAr: string;
}

@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly sessionMarkerKey = 'souqcore_has_session';

  private readonly accessTokenSignal = signal<string | null>(null);
  private readonly refreshTokenSignal = signal<string | null>(null);
  readonly user = signal<AuthUser | null>(null);
  readonly demoAccounts = signal<DemoAccount[]>([]);

  readonly isAuthenticated = computed(() => this.user() !== null && this.accessTokenSignal() !== null);
  readonly role = computed<UserRole | null>(() => this.user()?.role ?? null);
  readonly accessToken = this.accessTokenSignal.asReadonly();

  private inflightRefresh$: Observable<AuthSessionResponse | null> | null = null;

  async initializeSession(): Promise<void> {
    if (!this.hasSessionMarker()) return;
    try {
      await firstValueFrom(this.refreshSession());
    } catch {
      this.clearSession();
    }
  }

  login(email: string, password: string): Observable<AuthSessionResponse> {
    return this.http
      .post<AuthSessionResponse>('/api/v1/auth/login', { email, password }, { withCredentials: true })
      .pipe(tap((session) => this.applySession(session)));
  }

  registerCustomer(payload: RegisterCustomerPayload): Observable<AuthSessionResponse> {
    return this.http
      .post<AuthSessionResponse>('/api/v1/auth/register/customer', payload, { withCredentials: true })
      .pipe(tap((session) => this.applySession(session)));
  }

  registerVendor(payload: RegisterVendorPayload): Observable<AuthSessionResponse> {
    return this.http
      .post<AuthSessionResponse>('/api/v1/auth/register/vendor', payload, { withCredentials: true })
      .pipe(tap((session) => this.applySession(session)));
  }

  googleLogin(idToken: string): Observable<AuthSessionResponse> {
    return this.http
      .post<AuthSessionResponse>('/api/v1/auth/google', { idToken }, { withCredentials: true })
      .pipe(tap((session) => this.applySession(session)));
  }

  demoLogin(role: UserRole, email?: string): Observable<AuthSessionResponse> {
    return this.http
      .post<AuthSessionResponse>('/api/v1/auth/demo-login', { role, email: email ?? null }, { withCredentials: true })
      .pipe(tap((session) => this.applySession(session)));
  }

  async loadDemoAccounts(): Promise<void> {
    try {
      const accounts = await firstValueFrom(
        this.http.get<DemoAccount[]>('/api/v1/auth/demo-accounts')
      );
      this.demoAccounts.set(accounts);
    } catch {
      this.demoAccounts.set([]);
    }
  }

  refreshSession(): Observable<AuthSessionResponse | null> {
    if (this.inflightRefresh$) {
      return this.inflightRefresh$;
    }

    const body = this.refreshTokenSignal() ? { refreshToken: this.refreshTokenSignal() } : {};
    this.inflightRefresh$ = this.http
      .post<AuthSessionResponse>('/api/v1/auth/refresh', body, { withCredentials: true })
      .pipe(
        tap((session) => this.applySession(session)),
        catchError(() => {
          this.clearSession();
          return of(null);
        }),
        finalize(() => {
          this.inflightRefresh$ = null;
        }),
        shareReplay(1)
      );

    return this.inflightRefresh$;
  }

  logout(redirectHome = true): void {
    const refreshToken = this.refreshTokenSignal();
    this.http
      .post('/api/v1/auth/logout', refreshToken ? { refreshToken } : {}, { withCredentials: true })
      .pipe(catchError(() => of(null)))
      .subscribe();

    this.clearSession();
    if (redirectHome) {
      this.router.navigate(['/']);
    }
  }

  patchUserName(fullName: string): void {
    const current = this.user();
    if (current && fullName.trim()) {
      this.user.set({ ...current, fullName: fullName.trim() });
    }
  }

  routeByRole(role: UserRole): string {
    switch (role) {
      case 'Vendor':
        return '/vendor';
      case 'Admin':
        return '/admin';
      default:
        return '/';
    }
  }

  private applySession(session: AuthSessionResponse): void {
    this.accessTokenSignal.set(session.tokens.accessToken);
    this.refreshTokenSignal.set(session.tokens.refreshToken);
    this.user.set(session.user);
    try {
      localStorage.setItem(this.sessionMarkerKey, '1');
    } catch {
      // Ignore storage failures
    }
  }

  clearSession(): void {
    this.accessTokenSignal.set(null);
    this.refreshTokenSignal.set(null);
    this.user.set(null);
    try {
      localStorage.removeItem(this.sessionMarkerKey);
    } catch {
      // Ignore storage failures
    }
  }

  private hasSessionMarker(): boolean {
    try {
      return localStorage.getItem(this.sessionMarkerKey) === '1';
    } catch {
      return false;
    }
  }
}
