import { HttpErrorResponse } from '@angular/common/http';
import { NonNullableFormBuilder } from '@angular/forms';
import { TestBed } from '@angular/core/testing';
import { createTermsForm, termsValue } from './terms-form';
import { addMonthsIso, problemMessage, toIsoDate } from './ui';
import { provideTransloco } from '@jsverse/transloco';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { estimateMessage, receiptMessage, reminderItems, reminderMessage, statementMessage, waLink, waPhone, WhatsAppPhoneDialog } from './whatsapp';
import { DueItem, Installment, Quote, Receipt, Sale } from '../core/api/models';

describe('terms form', () => {
  it('defaults to 20% down, 12 months, flat 20%', () => {
    const form = createTermsForm(TestBed.inject(NonNullableFormBuilder));
    const t = termsValue(form);
    expect(t).toMatchObject({ downPaymentType: 'Percent', downPaymentValue: 20, months: 12, interestMethod: 'Flat', annualRate: 20, firstDueDate: null });
  });

  it('sends a zero rate when there is no interest and a zero fee when there is no fee', () => {
    const form = createTermsForm(TestBed.inject(NonNullableFormBuilder), { interestMethod: 'None', annualRate: 15, adminFeeType: 'None', adminFeeValue: 50 });
    const t = termsValue(form);
    expect(t.annualRate).toBe(0);
    expect(t.adminFeeValue).toBe(0);
  });
});

describe('fixed interest', () => {
  it('sends the fixed amount only for the FixedAmount method', () => {
    const fb = TestBed.inject(NonNullableFormBuilder);
    const fixed = termsValue(createTermsForm(fb, { interestMethod: 'FixedAmount', fixedInterestAmount: 2400, annualRate: 20 }));
    expect(fixed).toMatchObject({ interestMethod: 'FixedAmount', fixedInterestAmount: 2400, annualRate: 0 });
    const flat = termsValue(createTermsForm(fb, { interestMethod: 'Flat', fixedInterestAmount: 2400 }));
    expect(flat.fixedInterestAmount).toBe(0);
  });
});

describe('dates', () => {
  it('formats as yyyy-MM-dd', () => expect(toIsoDate(new Date(2027, 0, 5))).toBe('2027-01-05'));
  it('adds months', () => expect(addMonthsIso('2026-11-15', 3)).toBe('2027-02-15'));
});

describe('problemMessage', () => {
  it('prefers ProblemDetails detail', () => {
    const e = new HttpErrorResponse({ status: 409, error: { title: 'Business rule', detail: 'وصلت للحد الأقصى' } });
    expect(problemMessage(e)).toBe('وصلت للحد الأقصى');
  });

  it('joins validation errors', () => {
    const e = new HttpErrorResponse({ status: 400, error: { errors: { Phone: ['رقم الموبايل غير صحيح.'], Months: ['عدد الشهور من 1 لـ 120.'] } } });
    expect(problemMessage(e)).toContain('رقم الموبايل غير صحيح.');
    expect(problemMessage(e)).toContain('عدد الشهور');
  });
});

