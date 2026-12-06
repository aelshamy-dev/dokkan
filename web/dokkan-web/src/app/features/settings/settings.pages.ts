import { Component, inject, signal } from '@angular/core';
import { FormControl, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatTabsModule } from '@angular/material/tabs';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { ApiService } from '../../core/api/api.service';
import { InstallmentPlan, InsufficientStockMode, TenantUser } from '../../core/api/models';
import { FeatureCodes, FeatureFlagsService } from '../../core/features/feature-flags.service';
import { confirmDialog } from '../../shared/confirm-dialog';
import { TermsFormComponent, createTermsForm, patchTerms, termsValue } from '../../shared/terms-form';
import { DayPipe, MoneyPipe, Notify } from '../../shared/ui';

/** Owner settings: tabs routed as children. */
@Component({
  selector: 'app-settings-page',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, MatTabsModule, TranslocoPipe],
  template: `
    <div class="page-head"><h1>{{ 'nav.settings' | transloco }}</h1></div>
    <nav mat-tab-nav-bar [tabPanel]="panel">
      <a mat-tab-link routerLink="subscription" routerLinkActive #a="routerLinkActive" [active]="a.isActive">{{ 'settings.subscription' | transloco }}</a>
      <a mat-tab-link routerLink="users" routerLinkActive #b="routerLinkActive" [active]="b.isActive">{{ 'settings.users' | transloco }}</a>
      <a mat-tab-link routerLink="plans" routerLinkActive #c="routerLinkActive" [active]="c.isActive">{{ 'settings.plans' | transloco }}</a>
      @if (features.isEnabled(FeatureCodes.Inventory)) {
        <a mat-tab-link routerLink="inventory" routerLinkActive #d="routerLinkActive" [active]="d.isActive">{{ 'settings.inventory' | transloco }}</a>
      }
    </nav>
    <mat-tab-nav-panel #panel><router-outlet /></mat-tab-nav-panel>
  `,
})
export class SettingsPage {
  protected readonly features = inject(FeatureFlagsService);
  protected readonly FeatureCodes = FeatureCodes;
}

