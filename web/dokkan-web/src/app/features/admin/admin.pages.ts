import { Component, DestroyRef, inject, signal } from '@angular/core';
import { FormControl, NonNullableFormBuilder, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslocoPipe } from '@jsverse/transloco';
import { debounceTime } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import { AdminOverview, AdminTenant, AdminTenantFilter, Feedback, FeedbackStatus, Subscription } from '../../core/api/models';
import { DayPipe, MoneyPipe, Notify, openBlob, todayIso } from '../../shared/ui';
import { FeedbackThread } from '../support/feedback';

@Component({
  selector: 'app-activate-dialog',
  imports: [ReactiveFormsModule, MatDialogModule, MatButtonModule, MatFormFieldModule, MatIconModule, MatInputModule, TranslocoPipe, MoneyPipe, DayPipe],
  template: `
    <h2 mat-dialog-title>{{ 'admin.activate' | transloco }} · {{ data.tenant.name }}</h2>
    <mat-dialog-content>
      <p>{{ data.sub.tierNameAr }} / {{ data.sub.tierNameEn }} · {{ 'enums.BillingCycle.' + data.sub.billingCycle | transloco }} · <b>{{ data.sub.totalAmount | money }}</b></p>
      @for (l of data.sub.lines; track $index) { <div class="muted">{{ l.description }}: {{ l.amount | money }}</div> }
      <h3 class="proof-title">{{ 'subscription.proof' | transloco }}</h3>
      @if (data.sub.hasPaymentProof) {
        @if (proofUrl(); as src) {
          <a href="" (click)="$event.preventDefault(); openProof()" [title]="'admin.proofOpen' | transloco">
            <img class="proof" [src]="src" [alt]="'subscription.proof' | transloco" />
          </a>
          <div class="muted">{{ 'admin.proofUploaded' | transloco: { date: (data.sub.paymentProofUploadedAt | day) } }}</div>
        }
      } @else {
        <div class="banner"><mat-icon>warning</mat-icon>{{ 'admin.noProof' | transloco }}</div>
      }
      <form [formGroup]="form" class="col">
        <mat-form-field><mat-label>{{ 'admin.periodStart' | transloco }}</mat-label><input matInput type="date" formControlName="periodStart" /></mat-form-field>
        @if (data.sub.tierCode === 'Enterprise') {
          <mat-form-field><mat-label>{{ 'admin.customPrice' | transloco }}</mat-label><input matInput type="number" min="0" formControlName="customMonthlyPrice" /></mat-form-field>
        }
        <mat-form-field><mat-label>{{ 'common.notes' | transloco }}</mat-label><input matInput formControlName="notes" /></mat-form-field>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'common.cancel' | transloco }}</button>
      <button mat-flat-button (click)="save()">{{ 'admin.activate' | transloco }}</button>
    </mat-dialog-actions>
  `,
  styles: `
    .proof-title { margin: 12px 0 4px; font-size: 1rem; }
    .proof { display: block; max-width: 100%; max-height: 420px; border: 1px solid var(--mat-sys-outline-variant); border-radius: 8px; }
  `,
})
export class ActivateDialog {
  protected readonly data = inject<{ tenant: AdminTenant; sub: Subscription }>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<ActivateDialog, boolean>);
  private readonly api = inject(ApiService);
  private readonly notify = inject(Notify);
  protected readonly form = inject(NonNullableFormBuilder).group({ periodStart: [todayIso()], customMonthlyPrice: [null as number | null], notes: [''] });
  /** The merchant's transfer screenshot, checked before activating. */
  protected readonly proofUrl = signal<string | null>(null);

  constructor() {
    if (this.data.sub.hasPaymentProof) {
      this.api.paymentProof(this.data.sub.id, true).subscribe({
        next: (blob) => this.proofUrl.set(URL.createObjectURL(blob)),
        error: (e) => this.notify.error(e),
      });
    }
    inject(DestroyRef).onDestroy(() => {
      const url = this.proofUrl();
      if (url) URL.revokeObjectURL(url);
    });
  }

  openProof(): void {
    openBlob(this.api.paymentProof(this.data.sub.id, true), (e) => this.notify.error(e));
  }

  save(): void {
    const v = this.form.getRawValue();
    this.api
      .activateSubscription(this.data.sub.id, { periodStart: v.periodStart || null, customMonthlyPrice: v.customMonthlyPrice === null ? null : Number(v.customMonthlyPrice), notes: v.notes || null })
      .subscribe({ next: () => this.ref.close(true), error: (e) => this.notify.error(e) });
  }
}

