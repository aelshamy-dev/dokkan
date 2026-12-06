import { Component, computed, inject, signal } from '@angular/core';
import { FormControl, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoPipe } from '@jsverse/transloco';
import { Observable } from 'rxjs';
import { ApiService, DatedValueRequest } from '../../core/api/api.service';
import { AdminPricing, AdminTier, PriceTimeline } from '../../core/api/models';
import { DayPipe, MoneyPipe, Notify } from '../../shared/ui';

export interface DatedValueData {
  title: string;
  /** 'egp' for monthly prices, 'percent' for discounts. */
  unit: 'egp' | 'percent';
  timeline: PriceTimeline | null;
  today: string;
  max: number;
}

/** Sets a value from a date. Shows what applies now, what is scheduled, and the history it will join. */
@Component({
  selector: 'app-dated-value-dialog',
  imports: [ReactiveFormsModule, MatDialogModule, MatButtonModule, MatFormFieldModule, MatInputModule, TranslocoPipe, MoneyPipe, DayPipe],
  template: `
    <h2 mat-dialog-title>{{ data.title }}</h2>
    <mat-dialog-content>
      <form [formGroup]="form" class="col">
        <mat-form-field>
          <mat-label>{{ (data.unit === 'egp' ? 'adminPricing.monthlyPrice' : 'adminPricing.discountPercent') | transloco }}</mat-label>
          <input matInput type="number" min="0" [max]="data.max" step="0.01" formControlName="value" cdkFocusInitial />
          <span matTextSuffix>{{ data.unit === 'egp' ? ('common.egp' | transloco) : '%' }}</span>
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'adminPricing.effectiveFrom' | transloco }}</mat-label>
          <input matInput type="date" [min]="data.today" formControlName="effectiveFrom" />
          <mat-hint>{{ 'adminPricing.effectiveFromHint' | transloco }}</mat-hint>
        </mat-form-field>
      </form>
      @if (data.timeline?.history?.length) {
        <h3>{{ 'adminPricing.history' | transloco }}</h3>
        <table class="data">
          <thead><tr><th>{{ 'adminPricing.value' | transloco }}</th><th>{{ 'common.from' | transloco }}</th><th>{{ 'common.to' | transloco }}</th></tr></thead>
          <tbody>
            @for (h of data.timeline!.history; track h.id) {
              <tr [class.now]="h.effectiveFrom <= data.today && (!h.effectiveTo || h.effectiveTo >= data.today)">
                <td>@if (data.unit === 'egp') { {{ h.value | money }} } @else { {{ h.value }}% }</td>
                <td>{{ h.effectiveFrom | day }}</td>
                <td>{{ h.effectiveTo ? (h.effectiveTo | day) : '—' }}</td>
              </tr>
            }
          </tbody>
        </table>
      }
      <p class="muted">{{ 'adminPricing.frozenNote' | transloco }}</p>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'common.cancel' | transloco }}</button>
      <button mat-flat-button [disabled]="form.invalid" (click)="save()">{{ 'common.save' | transloco }}</button>
    </mat-dialog-actions>
  `,
  styles: `h3 { font-size: 0.95rem; margin: 8px 0 4px; } table.data { width: 100%; } tr.now { font-weight: 600; }`,
})
export class DatedValueDialog {
  protected readonly data = inject<DatedValueData>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<DatedValueDialog, DatedValueRequest>);
  protected readonly form = inject(NonNullableFormBuilder).group({
    value: [this.data.timeline?.scheduled?.value ?? this.data.timeline?.current ?? 0, [Validators.required, Validators.min(0), Validators.max(this.data.max)]],
    effectiveFrom: [this.data.today, Validators.required],
  });

  save(): void {
    const v = this.form.getRawValue();
    this.ref.close({ value: Number(v.value), effectiveFrom: v.effectiveFrom || null });
  }
}

