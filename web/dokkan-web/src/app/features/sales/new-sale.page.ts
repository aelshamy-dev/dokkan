import { Component, computed, inject, input, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { FormControl, NonNullableFormBuilder, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { Router } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { catchError, debounceTime, merge, of, switchMap } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import { CustomerListItem, InstallmentPlan, PaymentMethod, Product, Quote, SaleType, Terms } from '../../core/api/models';
import { CustomerPicker, ProductPicker } from '../../shared/pickers';
import { QuoteView } from '../../shared/schedule';
import { TermsFormComponent, createTermsForm, patchTerms, termsValue } from '../../shared/terms-form';
import { MoneyPipe, Notify, problemMessage, todayIso } from '../../shared/ui';
import { openCustomerDialog } from '../customers/customer-dialog';
import { printReceipt } from '../../shared/payment-dialogs';

interface Line {
  product: Product;
  quantity: number;
  unitPrice: number;
}

/**
 * The sale screen: cash or installment. All terms are chosen here; a saved plan only prefills them.
 * Terms, schedule and cost are frozen on the contract by the API.
 */
@Component({
  selector: 'app-new-sale-page',
  imports: [
    ReactiveFormsModule, MatCardModule, MatButtonModule, MatButtonToggleModule, MatIconModule, MatFormFieldModule, MatInputModule, MatSelectModule,
    TranslocoPipe, MoneyPipe, CustomerPicker, ProductPicker, TermsFormComponent, QuoteView,
  ],
  template: `
    <div class="page-head">
      <h1>{{ 'sales.new' | transloco }}</h1>
      <span class="spacer"></span>
      <mat-button-toggle-group [value]="saleType()" (change)="saleType.set($event.value)">
        <mat-button-toggle value="Installment">{{ 'enums.SaleType.Installment' | transloco }}</mat-button-toggle>
        <mat-button-toggle value="Cash">{{ 'enums.SaleType.Cash' | transloco }}</mat-button-toggle>
      </mat-button-toggle-group>
    </div>

    <mat-card appearance="outlined">
      <div class="row">
        <app-customer-picker class="grow" [(selected)]="customer" [label]="saleType() === 'Installment' ? 'sales.customerRequired' : 'sales.customerOptional'" />
        <button mat-stroked-button (click)="newCustomer()"><mat-icon>person_add</mat-icon>{{ 'customers.new' | transloco }}</button>
      </div>
      <app-product-picker (picked)="addLine($event)" />

      <div class="table-wrap">
        <table class="data">
          <thead>
            <tr>
              <th>{{ 'products.name' | transloco }}</th>
              <th>{{ 'sales.quantity' | transloco }}</th>
              <th>{{ 'sales.unitPrice' | transloco }}</th>
              <th>{{ 'sales.lineTotal' | transloco }}</th>
              <th></th>
            </tr>
          </thead>
          <tbody>
            @for (l of lines(); track l.product.id; let i = $index) {
              <tr>
                <td>{{ l.product.name }} <small class="muted" dir="ltr">{{ l.product.sku }}</small></td>
                <td><input class="cell" type="number" min="1" [value]="l.quantity" (change)="update(i, 'quantity', $event)" /></td>
                <td><input class="cell" type="number" min="0" [value]="l.unitPrice" (change)="update(i, 'unitPrice', $event)" /></td>
                <td>{{ l.quantity * l.unitPrice | money }}</td>
                <td><button mat-icon-button (click)="removeLine(i)" [attr.aria-label]="'common.delete' | transloco"><mat-icon>close</mat-icon></button></td>
              </tr>
            } @empty {
              <tr><td colspan="5" class="empty">{{ 'sales.noLines' | transloco }}</td></tr>
            }
          </tbody>
        </table>
      </div>

      <div class="grid">
        <mat-form-field>
          <mat-label>{{ 'sales.discount' | transloco }}</mat-label>
          <input matInput type="number" min="0" [formControl]="discount" />
          <span matTextSuffix>{{ 'common.egp' | transloco }}</span>
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'sales.date' | transloco }}</mat-label>
          <input matInput type="date" [formControl]="saleDate" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'payments.method' | transloco }}</mat-label>
          <mat-select [formControl]="method">
            <mat-option value="Cash">{{ 'enums.PaymentMethod.Cash' | transloco }}</mat-option>
            <mat-option value="Transfer">{{ 'enums.PaymentMethod.Transfer' | transloco }}</mat-option>
            <mat-option value="Wallet">{{ 'enums.PaymentMethod.Wallet' | transloco }}</mat-option>
          </mat-select>
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'common.notes' | transloco }}</mat-label>
          <input matInput [formControl]="notes" />
        </mat-form-field>
      </div>
      <p class="total">{{ 'sales.total' | transloco }}: <b>{{ total() | money }}</b></p>
    </mat-card>

    @if (saleType() === 'Installment') {
      <mat-card appearance="outlined">
        <mat-card-header><mat-card-title>{{ 'sales.terms' | transloco }}</mat-card-title></mat-card-header>
        <mat-card-content>
          <mat-form-field class="plan">
            <mat-label>{{ 'sales.plan' | transloco }}</mat-label>
            <mat-select [formControl]="plan">
              <mat-option [value]="null">—</mat-option>
              @for (p of plans(); track p.id) {
                <mat-option [value]="p">{{ p.name }}</mat-option>
              }
            </mat-select>
            <mat-hint>{{ 'sales.planHint' | transloco }}</mat-hint>
          </mat-form-field>
          <app-terms-form [group]="terms" />
          @if (quoteError()) {
            <p class="error">{{ quoteError() }}</p>
          }
          @if (quote(); as q) {
            <app-quote-view [quote]="q" />
          }
        </mat-card-content>
      </mat-card>
    }

    <div class="page-actions">
      <button mat-flat-button [disabled]="!canSave() || busy()" (click)="save()"><mat-icon>check</mat-icon>{{ 'sales.save' | transloco }}</button>
    </div>
  `,
  styles: `
    .cell { width: 90px; padding: 6px; border: 1px solid var(--mat-sys-outline-variant); border-radius: 6px; font: inherit; background: transparent; color: inherit; }
    .total { font-size: 1.15rem; }
    .grow { flex: 1; }
    .plan { width: min(100%, 420px); margin-bottom: 12px; }
  `,
})
export class NewSalePage {
  /** ?customerId= from the customer page. */
  readonly customerId = input<string>();

  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(Notify);

  protected readonly saleType = signal<SaleType>('Installment');
  protected readonly customer = signal<CustomerListItem | null>(null);
  protected readonly lines = signal<Line[]>([]);
  protected readonly plans = signal<InstallmentPlan[]>([]);
  protected readonly quote = signal<Quote | null>(null);
  protected readonly quoteError = signal<string | null>(null);
  protected readonly busy = signal(false);

  protected readonly discount = new FormControl(0, { nonNullable: true });
  protected readonly saleDate = new FormControl(todayIso(), { nonNullable: true });
  protected readonly method = new FormControl<PaymentMethod>('Cash', { nonNullable: true });
  protected readonly notes = new FormControl('', { nonNullable: true });
  protected readonly plan = new FormControl<InstallmentPlan | null>(null);
  protected readonly terms = createTermsForm(inject(NonNullableFormBuilder));

  private readonly discountValue = signal(0);
  protected readonly total = computed(() => this.lines().reduce((s, l) => s + l.quantity * l.unitPrice, 0) - this.discountValue());
  protected readonly canSave = computed(
    () => this.lines().length > 0 && this.total() > 0 && (this.saleType() === 'Cash' || (!!this.customer() && !!this.quote())),
  );

  constructor() {
    this.api.plans(true).subscribe((p) => this.plans.set(p));
    this.plan.valueChanges.pipe(takeUntilDestroyed()).subscribe((p) => p && patchTerms(this.terms, p.terms));
    this.discount.valueChanges.pipe(takeUntilDestroyed()).subscribe((d) => this.discountValue.set(Number(d) || 0));

    // From the calculator: prefilled terms.
    const state = this.router.getCurrentNavigation()?.extras.state as { terms?: Terms; planId?: number | null } | undefined;
    if (state?.terms) patchTerms(this.terms, state.terms);

    merge(toObservable(this.total), toObservable(this.saleType), this.terms.valueChanges, this.saleDate.valueChanges)
      .pipe(
        debounceTime(300),
        switchMap(() => {
          if (this.saleType() !== 'Installment' || this.total() <= 0 || this.terms.invalid) return of(null);
          const terms = termsValue(this.terms);
          return this.api.quote(this.total(), { ...terms, firstDueDate: terms.firstDueDate ?? this.defaultFirstDue() }).pipe(
            catchError((e) => {
              this.quoteError.set(problemMessage(e));
              return of(null);
            }),
          );
        }),
        takeUntilDestroyed(),
      )
      .subscribe((q) => {
        if (q) this.quoteError.set(null);
        this.quote.set(q);
      });
  }

  ngOnInit(): void {
    const id = Number(this.customerId());
    if (id) {
      this.api.customer(id).subscribe((c) =>
        this.customer.set({ id: c.id, fullName: c.fullName, phone: c.phone, nationalId: c.nationalId, address: c.address, activeContracts: 0, outstanding: 0 }),
      );
    }
  }

  /** One month after the sale date (the API's default too). */
  private defaultFirstDue(): string {
    const [y, m, d] = this.saleDate.value.split('-').map(Number);
    const date = new Date(y, m, d);
    const pad = (n: number) => String(n).padStart(2, '0');
    return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
  }

  addLine(product: Product): void {
    const existing = this.lines().findIndex((l) => l.product.id === product.id);
    if (existing >= 0) {
      this.lines.update((ls) => ls.map((l, i) => (i === existing ? { ...l, quantity: l.quantity + 1 } : l)));
    } else {
      this.lines.update((ls) => [...ls, { product, quantity: 1, unitPrice: product.sellingPrice }]);
    }
  }

  update(index: number, field: 'quantity' | 'unitPrice', event: Event): void {
    const value = Number((event.target as HTMLInputElement).value);
    this.lines.update((ls) => ls.map((l, i) => (i === index ? { ...l, [field]: field === 'quantity' ? Math.max(1, Math.floor(value)) : Math.max(0, value) } : l)));
  }

  removeLine(index: number): void {
    this.lines.update((ls) => ls.filter((_, i) => i !== index));
  }

  newCustomer(): void {
    openCustomerDialog(this.dialog, null).subscribe((c) => {
      if (c) this.customer.set({ id: c.id, fullName: c.fullName, phone: c.phone, nationalId: c.nationalId, address: c.address, activeContracts: 0, outstanding: 0 });
    });
  }

  save(): void {
    this.busy.set(true);
    const installment = this.saleType() === 'Installment';
    this.api
      .createSale({
        saleType: this.saleType(),
        customerId: this.customer()?.id ?? null,
        saleDate: this.saleDate.value || null,
        lines: this.lines().map((l) => ({ productId: l.product.id, quantity: l.quantity, unitPrice: l.unitPrice })),
        discountAmount: Number(this.discount.value) || 0,
        installmentPlanId: installment ? (this.plan.value?.id ?? null) : null,
        terms: installment ? termsValue(this.terms) : null,
        paymentMethod: this.method.value,
        notes: this.notes.value || null,
      })
      .subscribe({
        next: (r) => {
          r.warnings.forEach((w) => this.notify.text(w));
          if (r.receiptId) {
            const receiptId = r.receiptId;
            this.notify.okWithAction('sales.saved', 'payments.printReceipt', () => printReceipt(receiptId));
          } else {
            this.notify.ok('sales.saved');
          }
          void this.router.navigate(['/sales', r.sale.id]);
        },
        error: (e) => {
          this.notify.error(e);
          this.busy.set(false);
        },
      });
  }
}
