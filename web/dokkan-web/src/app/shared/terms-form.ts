import { Component, input } from '@angular/core';
import { FormControl, FormGroup, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoPipe } from '@jsverse/transloco';
import { AdminFeeTiming, AdminFeeType, DownPaymentType, InterestMethod, RebateMethod, Terms } from '../core/api/models';

export type TermsForm = FormGroup<{
  downPaymentType: FormControl<DownPaymentType>;
  downPaymentValue: FormControl<number>;
  months: FormControl<number>;
  interestMethod: FormControl<InterestMethod>;
  annualRate: FormControl<number>;
  fixedInterestAmount: FormControl<number>;
  adminFeeType: FormControl<AdminFeeType>;
  adminFeeValue: FormControl<number>;
  adminFeeTiming: FormControl<AdminFeeTiming>;
  rebateMethod: FormControl<RebateMethod>;
  firstDueDate: FormControl<string>;
}>;

/** The installment terms form used by the calculator, the sale screen and saved plans. */
export function createTermsForm(fb: NonNullableFormBuilder, terms?: Partial<Terms>): TermsForm {
  return fb.group({
    downPaymentType: fb.control<DownPaymentType>(terms?.downPaymentType ?? 'Percent'),
    downPaymentValue: fb.control(terms?.downPaymentValue ?? 20, [Validators.required, Validators.min(0)]),
    months: fb.control(terms?.months ?? 12, [Validators.required, Validators.min(1), Validators.max(120)]),
    interestMethod: fb.control<InterestMethod>(terms?.interestMethod ?? 'Flat'),
    annualRate: fb.control(terms?.annualRate ?? 20, [Validators.required, Validators.min(0), Validators.max(200)]),
    fixedInterestAmount: fb.control(terms?.fixedInterestAmount ?? 0, [Validators.required, Validators.min(0)]),
    adminFeeType: fb.control<AdminFeeType>(terms?.adminFeeType ?? 'None'),
    adminFeeValue: fb.control(terms?.adminFeeValue ?? 0, [Validators.min(0)]),
    adminFeeTiming: fb.control<AdminFeeTiming>(terms?.adminFeeTiming ?? 'Upfront'),
    rebateMethod: fb.control<RebateMethod>(terms?.rebateMethod ?? 'Proportional'),
    firstDueDate: fb.control(terms?.firstDueDate ?? ''),
  });
}

export function termsValue(form: TermsForm): Terms {
  const v = form.getRawValue();
  return {
    ...v,
    downPaymentValue: Number(v.downPaymentValue) || 0,
    months: Number(v.months) || 1,
    annualRate: v.interestMethod === 'Flat' || v.interestMethod === 'Reducing' ? Number(v.annualRate) || 0 : 0,
    fixedInterestAmount: v.interestMethod === 'FixedAmount' ? Number(v.fixedInterestAmount) || 0 : 0,
    adminFeeValue: v.adminFeeType === 'None' ? 0 : Number(v.adminFeeValue) || 0,
    firstDueDate: v.firstDueDate || null,
  };
}

export function patchTerms(form: TermsForm, terms: Terms): void {
  form.patchValue({ ...terms, fixedInterestAmount: terms.fixedInterestAmount ?? 0, firstDueDate: form.controls.firstDueDate.value });
}