/** Tier names and active-customer limit (the custom-priced tier has no limit). */
@Component({
  selector: 'app-tier-dialog',
  imports: [ReactiveFormsModule, MatDialogModule, MatButtonModule, MatFormFieldModule, MatInputModule, TranslocoPipe],
  template: `
    <h2 mat-dialog-title>{{ 'adminPricing.editTier' | transloco }} · {{ tier.code }}</h2>
    <mat-dialog-content>
      <form [formGroup]="form" class="col">
        <mat-form-field><mat-label>{{ 'adminPricing.nameAr' | transloco }}</mat-label><input matInput formControlName="nameAr" /></mat-form-field>
        <mat-form-field><mat-label>{{ 'adminPricing.nameEn' | transloco }}</mat-label><input matInput formControlName="nameEn" dir="ltr" /></mat-form-field>
        @if (!tier.isCustomPriced) {
          <mat-form-field>
            <mat-label>{{ 'adminPricing.maxActiveCustomers' | transloco }}</mat-label>
            <input matInput type="number" min="1" formControlName="maxActiveCustomers" />
            <mat-hint>{{ 'adminPricing.maxHint' | transloco }}</mat-hint>
          </mat-form-field>
        }
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'common.cancel' | transloco }}</button>
      <button mat-flat-button [disabled]="form.invalid" (click)="save()">{{ 'common.save' | transloco }}</button>
    </mat-dialog-actions>
  `,
})
export class TierDialog {
  protected readonly tier = inject<AdminTier>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<TierDialog, { nameAr: string; nameEn: string; maxActiveCustomers: number | null }>);
  protected readonly form = inject(NonNullableFormBuilder).group({
    nameAr: [this.tier.nameAr, [Validators.required, Validators.maxLength(100)]],
    nameEn: [this.tier.nameEn, [Validators.required, Validators.maxLength(100)]],
    maxActiveCustomers: [this.tier.maxActiveCustomers ?? 0, this.tier.isCustomPriced ? [] : [Validators.required, Validators.min(1)]],
  });

  save(): void {
    const v = this.form.getRawValue();
    this.ref.close({ nameAr: v.nameAr, nameEn: v.nameEn, maxActiveCustomers: this.tier.isCustomPriced ? null : Number(v.maxActiveCustomers) });
  }
}

