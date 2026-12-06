import { NgTemplateOutlet } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatTabsModule } from '@angular/material/tabs';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { ApiService } from '../../core/api/api.service';
import { Dashboard, DueItem } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { LanguageService } from '../../core/i18n/language.service';
import { openCollect, printReceipt } from '../../shared/payment-dialogs';
import { DayPipe, MoneyPipe, Notify } from '../../shared/ui';
import { WhatsAppShare } from '../../shared/whatsapp';

@Component({
  selector: 'app-dashboard-page',
  imports: [NgTemplateOutlet, MatCardModule, MatButtonModule, MatIconModule, MatProgressBarModule, MatTabsModule, RouterLink, TranslocoPipe, MoneyPipe, DayPipe],
  template: `
    <div class="page-head">
      <h1>{{ 'dashboard.welcome' | transloco: { name: auth.user()?.fullName } }}</h1>
      <span class="spacer"></span>
      <a mat-flat-button routerLink="/sales/new"><mat-icon>add_shopping_cart</mat-icon>{{ 'sales.new' | transloco }}</a>
      <a mat-stroked-button routerLink="/calculator"><mat-icon>calculate</mat-icon>{{ 'nav.calculator' | transloco }}</a>
    </div>

    @if (data(); as d) {
      @let u = d.usage;
      @if (!u.canSell) {
        <div class="banner error">
          <mat-icon>block</mat-icon>
          <span>{{ 'subscription.expiredBanner' | transloco }}</span>
          @if (auth.isOwner()) {
            <a mat-button routerLink="/settings/subscription">{{ 'subscription.confirmNow' | transloco }}</a>
          }
        </div>
      } @else if (u.isTrial) {
        <div class="banner">
          <mat-icon>hourglass_top</mat-icon>
          <span>{{ 'subscription.trialBanner' | transloco: { date: (u.trialEndsAt | day) } }}</span>
          @if (auth.isOwner()) {
            <a mat-button routerLink="/settings/subscription">{{ 'subscription.seePrice' | transloco }}</a>
          }
        </div>
      }
      @if (!u.isTrial && u.level !== 'Ok') {
        <div class="banner" [class.error]="u.level === 'Full'">
          <mat-icon>{{ u.level === 'Full' ? 'error' : 'warning' }}</mat-icon>
          <span>{{ (u.level === 'Full' ? 'subscription.limitReached' : 'subscription.nearLimit') | transloco: { count: u.activeCustomers, max: u.maxActiveCustomers } }}</span>
          @if (auth.isOwner() && u.suggestedTierCode) {
            <a mat-button routerLink="/settings/subscription">{{ 'subscription.upgrade' | transloco }}</a>
          }
        </div>
      }

      <div class="cards">
        <mat-card appearance="outlined" class="kpi">
          <span>{{ 'dashboard.dueToday' | transloco }}</span>
          <b>{{ d.dueTodayAmount | money }}</b>
          <small>{{ 'dashboard.installments' | transloco: { count: d.dueTodayCount } }}</small>
        </mat-card>
        <mat-card appearance="outlined" class="kpi warn">
          <span>{{ 'dashboard.overdue' | transloco }}</span>
          <b>{{ d.overdueAmount | money }}</b>
          <small>{{ 'dashboard.overdueDetail' | transloco: { count: d.overdueCount, customers: d.overdueCustomers } }}</small>
        </mat-card>
        <mat-card appearance="outlined" class="kpi">
          <span>{{ 'dashboard.expectedMonth' | transloco }}</span>
          <b>{{ d.expectedThisMonth | money }}</b>
          <small>{{ 'dashboard.collectedMonth' | transloco: { amount: (d.collectedThisMonth | money) } }}</small>
        </mat-card>
        <mat-card appearance="outlined" class="kpi">
          <span>{{ 'dashboard.collectedToday' | transloco }}</span>
          <b>{{ d.collectedToday | money }}</b>
          <small>{{ 'dashboard.salesMonth' | transloco: { count: d.salesThisMonth } }}</small>
        </mat-card>
        <mat-card appearance="outlined" class="kpi">
          <span>{{ 'dashboard.usage' | transloco }} · {{ language.lang() === 'ar' ? u.tierNameAr : u.tierNameEn }}</span>
          <b dir="ltr">{{ u.activeCustomers }} / {{ u.maxActiveCustomers ?? '∞' }}</b>
          <mat-progress-bar
            mode="determinate"
            [value]="u.maxActiveCustomers ? u.percent : 0"
            [class]="'meter-' + (u.isTrial ? 'Ok' : u.level)"
          />
          <small>{{ 'dashboard.activeCustomers' | transloco }}</small>
        </mat-card>
      </div>

      <mat-card appearance="outlined">
        <mat-tab-group>
          <mat-tab [label]="('dashboard.dueToday' | transloco) + ' (' + d.dueTodayCount + ')'">
            <ng-container *ngTemplateOutlet="list; context: { $implicit: d.dueToday }" />
            @if (!d.dueToday.length) {
              <p class="empty">{{ 'dashboard.nothingDue' | transloco }}</p>
            }
          </mat-tab>
          <mat-tab [label]="('dashboard.overdue' | transloco) + ' (' + d.overdueCount + ')'">
            <ng-container *ngTemplateOutlet="list; context: { $implicit: d.overdue }" />
            @if (!d.overdue.length) {
              <p class="empty">{{ 'dashboard.nothingOverdue' | transloco }}</p>
            }
          </mat-tab>
        </mat-tab-group>
        <a mat-button routerLink="/collections">{{ 'dashboard.fullList' | transloco }}</a>
      </mat-card>

      <ng-template #list let-items>
        @if (items.length) {
          <div class="table-wrap">
            <table class="data">
              <thead>
                <tr>
                  <th>{{ 'sales.customer' | transloco }}</th>
                  <th>{{ 'sales.saleNo' | transloco }}</th>
                  <th>#</th>
                  <th>{{ 'quote.dueDate' | transloco }}</th>
                  <th>{{ 'payments.remaining' | transloco }}</th>
                  <th></th>
                </tr>
              </thead>
              <tbody>
                @for (i of asDue(items); track i.installmentId) {
                  <tr>
                    <td>
                      {{ i.customerName }}
                      @if (i.customerPhone) {
                        <a class="muted" dir="ltr" [href]="'tel:' + i.customerPhone">{{ i.customerPhone }}</a>
                      }
                    </td>
                    <td><a [routerLink]="['/sales', i.saleId]">{{ i.saleNo }}</a></td>
                    <td>{{ i.seqNo }}</td>
                    <td>
                      {{ i.dueDate | day }}
                      @if (i.daysLate) {
                        <small class="late">{{ 'dashboard.daysLate' | transloco: { days: i.daysLate } }}</small>
                      }
                    </td>
                    <td><b>{{ i.remaining | money }}</b></td>
                    <td class="row-actions">
                      <button mat-stroked-button (click)="collect(i)">{{ 'payments.collect' | transloco }}</button>
                      <button mat-icon-button (click)="remind(i)" [attr.aria-label]="'share.remind' | transloco" [title]="'share.remind' | transloco"><mat-icon>chat</mat-icon></button>
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
      </ng-template>
    } @else {
      <mat-progress-bar mode="indeterminate" />
    }
  `,
  styles: `
    .meter-Ok { --mat-progress-bar-active-indicator-color: var(--mat-sys-primary); }
    .meter-Warning { --mat-progress-bar-active-indicator-color: #f59e0b; }
    .meter-Full { --mat-progress-bar-active-indicator-color: var(--mat-sys-error); }
    .late { color: var(--mat-sys-error); margin-inline-start: 6px; }
    .row-actions { white-space: nowrap; }
  `,
})
export class DashboardPage {
  protected readonly auth = inject(AuthService);
  protected readonly language = inject(LanguageService);
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(Notify);
  private readonly whatsApp = inject(WhatsAppShare);
  protected readonly data = signal<Dashboard | null>(null);

  constructor() {
    this.load();
  }

  load(): void {
    this.api.dashboard().subscribe({ next: (d) => this.data.set(d), error: (e) => this.notify.error(e) });
  }

  protected asDue(items: DueItem[]): DueItem[] {
    return items;
  }

  /** One WhatsApp reminder per customer, with everything of theirs due today or overdue. */
  remind(i: DueItem): void {
    const d = this.data();
    if (d) this.whatsApp.reminder([...d.overdue, ...d.dueToday], i, this.auth.user()?.tenantName ?? '');
  }

  collect(i: DueItem): void {
    openCollect(this.dialog, { saleId: i.saleId, saleNo: i.saleNo, customerName: i.customerName, suggested: i.remaining }).subscribe((receipt) => {
      if (!receipt) return;
      this.notify.okWithAction('payments.saved', 'payments.printReceipt', () => printReceipt(receipt.id));
      this.load();
    });
  }
}
