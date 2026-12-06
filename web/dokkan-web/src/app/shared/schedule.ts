import { Component, input } from '@angular/core';
import { TranslocoPipe } from '@jsverse/transloco';
import { Quote } from '../core/api/models';
import { DayPipe, MoneyPipe } from './ui';

/** Quote summary + schedule table (calculator, sale screen, printed estimate). */
@Component({
  selector: 'app-quote-view',
  imports: [TranslocoPipe, MoneyPipe, DayPipe],
  template: `
    @let q = quote();
    <div class="stats">
      <div class="stat"><span>{{ 'quote.price' | transloco }}</span><b>{{ q.price | money }}</b></div>
      <div class="stat"><span>{{ 'quote.downPayment' | transloco }}</span><b>{{ q.downPaymentAmount | money }}</b></div>
      <div class="stat"><span>{{ 'quote.financed' | transloco }}</span><b>{{ q.financedAmount | money }}</b></div>
      <div class="stat"><span>{{ 'quote.interest' | transloco }}</span><b>{{ q.interestAmount | money }}</b></div>
      @if (q.adminFeeAmount) {
        <div class="stat"><span>{{ 'quote.adminFee' | transloco }}</span><b>{{ q.adminFeeAmount | money }}</b></div>
      }
      <div class="stat accent"><span>{{ 'quote.dueAtSigning' | transloco }}</span><b>{{ q.dueAtSigning | money }}</b></div>
      <div class="stat accent"><span>{{ 'quote.installment' | transloco }}</span><b>{{ q.installmentAmount | money }}</b></div>
      <div class="stat"><span>{{ 'quote.totalPayable' | transloco }}</span><b>{{ q.totalPayable | money }}</b></div>
    </div>
    @if (q.lastInstallmentAmount !== q.installmentAmount) {
      <p class="muted">{{ 'quote.lastDiffers' | transloco: { amount: (q.lastInstallmentAmount | money) } }}</p>
    }
    @if (showSchedule()) {
      <div class="table-wrap">
        <table class="data">
          <thead>
            <tr>
              <th>#</th>
              <th>{{ 'quote.dueDate' | transloco }}</th>
              <th>{{ 'quote.amount' | transloco }}</th>
              <th>{{ 'quote.principal' | transloco }}</th>
              <th>{{ 'quote.interest' | transloco }}</th>
              @if (q.adminFeeAmount && q.adminFeeAmount !== q.upfrontFeeAmount) {
                <th>{{ 'quote.fee' | transloco }}</th>
              }
            </tr>
          </thead>
          <tbody>
            @for (r of q.schedule; track r.seqNo) {
              <tr>
                <td>{{ r.seqNo }}</td>
                <td>{{ r.dueDate | day }}</td>
                <td><b>{{ r.amount | money: false }}</b></td>
                <td>{{ r.principalPart | money: false }}</td>
                <td>{{ r.interestPart | money: false }}</td>
                @if (q.adminFeeAmount && q.adminFeeAmount !== q.upfrontFeeAmount) {
                  <td>{{ r.feePart | money: false }}</td>
                }
              </tr>
            }
          </tbody>
        </table>
      </div>
    }
  `,
})
export class QuoteView {
  readonly quote = input.required<Quote>();
  readonly showSchedule = input(true);
}