/** Platform admin home: where merchants stand, what needs follow-up, and the money. Tiles open the filtered list. */
@Component({
  selector: 'app-admin-overview-page',
  imports: [RouterLink, MatCardModule, MatIconModule, TranslocoPipe, MoneyPipe],
  template: `
    <div class="page-head"><h1>{{ 'admin.overview' | transloco }}</h1></div>
    @if (overview(); as o) {
      <h2>{{ 'admin.followUp' | transloco }}</h2>
      <div class="stats">
        <a class="stat link" [class.accent]="o.pendingActivation > 0" routerLink="/admin/tenants" [queryParams]="{ filter: 'PendingActivation' }">
          <span>{{ 'admin.filters.PendingActivation' | transloco }}</span><b>{{ o.pendingActivation }}</b><small>{{ o.pendingAmount | money }}</small>
        </a>
        <a class="stat link" [class.warn]="o.endingSoon > 0" routerLink="/admin/tenants" [queryParams]="{ filter: 'EndingSoon' }">
          <span>{{ 'admin.endingSoonDays' | transloco: { days: o.soonDays } }}</span><b>{{ o.endingSoon }}</b>
        </a>
        <a class="stat link" [class.warn]="o.overLimit > 0" routerLink="/admin/tenants" [queryParams]="{ filter: 'OverLimit' }">
          <span>{{ 'admin.filters.OverLimit' | transloco }}</span><b>{{ o.overLimit }}</b>
        </a>
        <a class="stat link" routerLink="/admin/tenants" [queryParams]="{ filter: 'TrialEnded' }">
          <span>{{ 'admin.filters.TrialEnded' | transloco }}</span><b>{{ o.trialEnded }}</b>
        </a>
        <a class="stat link" routerLink="/admin/tenants" [queryParams]="{ filter: 'Expired' }">
          <span>{{ 'admin.filters.Expired' | transloco }}</span><b>{{ o.expired }}</b>
        </a>
      </div>

      <h2>{{ 'admin.tenants' | transloco }}</h2>
      <div class="stats">
        <a class="stat link" routerLink="/admin/tenants"><span>{{ 'common.all' | transloco }}</span><b>{{ o.tenants }}</b></a>
        <a class="stat link" routerLink="/admin/tenants" [queryParams]="{ filter: 'Trial' }"><span>{{ 'admin.filters.Trial' | transloco }}</span><b>{{ o.trial }}</b></a>
        <a class="stat link" routerLink="/admin/tenants" [queryParams]="{ filter: 'Active' }"><span>{{ 'admin.filters.Active' | transloco }}</span><b>{{ o.active }}</b></a>
        @if (o.suspended) {
          <a class="stat link" routerLink="/admin/tenants" [queryParams]="{ filter: 'Suspended' }"><span>{{ 'admin.filters.Suspended' | transloco }}</span><b>{{ o.suspended }}</b></a>
        }
      </div>

      <h2>{{ 'admin.money' | transloco }}</h2>
      <div class="stats">
        <div class="stat accent"><span>{{ 'admin.mrr' | transloco }}</span><b>{{ o.monthlyRecurringRevenue | money }}</b><small>{{ 'admin.mrrHint' | transloco }}</small></div>
        <div class="stat"><span>{{ 'admin.activatedThisMonth' | transloco }}</span><b>{{ o.activatedThisMonth | money }}</b></div>
        <div class="stat"><span>{{ 'admin.pendingAmount' | transloco }}</span><b>{{ o.pendingAmount | money }}</b></div>
      </div>
      <mat-card appearance="outlined">
        <div class="table-wrap">
          <table class="data">
            <thead><tr><th>{{ 'admin.month' | transloco }}</th><th>{{ 'admin.activations' | transloco }}</th><th>{{ 'admin.received' | transloco }}</th></tr></thead>
            <tbody>
              @for (r of o.revenue; track r.year * 100 + r.month) {
                <tr><td>{{ r.month }}/{{ r.year }}</td><td>{{ r.activations }}</td><td>{{ r.amount | money }}</td></tr>
              }
            </tbody>
          </table>
        </div>
      </mat-card>
    }
  `,
  styles: `
    h2 { font-size: 1rem; margin: 16px 0 0; }
    .stat.link { text-decoration: none; color: inherit; cursor: pointer; }
    .stat.link:hover { outline: 1px solid var(--mat-sys-outline-variant); }
    .stat.warn { background: var(--mat-sys-error-container); color: var(--mat-sys-on-error-container); }
    .stat small { font-size: 0.8rem; opacity: 0.8; }
  `,
})
export class AdminOverviewPage {
  private readonly api = inject(ApiService);
  private readonly notify = inject(Notify);
  protected readonly overview = signal<AdminOverview | null>(null);