describe('whatsapp share', () => {
  const t = (key: string, params?: Record<string, unknown>) => key + (params ? JSON.stringify(params) : '');
  const money = (v: number) => `${v} EGP`;

  it('turns Egyptian local numbers into international digits', () => {
    expect(waPhone('01012345678')).toBe('201012345678');
    expect(waPhone('010 1234 5678')).toBe('201012345678');
    expect(waPhone('+20 101 234 5678')).toBe('201012345678');
    expect(waPhone('00201012345678')).toBe('201012345678');
    expect(waPhone('1012345678')).toBe('201012345678');
    expect(waPhone('966501234567')).toBe('966501234567');
    expect(waPhone('123')).toBeNull();
    expect(waPhone(null)).toBeNull();
  });

  it('builds a wa.me link with the encoded text, or a chat picker without a phone', () => {
    expect(waLink('01012345678', 'سلام & شكراً')).toBe('https://wa.me/201012345678?text=' + encodeURIComponent('سلام & شكراً'));
    expect(waLink(null, 'hi')).toBe('https://wa.me/?text=hi');
  });

  it('writes the receipt with amount, contract and what is left', () => {
    const r = {
      tenantName: 'Shop', receiptNo: 'R-7', paymentDate: '2026-12-01', customerName: 'Ali', amount: 500, rebateAmount: 0,
      paymentType: 'Installment', saleNo: 'S-1', outstandingAfter: 1500, allocations: [{ seqNo: 3, dueDate: '2026-12-01', paid: 500, rebate: 0 }],
    } as unknown as Receipt;
    const text = receiptMessage(r, t, money);
    expect(text.split('\n')[0]).toBe('*Shop*');
    expect(text).toContain('share.receiptHead{"no":"R-7","date":"01/12/2026"}');
    expect(text).toContain('"amount":"500 EGP"');
    expect(text).toContain('share.covered{"list":"3"}');
    expect(text).toContain('share.outstanding{"amount":"1500 EGP"}');
    expect(text).not.toContain('share.rebate');
  });

  it('lists open installments in the statement, flags late ones and sums the rest', () => {
    const inst = (seqNo: number, remaining: number, isOverdue = false) =>
      ({ seqNo, dueDate: '2027-01-05', remaining, isOverdue, status: remaining ? 'Pending' : 'Paid' }) as Installment;
    const installments = [inst(1, 0), inst(2, 300, true), ...Array.from({ length: 14 }, (_, i) => inst(i + 3, 100))];
    const s = { saleNo: 'S-1', customer: { fullName: 'Ali', phone: '01012345678' }, paidTotal: 1000, outstanding: 1700, installments } as unknown as Sale;
    const lines = statementMessage(s, 'Shop', '2026-12-06', t, money).split('\n');
    expect(lines).toContain('share.paidCount{"paid":1,"total":16}');
    expect(lines).toContain('share.overdue{"count":1,"amount":"300 EGP"}');
    expect(lines).toContain('2) 05/01/2027 — 300 EGP ⚠️ share.late');
    expect(lines.filter((l) => /^\d+\) /.test(l))).toHaveLength(12);
    expect(lines).toContain('share.more{"count":3,"amount":"300 EGP"}');
  });

  it('opens wa.me with the typed number when the dialog button is clicked', async () => {
    const opened = vi.spyOn(window, 'open').mockReturnValue(null);
    const close = vi.fn();
    TestBed.configureTestingModule({
      imports: [WhatsAppPhoneDialog],
      providers: [
        provideTransloco({ config: { availableLangs: ['ar', 'en'], defaultLang: 'ar' } }),
        { provide: MAT_DIALOG_DATA, useValue: { title: 'share.estimate', message: () => 'hello' } },
        { provide: MatDialogRef, useValue: { close } },
      ],
    });
    const fixture = TestBed.createComponent(WhatsAppPhoneDialog);
    fixture.detectChanges();
    const input = fixture.nativeElement.querySelector('input') as HTMLInputElement;
    input.value = '01012345678';
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
    await fixture.whenStable();
    const send = fixture.nativeElement.querySelector('mat-dialog-actions button:last-child') as HTMLButtonElement;
    expect(send.disabled).toBe(false);
    send.click();
    expect(opened).toHaveBeenCalledWith('https://wa.me/201012345678?text=hello', '_blank', 'noopener');
    expect(close).toHaveBeenCalledWith(true);
    opened.mockRestore();
  });

  it('sends one reminder per customer with each due installment, its date and lateness, oldest first', () => {
    const due = (customerId: number | null, saleId: number, seqNo: number, dueDate: string, remaining: number, daysLate = 0) =>
      ({ customerId, customerName: customerId ? 'Ali' : null, customerPhone: '01012345678', saleId, saleNo: `S-${saleId}`, seqNo, dueDate, remaining, daysLate }) as DueItem;
    const all = [due(1, 1, 4, '2026-12-06', 500), due(2, 9, 1, '2026-12-01', 900, 5), due(1, 1, 3, '2026-11-06', 500, 30), due(1, 2, 7, '2026-12-06', 250)];

    const items = reminderItems(all, all[0]);
    expect(items.map((i) => `${i.saleNo}/${i.seqNo}`)).toEqual(['S-1/3', 'S-1/4', 'S-2/7']);

    const lines = reminderMessage(items, 'Shop', t, money).split('\n');
    expect(lines[0]).toBe('*Shop*');
    expect(lines).toContain('share.hello{"name":"Ali"}');
    expect(lines).toContain('• share.reminderLine{"saleNo":"S-1","seqNo":3,"amount":"500 EGP"} — share.lateSince{"date":"06/11/2026","days":30}');
    expect(lines).toContain('• share.reminderLine{"saleNo":"S-1","seqNo":4,"amount":"500 EGP"} — share.dueOn{"date":"06/12/2026"}');
    expect(lines).toContain('share.reminderTotal{"amount":"1250 EGP"}');

    const single = reminderMessage(reminderItems(all, all[1]), 'Shop', t, money);
    expect(single).not.toContain('share.reminderTotal');

    // Rows without a customer are grouped by contract only.
    const anonymous = [due(null, 5, 1, '2026-12-01', 100), due(null, 6, 1, '2026-12-01', 100)];
    expect(reminderItems(anonymous, anonymous[0])).toHaveLength(1);
    expect(reminderMessage(reminderItems(anonymous, anonymous[0]), 'Shop', t, money)).toContain('share.helloNoName');
  });

  it('writes the estimate with what is due at signing, the installments and the total', () => {
    const q = {
      price: 20000, downPaymentAmount: 4000, upfrontFeeAmount: 0, dueAtSigning: 4000, installmentAmount: 1600, lastInstallmentAmount: 1600, totalPayable: 23200,
      schedule: Array.from({ length: 12 }, (_, i) => ({ seqNo: i + 1, dueDate: '2027-01-06', amount: 1600 })),
    } as unknown as Quote;
    const lines = estimateMessage(q, 'Shop', '2026-12-06', t, money).split('\n');
    expect(lines[0]).toBe('*Shop*');
    expect(lines).toContain('share.dueAtSigning{"amount":"4000 EGP"}');
    expect(lines).toContain('share.installments{"months":12,"amount":"1600 EGP"}');
    expect(lines).toContain('share.firstDue{"date":"06/01/2027"}');
    expect(lines).toContain('share.totalPayable{"amount":"23200 EGP"}');
    expect(lines.some((l) => l.startsWith('share.lastInstallment') || l.startsWith('share.upfrontFee'))).toBe(false);
  });
});
