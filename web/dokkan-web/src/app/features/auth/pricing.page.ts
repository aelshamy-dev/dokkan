import { Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { ApiService } from '../../core/api/api.service';
import { Pricing } from '../../core/api/models';
import { LanguageService } from '../../core/i18n/language.service';
import { MoneyPipe } from '../../shared/ui';
import { Logo } from '../../shared/logo';

/**
 * Public pricing page shown at sign-up: tiers, add-ons, bundle discount and the active-customer rule.
 * Every number comes from the pricing tables through the API.
 */
@Component({
  selector: 'app-pricing-page',
  imports: [MatCardModule, MatButtonModule, RouterLink, TranslocoPipe, MoneyPipe, Logo],
  template: `
    <button mat-button class="lang" (click)="language.toggle()">{{ 'app.language' | transloco }}</button>
    <div class="pricing">
      <a routerLink="/" class="home"><app-logo [size]="36" /></a>
      <h1>{{ 'pricing.title' | transloco }}</h1>
      @if (pricing(); as p) {
        <p>{{ 'pricing.trial' | transloco: { days: p.trialDays } }}</p>
        <p class="muted">{{ 'subscription.activeRule' | transloco }}</p>
        <div class="tiers">
          @for (t of p.tiers; track t.code) {
            <mat-card appearance="outlined" class="tier">
              <mat-card-header>
                <mat-card-title>{{ language.lang() === 'ar' ? t.nameAr : t.nameEn }}</mat-card-title>
                <mat-card-subtitle>
                  @if (t.maxActiveCustomers) { {{ 'pricing.upTo' | transloco: { count: t.maxActiveCustomers } }} } @else { {{ 'pricing.unlimited' | transloco }} }
                </mat-card-subtitle>
              </mat-card-header>
              <mat-card-content>
                <p class="price">
                  @if (t.isCustomPriced) { {{ 'pricing.custom' | transloco }} } @else { {{ t.monthlyPrice | money }} <small>/ {{ 'subscription.month' | transloco }}</small> }
                </p>
                @for (a of t.addOns; track a.featureCode) {
                  <div>+ {{ language.lang() === 'ar' ? a.nameAr : a.nameEn }}: {{ a.monthlyPrice | money }}</div>
                }
              </mat-card-content>
            </mat-card>
          }
        </div>
        <ul>
          @for (d of p.bundleDiscounts; track d.addOnCount) {
            <li>{{ 'pricing.bundle' | transloco: { count: d.addOnCount, percent: d.discountPercent } }}</li>
          }
          <li>{{ 'pricing.annual' | transloco: { months: p.annualMonthsCharged } }}</li>
          <li>{{ 'pricing.never' | transloco }}</li>
        </ul>
      }
      <a mat-flat-button routerLink="/register">{{ 'pricing.start' | transloco }}</a>
    </div>
  `,
  styles: `
    .home { display: inline-flex; margin-bottom: 16px; text-decoration: none; }
    .pricing { max-width: 1000px; margin: 0 auto; padding: 24px 16px; }
    .tiers { display: grid; grid-template-columns: repeat(auto-fit, minmax(210px, 1fr)); gap: 16px; margin: 16px 0; }
    .price { font-size: 1.6rem; font-weight: 700; color: var(--mat-sys-primary); }
    .lang { position: fixed; inset-block-start: 8px; inset-inline-end: 8px; }
  `,
})
export class PricingPage {
  protected readonly language = inject(LanguageService);
  protected readonly pricing = signal<Pricing | null>(null);

  constructor() {
    inject(ApiService).pricing().subscribe((p) => this.pricing.set(p));
  }
}