  constructor() {
    this.api.adminOverview().subscribe({ next: (o) => this.overview.set(o), error: (e) => this.notify.error(e) });
  }
}

/** Platform admin: merchants, their subscriptions, and manual activation after payment. ?filter= comes from the overview tiles. */
@Component({
  selector: 'app-admin-tenants-page',
  imports: [ReactiveFormsModule, MatCardModule, MatButtonModule, MatIconModule, MatFormFieldModule, MatInputModule, MatSelectModule, TranslocoPipe, MoneyPipe, DayPipe],
  template: `
    <div class="page-head"><h1>{{ 'admin.tenants' | transloco }}</h1></div>
    <mat-card appearance="outlined">
      <div class="filters">
        <mat-form-field><mat-label>{{ 'common.search' | transloco }}</mat-label><input matInput [formControl]="search" /></mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'admin.show' | transloco }}</mat-label>
          <mat-select [value]="filter()" (selectionChange)="setFilter($event.value)">
            <mat-option [value]="null">{{ 'common.all' | transloco }}</mat-option>
            @for (f of filters; track f) { <mat-option [value]="f">{{ 'admin.filters.' + f | transloco }}</mat-option> }
          </mat-select>
        </mat-form-field>
        <span class="spacer"></span>
        <span class="muted">{{ tenants().length }}</span>
      </div>
      <div class="table-wrap">
        <table class="data">
          <thead><tr>
            <th>{{ 'admin.tenant' | transloco }}</th><th>{{ 'auth.phone' | transloco }}</th><th>{{ 'admin.since' | transloco }}</th>
            <th>{{ 'admin.state' | transloco }}</th><th>{{ 'admin.endsOn' | transloco }}</th>
            <th>{{ 'dashboard.activeCustomers' | transloco }}</th><th>{{ 'subscription.current' | transloco }}</th><th>{{ 'admin.pending' | transloco }}</th>
          </tr></thead>
          <tbody>
            @for (t of tenants(); track t.tenantId) {
              <tr>
                <td>{{ t.name }}<br /><small class="muted" dir="ltr">{{ t.email }}</small></td>
                <td><span dir="ltr">{{ t.phone }}</span></td>
                <td>{{ t.createdAt | day }}</td>
                <td><span class="badge" [class]="'badge st-' + t.state">{{ 'admin.states.' + t.state | transloco }}</span></td>
                <td [class.soon]="t.endingSoon">{{ t.endsOn | day }}</td>
                <td [class.over]="t.overLimit">
                  {{ t.activeCustomers }}@if (t.maxActiveCustomers) { / {{ t.maxActiveCustomers }} }
                  @if (t.overLimit) { <mat-icon class="inline" [title]="'admin.filters.OverLimit' | transloco">warning</mat-icon> }
                </td>
                <td>
                  @if (t.current; as c) {
                    {{ c.tierNameEn }} · {{ 'enums.BillingCycle.' + c.billingCycle | transloco }}
                    @if (c.totalAmount) { <br /><small class="muted">{{ c.totalAmount | money }}</small> }
                  }
                </td>
                <td>
                  @if (t.pending; as p) {
                    {{ p.tierNameEn }} · {{ p.totalAmount | money }}
                    @if (!p.hasPaymentProof) { <small class="no-proof" [title]="'admin.noProof' | transloco"><mat-icon class="inline">hide_image</mat-icon>{{ 'admin.noProofShort' | transloco }}</small> }
                    <button mat-flat-button (click)="activate(t, p)">{{ 'admin.activate' | transloco }}</button>
                  }
                </td>
              </tr>
            } @empty {
              <tr><td colspan="8" class="empty">{{ 'common.noData' | transloco }}</td></tr>
            }
          </tbody>
        </table>
      </div>
    </mat-card>
  `,
  styles: `
    .soon { color: var(--mat-sys-error); font-weight: 600; }
    .over { color: var(--mat-sys-error); font-weight: 600; }
    .no-proof { display: block; color: var(--mat-sys-error); }
    mat-icon.inline { font-size: 18px; width: 18px; height: 18px; vertical-align: middle; }
    .st-Trial { background: var(--mat-sys-tertiary-container); }
    .st-Active { background: var(--mat-sys-primary-container); }
    .st-TrialEnded, .st-Expired, .st-Suspended { background: var(--mat-sys-error-container); color: var(--mat-sys-on-error-container); }
  `,
})
export class AdminTenantsPage {
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(Notify);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  protected readonly filters: AdminTenantFilter[] = ['PendingActivation', 'EndingSoon', 'OverLimit', 'Trial', 'TrialEnded', 'Active', 'Expired', 'Suspended'];
  protected readonly tenants = signal<AdminTenant[]>([]);
  protected readonly filter = signal<AdminTenantFilter | null>(null);
  protected readonly search = new FormControl('', { nonNullable: true });