/** Platform admin: tier prices and limits, add-on prices, bundle discounts and platform settings. */
@Component({
  selector: 'app-admin-pricing-page',
  imports: [ReactiveFormsModule, MatCardModule, MatButtonModule, MatIconModule, MatFormFieldModule, MatInputModule, MatTooltipModule, TranslocoPipe, MoneyPipe, DayPipe],
  template: `
    <div class="page-head"><h1>{{ 'adminPricing.title' | transloco }}</h1></div>
    <p class="muted">{{ 'adminPricing.intro' | transloco }}</p>
    @if (pricing(); as p) {
      <mat-card appearance="outlined">
        <mat-card-header><mat-card-title>{{ 'adminPricing.tiers' | transloco }}</mat-card-title></mat-card-header>
        <div class="table-wrap">
          <table class="data">
            <thead><tr>
              <th>{{ 'adminPricing.tier' | transloco }}</th><th>{{ 'adminPricing.maxActiveCustomers' | transloco }}</th>
              <th>{{ 'adminPricing.monthlyPrice' | transloco }}</th><th>{{ 'adminPricing.scheduled' | transloco }}</th><th></th>
            </tr></thead>
            <tbody>
              @for (t of p.tiers; track t.id) {
                <tr>
                  <td>{{ t.nameAr }} / {{ t.nameEn }}</td>
                  <td>{{ t.maxActiveCustomers ?? ('adminPricing.unlimited' | transloco) }}</td>
                  <td>
                    @if (t.isCustomPriced) { <span class="muted">{{ 'adminPricing.customPriced' | transloco }}</span> }
                    @else { <b>{{ t.price.current | money }}</b> }
                  </td>
                  <td>
                    @if (t.price.scheduled; as s) { {{ s.value | money }} <small class="muted">{{ 'adminPricing.from' | transloco }} {{ s.effectiveFrom | day }}</small> }
                  </td>
                  <td class="actions">
                    <button mat-icon-button (click)="editTier(t)" [matTooltip]="'adminPricing.editTier' | transloco"><mat-icon>edit</mat-icon></button>
                    @if (!t.isCustomPriced) {
                      <button mat-stroked-button (click)="editTierPrice(t)">{{ 'adminPricing.changePrice' | transloco }}</button>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </mat-card>

      <mat-card appearance="outlined">
        <mat-card-header><mat-card-title>{{ 'adminPricing.addOns' | transloco }}</mat-card-title></mat-card-header>
        <div class="table-wrap">
          <table class="data">
            <thead><tr>
              <th>{{ 'adminPricing.addOn' | transloco }}</th>
              @for (t of p.tiers; track t.id) { <th>{{ t.nameEn }}</th> }
            </tr></thead>
            <tbody>
              @for (f of p.addOns; track f.id) {
                <tr>
                  <td>{{ f.nameAr }} / {{ f.nameEn }}</td>
                  @for (t of p.tiers; track t.id) {
                    @let price = addOnPrice(f.id, t.id);
                    <td>
                      <button mat-button class="cell" (click)="editAddOnPrice(f.id, f.nameEn, t)">
                        {{ price?.current != null ? (price!.current | money) : '—' }}
                        <mat-icon>edit</mat-icon>
                      </button>
                      @if (price?.scheduled; as s) { <br /><small class="muted">{{ s.value | money }} {{ 'adminPricing.from' | transloco }} {{ s.effectiveFrom | day }}</small> }
                    </td>
                  }
                </tr>
              }
            </tbody>
          </table>
        </div>
      </mat-card>

      <mat-card appearance="outlined">
        <mat-card-header>
          <mat-card-title>{{ 'adminPricing.bundleDiscounts' | transloco }}</mat-card-title>
          <mat-card-subtitle>{{ 'adminPricing.bundleHint' | transloco }}</mat-card-subtitle>
        </mat-card-header>
        <div class="table-wrap">
          <table class="data">
            <thead><tr><th>{{ 'adminPricing.addOnCount' | transloco }}</th><th>{{ 'adminPricing.discountPercent' | transloco }}</th><th>{{ 'adminPricing.scheduled' | transloco }}</th><th></th></tr></thead>
            <tbody>
              @for (d of p.bundleDiscounts; track d.addOnCount) {
                <tr>
                  <td>{{ d.addOnCount }}+</td>
                  <td><b>{{ d.percent.current != null ? d.percent.current + '%' : '—' }}</b></td>
                  <td>@if (d.percent.scheduled; as s) { {{ s.value }}% <small class="muted">{{ 'adminPricing.from' | transloco }} {{ s.effectiveFrom | day }}</small> }</td>
                  <td class="actions"><button mat-stroked-button (click)="editDiscount(d.addOnCount, d.percent)">{{ 'adminPricing.change' | transloco }}</button></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <mat-card-actions>
          <button mat-button (click)="editDiscount(nextAddOnCount(), null)"><mat-icon>add</mat-icon>{{ 'adminPricing.addDiscount' | transloco: { count: nextAddOnCount() } }}</button>
        </mat-card-actions>
      </mat-card>

      <mat-card appearance="outlined">
        <mat-card-header><mat-card-title>{{ 'adminPricing.settings' | transloco }}</mat-card-title></mat-card-header>
        <div class="settings">
          @for (s of p.settings; track s.key) {
            <div class="setting">
              <div>
                <b>{{ 'adminPricing.settingNames.' + s.key | transloco }}</b>
                <div class="muted">{{ 'adminPricing.settingHints.' + s.key | transloco }}</div>
              </div>
              <mat-form-field subscriptSizing="dynamic">
                <input matInput [formControl]="settingControl(s.key, s.value)" [attr.inputmode]="s.key === 'AdminEmail' ? 'email' : 'numeric'" dir="ltr" />
              </mat-form-field>
              <button mat-stroked-button [disabled]="settingControl(s.key, s.value).value === s.value" (click)="saveSetting(s.key)">{{ 'common.save' | transloco }}</button>
            </div>
          }
        </div>
      </mat-card>
    }
  `,
  styles: `
    mat-card { margin-bottom: 16px; }
    td.actions { text-align: end; white-space: nowrap; }
    button.cell { min-width: 0; }
    button.cell mat-icon { font-size: 16px; width: 16px; height: 16px; opacity: 0.6; }
    .settings { display: flex; flex-direction: column; gap: 8px; padding: 8px 16px 16px; }
    .setting { display: grid; grid-template-columns: 1fr 220px auto; gap: 12px; align-items: center; }
    @media (max-width: 700px) { .setting { grid-template-columns: 1fr; } }
  `,
})
export class AdminPricingPage {
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(Notify);
  protected readonly pricing = signal<AdminPricing | null>(null);
  private readonly settingControls = new Map<string, FormControl<string>>();