@Component({
  selector: 'app-users-page',
  imports: [ReactiveFormsModule, MatCardModule, MatButtonModule, MatIconModule, MatFormFieldModule, MatInputModule, MatSlideToggleModule, TranslocoPipe, DayPipe],
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><mat-card-title>{{ 'users.title' | transloco }}</mat-card-title><mat-card-subtitle>{{ 'users.hint' | transloco }}</mat-card-subtitle></mat-card-header>
      <div class="table-wrap">
        <table class="data">
          <thead><tr><th>{{ 'users.name' | transloco }}</th><th>{{ 'auth.email' | transloco }}</th><th>{{ 'users.role' | transloco }}</th><th>{{ 'users.since' | transloco }}</th><th>{{ 'users.active' | transloco }}</th><th></th></tr></thead>
          <tbody>
            @for (u of users(); track u.id) {
              <tr>
                <td>{{ u.fullName }}</td><td dir="ltr">{{ u.email }}</td><td>{{ 'roles.' + u.role | transloco }}</td><td>{{ u.createdAt | day }}</td>
                <td>@if (u.role === 'Staff') { <mat-slide-toggle [checked]="u.isActive" (change)="setActive(u, $event.checked)" /> } @else { ✓ }</td>
                <td>@if (u.role === 'Staff') { <button mat-button (click)="reset(u)">{{ 'users.resetPassword' | transloco }}</button> }</td>
              </tr>
            }
          </tbody>
        </table>
      </div>
    </mat-card>
    <mat-card appearance="outlined">
      <mat-card-header><mat-card-title>{{ 'users.addStaff' | transloco }}</mat-card-title></mat-card-header>
      <mat-card-content>
        <form [formGroup]="form" class="grid">
          <mat-form-field><mat-label>{{ 'users.name' | transloco }}</mat-label><input matInput formControlName="fullName" /></mat-form-field>
          <mat-form-field><mat-label>{{ 'auth.email' | transloco }}</mat-label><input matInput type="email" formControlName="email" dir="ltr" /></mat-form-field>
          <mat-form-field><mat-label>{{ 'auth.phone' | transloco }}</mat-label><input matInput formControlName="phone" dir="ltr" /></mat-form-field>
          <mat-form-field><mat-label>{{ 'auth.password' | transloco }}</mat-label><input matInput type="password" formControlName="password" autocomplete="new-password" /></mat-form-field>
        </form>
        <button mat-flat-button [disabled]="form.invalid" (click)="add()"><mat-icon>person_add</mat-icon>{{ 'users.addStaff' | transloco }}</button>
      </mat-card-content>
    </mat-card>
  `,
})
export class UsersPage {
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(Notify);
  protected readonly users = signal<TenantUser[]>([]);
  protected readonly form = inject(NonNullableFormBuilder).group({
    fullName: ['', Validators.required],
    email: ['', [Validators.required, Validators.email]],
    phone: [''],
    password: ['', [Validators.required, Validators.minLength(8)]],
  });

  constructor() {
    this.load();
  }

  load(): void {
    this.api.users().subscribe((u) => this.users.set(u));
  }

  add(): void {
    const v = this.form.getRawValue();
    this.api.createStaff({ ...v, phone: v.phone || null }).subscribe({
      next: () => {
        this.form.reset();
        this.notify.ok('common.saved');
        this.load();
      },
      error: (e) => this.notify.error(e),
    });
  }

  setActive(u: TenantUser, active: boolean): void {
    this.api.setUserActive(u.id, active).subscribe({ next: () => this.load(), error: (e) => this.notify.error(e) });
  }

  reset(u: TenantUser): void {
    confirmDialog(this.dialog, { title: 'users.resetPassword', message: u.fullName, reasonLabel: 'users.newPassword' }).subscribe((pw) => {
      if (typeof pw === 'string') this.api.resetPassword(u.id, pw).subscribe({ next: () => this.notify.ok('common.saved'), error: (e) => this.notify.error(e) });
    });
  }
}

/** Saved installment plans: optional templates that prefill the sale form. */
@Component({
  selector: 'app-plans-page',
  imports: [ReactiveFormsModule, MatCardModule, MatButtonModule, MatIconModule, MatFormFieldModule, MatInputModule, MatCheckboxModule, TranslocoPipe, TermsFormComponent, MoneyPipe],
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><mat-card-title>{{ 'plans.title' | transloco }}</mat-card-title><mat-card-subtitle>{{ 'plans.hint' | transloco }}</mat-card-subtitle></mat-card-header>
      <div class="table-wrap">
        <table class="data">
          <thead><tr><th>{{ 'plans.name' | transloco }}</th><th>{{ 'terms.months' | transloco }}</th><th>{{ 'terms.downPayment' | transloco }}</th><th>{{ 'terms.interestMethod' | transloco }}</th><th></th></tr></thead>
          <tbody>
            @for (p of plans(); track p.id) {
              <tr [class.inactive]="!p.isActive">
                <td>{{ p.name }}</td><td>{{ p.terms.months }}</td>
                <td>{{ p.terms.downPaymentValue }}{{ p.terms.downPaymentType === 'Percent' ? '%' : '' }}</td>
                <td>{{ 'enums.InterestMethod.' + p.terms.interestMethod | transloco }} {{ p.terms.interestMethod === 'FixedAmount' ? (p.terms.fixedInterestAmount | money) : p.terms.annualRate ? p.terms.annualRate + '%' : '' }}</td>
                <td class="actions">
                  <button mat-icon-button (click)="edit(p)"><mat-icon>edit</mat-icon></button>
                  <button mat-icon-button (click)="remove(p)"><mat-icon>delete</mat-icon></button>
                </td>
              </tr>
            } @empty {
              <tr><td colspan="5" class="empty">{{ 'common.noData' | transloco }}</td></tr>
            }
          </tbody>
        </table>
      </div>
    </mat-card>
    <mat-card appearance="outlined">
      <mat-card-header><mat-card-title>{{ (editing() ? 'plans.edit' : 'plans.new') | transloco }}</mat-card-title></mat-card-header>
      <mat-card-content>
        <div class="row">
          <mat-form-field><mat-label>{{ 'plans.name' | transloco }}</mat-label><input matInput [formControl]="name" /></mat-form-field>
          <mat-checkbox [formControl]="active">{{ 'products.active' | transloco }}</mat-checkbox>
        </div>
        <app-terms-form [group]="terms" [showFirstDue]="false" />
        <button mat-flat-button [disabled]="name.invalid || terms.invalid" (click)="save()">{{ 'common.save' | transloco }}</button>
        @if (editing()) { <button mat-button (click)="clear()">{{ 'common.cancel' | transloco }}</button> }
      </mat-card-content>
    </mat-card>
  `,
  styles: `.inactive { opacity: 0.55; }`,
})
export class PlansPage {
  private readonly api = inject(ApiService);
  private readonly notify = inject(Notify);
  private readonly fb = inject(NonNullableFormBuilder);
  protected readonly plans = signal<InstallmentPlan[]>([]);
  protected readonly editing = signal<InstallmentPlan | null>(null);
  protected readonly name = new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(100)] });
  protected readonly active = new FormControl(true, { nonNullable: true });
  protected readonly terms = createTermsForm(this.fb);

  constructor() {
    this.load();
  }

  load(): void {
    this.api.plans().subscribe((p) => this.plans.set(p));
  }

  edit(p: InstallmentPlan): void {
    this.editing.set(p);
    this.name.setValue(p.name);
    this.active.setValue(p.isActive);
    patchTerms(this.terms, p.terms);
  }

  clear(): void {
    this.editing.set(null);
    this.name.setValue('');
    this.active.setValue(true);
    this.terms.reset();
  }

  save(): void {
    this.api.savePlan({ name: this.name.value, isActive: this.active.value, terms: { ...termsValue(this.terms), firstDueDate: null } }, this.editing()?.id).subscribe({
      next: () => {
        this.notify.ok('common.saved');
        this.clear();
        this.load();
      },
      error: (e) => this.notify.error(e),
    });
  }

  remove(p: InstallmentPlan): void {
    this.api.deletePlan(p.id).subscribe({ next: () => this.load(), error: (e) => this.notify.error(e) });
  }
}