  constructor() {
    this.route.queryParamMap.pipe(takeUntilDestroyed()).subscribe((q) => {
      const f = q.get('filter') as AdminTenantFilter | null;
      this.filter.set(f && this.filters.includes(f) ? f : null);
      this.load();
    });
    this.search.valueChanges.pipe(debounceTime(300), takeUntilDestroyed()).subscribe(() => this.load());
  }

  setFilter(filter: AdminTenantFilter | null): void {
    void this.router.navigate([], { queryParams: { filter }, replaceUrl: true });
  }

  load(): void {
    this.api.adminTenants(this.search.value || null, this.filter()).subscribe({ next: (t) => this.tenants.set(t), error: (e) => this.notify.error(e) });
  }

  activate(tenant: AdminTenant, sub: Subscription): void {
    this.dialog.open(ActivateDialog, { data: { tenant, sub }, width: '480px' }).afterClosed().subscribe((ok) => {
      if (ok) {
        this.notify.ok('admin.activated');
        this.load();
      }
    });
  }
}

@Component({
  selector: 'app-admin-feedback-page',
  imports: [MatButtonModule, MatButtonToggleModule, TranslocoPipe, FeedbackThread],
  template: `
    <div class="page-head">
      <h1>{{ 'admin.feedback' | transloco }}</h1>
      <span class="spacer"></span>
      <mat-button-toggle-group [value]="status()" (change)="status.set($event.value); load()">
        <mat-button-toggle [value]="null">{{ 'common.all' | transloco }}</mat-button-toggle>
        @for (s of statuses; track s) { <mat-button-toggle [value]="s">{{ 'enums.FeedbackStatus.' + s | transloco }}</mat-button-toggle> }
      </mat-button-toggle-group>
    </div>
    @for (f of items(); track f.id) {
      <app-feedback-thread [item]="f" [admin]="true" (changed)="replace($event)">
        <div class="row">
          @for (s of statuses; track s) {
            <button mat-stroked-button [disabled]="f.status === s" (click)="setStatus(f, s)">{{ 'enums.FeedbackStatus.' + s | transloco }}</button>
          }
        </div>
      </app-feedback-thread>
    } @empty {
      <p class="empty">{{ 'common.noData' | transloco }}</p>
    }
  `,
})
export class AdminFeedbackPage {
  private readonly api = inject(ApiService);
  private readonly notify = inject(Notify);
  protected readonly statuses: FeedbackStatus[] = ['New', 'InProgress', 'Resolved'];
  protected readonly status = signal<FeedbackStatus | null>('New');
  protected readonly items = signal<Feedback[]>([]);

  constructor() {
    this.load();
  }

  load(): void {
    this.api.adminFeedback(this.status()).subscribe({ next: (f) => this.items.set(f), error: (e) => this.notify.error(e) });
  }

  replace(f: Feedback): void {
    this.items.update((items) => items.map((x) => (x.id === f.id ? f : x)));
  }

  setStatus(f: Feedback, s: FeedbackStatus): void {
    this.api.adminSetFeedbackStatus(f.id, s).subscribe({ next: (x) => this.replace(x), error: (e) => this.notify.error(e) });
  }
}
