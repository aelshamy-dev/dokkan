import { Component, inject, input, signal } from '@angular/core';
import { TranslocoPipe } from '@jsverse/transloco';
import { forkJoin } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import { Quote, Receipt, Sale } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { QuoteView } from '../../shared/schedule';
import { DayPipe, MoneyPipe, todayIso } from '../../shared/ui';
import { WhatsAppShare } from '../../shared/whatsapp';
import { ESTIMATE_KEY } from '../sales/calculator.page';

/** Waits for fonts/data to render, then opens the print dialog ("Save as PDF" gives the PDF). */
function printSoon(): void {
  setTimeout(() => window.print(), 400);
}

const printStyles = `
  :host { display: block; max-width: 800px; margin: 0 auto; padding: 24px; background: #fff; color: #111; }
  header { display: flex; justify-content: space-between; align-items: flex-start; border-bottom: 2px solid #111; padding-bottom: 8px; margin-bottom: 16px; }
  h1 { margin: 0; font-size: 1.4rem; }
  h2 { font-size: 1.05rem; margin: 18px 0 6px; }
  dl { display: grid; grid-template-columns: max-content 1fr; gap: 4px 16px; margin: 0; }
  dt { color: #555; }
  dd { margin: 0; font-weight: 500; }
  table { width: 100%; border-collapse: collapse; font-size: 0.9rem; }
  th, td { border: 1px solid #999; padding: 4px 6px; text-align: start; }
  .sign { display: grid; grid-template-columns: 1fr 1fr 1fr; gap: 24px; margin-top: 48px; text-align: center; }
  .sign div { border-top: 1px solid #111; padding-top: 6px; }
  .void { color: #b91c1c; font-size: 1.4rem; font-weight: 700; border: 3px solid #b91c1c; padding: 4px 12px; display: inline-block; }
  .big { font-size: 1.5rem; font-weight: 700; }
  .tools { display: flex; justify-content: flex-end; margin-bottom: 12px; }
  .tools button { display: inline-flex; align-items: center; gap: 6px; padding: 8px 14px; border: 0; border-radius: 6px; background: #25d366; color: #fff; font: inherit; font-weight: 600; cursor: pointer; }
  @media print { :host { padding: 0; } .no-print { display: none; } }
`;

