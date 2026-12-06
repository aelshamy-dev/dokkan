import { Component, inject, signal } from '@angular/core';
import { FormControl, NonNullableFormBuilder, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatSelectModule } from '@angular/material/select';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { debounceTime, merge } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import { Paged, Product, ProfitReport, TransactionKind, TransactionLogItem } from '../../core/api/models';
import { ProductPicker } from '../../shared/pickers';
import { DayPipe, MoneyPipe, Notify, thisMonthRange } from '../../shared/ui';

/** Profit booked at sale and profit realized in proportion to collections, side by side. */
@Component({
  selector: 'app-profit-page',
  imports: [ReactiveFormsModule, RouterLink, MatCardModule, MatButtonModule, MatIconModule, MatFormFieldModule, MatInputModule, MatCheckboxModule, TranslocoPipe, MoneyPipe, DayPipe, ProductPicker],
  template: `
    <div class="page-head"><h1>{{ 'nav.profit' | transloco }}</h1></div>
    <mat-card appearance="outlined">
      <form [formGroup]="filters" class="filters">
        <mat-form-field><mat-label>{{ 'common.from' | transloco }}</mat-label><input matInput type="date" formControlName="from" /></mat-form-field>
        <mat-form-field><mat-label>{{ 'common.to' | transloco }}</mat-label><input matInput type="date" formControlName="to" /></mat-form-field>
        <mat-checkbox formControlName="includeLegacy">{{ 'reports.includeLegacy' | transloco }}</mat-checkbox>
      </form>
      <div class="row">
        <app-product-picker class="grow" label="reports.filterProduct" (picked)="product.set($event); load()" />
        @if (product(); as p) {
          <span>{{ p.name }} <button mat-icon-button (click)="product.set(null); load()"><mat-icon>close</mat-icon></button></span>
        }
      </div>
    </mat-card>

    @if (report(); as r) {
      <div class="split">
        <mat-card appearance="outlined">
          <mat-card-header><mat-card-title>{{ 'reports.booked' | transloco }}</mat-card-title><mat-card-subtitle>{{ 'reports.bookedHint' | transloco }}</mat-card-subtitle></mat-card-header>
          <mat-card-content>
            <dl class="info">
              <dt>{{ 'reports.revenue' | transloco }}</dt><dd>{{ r.summary.revenue | money }}</dd>
              <dt>{{ 'reports.cost' | transloco }}</dt><dd>{{ r.summary.cost | money }}</dd>
              <dt>{{ 'reports.goodsProfit' | transloco }}</dt><dd>{{ r.summary.goodsProfit | money }}</dd>
              <dt>{{ 'reports.interestIncome' | transloco }}</dt><dd>{{ r.summary.interestIncome | money }}</dd>
              <dt>{{ 'reports.feeIncome' | transloco }}</dt><dd>{{ r.summary.feeIncome | money }}</dd>
              <dt><b>{{ 'reports.grossProfit' | transloco }}</b></dt><dd class="big">{{ r.summary.bookedProfit | money }}</dd>
            </dl>
          </mat-card-content>
        </mat-card>
        <mat-card appearance="outlined">
          <mat-card-header><mat-card-title>{{ 'reports.realized' | transloco }}</mat-card-title><mat-card-subtitle>{{ 'reports.realizedHint' | transloco }}</mat-card-subtitle></mat-card-header>
          <mat-card-content>
            <dl class="info">
              <dt>{{ 'reports.collected' | transloco }}</dt><dd>{{ r.summary.collected | money }}</dd>
              <dt><b>{{ 'reports.realizedProfit' | transloco }}</b></dt><dd class="big">{{ r.summary.realizedProfit | money }}</dd>
            </dl>
          </mat-card-content>
        </mat-card>
      </div>

      <mat-card appearance="outlined">
        <mat-card-header><mat-card-title>{{ 'reports.byProduct' | transloco }}</mat-card-title></mat-card-header>
        <div class="table-wrap">
          <table class="data">
            <thead><tr>
              <th>{{ 'products.name' | transloco }}</th><th>{{ 'sales.quantity' | transloco }}</th><th>{{ 'reports.revenue' | transloco }}</th><th>{{ 'reports.cost' | transloco }}</th>
              <th>{{ 'reports.goodsProfit' | transloco }}</th><th>{{ 'reports.interestAndFees' | transloco }}</th><th>{{ 'reports.booked' | transloco }}</th><th>{{ 'reports.realized' | transloco }}</th>
            </tr></thead>
            <tbody>
              @for (p of r.byProduct; track p.productId) {
                <tr><td>{{ p.name }}</td><td>{{ p.quantity }}</td><td>{{ p.revenue | money }}</td><td>{{ p.cost | money }}</td><td>{{ p.goodsProfit | money }}</td>
                  <td>{{ p.interestAndFees | money }}</td><td><b>{{ p.bookedProfit | money }}</b></td><td>{{ p.realizedProfit | money }}</td></tr>
              } @empty {
                <tr><td colspan="8" class="empty">{{ 'common.noData' | transloco }}</td></tr>
              }
            </tbody>
          </table>
        </div>
      </mat-card>

      <mat-card appearance="outlined">
        <mat-card-header><mat-card-title>{{ 'reports.bySale' | transloco }}</mat-card-title></mat-card-header>
        <div class="table-wrap">
          <table class="data">
            <thead><tr>
              <th>{{ 'sales.saleNo' | transloco }}</th><th>{{ 'sales.date' | transloco }}</th><th>{{ 'sales.customer' | transloco }}</th>
              <th>{{ 'reports.revenue' | transloco }}</th><th>{{ 'reports.cost' | transloco }}</th><th>{{ 'reports.interestAndFees' | transloco }}</th><th>{{ 'reports.booked' | transloco }}</th>
            </tr></thead>
            <tbody>
              @for (s of r.bySale; track s.saleId) {
                <tr><td><a [routerLink]="['/sales', s.saleId]">{{ s.saleNo }}</a></td><td>{{ s.saleDate | day }}</td><td>{{ s.customerName ?? '—' }}</td>
                  <td>{{ s.revenue | money }}</td><td>{{ s.cost | money }}</td><td>{{ s.interestAndFees | money }}</td><td><b>{{ s.bookedProfit | money }}</b></td></tr>
              }
            </tbody>
          </table>
        </div>
      </mat-card>
    }
  `,
  styles: `
    .split { display: grid; grid-template-columns: repeat(auto-fit, minmax(280px, 1fr)); gap: 16px; }
    .big { font-size: 1.4rem; font-weight: 700; color: var(--mat-sys-primary); }
    .grow { flex: 1; }
  `,
})
export class ProfitPage {
  private readonly api = inject(ApiService);
  private readonly notify = inject(Notify);
  protected readonly report = signal<ProfitReport | null>(null);
  protected readonly product = signal<Product | null>(null);
  protected readonly filters = inject(NonNullableFormBuilder).group({ ...thisMonthRange(), includeLegacy: false });

