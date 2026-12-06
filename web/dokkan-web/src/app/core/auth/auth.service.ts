import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, tap } from 'rxjs';
import { AuthResponse, LoginRequest, RegisterTenantRequest, Roles, UserInfo } from './auth.models';

const STORAGE_KEY = 'dokkan.auth';

/** Holds the session (tokens + user) and talks to /api/auth. */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  private readonly session = signal<AuthResponse | null>(this.load());

  readonly user = computed<UserInfo | null>(() => this.session()?.user ?? null);
  readonly isLoggedIn = computed(() => this.session() !== null);
  readonly isOwner = computed(() => this.user()?.roles.includes(Roles.Owner) ?? false);
  readonly isPlatformAdmin = computed(() => this.user()?.roles.includes(Roles.PlatformAdmin) ?? false);

  get accessToken(): string | null {
    return this.session()?.accessToken ?? null;
  }

  login(request: LoginRequest): Observable<AuthResponse> {
    return this.http.post<AuthResponse>('/api/auth/login', request).pipe(tap((r) => this.save(r)));
  }

  register(request: RegisterTenantRequest): Observable<AuthResponse> {
    return this.http.post<AuthResponse>('/api/auth/register', request).pipe(tap((r) => this.save(r)));
  }

  refresh(): Observable<AuthResponse> {
    const refreshToken = this.session()?.refreshToken ?? '';
    return this.http.post<AuthResponse>('/api/auth/refresh', { refreshToken }).pipe(tap((r) => this.save(r)));
  }

  logout(): void {
    this.save(null);
    void this.router.navigate(['/login']);
  }

  private save(response: AuthResponse | null): void {
    this.session.set(response);
    try {
      if (response) {
        localStorage.setItem(STORAGE_KEY, JSON.stringify(response));
      } else {
        localStorage.removeItem(STORAGE_KEY);
      }
    } catch {
      /* storage unavailable */
    }
  }

  private load(): AuthResponse | null {
    try {
      const raw = localStorage.getItem(STORAGE_KEY);
      return raw ? (JSON.parse(raw) as AuthResponse) : null;
    } catch {
      return null;
    }
  }
}
