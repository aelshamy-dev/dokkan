import { Component, Injectable, inject } from '@angular/core';
import { AbstractControl, FormControl, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { TranslocoPipe, TranslocoService } from '@jsverse/transloco';
import { Observable } from 'rxjs';
import { DueItem, Quote, Receipt, Sale } from '../core/api/models';
import { LanguageService } from '../core/i18n/language.service';
import { formatDay, formatMoney, Notify } from './ui';

/** Installments listed one by one in a statement; the rest are summed in one line (keeps the wa.me URL short). */
const MAX_LISTED_INSTALLMENTS = 12;

/**
 * Phone in the international digits-only form wa.me expects, or null when it cannot be one.
 * Egyptian local numbers (01xxxxxxxxx) get the 20 country code.
 */
export function waPhone(phone: string | null | undefined): string | null {
  if (!phone) return null;
  let digits = phone.replace(/\D/g, '');
  if (digits.startsWith('00')) digits = digits.slice(2);
  if (/^01\d{9}$/.test(digits)) digits = '2' + digits;
  else if (/^1\d{9}$/.test(digits)) digits = '20' + digits;
  return digits.length >= 8 && digits.length <= 15 ? digits : null;
}

/** wa.me link with a ready message. Without a phone WhatsApp asks the merchant to pick the chat. */
export function waLink(phone: string | null | undefined, text: string): string {
  const to = waPhone(phone);
  return `https://wa.me/${to ?? ''}?text=${encodeURIComponent(text)}`;
}

type Translate = (key: string, params?: Record<string, unknown>) => string;
type Money = (value: number) => string;

export function receiptMessage(r: Receipt, t: Translate, money: Money): string {
  const lines = [
    `*${r.tenantName}*`,
    t('share.receiptHead', { no: r.receiptNo, date: formatDay(r.paymentDate) }),
    t('share.receivedFrom', { name: r.customerName ?? '—', amount: money(r.amount), type: t('enums.PaymentType.' + r.paymentType) }),
  ];
  if (r.rebateAmount) lines.push(t('share.rebate', { amount: money(r.rebateAmount) }));
  lines.push(t('share.contract', { no: r.saleNo }));
  if (r.allocations.length) lines.push(t('share.covered', { list: r.allocations.map((a) => a.seqNo).join(', ') }));
  lines.push(t('share.outstanding', { amount: money(r.outstandingAfter) }), '', t('share.thanks'));
  return lines.join('\n');
}

export function statementMessage(s: Sale, tenantName: string, today: string, t: Translate, money: Money): string {
  const paid = s.installments.filter((i) => i.remaining <= 0);
  const open = s.installments.filter((i) => i.remaining > 0);
  const lines = [
    `*${tenantName}*`,
    t('share.statementHead', { no: s.saleNo, date: formatDay(today) }),
    t('share.customer', { name: s.customer?.fullName ?? '—' }),
    '',
    t('share.paidTotal', { amount: money(s.paidTotal) }),
    t('share.outstanding', { amount: money(s.outstanding) }),
    t('share.paidCount', { paid: paid.length, total: s.installments.length }),
  ];
  const overdue = open.filter((i) => i.isOverdue);
  if (overdue.length) {
    lines.push(t('share.overdue', { count: overdue.length, amount: money(overdue.reduce((sum, i) => sum + i.remaining, 0)) }));
  }
  if (open.length) {
    lines.push('', t('share.remainingInstallments'));
    for (const i of open.slice(0, MAX_LISTED_INSTALLMENTS)) {
      const flag = i.isOverdue ? ` ⚠️ ${t('share.late')}` : i.status === 'Partial' ? ` (${t('enums.InstallmentStatus.Partial')})` : '';
      lines.push(`${i.seqNo}) ${formatDay(i.dueDate)} — ${money(i.remaining)}${flag}`);
    }
    const rest = open.slice(MAX_LISTED_INSTALLMENTS);
    if (rest.length) {
      lines.push(t('share.more', { count: rest.length, amount: money(rest.reduce((sum, i) => sum + i.remaining, 0)) }));
    }
  } else {
    lines.push('', t('share.allPaid'));
  }
  lines.push('', t('share.thanks'));
  return lines.join('\n');
}

/** The key that groups due rows into one reminder: the customer, or the contract when there is no customer. */
export function reminderKey(i: DueItem): string {
  return i.customerId != null ? `c${i.customerId}` : `s${i.saleId}`;
}

/** The rows of `all` that go in the same reminder as `row`, oldest first. */
export function reminderItems(all: readonly DueItem[], row: DueItem): DueItem[] {
  const key = reminderKey(row);
  return all.filter((i) => reminderKey(i) === key).sort((a, b) => a.dueDate.localeCompare(b.dueDate) || a.seqNo - b.seqNo);
}

/** Payment reminder for one customer: each due installment with its date (and lateness) and the total. */
export function reminderMessage(items: readonly DueItem[], tenantName: string, t: Translate, money: Money): string {
  const name = items[0]?.customerName;
  const lines = [`*${tenantName}*`, name ? t('share.hello', { name }) : t('share.helloNoName'), t('share.reminderIntro'), ''];
  for (const i of items) {
    const when = i.daysLate > 0 ? t('share.lateSince', { date: formatDay(i.dueDate), days: i.daysLate }) : t('share.dueOn', { date: formatDay(i.dueDate) });
    lines.push(`• ${t('share.reminderLine', { saleNo: i.saleNo, seqNo: i.seqNo, amount: money(i.remaining) })} — ${when}`);
  }
  if (items.length > 1) lines.push('', t('share.reminderTotal', { amount: money(items.reduce((s, i) => s + i.remaining, 0)) }));
  lines.push('', t('share.reminderClose'), t('share.thanks'));
  return lines.join('\n');
}

/** Installment estimate from the calculator: what is due at signing, the monthly installment and the total. */
export function estimateMessage(q: Quote, tenantName: string, today: string, t: Translate, money: Money): string {
  const months = q.schedule.length;
  const lines = [`*${tenantName}*`, t('share.estimateHead', { date: formatDay(today) }), '', t('share.price', { amount: money(q.price) })];
  lines.push(t('share.downPayment', { amount: money(q.downPaymentAmount) }));
  if (q.upfrontFeeAmount) lines.push(t('share.upfrontFee', { amount: money(q.upfrontFeeAmount) }));
  lines.push(t('share.dueAtSigning', { amount: money(q.dueAtSigning) }));
  lines.push(t('share.installments', { months, amount: money(q.installmentAmount) }));
  if (q.lastInstallmentAmount !== q.installmentAmount) lines.push(t('share.lastInstallment', { amount: money(q.lastInstallmentAmount) }));
  if (months) lines.push(t('share.firstDue', { date: formatDay(q.schedule[0].dueDate) }));
  lines.push(t('share.totalPayable', { amount: money(q.totalPayable) }), '', t('print.estimateNote'), t('share.thanks'));
  return lines.join('\n');
}

function phoneValidator(control: AbstractControl<string>): ValidationErrors | null {
  return !control.value || waPhone(control.value) ? null : { phone: true };
}

interface PhoneDialogData {
  title: string;
  /** Builds the message once the phone is known. */
  message: () => string;
}

/**
 * Asks for the customer's WhatsApp number, then opens wa.me. The tab is opened in the button's own click
 * (not after the dialog closes) so popup blockers let it through.
 */
@Component({
  selector: 'app-whatsapp-phone-dialog',
  imports: [ReactiveFormsModule, MatDialogModule, MatButtonModule, MatFormFieldModule, MatInputModule, MatIconModule, TranslocoPipe],
  template: `
    <h2 mat-dialog-title>{{ data.title | transloco }}</h2>
    <!-- No <form>: without a form directive (ngSubmit) never fires and the browser submits the page instead. -->
    <mat-dialog-content>
      <mat-form-field class="full">
        <mat-label>{{ 'share.phone' | transloco }}</mat-label>
        <input matInput type="tel" inputmode="tel" dir="ltr" autocomplete="tel" placeholder="01xxxxxxxxx" [formControl]="phone" (keydown.enter)="send()" cdkFocusInitial />
        @if (phone.hasError('phone')) {
          <mat-error>{{ 'share.invalidPhone' | transloco }}</mat-error>
        } @else if (phone.hasError('required')) {
          <mat-error>{{ 'auth.required' | transloco }}</mat-error>
        }
      </mat-form-field>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button type="button" mat-dialog-close>{{ 'common.cancel' | transloco }}</button>
      <button mat-flat-button type="button" [disabled]="phone.invalid" (click)="send()"><mat-icon>send</mat-icon>{{ 'share.send' | transloco }}</button>
    </mat-dialog-actions>
  `,
})
export class WhatsAppPhoneDialog {
  protected readonly data = inject<PhoneDialogData>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<WhatsAppPhoneDialog>);
  protected readonly phone = new FormControl('', { nonNullable: true, validators: [Validators.required, phoneValidator] });

  send(): void {
    if (this.phone.invalid) return;
    open(waLink(this.phone.value, this.data.message()));
    this.ref.close(true);
  }
}