@Component({
  selector: 'app-print-contract',
  imports: [TranslocoPipe, MoneyPipe, DayPipe],
  template: `
    @if (sale(); as s) {
      @if (s.terms && s.status !== 'Cancelled') {
        <div class="tools no-print"><button type="button" (click)="share(s)">{{ 'share.statement' | transloco }}</button></div>
      }
      <header>
        <div>
          <h1>{{ auth.user()?.tenantName }}</h1>
          <div>{{ (s.saleType === 'Cash' ? 'sales.invoice' : 'print.contractTitle') | transloco }}</div>
        </div>
        <dl>
          <dt>{{ 'sales.saleNo' | transloco }}</dt><dd>{{ s.saleNo }}</dd>
          <dt>{{ 'sales.date' | transloco }}</dt><dd>{{ s.saleDate | day }}</dd>
          @if (s.legacyContractNo) { <dt>{{ 'legacy.contractNo' | transloco }}</dt><dd>{{ s.legacyContractNo }}</dd> }
        </dl>
      </header>
      @if (s.status === 'Cancelled') { <p class="void">{{ 'enums.SaleStatus.Cancelled' | transloco }}</p> }

      @if (s.customer; as c) {
        <h2>{{ 'print.buyer' | transloco }}</h2>
        <dl>
          <dt>{{ 'customers.fullName' | transloco }}</dt><dd>{{ c.fullName }}</dd>
          <dt>{{ 'customers.nationalId' | transloco }}</dt><dd>{{ c.nationalId ?? '—' }}</dd>
          <dt>{{ 'customers.phone' | transloco }}</dt><dd><span dir="ltr">{{ c.phone }}</span></dd>
          <dt>{{ 'customers.address' | transloco }}</dt><dd>{{ c.address ?? '—' }}</dd>
        </dl>
      }

      <h2>{{ 'sales.lines' | transloco }}</h2>
      <table>
        <thead><tr><th>{{ 'products.name' | transloco }}</th><th>{{ 'sales.quantity' | transloco }}</th><th>{{ 'sales.unitPrice' | transloco }}</th><th>{{ 'sales.lineTotal' | transloco }}</th></tr></thead>
        <tbody>
          @for (l of s.lines; track l.id) {
            <tr><td>{{ l.description }}</td><td>{{ l.quantity }}</td><td>{{ l.unitPrice | money }}</td><td>{{ l.lineTotal | money }}</td></tr>
          }
          @if (s.discountAmount) { <tr><td colspan="3">{{ 'sales.discount' | transloco }}</td><td>- {{ s.discountAmount | money }}</td></tr> }
          <tr><td colspan="3"><b>{{ 'sales.total' | transloco }}</b></td><td><b>{{ s.totalPrice | money }}</b></td></tr>
        </tbody>
      </table>

      @if (s.terms; as t) {
        <h2>{{ 'sales.terms' | transloco }}</h2>
        <dl>
          <dt>{{ 'quote.downPayment' | transloco }}</dt><dd>{{ t.downPaymentAmount | money }}</dd>
          <dt>{{ 'quote.financed' | transloco }}</dt><dd>{{ t.financedAmount | money }}</dd>
          <dt>{{ 'terms.interestMethod' | transloco }}</dt><dd>{{ 'enums.InterestMethod.' + t.interestMethod | transloco }} {{ t.interestMethod === 'FixedAmount' ? (t.fixedInterestAmount | money) : t.annualRate ? t.annualRate + '%' : '' }}</dd>
          <dt>{{ 'quote.interest' | transloco }}</dt><dd>{{ t.interestAmount | money }}</dd>
          @if (t.adminFeeAmount) { <dt>{{ 'quote.adminFee' | transloco }}</dt><dd>{{ t.adminFeeAmount | money }}</dd> }
          <dt>{{ 'quote.totalPayable' | transloco }}</dt><dd>{{ t.totalPayable | money }}</dd>
          <dt>{{ 'terms.rebateMethod' | transloco }}</dt><dd>{{ 'enums.RebateMethod.' + t.rebateMethod | transloco }}</dd>
        </dl>
        <h2>{{ 'print.schedule' | transloco }}</h2>
        <table>
          <thead><tr><th>#</th><th>{{ 'quote.dueDate' | transloco }}</th><th>{{ 'quote.amount' | transloco }}</th><th>{{ 'sales.paid' | transloco }}</th></tr></thead>
          <tbody>
            @for (i of s.installments; track i.id) {
              <tr><td>{{ i.seqNo }}</td><td>{{ i.dueDate | day }}</td><td>{{ i.amount | money }}</td><td>{{ i.paidAmount ? (i.paidAmount | money) : '' }}</td></tr>
            }
          </tbody>
        </table>
        <p>{{ 'print.clause' | transloco }}</p>
        <div class="sign">
          <div>{{ 'print.seller' | transloco }}</div>
          <div>{{ 'print.buyer' | transloco }}</div>
          <div>{{ 'customers.guarantor' | transloco }}</div>
        </div>
      }
    }
  `,
  styles: printStyles,
})
export class PrintContractPage {
  readonly id = input.required<string>();
  protected readonly auth = inject(AuthService);
  private readonly api = inject(ApiService);
  protected readonly sale = signal<Sale | null>(null);
  private readonly whatsApp = inject(WhatsAppShare);

  share(s: Sale): void {
    this.whatsApp.statement(s, this.auth.user()?.tenantName ?? '', todayIso());
  }

  ngOnInit(): void {
    this.api.sale(Number(this.id())).subscribe((s) => {
      this.sale.set(s);
      printSoon();
    });
  }
}