@Component({
  selector: 'app-inventory-settings-page',
  imports: [ReactiveFormsModule, MatCardModule, MatButtonModule, MatFormFieldModule, MatSelectModule, TranslocoPipe],
  template: `
    <mat-card appearance="outlined">
      <mat-card-header><mat-card-title>{{ 'settings.inventory' | transloco }}</mat-card-title></mat-card-header>
      <mat-card-content>
        <mat-form-field>
          <mat-label>{{ 'inventory.insufficientMode' | transloco }}</mat-label>
          <mat-select [formControl]="mode">
            <mat-option value="Warn">{{ 'enums.InsufficientStockMode.Warn' | transloco }}</mat-option>
            <mat-option value="Block">{{ 'enums.InsufficientStockMode.Block' | transloco }}</mat-option>
          </mat-select>
        </mat-form-field>
        <button mat-flat-button (click)="save()">{{ 'common.save' | transloco }}</button>
      </mat-card-content>
    </mat-card>
  `,
})
export class InventorySettingsPage {
  private readonly api = inject(ApiService);
  private readonly notify = inject(Notify);
  protected readonly mode = new FormControl<InsufficientStockMode>('Warn', { nonNullable: true });

  constructor() {
    this.api.inventorySettings().subscribe((s) => this.mode.setValue(s.insufficientStockMode));
  }

  save(): void {
    this.api.saveInventorySettings(this.mode.value).subscribe({ next: () => this.notify.ok('common.saved'), error: (e) => this.notify.error(e) });
  }
}
