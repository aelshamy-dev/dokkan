import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';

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

  load(): void {
    this.http.get<TenantFeature[]>('/api/features/me').subscribe((f) => this.features.set(f));
  }

  isEnabled(code: string): boolean {
    return this.features().some((f) => f.code === code && f.isEnabled);
  }
}