/** One printed receipt; shared by the single and multi-receipt print pages. */
@Component({
  selector: 'app-receipt-view',
  imports: [TranslocoPipe, MoneyPipe, DayPipe],
  template: `
    @let r = receipt();
    @if (!r.isVoided) {
      <div class="tools no-print"><button type="button" (click)="share(r)">{{ 'share.receipt' | transloco }}</button></div>
    }
    <header>
      <div><h1>{{ r.tenantName }}</h1><div>{{ 'print.receiptTitle' | transloco }}</div></div>
      <dl>
        <dt>{{ 'payments.receiptNo' | transloco }}</dt><dd>{{ r.receiptNo }}</dd>
        <dt>{{ 'payments.date' | transloco }}</dt><dd>{{ r.paymentDate | day }}</dd>
      </dl>
    </header>
    @if (r.isVoided) { <p class="void">{{ 'payments.voided' | transloco }}: {{ r.voidReason }}</p> }
    <dl>
      <dt>{{ 'print.receivedFrom' | transloco }}</dt><dd>{{ r.customerName ?? '—' }} <span dir="ltr">{{ r.customerPhone }}</span></dd>
      <dt>{{ 'sales.saleNo' | transloco }}</dt><dd>{{ r.saleNo }}</dd>
      <dt>{{ 'payments.type' | transloco }}</dt><dd>{{ 'enums.PaymentType.' + r.paymentType | transloco }} · {{ 'enums.PaymentMethod.' + r.method | transloco }}</dd>
      <dt>{{ 'payments.amount' | transloco }}</dt><dd class="big">{{ r.amount | money }}</dd>
      @if (r.rebateAmount) { <dt>{{ 'payments.rebate' | transloco }}</dt><dd>{{ r.rebateAmount | money }}</dd> }
      <dt>{{ 'print.outstandingAfter' | transloco }}</dt><dd>{{ r.outstandingAfter | money }}</dd>
      @if (r.note) { <dt>{{ 'common.note' | transloco }}</dt><dd>{{ r.note }}</dd> }
    </dl>
    @if (r.allocations.length) {
      <h2>{{ 'print.coveredInstallments' | transloco }}</h2>
      <table>
        <thead><tr><th>#</th><th>{{ 'quote.dueDate' | transloco }}</th><th>{{ 'sales.paid' | transloco }}</th></tr></thead>
        <tbody>
          @for (a of r.allocations; track a.seqNo) {
            <tr><td>{{ a.seqNo }}</td><td>{{ a.dueDate | day }}</td><td>{{ a.paid | money }}</td></tr>
          }
        </tbody>
      </table>
    }
    <div class="sign"><div>{{ 'print.cashier' | transloco }}</div><div></div><div>{{ 'print.customerSign' | transloco }}</div></div>
  `,
  styles: printStyles,
})
export class ReceiptView {
  readonly receipt = input.required<Receipt>();
  private readonly whatsApp = inject(WhatsAppShare);

  share(r: Receipt): void {
    this.whatsApp.receipt(r);
  }
}

@Component({
  selector: 'app-print-receipt',
  imports: [ReceiptView],
  template: `@if (receipt(); as r) { <app-receipt-view [receipt]="r" /> }`,
})
export class PrintReceiptPage {
  readonly id = input.required<string>();
  private readonly api = inject(ApiService);
  protected readonly receipt = signal<Receipt | null>(null);

  ngOnInit(): void {
    this.api.receipt(Number(this.id())).subscribe((r) => {
      this.receipt.set(r);
      printSoon();
    });
  }
}

/** Receipts of a batch collection (?ids=1,2,3), one per printed page. */
@Component({
  selector: 'app-print-receipts',
  imports: [ReceiptView],
  template: `
    @for (r of receipts(); track r.id) {
      <app-receipt-view [receipt]="r" class="page" />
    }
  `,
  styles: `.page { break-after: page; } .page:last-child { break-after: auto; }`,
})
export class PrintReceiptsPage {
  readonly ids = input<string>('');
  private readonly api = inject(ApiService);
  protected readonly receipts = signal<Receipt[]>([]);

  ngOnInit(): void {
    const ids = this.ids().split(',').map(Number).filter((n) => n > 0);
    if (!ids.length) return;
    forkJoin(ids.map((id) => this.api.receipt(id))).subscribe((r) => {
      this.receipts.set(r);
      printSoon();
    });
  }
}

/** Printable/shareable estimate from the calculator (nothing saved: the quote is passed via sessionStorage). */
@Component({
  selector: 'app-print-estimate',
  imports: [TranslocoPipe, QuoteView, DayPipe],
  template: `
    <header>
      <div><h1>{{ auth.user()?.tenantName }}</h1><div>{{ 'print.estimateTitle' | transloco }}</div></div>
      <dl><dt>{{ 'sales.date' | transloco }}</dt><dd>{{ today | day }}</dd></dl>
    </header>
    @if (quote(); as q) {
      <app-quote-view [quote]="q" />
      <p>{{ 'print.estimateNote' | transloco }}</p>
    } @else {
      <p>{{ 'common.noData' | transloco }}</p>
    }
  `,
  styles: printStyles,
})
export class PrintEstimatePage {
  protected readonly auth = inject(AuthService);
  protected readonly today = new Date().toISOString();
  protected readonly quote = signal<Quote | null>(this.read());

  ngOnInit(): void {
    if (this.quote()) printSoon();
  }

  private read(): Quote | null {
    try {
      const raw = sessionStorage.getItem(ESTIMATE_KEY) ?? localStorage.getItem(ESTIMATE_KEY);
      return raw ? (JSON.parse(raw) as Quote) : null;
    } catch {
      return null;
    }
  }
}
