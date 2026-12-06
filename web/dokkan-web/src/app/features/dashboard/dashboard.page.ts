import { Component, inject } from '@angular/core';
import { MatCardModule } from '@angular/material/card';
import { TranslocoPipe } from '@jsverse/transloco';
import { AuthService } from '../../core/auth/auth.service';

/** Placeholder. The real dashboard (due today, overdue, usage meter) is built in step 3. */
@Component({
  selector: 'app-dashboard-page',
  imports: [MatCardModule, TranslocoPipe],
  template: `
    <mat-card appearance="outlined">
      <mat-card-header>
        <mat-card-title>{{ 'dashboard.welcome' | transloco: { name: auth.user()?.fullName } }}</mat-card-title>
        <mat-card-subtitle>{{ 'dashboard.tenant' | transloco: { tenant: auth.user()?.tenantName } }}</mat-card-subtitle>
      </mat-card-header>
      <mat-card-content>
        <p>{{ 'dashboard.comingSoon' | transloco }}</p>
      </mat-card-content>
    </mat-card>
  `,
})
export class DashboardPage {
  protected readonly auth = inject(AuthService);
}