@Component({
  selector: 'app-terms-form',
  imports: [ReactiveFormsModule, MatFormFieldModule, MatInputModule, MatSelectModule, TranslocoPipe],
  template: `
    <div class="grid" [formGroup]="group()">
      <mat-form-field>
        <mat-label>{{ 'terms.downPaymentType' | transloco }}</mat-label>
        <mat-select formControlName="downPaymentType">
          <mat-option value="Percent">{{ 'enums.DownPaymentType.Percent' | transloco }}</mat-option>
          <mat-option value="Fixed">{{ 'enums.DownPaymentType.Fixed' | transloco }}</mat-option>
        </mat-select>
      </mat-form-field>
      <mat-form-field>
        <mat-label>{{ 'terms.downPayment' | transloco }}</mat-label>
        <input matInput type="number" min="0" formControlName="downPaymentValue" />
        <span matTextSuffix>{{ group().controls.downPaymentType.value === 'Percent' ? '%' : ('common.egp' | transloco) }}</span>
      </mat-form-field>
      <mat-form-field>
        <mat-label>{{ 'terms.months' | transloco }}</mat-label>
        <input matInput type="number" min="1" max="120" formControlName="months" />
      </mat-form-field>
      @if (showFirstDue()) {
        <mat-form-field>
          <mat-label>{{ 'terms.firstDueDate' | transloco }}</mat-label>
          <input matInput type="date" formControlName="firstDueDate" />
          <mat-hint>{{ 'terms.firstDueHint' | transloco }}</mat-hint>
        </mat-form-field>
      }
      <mat-form-field>
        <mat-label>{{ 'terms.interestMethod' | transloco }}</mat-label>
        <mat-select formControlName="interestMethod">
          <mat-option value="None">{{ 'enums.InterestMethod.None' | transloco }}</mat-option>
          <mat-option value="Flat">{{ 'enums.InterestMethod.Flat' | transloco }}</mat-option>
          <mat-option value="Reducing">{{ 'enums.InterestMethod.Reducing' | transloco }}</mat-option>
          <mat-option value="FixedAmount">{{ 'enums.InterestMethod.FixedAmount' | transloco }}</mat-option>
        </mat-select>
      </mat-form-field>
      @if (group().controls.interestMethod.value === 'FixedAmount') {
        <mat-form-field>
          <mat-label>{{ 'terms.fixedInterest' | transloco }}</mat-label>
          <input matInput type="number" min="0" formControlName="fixedInterestAmount" />
          <span matTextSuffix>{{ 'common.egp' | transloco }}</span>
          <mat-hint>{{ 'terms.fixedInterestHint' | transloco }}</mat-hint>
        </mat-form-field>
      }
      @if (group().controls.interestMethod.value === 'Flat' || group().controls.interestMethod.value === 'Reducing') {
        <mat-form-field>
          <mat-label>{{ 'terms.annualRate' | transloco }}</mat-label>
          <input matInput type="number" min="0" formControlName="annualRate" />
          <span matTextSuffix>%</span>
        </mat-form-field>
      }
      <mat-form-field>
        <mat-label>{{ 'terms.adminFeeType' | transloco }}</mat-label>
        <mat-select formControlName="adminFeeType">
          <mat-option value="None">{{ 'enums.AdminFeeType.None' | transloco }}</mat-option>
          <mat-option value="Fixed">{{ 'enums.AdminFeeType.Fixed' | transloco }}</mat-option>
          <mat-option value="Percent">{{ 'enums.AdminFeeType.Percent' | transloco }}</mat-option>
        </mat-select>
      </mat-form-field>
      @if (group().controls.adminFeeType.value !== 'None') {
        <mat-form-field>
          <mat-label>{{ 'terms.adminFee' | transloco }}</mat-label>
          <input matInput type="number" min="0" formControlName="adminFeeValue" />
          <span matTextSuffix>{{ group().controls.adminFeeType.value === 'Percent' ? '%' : ('common.egp' | transloco) }}</span>
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'terms.adminFeeTiming' | transloco }}</mat-label>
          <mat-select formControlName="adminFeeTiming">
            <mat-option value="Upfront">{{ 'enums.AdminFeeTiming.Upfront' | transloco }}</mat-option>
            <mat-option value="Spread">{{ 'enums.AdminFeeTiming.Spread' | transloco }}</mat-option>
          </mat-select>
        </mat-form-field>
      }
      <mat-form-field>
        <mat-label>{{ 'terms.rebateMethod' | transloco }}</mat-label>
        <mat-select formControlName="rebateMethod">
          <mat-option value="Proportional">{{ 'enums.RebateMethod.Proportional' | transloco }}</mat-option>
          <mat-option value="RuleOf78">{{ 'enums.RebateMethod.RuleOf78' | transloco }}</mat-option>
          <mat-option value="None">{{ 'enums.RebateMethod.None' | transloco }}</mat-option>
        </mat-select>
      </mat-form-field>
    </div>
  `,
})
export class TermsFormComponent {
  readonly group = input.required<TermsForm>();
  readonly showFirstDue = input(true);
}