  constructor() {
    this.load();
    this.filters.valueChanges.pipe(debounceTime(300)).subscribe(() => this.load());
  }

  load(): void {
    const v = this.filters.getRawValue();
    if (!v.from || !v.to) return;
    this.api.profit({ from: v.from, to: v.to, productId: this.product()?.id, includeLegacy: v.includeLegacy }).subscribe({
      next: (r) => this.report.set(r),
      error: (e) => this.notify.error(e),
    });
  }
}

/** Detailed log: sales, payments and stock movements, filtered by date, product and customer. */
@Component({
  selector: 'app-transactions-page',
  imports: [ReactiveFormsModule, RouterLink, MatCardModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatPaginatorModule, TranslocoPipe, MoneyPipe, DayPipe],
  template: `
    <div class="page-head"><h1>{{ 'nav.transactions' | transloco }}</h1></div>
    <mat-card appearance="outlined">
      <form [formGroup]="filters" class="filters">
        <mat-form-field><mat-label>{{ 'common.from' | transloco }}</mat-label><input matInput type="date" formControlName="from" /></mat-form-field>
        <mat-form-field><mat-label>{{ 'common.to' | transloco }}</mat-label><input matInput type="date" formControlName="to" /></mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'reports.kind' | transloco }}</mat-label>
          <mat-select formControlName="kind">
            <mat-option [value]="null">{{ 'common.all' | transloco }}</mat-option>
            @for (k of kinds; track k) { <mat-option [value]="k">{{ 'enums.TransactionKind.' + k | transloco }}</mat-option> }
          </mat-select>
        </mat-form-field>
      </form>
      <div class="table-wrap">
        <table class="data">
          <thead><tr>
            <th>{{ 'sales.date' | transloco }}</th><th>{{ 'reports.kind' | transloco }}</th><th>{{ 'reports.reference' | transloco }}</th><th>{{ 'reports.description' | transloco }}</th>
            <th>{{ 'sales.customer' | transloco }}</th><th>{{ 'products.name' | transloco }}</th><th>{{ 'payments.amount' | transloco }}</th><th>{{ 'sales.quantity' | transloco }}</th>
          </tr></thead>
          <tbody>
            @for (t of page()?.items ?? []; track $index) {
              <tr [class.voided]="t.isCancelled">
                <td>{{ t.date | day }}</td><td>{{ 'enums.TransactionKind.' + t.kind | transloco }}</td>
                <td>@if (t.saleId) { <a [routerLink]="['/sales', t.saleId]">{{ t.reference }}</a> } @else { {{ t.reference }} }</td>
                <td>{{ t.description }}</td><td>{{ t.customerName }}</td><td>{{ t.productName }}</td>
                <td>{{ t.amount === null ? '' : (t.amount | money) }}</td><td dir="ltr">{{ t.quantity }}</td>
              </tr>
            } @empty {
              <tr><td colspan="8" class="empty">{{ 'common.noData' | transloco }}</td></tr>
            }
          </tbody>
        </table>
      </div>
      <mat-paginator [length]="page()?.totalCount ?? 0" [pageSize]="50" [pageIndex]="pageIndex" (page)="paginate($event)" />
    </mat-card>
  `,
  styles: `.voided { opacity: 0.55; text-decoration: line-through; }`,
})
export class TransactionsPage {
  private readonly api = inject(ApiService);
  private readonly notify = inject(Notify);
  protected readonly kinds: TransactionKind[] = ['Sale', 'Payment', 'Stock'];
  protected readonly page = signal<Paged<TransactionLogItem> | null>(null);
  protected readonly filters = inject(NonNullableFormBuilder).group({ ...thisMonthRange(), kind: new FormControl<TransactionKind | null>(null) });
  protected pageIndex = 0;

  constructor() {
    this.load();
    merge(this.filters.valueChanges.pipe(debounceTime(300))).subscribe(() => ((this.pageIndex = 0), this.load()));
  }

  load(): void {
    const v = this.filters.getRawValue();
    this.api.transactions({ from: v.from, to: v.to, kind: v.kind, page: this.pageIndex + 1, pageSize: 50 }).subscribe({
      next: (p) => this.page.set(p),
      error: (e) => this.notify.error(e),
    });
  }

  paginate(e: PageEvent): void {
    this.pageIndex = e.pageIndex;
    this.load();
  }
}
