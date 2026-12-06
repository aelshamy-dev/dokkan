import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { Observable, catchError, of, shareReplay, tap } from 'rxjs';

export interface TenantFeature {
  code: string;
  nameAr: string;
  nameEn: string;
  isAddOn: boolean;
  isEnabled: boolean;
}

export const FeatureCodes = {
  Inventory: 'Inventory',
  ProfitReports: 'ProfitReports',
} as const;

/** Feature flags of the signed-in merchant. Flags only hide UI; the API enforces them too. */
@Injectable({ providedIn: 'root' })
export class FeatureFlagsService {
  private readonly http = inject(HttpClient);
  readonly features = signal<TenantFeature[]>([]);
  private loading$: Observable<TenantFeature[]> | null = null;

  load(): void {
    this.loading$ = null;
    this.ensureLoaded().subscribe();
  }

  /** Loads once per session (route guards wait on this). */
  ensureLoaded(): Observable<TenantFeature[]> {
    this.loading$ ??= this.http.get<TenantFeature[]>('/api/features/me').pipe(
      tap((f) => this.features.set(f)),
      catchError(() => of([])),
      shareReplay(1),
    );
    return this.loading$;
  }

  isEnabled(code: string): boolean {
    return this.features().some((f) => f.code === code && f.isEnabled);
  }
}