  protected readonly nextAddOnCount = computed(() => Math.max(0, ...(this.pricing()?.bundleDiscounts.map((d) => d.addOnCount) ?? [])) + 1);

  constructor() {
    this.apply(this.api.adminPricing(), false);
  }

  addOnPrice(featureId: number, tierId: number): PriceTimeline | null {
    return this.pricing()?.addOnPrices.find((p) => p.featureId === featureId && p.tierId === tierId)?.price ?? null;
  }

  editTier(t: AdminTier): void {
    this.dialog.open(TierDialog, { data: t, width: '420px' }).afterClosed().subscribe((body) => {
      if (body) this.apply(this.api.adminUpdateTier(t.id, body));
    });
  }

  editTierPrice(t: AdminTier): void {
    this.openDated({ title: `${t.nameAr} / ${t.nameEn}`, unit: 'egp', timeline: t.price, max: 1_000_000 }, (body) => this.api.adminSetTierPrice(t.id, body));
  }

  editAddOnPrice(featureId: number, featureName: string, t: AdminTier): void {
    this.openDated({ title: `${featureName} · ${t.nameEn}`, unit: 'egp', timeline: this.addOnPrice(featureId, t.id), max: 1_000_000 }, (body) =>
      this.api.adminSetAddOnPrice(featureId, t.id, body),
    );
  }

  editDiscount(addOnCount: number, timeline: PriceTimeline | null): void {
    this.openDated({ title: `${addOnCount}+`, unit: 'percent', timeline, max: 100 }, (body) => this.api.adminSetBundleDiscount(addOnCount, body));
  }

  /** One control per setting, created with the saved value (the Save button compares against it). */
  settingControl(key: string, value: string): FormControl<string> {
    let control = this.settingControls.get(key);
    if (!control) {
      control = new FormControl(value, { nonNullable: true });
      this.settingControls.set(key, control);
    }
    return control;
  }

  saveSetting(key: string): void {
    const control = this.settingControls.get(key);
    if (control) this.apply(this.api.adminUpdateSetting(key, String(control.value ?? '').trim()));
  }

  private openDated(data: Omit<DatedValueData, 'today'>, send: (body: DatedValueRequest) => Observable<AdminPricing>): void {
    const today = this.pricing()?.today ?? '';
    this.dialog
      .open<DatedValueDialog, DatedValueData, DatedValueRequest>(DatedValueDialog, { data: { ...data, today }, width: '480px' })
      .afterClosed()
      .subscribe((body) => {
        if (body) this.apply(send(body));
      });
  }

  /** Every admin pricing call answers with the full, fresh pricing. */
  private apply(call: Observable<AdminPricing>, toast = true): void {
    call.subscribe({
      next: (p) => {
        this.pricing.set(p);
        for (const s of p.settings) this.settingControls.get(s.key)?.setValue(s.value);
        if (toast) this.notify.ok('adminPricing.saved');
      },
      error: (e) => this.notify.error(e),
    });
  }
}
