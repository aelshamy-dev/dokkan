import { Component, computed, inject, input, signal } from '@angular/core';
import { FormArray, FormControl, FormGroup, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { Router } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { ApiService } from '../../core/api/api.service';
import { CustomerListItem, Product } from '../../core/api/models';
import { CustomerPicker, ProductPicker } from '../../shared/pickers';
import { MoneyPipe, Notify, addMonthsIso, todayIso } from '../../shared/ui';

type ScheduleRowForm = FormGroup<{ dueDate: FormControl<string>; amount: FormControl<number> }>;
type PaidRowForm = FormGroup<{ paymentDate: FormControl<string>; amount: FormControl<number> }>;

/**
 * Enter an existing paper contract. The schedule is stored exactly as typed (never recalculated),
 * there is no stock impact, and already-paid installments are recorded with their original dates.
 */
@Component({
  selector: 'app-legacy-contract-page',
  imports: [ReactiveFormsModule, MatCardModule, MatButtonModule, MatIconModule, MatFormFieldModule, MatInputModule, TranslocoPipe, MoneyPipe, CustomerPicker, ProductPicker],
  template: `
    <div class="page-head"><h1>{{ 'nav.legacy' | transloco }}</h1></div>
    <p class="muted">{{ 'legacy.hint' | transloco }}</p>

    <mat-card appearance="outlined">
      <app-customer-picker [(selected)]="customer" label="sales.customerRequired" />
      <form [formGroup]="form" class="grid">
        <mat-form-field>
          <mat-label>{{ 'legacy.contractNo' | transloco }}</mat-label>
          <input matInput formControlName="contractNo" dir="ltr" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'legacy.contractDate' | transloco }}</mat-label>
          <input matInput type="date" formControlName="saleDate" />
        </mat-form-field>
        <mat-form-field class="span2">
          <mat-label>{{ 'legacy.item' | transloco }}</mat-label>
          <input matInput formControlName="item" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'legacy.price' | transloco }}</mat-label>
          <input matInput type="number" min="1" formControlName="price" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'quote.downPayment' | transloco }}</mat-label>
          <input matInput type="number" min="0" formControlName="downPayment" />
        </mat-form-field>
        <mat-form-field class="span2">
          <mat-label>{{ 'common.notes' | transloco }}</mat-label>
          <input matInput formControlName="notes" />
        </mat-form-field>
      </form>
      <div class="row">
        <app-product-picker class="grow" label="legacy.linkProduct" (picked)="product.set($event)" />
        @if (product(); as p) {
          <span>{{ p.name }} <button mat-icon-button (click)="product.set(null)"><mat-icon>close</mat-icon></button></span>
        }
      </div>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header><mat-card-title>{{ 'legacy.schedule' | transloco }}</mat-card-title></mat-card-header>
      <mat-card-content>
        <form [formGroup]="generator" class="row">
          <mat-form-field><mat-label>{{ 'terms.months' | transloco }}</mat-label><input matInput type="number" min="1" formControlName="count" /></mat-form-field>
          <mat-form-field><mat-label>{{ 'quote.installment' | transloco }}</mat-label><input matInput type="number" min="1" formControlName="amount" /></mat-form-field>
          <mat-form-field><mat-label>{{ 'terms.firstDueDate' | transloco }}</mat-label><input matInput type="date" formControlName="firstDue" /></mat-form-field>
          <button mat-stroked-button type="button" (click)="generate()">{{ 'legacy.fill' | transloco }}</button>
        </form>
        <div class="table-wrap">
          <table class="data">
            <thead><tr><th>#</th><th>{{ 'quote.dueDate' | transloco }}</th><th>{{ 'quote.amount' | transloco }}</th><th></th></tr></thead>
            <tbody>
              @for (row of schedule.controls; track row; let i = $index) {
                <tr [formGroup]="row">
                  <td>{{ i + 1 }}</td>
                  <td><input class="cell" type="date" formControlName="dueDate" /></td>
                  <td><input class="cell" type="number" min="1" formControlName="amount" /></td>
                  <td><button mat-icon-button type="button" (click)="schedule.removeAt(i)"><mat-icon>close</mat-icon></button></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <button mat-button type="button" (click)="addRow()"><mat-icon>add</mat-icon>{{ 'legacy.addRow' | transloco }}</button>
        <p>{{ 'legacy.scheduleTotal' | transloco }}: <b>{{ scheduleTotal() | money }}</b></p>
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header><mat-card-title>{{ 'legacy.paid' | transloco }}</mat-card-title></mat-card-header>
      <mat-card-content>
        <div class="table-wrap">
          <table class="data">
            <thead><tr><th>{{ 'payments.date' | transloco }}</th><th>{{ 'payments.amount' | transloco }}</th><th></th></tr></thead>
            <tbody>
              @for (row of paid.controls; track row; let i = $index) {
                <tr [formGroup]="row">
                  <td><input class="cell" type="date" formControlName="paymentDate" /></td>
                  <td><input class="cell" type="number" min="1" formControlName="amount" /></td>
                  <td><button mat-icon-button type="button" (click)="paid.removeAt(i)"><mat-icon>close</mat-icon></button></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <button mat-button type="button" (click)="addPaid()"><mat-icon>add</mat-icon>{{ 'legacy.addPayment' | transloco }}</button>
        <button mat-button type="button" (click)="markPaidUpToToday()">{{ 'legacy.paidUpToToday' | transloco }}</button>
      </mat-card-content>
    </mat-card>

    <div class="page-actions">
      <button mat-flat-button [disabled]="!customer() || form.invalid || !schedule.length || schedule.invalid || paid.invalid || busy()" (click)="save()">
        <mat-icon>check</mat-icon>{{ 'common.save' | transloco }}
      </button>
    </div>
  `,
  styles: `
    .cell { width: 150px; padding: 6px; border: 1px solid var(--mat-sys-outline-variant); border-radius: 6px; font: inherit; background: transparent; color: inherit; }
    .grow { flex: 1; }
  `,
})
export class LegacyContractPage {
  readonly customerId = input<string>();
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  private readonly notify = inject(Notify);
  private readonly fb = inject(NonNullableFormBuilder);

  protected readonly customer = signal<CustomerListItem | null>(null);
  protected readonly product = signal<Product | null>(null);
  protected readonly busy = signal(false);

  protected readonly form = this.fb.group({
    contractNo: ['', [Validators.required, Validators.maxLength(50)]],
    saleDate: [todayIso(), Validators.required],
    item: ['', [Validators.required, Validators.maxLength(200)]],
    price: [0, [Validators.required, Validators.min(1)]],
    downPayment: [0, [Validators.min(0)]],
    notes: [''],
  });
  protected readonly generator = this.fb.group({ count: [12], amount: [0], firstDue: [addMonthsIso(todayIso(), 1)] });
  protected readonly schedule = new FormArray<ScheduleRowForm>([]);
  protected readonly paid = new FormArray<PaidRowForm>([]);

  private readonly version = signal(0);
  protected readonly scheduleTotal = computed(() => {
    this.version();
    return this.schedule.controls.reduce((s, r) => s + (Number(r.controls.amount.value) || 0), 0);
  });

  constructor() {
    this.schedule.valueChanges.subscribe(() => this.version.update((v) => v + 1));
  }

  ngOnInit(): void {
    const id = Number(this.customerId());
    if (id) {
      this.api.customer(id).subscribe((c) =>
        this.customer.set({ id: c.id, fullName: c.fullName, phone: c.phone, nationalId: c.nationalId, address: c.address, activeContracts: 0, outstanding: 0 }),
      );
    }
  }

  private scheduleRow(dueDate = '', amount = 0): ScheduleRowForm {
    return this.fb.group({ dueDate: [dueDate, Validators.required], amount: [amount, [Validators.required, Validators.min(0.01)]] });
  }

  private paidRow(paymentDate = '', amount = 0): PaidRowForm {
    return this.fb.group({ paymentDate: [paymentDate, Validators.required], amount: [amount, [Validators.required, Validators.min(0.01)]] });
  }

  generate(): void {
    const g = this.generator.getRawValue();
    this.schedule.clear();
    for (let i = 0; i < Number(g.count); i++) this.schedule.push(this.scheduleRow(addMonthsIso(g.firstDue, i), Number(g.amount)));
  }

  addRow(): void {
    const last = this.schedule.at(this.schedule.length - 1)?.getRawValue();
    this.schedule.push(this.scheduleRow(last ? addMonthsIso(last.dueDate, 1) : this.generator.controls.firstDue.value, last?.amount ?? 0));
  }

  addPaid(): void {
    this.paid.push(this.paidRow(todayIso(), 0));
  }

  /** One payment per installment already due, on its due date. */
  markPaidUpToToday(): void {
    const today = todayIso();
    this.paid.clear();
    this.schedule.controls.map((r) => r.getRawValue()).filter((r) => r.dueDate <= today).forEach((r) => this.paid.push(this.paidRow(r.dueDate, Number(r.amount))));
  }

  save(): void {
    const v = this.form.getRawValue();
    this.busy.set(true);
    this.api
      .createLegacy({
        customerId: this.customer()!.id,
        legacyContractNo: v.contractNo,
        saleDate: v.saleDate,
        itemDescription: v.item,
        productId: this.product()?.id ?? null,
        totalPrice: Number(v.price),
        downPayment: Number(v.downPayment) || 0,
        schedule: this.schedule.controls.map((r) => ({ dueDate: r.controls.dueDate.value, amount: Number(r.controls.amount.value) })),
        payments: this.paid.controls.map((r) => ({ paymentDate: r.controls.paymentDate.value, amount: Number(r.controls.amount.value) })),
        notes: v.notes || null,
      })
      .subscribe({
        next: (s) => {
          this.notify.ok('common.saved');
          void this.router.navigate(['/sales', s.id]);
        },
        error: (e) => {
          this.notify.error(e);
          this.busy.set(false);
        },
      });
  }
}

