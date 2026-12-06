import { Component, inject, signal } from '@angular/core';
import { FormControl, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { TranslocoPipe } from '@jsverse/transloco';
import { ApiService } from '../../core/api/api.service';
import { StockMovement, StockReportRow } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { DayPipe, MoneyPipe, Notify } from '../../shared/ui';

@Component({
  selector: 'app-stock-in-dialog',
  imports: [ReactiveFormsModule, MatDialogModule, MatButtonModule, MatFormFieldModule, MatInputModule, TranslocoPipe],
  template: `
    <h2 mat-dialog-title>{{ 'inventory.stockIn' | transloco }} · {{ data.name }}</h2>
    <mat-dialog-content>
      <form [formGroup]="form" class="col">
        <mat-form-field>
          <mat-label>{{ 'inventory.quantity' | transloco }}</mat-label>
          <input matInput type="number" formControlName="quantity" cdkFocusInitial />
          <mat-hint>{{ 'inventory.quantityHint' | transloco }}</mat-hint>
        </mat-form-field>
        @if (auth.isOwner()) {
          <mat-form-field>
            <mat-label>{{ 'inventory.unitCost' | transloco }}</mat-label>
            <input matInput type="number" min="0" formControlName="unitCost" />
          </mat-form-field>
        }
        <mat-form-field>
          <mat-label>{{ 'common.note' | transloco }}</mat-label>
          <input matInput formControlName="note" />
        </mat-form-field>
      </form>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'common.cancel' | transloco }}</button>
      <button mat-flat-button [disabled]="form.invalid || !form.controls.quantity.value" (click)="save()">{{ 'common.save' | transloco }}</button>
    </mat-dialog-actions>
  `,
})
export class StockInDialog {
  protected readonly data = inject<StockReportRow>(MAT_DIALOG_DATA);
  protected readonly auth = inject(AuthService);
  private readonly ref = inject(MatDialogRef<StockInDialog, boolean>);
  private readonly api = inject(ApiService);
  private readonly notify = inject(Notify);
  protected readonly form = inject(NonNullableFormBuilder).group({
    quantity: [1, Validators.required],
    unitCost: [null as number | null],
    note: [''],
  });

  save(): void {
    const v = this.form.getRawValue();
    this.api.stockIn({ productId: this.data.productId, quantity: Number(v.quantity), unitCost: v.unitCost === null ? null : Number(v.unitCost), note: v.note || null }).subscribe({
      next: () => this.ref.close(true),
      error: (e) => this.notify.error(e),
    });
  }
}

@Component({
  selector: 'app-movements-dialog',
  imports: [MatDialogModule, MatButtonModule, TranslocoPipe, MoneyPipe, DayPipe],
  template: `
    <h2 mat-dialog-title>{{ 'inventory.movements' | transloco }} · {{ data.name }}</h2>
    <mat-dialog-content>
      <table class="data">
        <thead><tr><th>{{ 'sales.date' | transloco }}</th><th>{{ 'inventory.type' | transloco }}</th><th>{{ 'inventory.quantity' | transloco }}</th><th>{{ 'inventory.unitCost' | transloco }}</th><th>{{ 'common.note' | transloco }}</th></tr></thead>
        <tbody>
          @for (m of movements(); track m.id) {
            <tr>
              <td>{{ m.occurredAt | day }}</td>
              <td>{{ 'enums.StockMovementType.' + m.type | transloco }} {{ m.saleNo ?? '' }}</td>
              <td dir="ltr">{{ m.quantity > 0 ? '+' : '' }}{{ m.quantity }}</td>
              <td>{{ m.unitCost | money }}</td>
              <td>{{ m.note }}</td>
            </tr>
          } @empty {
            <tr><td colspan="5" class="empty">{{ 'common.noData' | transloco }}</td></tr>
          }
        </tbody>
      </table>
    </mat-dialog-content>
    <mat-dialog-actions align="end"><button mat-button mat-dialog-close>{{ 'common.close' | transloco }}</button></mat-dialog-actions>
  `,
})
export class MovementsDialog {
  protected readonly data = inject<StockReportRow>(MAT_DIALOG_DATA);
  protected readonly movements = signal<StockMovement[]>([]);

  constructor() {
    inject(ApiService).stockMovements({ productId: this.data.productId, pageSize: 100 }).subscribe((p) => this.movements.set(p.items));
  }
}

/** Inventory add-on: sold vs remaining per product, low-stock alert, stock in. */
@Component({
  selector: 'app-inventory-page',
  imports: [ReactiveFormsModule, MatCardModule, MatButtonModule, MatIconModule, MatCheckboxModule, TranslocoPipe],
  template: `
    <div class="page-head"><h1>{{ 'nav.inventory' | transloco }}</h1></div>
    @if (lowCount()) {
      <div class="banner"><mat-icon>warning</mat-icon>{{ 'inventory.lowAlert' | transloco: { count: lowCount() } }}</div>
    }
    <mat-card appearance="outlined">
      <div class="filters"><mat-checkbox [formControl]="lowOnly">{{ 'products.lowOnly' | transloco }}</mat-checkbox></div>
      <div class="table-wrap">
        <table class="data">
          <thead><tr>
            <th>{{ 'products.sku' | transloco }}</th><th>{{ 'products.name' | transloco }}</th><th>{{ 'inventory.opening' | transloco }}</th>
            <th>{{ 'inventory.in' | transloco }}</th><th>{{ 'inventory.sold' | transloco }}</th><th>{{ 'inventory.returned' | transloco }}</th>
            <th>{{ 'products.onHand' | transloco }}</th><th>{{ 'products.reorderLevel' | transloco }}</th><th></th>
          </tr></thead>
          <tbody>
            @for (r of rows(); track r.productId) {
              <tr [class.low]="r.isLow">
                <td dir="ltr">{{ r.sku }}</td><td>{{ r.name }}</td><td>{{ r.opening }}</td><td>{{ r.stockIn }}</td><td>{{ r.sold }}</td><td>{{ r.returned }}</td>
                <td><b>{{ r.onHand }}</b></td><td>{{ r.reorderLevel }}</td>
                <td class="actions">
                  <button mat-stroked-button (click)="stockIn(r)"><mat-icon>add</mat-icon>{{ 'inventory.stockIn' | transloco }}</button>
                  <button mat-icon-button (click)="history(r)" [attr.aria-label]="'inventory.movements' | transloco"><mat-icon>history</mat-icon></button>
                </td>
              </tr>
            } @empty {
              <tr><td colspan="9" class="empty">{{ 'common.noData' | transloco }}</td></tr>
            }
          </tbody>
        </table>
      </div>
    </mat-card>
  `,
  styles: `.low td { background: color-mix(in srgb, #f59e0b 14%, transparent); }`,
})
export class InventoryPage {
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(Notify);
  protected readonly rows = signal<StockReportRow[]>([]);
  protected readonly lowCount = signal(0);
  protected readonly lowOnly = new FormControl(false, { nonNullable: true });

  constructor() {
    this.load();
    this.lowOnly.valueChanges.subscribe(() => this.load());
  }

  load(): void {
    this.api.stockReport(this.lowOnly.value).subscribe({
      next: (rows) => {
        this.rows.set(rows);
        this.lowCount.set(rows.filter((r) => r.isLow).length);
      },
      error: (e) => this.notify.error(e),
    });
  }

  stockIn(r: StockReportRow): void {
    this.dialog.open(StockInDialog, { data: r, width: '400px' }).afterClosed().subscribe((ok) => ok && this.load());
  }

  history(r: StockReportRow): void {
    this.dialog.open(MovementsDialog, { data: r, width: '720px' });
  }
}
