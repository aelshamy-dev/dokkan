import { Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormArray, FormControl, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoPipe } from '@jsverse/transloco';
import { Observable } from 'rxjs';
import { ApiService } from '../core/api/api.service';
import { PaymentMethod, Receipt, SettlementQuote } from '../core/api/models';
import { MoneyPipe, Notify, todayIso } from './ui';

export interface CollectData {
  saleId: number;
  saleNo: string;
  customerName: string | null;
  suggested: number;
  outstanding?: number;
}

/** Records a full or partial installment payment. Closes with the receipt. */
@Component({
  selector: 'app-collect-dialog',
  imports: [ReactiveFormsModule, MatDialogModule, MatButtonModule, MatFormFieldModule, MatInputModule, MatSelectModule, TranslocoPipe, MoneyPipe],
  template: `
    <h2 mat-dialog-title>{{ 'payments.collect' | transloco }} · {{ data.saleNo }}</h2>
    <mat-dialog-content>
      <p>{{ data.customerName }}</p>
      @if (data.outstanding) {
        <p class="muted">{{ 'sales.outstanding' | transloco }}: {{ data.outstanding | money }}</p>
      }
      <form [formGroup]="form" class="col">
        <mat-form-field>
          <mat-label>{{ 'payments.amount' | transloco }}</mat-label>
          <input matInput type="number" min="0.01" formControlName="amount" cdkFocusInitial />
          <span matTextSuffix>{{ 'common.egp' | transloco }}</span>
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'payments.date' | transloco }}</mat-label>
          <input matInput type="date" formControlName="paymentDate" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'payments.method' | transloco }}</mat-label>
          <mat-select formControlName="method">
            @for (m of methods; track m) {
              <mat-option [value]="m">{{ 'enums.PaymentMethod.' + m | transloco }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'common.note' | transloco }}</mat-label>
          <input matInput formControlName="note" />
        </mat-form-field>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'common.cancel' | transloco }}</button>
      <button mat-flat-button [disabled]="form.invalid || busy()" (click)="save()">{{ 'payments.collect' | transloco }}</button>
    </mat-dialog-actions>
  `,
})
export class CollectDialog {
  protected readonly data = inject<CollectData>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<CollectDialog, Receipt>);
  private readonly api = inject(ApiService);
  private readonly notify = inject(Notify);
  protected readonly methods: PaymentMethod[] = ['Cash', 'Transfer', 'Wallet'];
  protected readonly busy = signal(false);

  protected readonly form = inject(NonNullableFormBuilder).group({
    amount: [this.data.suggested, [Validators.required, Validators.min(0.01)]],
    paymentDate: [todayIso(), Validators.required],
    method: ['Cash' as PaymentMethod],
    note: [''],
  });

  save(): void {
    const v = this.form.getRawValue();
    this.busy.set(true);
    this.api.recordPayment({ saleId: this.data.saleId, amount: Number(v.amount), paymentDate: v.paymentDate, method: v.method, note: v.note || null }).subscribe({
      next: (r) => this.ref.close(r),
      error: (e) => {
        this.notify.error(e);
        this.busy.set(false);
      },
    });
  }
}

/** Shows the early-settlement figures (rebate) and settles the contract. Closes with the receipt. */
@Component({
  selector: 'app-settle-dialog',
  imports: [ReactiveFormsModule, MatDialogModule, MatButtonModule, MatFormFieldModule, MatInputModule, MatSelectModule, TranslocoPipe, MoneyPipe],
  template: `
    <h2 mat-dialog-title>{{ 'payments.settle' | transloco }}</h2>
    <mat-dialog-content>
      <form [formGroup]="form" class="col">
        <mat-form-field>
          <mat-label>{{ 'payments.settlementDate' | transloco }}</mat-label>
          <input matInput type="date" formControlName="date" (change)="load()" />
        </mat-form-field>
      </form>
      @if (quote(); as q) {
        <div class="stats">
          <div class="stat"><span>{{ 'payments.outstanding' | transloco }}</span><b>{{ q.outstanding | money }}</b></div>
          <div class="stat"><span>{{ 'payments.rebate' | transloco }}</span><b>{{ q.rebate | money }}</b></div>
          <div class="stat accent"><span>{{ 'payments.amountDue' | transloco }}</span><b>{{ q.amountDue | money }}</b></div>
        </div>
        <p class="muted">
          {{ 'payments.rebateNote' | transloco: { count: q.remainingInstallments, method: ('enums.RebateMethod.' + q.rebateMethod | transloco) } }}
        </p>
      }
      <form [formGroup]="form" class="col">
        <mat-form-field>
          <mat-label>{{ 'payments.method' | transloco }}</mat-label>
          <mat-select formControlName="method">
            <mat-option value="Cash">{{ 'enums.PaymentMethod.Cash' | transloco }}</mat-option>
            <mat-option value="Transfer">{{ 'enums.PaymentMethod.Transfer' | transloco }}</mat-option>
            <mat-option value="Wallet">{{ 'enums.PaymentMethod.Wallet' | transloco }}</mat-option>
          </mat-select>
        </mat-form-field>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'common.cancel' | transloco }}</button>
      <button mat-flat-button [disabled]="!quote() || busy()" (click)="save()">{{ 'payments.settleNow' | transloco }}</button>
    </mat-dialog-actions>
  `,
})
export class SettleDialog {
  protected readonly saleId = inject<number>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<SettleDialog, Receipt>);
  private readonly api = inject(ApiService);
  private readonly notify = inject(Notify);
  protected readonly quote = signal<SettlementQuote | null>(null);
  protected readonly busy = signal(false);
  protected readonly form = inject(NonNullableFormBuilder).group({ date: [todayIso()], method: ['Cash' as PaymentMethod] });

  constructor() {
    this.load();
  }

  load(): void {
    this.quote.set(null);
    this.api.settlementQuote(this.saleId, this.form.controls.date.value).subscribe({ next: (q) => this.quote.set(q), error: (e) => this.notify.error(e) });
  }

  save(): void {
    const v = this.form.getRawValue();
    this.busy.set(true);
    this.api.settle({ saleId: this.saleId, settlementDate: v.date, method: v.method, note: null }).subscribe({
      next: (r) => this.ref.close(r),
      error: (e) => {
        this.notify.error(e);
        this.busy.set(false);
      },
    });
  }
}

