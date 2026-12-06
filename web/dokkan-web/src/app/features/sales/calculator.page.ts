import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { Router } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { catchError, debounceTime, merge, of, switchMap } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import { InstallmentPlan, Quote } from '../../core/api/models';
import { QuoteView } from '../../shared/schedule';
import { TermsFormComponent, createTermsForm, patchTerms, termsValue } from '../../shared/terms-form';
import { problemMessage, todayIso } from '../../shared/ui';
import { WhatsAppShare } from '../../shared/whatsapp';
import { AuthService } from '../../core/auth/auth.service';

export const ESTIMATE_KEY = 'dokkan.estimate';

/** Estimate: the same terms form + engine as the sale. Saves nothing; prints; converts to a sale in one click. */
@Component({
  selector: 'app-calculator-page',
  imports: [ReactiveFormsModule, MatCardModule, MatButtonModule, MatIconModule, MatFormFieldModule, MatInputModule, MatSelectModule, TranslocoPipe, TermsFormComponent, QuoteView],
  template: `
    <div class="page-head">
      <h1>{{ 'nav.calculator' | transloco }}</h1>
      <span class="spacer"></span>
      <button mat-stroked-button [disabled]="!quote()" (click)="share()"><mat-icon>share</mat-icon>{{ 'share.whatsapp' | transloco }}</button>
      <button mat-stroked-button [disabled]="!quote()" (click)="print()"><mat-icon>print</mat-icon>{{ 'calculator.print' | transloco }}</button>
      <button mat-flat-button [disabled]="!quote()" (click)="toSale()"><mat-icon>add_shopping_cart</mat-icon>{{ 'calculator.toSale' | transloco }}</button>
    </div>
    <mat-card appearance="outlined">
      <div class="grid">
        <mat-form-field>
          <mat-label>{{ 'calculator.price' | transloco }}</mat-label>
          <input matInput type="number" min="1" [formControl]="price" />
          <span matTextSuffix>{{ 'common.egp' | transloco }}</span>
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'sales.plan' | transloco }}</mat-label>
          <mat-select [formControl]="plan">
            <mat-option [value]="null">—</mat-option>
            @for (p of plans(); track p.id) {
              <mat-option [value]="p">{{ p.name }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
      </div>
      <app-terms-form [group]="terms" />
    </mat-card>
    @if (error()) {
      <p class="error">{{ error() }}</p>
    }
    @if (quote(); as q) {
      <mat-card appearance="outlined"><app-quote-view [quote]="q" /></mat-card>
    }
  `,
})
export class CalculatorPage {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  private readonly auth = inject(AuthService);
  private readonly whatsApp = inject(WhatsAppShare);
  protected readonly price = new FormControl(20000, { nonNullable: true, validators: [Validators.required, Validators.min(1)] });
  protected readonly plan = new FormControl<InstallmentPlan | null>(null);
  protected readonly terms = createTermsForm(inject(NonNullableFormBuilder));
  protected readonly plans = signal<InstallmentPlan[]>([]);
  protected readonly quote = signal<Quote | null>(null);
  protected readonly error = signal<string | null>(null);

  constructor() {
    this.api.plans(true).subscribe((p) => this.plans.set(p));
    this.plan.valueChanges.pipe(takeUntilDestroyed()).subscribe((p) => p && patchTerms(this.terms, p.terms));

    merge(this.price.valueChanges, this.terms.valueChanges)
      .pipe(
        debounceTime(300),
        switchMap(() => {
          if (this.price.invalid || this.terms.invalid) return of(null);
          return this.api.quote(Number(this.price.value), termsValue(this.terms)).pipe(
            catchError((e) => {
              this.error.set(problemMessage(e));
              return of(null);
            }),
          );
        }),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe((q) => {
        if (q) this.error.set(null);
        this.quote.set(q);
      });
    this.price.updateValueAndValidity();
  }

  share(): void {
    const q = this.quote();
    if (q) this.whatsApp.estimate(q, this.auth.user()?.tenantName ?? '', todayIso());
  }

  print(): void {
    const json = JSON.stringify(this.quote());
    try {
      sessionStorage.setItem(ESTIMATE_KEY, json);
      localStorage.setItem(ESTIMATE_KEY, json); // new tabs do not always get a copy of sessionStorage
    } catch {
      /* storage unavailable: the print tab shows "no data" */
    }
    window.open('/print/estimate', '_blank');
  }

  toSale(): void {
    void this.router.navigate(['/sales/new'], { state: { terms: termsValue(this.terms), price: this.price.value, planId: this.plan.value?.id ?? null } });
  }
}
