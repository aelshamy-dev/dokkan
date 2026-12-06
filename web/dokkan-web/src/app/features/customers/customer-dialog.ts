import { Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { TranslocoPipe } from '@jsverse/transloco';
import { Observable } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import { Customer } from '../../core/api/models';
import { Notify } from '../../shared/ui';

const nationalId = Validators.pattern(/^[0-9]{14}$/);
const phone = Validators.pattern(/^[0-9+ ]+$/);

/** Create / edit a customer with an optional guarantor. */
@Component({
  selector: 'app-customer-dialog',
  imports: [ReactiveFormsModule, MatDialogModule, MatButtonModule, MatFormFieldModule, MatInputModule, MatCheckboxModule, TranslocoPipe],
  template: `
    <h2 mat-dialog-title>{{ (data ? 'customers.edit' : 'customers.new') | transloco }}</h2>
    <mat-dialog-content>
      <form [formGroup]="form" class="grid">
        <mat-form-field class="span2">
          <mat-label>{{ 'customers.fullName' | transloco }}</mat-label>
          <input matInput formControlName="fullName" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'customers.nationalId' | transloco }}</mat-label>
          <input matInput formControlName="nationalId" dir="ltr" maxlength="14" />
          <mat-hint>{{ 'customers.nationalIdHint' | transloco }}</mat-hint>
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'customers.phone' | transloco }}</mat-label>
          <input matInput formControlName="phone" dir="ltr" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'customers.phone2' | transloco }}</mat-label>
          <input matInput formControlName="phone2" dir="ltr" />
        </mat-form-field>
        <mat-form-field class="span2">
          <mat-label>{{ 'customers.address' | transloco }}</mat-label>
          <input matInput formControlName="address" />
        </mat-form-field>
        <mat-form-field class="span2">
          <mat-label>{{ 'common.notes' | transloco }}</mat-label>
          <textarea matInput formControlName="notes" rows="2"></textarea>
        </mat-form-field>
      </form>

      <mat-checkbox [checked]="hasGuarantor()" (change)="hasGuarantor.set($event.checked)">{{ 'customers.hasGuarantor' | transloco }}</mat-checkbox>
      @if (hasGuarantor()) {
        <form [formGroup]="guarantor" class="grid">
          <mat-form-field class="span2">
            <mat-label>{{ 'customers.guarantorName' | transloco }}</mat-label>
            <input matInput formControlName="fullName" />
          </mat-form-field>
          <mat-form-field>
            <mat-label>{{ 'customers.nationalId' | transloco }}</mat-label>
            <input matInput formControlName="nationalId" dir="ltr" maxlength="14" />
          </mat-form-field>
          <mat-form-field>
            <mat-label>{{ 'customers.phone' | transloco }}</mat-label>
            <input matInput formControlName="phone" dir="ltr" />
          </mat-form-field>
          <mat-form-field>
            <mat-label>{{ 'customers.relation' | transloco }}</mat-label>
            <input matInput formControlName="relation" />
          </mat-form-field>
          <mat-form-field>
            <mat-label>{{ 'customers.address' | transloco }}</mat-label>
            <input matInput formControlName="address" />
          </mat-form-field>
        </form>
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'common.cancel' | transloco }}</button>
      <button mat-flat-button [disabled]="form.invalid || (hasGuarantor() && guarantor.invalid) || busy()" (click)="save()">{{ 'common.save' | transloco }}</button>
    </mat-dialog-actions>
  `,
})
export class CustomerDialog {
  protected readonly data = inject<Customer | null>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<CustomerDialog, Customer>);
  private readonly api = inject(ApiService);
  private readonly notify = inject(Notify);
  private readonly fb = inject(NonNullableFormBuilder);
  protected readonly busy = signal(false);
  protected readonly hasGuarantor = signal(!!this.data?.guarantor);

  protected readonly form = this.fb.group({
    fullName: [this.data?.fullName ?? '', [Validators.required, Validators.maxLength(200)]],
    nationalId: [this.data?.nationalId ?? '', nationalId],
    phone: [this.data?.phone ?? '', [Validators.required, phone]],
    phone2: [this.data?.phone2 ?? '', phone],
    address: [this.data?.address ?? ''],
    notes: [this.data?.notes ?? ''],
  });

  protected readonly guarantor = this.fb.group({
    fullName: [this.data?.guarantor?.fullName ?? '', Validators.required],
    nationalId: [this.data?.guarantor?.nationalId ?? '', nationalId],
    phone: [this.data?.guarantor?.phone ?? '', phone],
    address: [this.data?.guarantor?.address ?? ''],
    relation: [this.data?.guarantor?.relation ?? ''],
  });

  save(): void {
    const v = this.form.getRawValue();
    const g = this.guarantor.getRawValue();
    const empty = (s: string) => s.trim() || null;
    this.busy.set(true);
    this.api
      .saveCustomer(
        {
          fullName: v.fullName,
          nationalId: empty(v.nationalId),
          phone: v.phone,
          phone2: empty(v.phone2),
          address: empty(v.address),
          notes: empty(v.notes),
          guarantor: this.hasGuarantor()
            ? { fullName: g.fullName, nationalId: empty(g.nationalId), phone: empty(g.phone), address: empty(g.address), relation: empty(g.relation) }
            : null,
        },
        this.data?.id,
      )
      .subscribe({
        next: (c) => this.ref.close(c),
        error: (e) => {
          this.notify.error(e);
          this.busy.set(false);
        },
      });
  }
}

export function openCustomerDialog(dialog: MatDialog, customer: Customer | null): Observable<Customer | undefined> {
  return dialog.open<CustomerDialog, Customer | null, Customer>(CustomerDialog, { data: customer, width: '640px' }).afterClosed();
}
