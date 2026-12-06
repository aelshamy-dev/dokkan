import { Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { TranslocoPipe, TranslocoService } from '@jsverse/transloco';
import { ApiService } from '../../core/api/api.service';
import { BillingCycle, Pricing, Subscription, SubscriptionQuote, Usage } from '../../core/api/models';
import { LanguageService } from '../../core/i18n/language.service';
import { confirmDialog } from '../../shared/confirm-dialog';
import { DayPipe, IMAGE_ACCEPT, MoneyPipe, Notify, imageProblem, openBlob } from '../../shared/ui';

/**
 * Subscription & pricing transparency: usage meter, the tier set by active customers, add-ons, bundle discount,
 * and an explicit price confirmation before any change. Activation is manual by the platform admin.
 */
@Component({
  selector: 'app-subscription-page',
  imports: [MatCardModule, MatButtonModule, MatButtonToggleModule, MatCheckboxModule, MatIconModule, MatProgressBarModule, TranslocoPipe, MoneyPipe, DayPipe],
  template: `
    @if (usage(); as u) {
      <mat-card appearance="outlined">
        <mat-card-header>
          <mat-card-title>{{ 'subscription.current' | transloco }}: {{ lang() === 'ar' ? u.tierNameAr : u.tierNameEn }}</mat-card-title>
          <mat-card-subtitle><span class="badge">{{ 'enums.SubscriptionStatus.' + u.status | transloco }}</span>
            @if (u.isTrial) { {{ 'subscription.trialEnds' | transloco: { date: (u.trialEndsAt | day) } }} }
            @if (u.periodEnd) { {{ 'subscription.periodEnds' | transloco: { date: (u.periodEnd | day) } }} }
          </mat-card-subtitle>
        </mat-card-header>
        <mat-card-content>
          <p class="big" dir="ltr">{{ u.activeCustomers }} / {{ u.maxActiveCustomers ?? '∞' }}</p>
          <mat-progress-bar mode="determinate" [value]="u.maxActiveCustomers ? u.percent : 0" />
          <p class="muted">{{ 'subscription.activeRule' | transloco }}</p>
          @if (u.hasPendingConfirmation) { <div class="banner"><mat-icon>schedule</mat-icon>{{ 'subscription.pendingBanner' | transloco }}</div> }
        </mat-card-content>
      </mat-card>
    }

    <mat-card appearance="outlined">
      <mat-card-header><mat-card-title>{{ 'subscription.choose' | transloco }}</mat-card-title></mat-card-header>
      <mat-card-content>
        <mat-button-toggle-group [value]="cycle()" (change)="cycle.set($event.value); refresh()">
          <mat-button-toggle value="Monthly">{{ 'enums.BillingCycle.Monthly' | transloco }}</mat-button-toggle>
          <mat-button-toggle value="Annual">{{ 'enums.BillingCycle.Annual' | transloco }} ({{ 'subscription.annualNote' | transloco: { months: pricing()?.annualMonthsCharged } }})</mat-button-toggle>
        </mat-button-toggle-group>
        <div class="row">
          @for (a of addOnChoices(); track a.code) {
            <mat-checkbox [checked]="addOns().includes(a.code)" (change)="toggle(a.code, $event.checked)">
              {{ lang() === 'ar' ? a.nameAr : a.nameEn }} (+{{ a.price | money }} / {{ 'subscription.month' | transloco }})
            </mat-checkbox>
          }
        </div>
        @if (quote(); as q) {
          <table class="data">
            <tbody>
              @for (l of q.lines; track $index) {
                <tr><td>{{ l.description }}</td><td>{{ l.monthlyPrice | money }} × {{ l.months }}</td><td>{{ l.amount | money }}</td></tr>
              }
              @if (q.discountAmount) {
                <tr><td colspan="2">{{ 'subscription.bundleDiscount' | transloco: { percent: q.discountPercent } }}</td><td>- {{ q.discountAmount | money }}</td></tr>
              }
              <tr><td colspan="2"><b>{{ 'subscription.total' | transloco }} ({{ 'subscription.covers' | transloco: { months: q.monthsCovered } }})</b></td><td><b>{{ q.totalAmount | money }}</b></td></tr>
            </tbody>
          </table>
          <p class="muted">{{ 'subscription.tierBecause' | transloco: { count: q.activeCustomers, tier: (lang() === 'ar' ? q.tierNameAr : q.tierNameEn) } }}</p>
          @if (q.isCustomPriced) { <p class="muted">{{ 'subscription.customPrice' | transloco }}</p> }

          <div class="proof">
            <p>{{ (q.isCustomPriced ? 'subscription.proofOptional' : 'subscription.proofHint') | transloco: { total: (q.totalAmount | money) } }}</p>
            <input #proofInput type="file" [accept]="accept" hidden (change)="pickProof(proofInput)" />
            <button mat-stroked-button type="button" (click)="proofInput.click()">
              <mat-icon>add_photo_alternate</mat-icon>{{ (proof() ? 'subscription.proofChange' : 'subscription.proofPick') | transloco }}
            </button>
            @if (proofPreview(); as src) {
              <img class="proof-preview" [src]="src" [alt]="'subscription.proof' | transloco" />
            }
          </div>
          <button mat-flat-button [disabled]="busy() || (!q.isCustomPriced && !proof())" (click)="confirm(q)"><mat-icon>verified</mat-icon>{{ 'subscription.confirmPrice' | transloco }}</button>
          @if (!q.isCustomPriced && !proof()) { <small class="muted"> {{ 'subscription.proofRequired' | transloco }}</small> }
        }
      </mat-card-content>
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header><mat-card-title>{{ 'subscription.history' | transloco }}</mat-card-title></mat-card-header>
      <div class="table-wrap">
        <table class="data">
          <thead><tr><th>{{ 'subscription.tier' | transloco }}</th><th>{{ 'sales.status' | transloco }}</th><th>{{ 'subscription.cycle' | transloco }}</th><th>{{ 'subscription.period' | transloco }}</th><th>{{ 'subscription.total' | transloco }}</th><th>{{ 'subscription.proof' | transloco }}</th></tr></thead>
          <tbody>
            @for (s of history(); track s.id) {
              <tr>
                <td>{{ lang() === 'ar' ? s.tierNameAr : s.tierNameEn }}</td>
                <td>{{ 'enums.SubscriptionStatus.' + s.status | transloco }}</td>
                <td>{{ 'enums.BillingCycle.' + s.billingCycle | transloco }}</td>
                <td>{{ s.periodStart ? (s.periodStart | day) + ' → ' + (s.periodEnd | day) : (s.trialEndsAt | day) }}</td>
                <td>{{ s.totalAmount | money }}</td>
                <td class="proof-cell">
                  @if (s.hasPaymentProof) {
                    <button mat-button (click)="viewProof(s)"><mat-icon>image</mat-icon>{{ 'subscription.proofView' | transloco }}</button>
                  }
                  @if (s.status === 'PendingActivation') {
                    <button mat-button (click)="replaceTarget = s; replaceInput.click()">
                      <mat-icon>upload</mat-icon>{{ (s.hasPaymentProof ? 'subscription.proofChange' : 'subscription.proofPick') | transloco }}
                    </button>
                  } @else if (!s.hasPaymentProof) {
                    —
                  }
                </td>
              </tr>
            }
          </tbody>
        </table>
        <input #replaceInput type="file" [accept]="accept" hidden (change)="replaceProof(replaceInput)" />
      </div>
    </mat-card>
  `,
  styles: `
    .big { font-size: 2rem; font-weight: 700; margin: 0; }
    .proof { margin: 12px 0; display: flex; flex-direction: column; align-items: flex-start; gap: 8px; }
    .proof p { margin: 0; }
    .proof-preview { max-width: 260px; max-height: 320px; border: 1px solid var(--mat-sys-outline-variant); border-radius: 8px; }
    .proof-cell { white-space: nowrap; }
  `,
})
export class SubscriptionPage {
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(Notify);
  private readonly transloco = inject(TranslocoService);
  protected readonly lang = inject(LanguageService).lang;

  protected readonly usage = signal<Usage | null>(null);
  protected readonly pricing = signal<Pricing | null>(null);
  protected readonly quote = signal<SubscriptionQuote | null>(null);
  protected readonly history = signal<Subscription[]>([]);
  protected readonly cycle = signal<BillingCycle>('Monthly');
  protected readonly addOns = signal<string[]>([]);
  protected readonly accept = IMAGE_ACCEPT;
  /** Transfer screenshot picked for the next confirmation, and its preview. */
  protected readonly proof = signal<File | null>(null);
  protected readonly proofPreview = signal<string | null>(null);
  protected readonly busy = signal(false);
  /** Pending subscription whose screenshot is being uploaded from the history table. */
  protected replaceTarget: Subscription | null = null;

  /** Add-on prices for the tier the quote landed on. */
  protected readonly addOnChoices = computed(() => {
    const tierCode = this.quote()?.tierCode ?? this.usage()?.tierCode;
    const tier = this.pricing()?.tiers.find((t) => t.code === tierCode) ?? this.pricing()?.tiers[0];
    return (tier?.addOns ?? []).map((a) => ({ code: a.featureCode, nameAr: a.nameAr, nameEn: a.nameEn, price: a.monthlyPrice }));
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => this.setProof(null));
    this.api.usage().subscribe((u) => this.usage.set(u));
    this.api.pricing().subscribe((p) => this.pricing.set(p));
    this.loadHistory();
    this.refresh();
  }

  loadHistory(): void {
    this.api.subscriptionHistory().subscribe((h) => this.history.set(h));
  }

  toggle(code: string, on: boolean): void {
    this.addOns.update((a) => (on ? [...a, code] : a.filter((x) => x !== code)));
    this.refresh();
  }

  refresh(): void {
    this.api.subscriptionQuote(this.cycle(), this.addOns()).subscribe({ next: (q) => this.quote.set(q), error: (e) => this.notify.error(e) });
  }

  /** Takes the picked file if it is an image the API accepts; the input is cleared so the same file can be picked again. */
  private picked(input: HTMLInputElement): File | null {
    const file = input.files?.item(0) ?? null;
    input.value = '';
    if (!file) return null;
    const problem = imageProblem(file);
    if (problem) {
      this.notify.text(this.transloco.translate(problem));
      return null;
    }
    return file;
  }

  pickProof(input: HTMLInputElement): void {
    const file = this.picked(input);
    if (file) this.setProof(file);
  }

  private setProof(file: File | null): void {
    const old = this.proofPreview();
    if (old) URL.revokeObjectURL(old);
    this.proof.set(file);
    this.proofPreview.set(file ? URL.createObjectURL(file) : null);
  }

  replaceProof(input: HTMLInputElement): void {
    const file = this.picked(input);
    const target = this.replaceTarget;
    this.replaceTarget = null;
    if (!file || !target) return;
    this.api.uploadPaymentProof(target.id, file).subscribe({
      next: () => {
        this.notify.ok('subscription.proofUploaded');
        this.loadHistory();
      },
      error: (e) => this.notify.error(e),
    });
  }

  viewProof(s: Subscription): void {
    openBlob(this.api.paymentProof(s.id), (e) => this.notify.error(e));
  }

  /** Explicit price confirmation: the merchant sees the exact total before anything changes. */
  confirm(q: SubscriptionQuote): void {
    const tier = this.lang() === 'ar' ? q.tierNameAr : q.tierNameEn;
    const total = new Intl.NumberFormat('en-EG').format(q.totalAmount);
    const message = this.transloco.translate('subscription.confirmMessage', { tier, total, months: q.monthsCovered });
    confirmDialog(this.dialog, { title: 'subscription.confirmPrice', message }).subscribe((ok) => {
      if (!ok) return;
      this.busy.set(true);
      this.api.confirmSubscription(q.billingCycle, this.addOns(), this.proof()).subscribe({
        next: () => {
          this.busy.set(false);
          this.setProof(null);
          this.notify.ok('subscription.confirmed');
          this.api.usage().subscribe((u) => this.usage.set(u));
          this.loadHistory();
        },
        error: (e) => {
          this.busy.set(false);
          this.notify.error(e);
        },
      });
    });
  }
}