export interface BatchCollectLine {
  saleId: number;
  saleNo: string;
  /** What the selected installments of this contract still owe: the default amount. */
  suggested: number;
}

export interface BatchCollectData {
  customerName: string | null;
  lines: BatchCollectLine[];
}

/** Collects several contracts of one customer in one go. Closes with the receipts (one per contract). */
@Component({
  selector: 'app-batch-collect-dialog',
  imports: [ReactiveFormsModule, MatDialogModule, MatButtonModule, MatFormFieldModule, MatInputModule, MatSelectModule, TranslocoPipe, MoneyPipe],
  template: `
    <h2 mat-dialog-title>{{ 'payments.batchTitle' | transloco }}</h2>
    <mat-dialog-content>
      <p>{{ data.customerName }}</p>
      <table class="data">
        <thead><tr><th>{{ 'payments.contract' | transloco }}</th><th>{{ 'payments.amount' | transloco }}</th></tr></thead>
        <tbody>
          @for (l of data.lines; track l.saleId; let idx = $index) {
            <tr>
              <td>{{ l.saleNo }}</td>
              <td>
                <mat-form-field subscriptSizing="dynamic" class="amount">
                  <input matInput type="number" min="0.01" [formControl]="amounts.at(idx)" />
                  <span matTextSuffix>{{ 'common.egp' | transloco }}</span>
                </mat-form-field>
              </td>
            </tr>
          }
        </tbody>
        <tfoot><tr><th>{{ 'payments.batchTotal' | transloco }}</th><th>{{ total() | money }}</th></tr></tfoot>
      </table>
      <form [formGroup]="form" class="col">
        <mat-form-field>
          <mat-label>{{ 'payments.date' | transloco }}</mat-label>
          <input matInput type="date" formControlName="paymentDate" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'payments.method' | transloco }}</mat-label>
          <mat-select formControlName="method">
            @for (m of methods; track m) {
              <mat-option [value]="m">{{ 'enums.PaymentMethod.' + m | transloco }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'common.note' | transloco }}</mat-label>
          <input matInput formControlName="note" />
        </mat-form-field>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'common.cancel' | transloco }}</button>
      <button mat-flat-button [disabled]="amounts.invalid || form.invalid || busy()" (click)="save()">{{ 'payments.collect' | transloco }} · {{ total() | money }}</button>
    </mat-dialog-actions>
  `,
  styles: `table.data { width: 100%; margin-bottom: 12px; } .amount { width: 100%; } tfoot th { padding-top: 8px; }`,
})
export class BatchCollectDialog {
  protected readonly data = inject<BatchCollectData>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<BatchCollectDialog, Receipt[]>);
  private readonly api = inject(ApiService);
  private readonly notify = inject(Notify);
  protected readonly methods: PaymentMethod[] = ['Cash', 'Transfer', 'Wallet'];
  protected readonly busy = signal(false);

  protected readonly amounts = new FormArray(
    this.data.lines.map((l) => new FormControl(l.suggested, { nonNullable: true, validators: [Validators.required, Validators.min(0.01)] })),
  );
  private readonly amountValues = toSignal(this.amounts.valueChanges, { initialValue: this.amounts.getRawValue() });
  protected readonly total = computed(() => this.amountValues().reduce((s, a) => s + (Number(a) || 0), 0));

  protected readonly form = inject(NonNullableFormBuilder).group({
    paymentDate: [todayIso(), Validators.required],
    method: ['Cash' as PaymentMethod],
    note: [''],
  });

  save(): void {
    const v = this.form.getRawValue();
    const amounts = this.amounts.getRawValue();
    this.busy.set(true);
    this.api
      .recordBatchPayment({
        lines: this.data.lines.map((l, i) => ({ saleId: l.saleId, amount: Number(amounts[i]) })),
        paymentDate: v.paymentDate,
        method: v.method,
        note: v.note || null,
      })
      .subscribe({
        next: (r) => this.ref.close(r),
        error: (e) => {
          this.notify.error(e);
          this.busy.set(false);
        },
      });
  }
}

export function openBatchCollect(dialog: MatDialog, data: BatchCollectData): Observable<Receipt[] | undefined> {
  return dialog.open<BatchCollectDialog, BatchCollectData, Receipt[]>(BatchCollectDialog, { data, width: '520px' }).afterClosed();
}

export function openCollect(dialog: MatDialog, data: CollectData): Observable<Receipt | undefined> {
  return dialog.open<CollectDialog, CollectData, Receipt>(CollectDialog, { data, width: '420px' }).afterClosed();
}

export function openSettle(dialog: MatDialog, saleId: number): Observable<Receipt | undefined> {
  return dialog.open<SettleDialog, number, Receipt>(SettleDialog, { data: saleId, width: '480px' }).afterClosed();
}

/** Opens the printable receipt in a new tab (it prints itself). */
export function printReceipt(id: number): void {
  window.open(`/print/receipt/${id}`, '_blank');
}

/** Several receipts on one print job, one per page. */
export function printReceipts(ids: number[]): void {
  if (ids.length === 1) return printReceipt(ids[0]);
  window.open(`/print/receipts?ids=${ids.join(',')}`, '_blank');
}
