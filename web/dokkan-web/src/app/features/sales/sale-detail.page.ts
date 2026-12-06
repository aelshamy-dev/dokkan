import { Component, inject, input, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { ApiService } from '../../core/api/api.service';
import { PaymentSummary, Sale } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { confirmDialog } from '../../shared/confirm-dialog';
import { openCollect, openSettle, printReceipt } from '../../shared/payment-dialogs';
import { DayPipe, MoneyPipe, Notify, todayIso } from '../../shared/ui';
import { WhatsAppShare } from '../../shared/whatsapp';

/** The contract: terms, schedule, payments and actions (collect, settle early, cancel, print). */
@Component({
  selector: 'app-sale-detail-page',
  imports: [RouterLink, MatCardModule, MatButtonModule, MatIconModule, MatMenuModule, TranslocoPipe, MoneyPipe, DayPipe],
  template: `
    @if (sale(); as s) {
      <div class="page-head">
        <h1>
          {{ (s.saleType === 'Cash' ? 'sales.invoice' : 'sales.contract') | transloco }} {{ s.saleNo }}
          <span class="badge" [class]="'badge s-' + s.status">{{ 'enums.SaleStatus.' + s.status | transloco }}</span>
          @if (s.isLegacy) {
            <span class="badge">{{ 'sales.legacy' | transloco }} {{ s.legacyContractNo }}</span>
          }
        </h1>
        <span class="spacer"></span>
        @if (s.status === 'Active') {
          <button mat-flat-button (click)="collect(s)"><mat-icon>payments</mat-icon>{{ 'payments.collect' | transloco }}</button>
          <button mat-stroked-button (click)="settle(s)"><mat-icon>done_all</mat-icon>{{ 'payments.settle' | transloco }}</button>
        }
        <button mat-stroked-button (click)="print(s)"><mat-icon>print</mat-icon>{{ 'sales.print' | transloco }}</button>
        @if (s.terms && s.status !== 'Cancelled') {
          <button mat-stroked-button (click)="shareStatement(s)"><mat-icon>share</mat-icon>{{ 'share.statement' | transloco }}</button>
        }
        @if (auth.isOwner() && s.status !== 'Cancelled') {
          <button mat-icon-button [matMenuTriggerFor]="more" [attr.aria-label]="'common.more' | transloco"><mat-icon>more_vert</mat-icon></button>
          <mat-menu #more>
            <button mat-menu-item (click)="cancel(s)"><mat-icon>cancel</mat-icon>{{ 'sales.cancel' | transloco }}</button>
          </mat-menu>
        }
      </div>

      @if (s.status === 'Cancelled') {
        <div class="banner error"><mat-icon>cancel</mat-icon>{{ 'sales.cancelledOn' | transloco: { date: (s.cancelledAt | day), reason: s.cancelReason } }}</div>
      }

      <div class="cards">
        <mat-card appearance="outlined" class="kpi"><span>{{ 'sales.customer' | transloco }}</span>
          @if (s.customer; as c) {
            <b><a [routerLink]="['/customers', c.id]">{{ c.fullName }}</a></b><small dir="ltr">{{ c.phone }}</small>
          } @else {
            <b>—</b>
          }
        </mat-card>
        <mat-card appearance="outlined" class="kpi"><span>{{ 'sales.date' | transloco }}</span><b>{{ s.saleDate | day }}</b></mat-card>
        <mat-card appearance="outlined" class="kpi"><span>{{ 'sales.total' | transloco }}</span><b>{{ s.totalPrice | money }}</b>
          @if (s.discountAmount) { <small>{{ 'sales.discount' | transloco }} {{ s.discountAmount | money }}</small> }
        </mat-card>
        <mat-card appearance="outlined" class="kpi"><span>{{ 'sales.paid' | transloco }}</span><b>{{ s.paidTotal | money }}</b></mat-card>
        @if (s.terms) {
          <mat-card appearance="outlined" class="kpi warn"><span>{{ 'sales.outstanding' | transloco }}</span><b>{{ s.outstanding | money }}</b></mat-card>
        }
      </div>

      <mat-card appearance="outlined">
        <mat-card-header><mat-card-title>{{ 'sales.lines' | transloco }}</mat-card-title></mat-card-header>
        <div class="table-wrap">
          <table class="data">
            <thead><tr>
              <th>{{ 'products.name' | transloco }}</th><th>{{ 'sales.quantity' | transloco }}</th><th>{{ 'sales.unitPrice' | transloco }}</th>
              @if (auth.isOwner()) { <th>{{ 'products.costPrice' | transloco }}</th> }
              <th>{{ 'sales.lineTotal' | transloco }}</th>
            </tr></thead>
            <tbody>
              @for (l of s.lines; track l.id) {
                <tr>
                  <td>{{ l.description }}</td><td>{{ l.quantity }}</td><td>{{ l.unitPrice | money }}</td>
                  @if (auth.isOwner()) { <td>{{ l.unitCost | money }}</td> }
                  <td>{{ l.lineTotal | money }}</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </mat-card>

      @if (s.terms; as t) {
        <mat-card appearance="outlined">
          <mat-card-header><mat-card-title>{{ 'sales.terms' | transloco }}</mat-card-title></mat-card-header>
          <mat-card-content>
            <div class="stats">
              <div class="stat"><span>{{ 'quote.downPayment' | transloco }}</span><b>{{ t.downPaymentAmount | money }}</b></div>
              <div class="stat"><span>{{ 'quote.financed' | transloco }}</span><b>{{ t.financedAmount | money }}</b></div>
              <div class="stat"><span>{{ 'terms.interestMethod' | transloco }}</span><b>{{ 'enums.InterestMethod.' + t.interestMethod | transloco }} {{ t.interestMethod === 'FixedAmount' ? (t.fixedInterestAmount | money) : t.annualRate ? t.annualRate + '%' : '' }}</b></div>
              <div class="stat"><span>{{ 'quote.interest' | transloco }}</span><b>{{ t.interestAmount | money }}</b></div>
              @if (t.adminFeeAmount) {
                <div class="stat"><span>{{ 'quote.adminFee' | transloco }}</span><b>{{ t.adminFeeAmount | money }} ({{ 'enums.AdminFeeTiming.' + t.adminFeeTiming | transloco }})</b></div>
              }
              <div class="stat"><span>{{ 'terms.months' | transloco }}</span><b>{{ t.months }} × {{ t.installmentAmount | money }}</b></div>
              <div class="stat"><span>{{ 'quote.totalPayable' | transloco }}</span><b>{{ t.totalPayable | money }}</b></div>
              <div class="stat"><span>{{ 'terms.rebateMethod' | transloco }}</span><b>{{ 'enums.RebateMethod.' + t.rebateMethod | transloco }}</b></div>
            </div>
          </mat-card-content>
          <div class="table-wrap">
            <table class="data">
              <thead><tr>
                <th>#</th><th>{{ 'quote.dueDate' | transloco }}</th><th>{{ 'quote.amount' | transloco }}</th>
                <th>{{ 'sales.paid' | transloco }}</th><th>{{ 'payments.rebate' | transloco }}</th><th>{{ 'payments.remaining' | transloco }}</th><th>{{ 'sales.status' | transloco }}</th>
              </tr></thead>
              <tbody>
                @for (i of s.installments; track i.id) {
                  <tr [class.overdue]="i.isOverdue">
                    <td>{{ i.seqNo }}</td><td>{{ i.dueDate | day }}</td><td>{{ i.amount | money: false }}</td>
                    <td>{{ i.paidAmount | money: false }}</td><td>{{ i.rebateAmount | money: false }}</td><td><b>{{ i.remaining | money: false }}</b></td>
                    <td><span class="badge" [class]="'badge i-' + i.status">{{ 'enums.InstallmentStatus.' + i.status | transloco }}</span>
                      @if (i.isOverdue) { <small class="late">{{ 'dashboard.overdue' | transloco }}</small> }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
          </div>
        </mat-card>
      }

      <mat-card appearance="outlined">
        <mat-card-header><mat-card-title>{{ 'sales.payments' | transloco }}</mat-card-title></mat-card-header>
        <div class="table-wrap">
          <table class="data">
            <thead><tr>
              <th>{{ 'payments.receiptNo' | transloco }}</th><th>{{ 'payments.date' | transloco }}</th><th>{{ 'payments.type' | transloco }}</th>
              <th>{{ 'payments.amount' | transloco }}</th><th>{{ 'payments.method' | transloco }}</th><th></th>
            </tr></thead>
            <tbody>
              @for (p of s.payments; track p.id) {
                <tr [class.voided]="p.isVoided">
                  <td>{{ p.receiptNo }}</td><td>{{ p.paymentDate | day }}</td>
                  <td>{{ 'enums.PaymentType.' + p.paymentType | transloco }}
                    @if (p.isVoided) { <small class="late">{{ 'payments.voided' | transloco }}: {{ p.voidReason }}</small> }
                  </td>
                  <td>{{ p.amount | money }} @if (p.rebateAmount) { <small class="muted">+ {{ 'payments.rebate' | transloco }} {{ p.rebateAmount | money }}</small> }</td>
                  <td>{{ 'enums.PaymentMethod.' + p.method | transloco }}</td>
                  <td class="actions">
                    <button mat-icon-button (click)="printReceipt(p.id)" [attr.aria-label]="'payments.printReceipt' | transloco"><mat-icon>receipt_long</mat-icon></button>
                    @if (!p.isVoided) {
                      <button mat-icon-button (click)="shareReceipt(p.id)" [attr.aria-label]="'share.receipt' | transloco"><mat-icon>share</mat-icon></button>
                    }
                    @if (auth.isOwner() && !p.isVoided && (p.paymentType === 'Installment' || p.paymentType === 'EarlySettlement')) {
                      <button mat-icon-button (click)="voidPayment(p)" [attr.aria-label]="'payments.void' | transloco"><mat-icon>undo</mat-icon></button>
                    }
                  </td>
                </tr>
              } @empty {
                <tr><td colspan="6" class="empty">{{ 'common.noData' | transloco }}</td></tr>
              }
            </tbody>
          </table>
        </div>
      </mat-card>
    }
  `,
  styles: `
    .overdue td { background: color-mix(in srgb, var(--mat-sys-error) 8%, transparent); }
    .voided { opacity: 0.55; text-decoration: line-through; }
    .late { color: var(--mat-sys-error); margin-inline-start: 6px; }
  `,
})
export class SaleDetailPage {
  readonly id = input.required<string>();
  protected readonly auth = inject(AuthService);
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(Notify);
  private readonly share = inject(WhatsAppShare);
  protected readonly sale = signal<Sale | null>(null);
  protected readonly printReceipt = printReceipt;

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.api.sale(Number(this.id())).subscribe({ next: (s) => this.sale.set(s), error: (e) => this.notify.error(e) });
  }

  collect(s: Sale): void {
    const next = s.installments.find((i) => i.remaining > 0);
    openCollect(this.dialog, { saleId: s.id, saleNo: s.saleNo, customerName: s.customer?.fullName ?? null, suggested: next?.remaining ?? 0, outstanding: s.outstanding }).subscribe((r) => {
      if (!r) return;
      this.notify.okWithAction('payments.saved', 'payments.printReceipt', () => printReceipt(r.id));
      this.load();
    });
  }

  settle(s: Sale): void {
    openSettle(this.dialog, s.id).subscribe((r) => {
      if (!r) return;
      this.notify.okWithAction('payments.settled', 'payments.printReceipt', () => printReceipt(r.id));
      this.load();
    });
  }

  cancel(s: Sale): void {
    confirmDialog(this.dialog, { title: 'sales.cancelTitle', message: 'sales.cancelMessage', reasonLabel: 'sales.cancelReason', danger: true, confirmLabel: 'sales.cancel' }).subscribe(
      (reason) => {
        if (typeof reason === 'string') this.api.cancelSale(s.id, reason).subscribe({ next: (x) => this.sale.set(x), error: (e) => this.notify.error(e) });
      },
    );
  }

  voidPayment(p: PaymentSummary): void {
    confirmDialog(this.dialog, { title: 'payments.voidTitle', message: p.receiptNo, reasonLabel: 'payments.voidReason', danger: true, confirmLabel: 'payments.void' }).subscribe(
      (reason) => {
        if (typeof reason === 'string') this.api.voidPayment(p.id, reason).subscribe({ next: () => this.load(), error: (e) => this.notify.error(e) });
      },
    );
  }

  shareStatement(s: Sale): void {
    this.share.statement(s, this.auth.user()?.tenantName ?? '', todayIso());
  }

  shareReceipt(paymentId: number): void {
    this.share.receiptFrom(this.api.receipt(paymentId));
  }

  print(s: Sale): void {
    window.open(`/print/contract/${s.id}`, '_blank');
  }
}