/** Opens WhatsApp (app on a phone, web on a PC) with a ready message; the merchant sends it from their own number. */
@Injectable({ providedIn: 'root' })
export class WhatsAppShare {
  private readonly transloco = inject(TranslocoService);
  private readonly language = inject(LanguageService);
  private readonly notify = inject(Notify);
  private readonly dialog = inject(MatDialog);

  private readonly t: Translate = (key, params) => this.transloco.translate(key, params);
  private readonly money: Money = (value) => formatMoney(value, this.language.lang());

  receipt(r: Receipt): void {
    open(waLink(r.customerPhone, receiptMessage(r, this.t, this.money)));
  }

  statement(s: Sale, tenantName: string, today: string): void {
    open(waLink(s.customer?.phone, statementMessage(s, tenantName, today, this.t, this.money)));
  }

  /** Calculator estimate: there is no customer yet, so the merchant types the number first. */
  /** Reminder for the customer of `row`, covering all of their rows in `all`. */
  reminder(all: readonly DueItem[], row: DueItem, tenantName: string): void {
    const items = reminderItems(all, row);
    open(waLink(row.customerPhone, reminderMessage(items, tenantName, this.t, this.money)));
  }

  estimate(q: Quote, tenantName: string, today: string): void {
    this.dialog.open<WhatsAppPhoneDialog, PhoneDialogData>(WhatsAppPhoneDialog, {
      width: '400px',
      data: { title: 'share.estimate', message: () => estimateMessage(q, tenantName, today, this.t, this.money) },
    });
  }

  /**
   * Shares a receipt that still has to be loaded. The tab is opened during the click and pointed at
   * WhatsApp once the data is in, so popup blockers let it through.
   */
  receiptFrom(load: Observable<Receipt>): void {
    const tab = window.open('', '_blank');
    load.subscribe({
      next: (r) => {
        const url = waLink(r.customerPhone, receiptMessage(r, this.t, this.money));
        if (tab) tab.location.href = url;
        else open(url);
      },
      error: (e) => {
        tab?.close();
        this.notify.error(e);
      },
    });
  }
}

function open(url: string): void {
  window.open(url, '_blank', 'noopener');
}
