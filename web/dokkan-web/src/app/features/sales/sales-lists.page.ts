import { Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatSelectModule } from '@angular/material/select';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { debounceTime, merge } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import { DueItem, Paged, PaymentListItem, SaleListItem, SaleStatus, SaleType } from '../../core/api/models';
import { openBatchCollect, openCollect, printReceipt, printReceipts } from '../../shared/payment-dialogs';
import { DayPipe, MoneyPipe, Notify, todayIso } from '../../shared/ui';
import { reminderKey, WhatsAppShare } from '../../shared/whatsapp';
import { AuthService } from '../../core/auth/auth.service';

@Component({
  selector: 'app-sales-page',
  imports: [ReactiveFormsModule, RouterLink, MatCardModule, MatButtonModule, MatIconModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatPaginatorModule, TranslocoPipe, MoneyPipe, DayPipe],
  template: `
    <div class="page-head">
      <h1>{{ 'nav.sales' | transloco }}</h1>
      <span class="spacer"></span>
      <a mat-stroked-button routerLink="/sales/legacy"><mat-icon>history_edu</mat-icon>{{ 'nav.legacy' | transloco }}</a>
      <a mat-flat-button routerLink="/sales/new"><mat-icon>add_shopping_cart</mat-icon>{{ 'sales.new' | transloco }}</a>
    </div>
    <mat-card appearance="outlined">
      <div class="filters">
        <mat-form-field>
          <mat-label>{{ 'sales.searchHint' | transloco }}</mat-label>
          <input matInput [formControl]="search" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'sales.type' | transloco }}</mat-label>
          <mat-select [formControl]="type">
            <mat-option [value]="null">{{ 'common.all' | transloco }}</mat-option>
            <mat-option value="Installment">{{ 'enums.SaleType.Installment' | transloco }}</mat-option>
            <mat-option value="Cash">{{ 'enums.SaleType.Cash' | transloco }}</mat-option>
          </mat-select>
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'sales.status' | transloco }}</mat-label>
          <mat-select [formControl]="status">
            <mat-option [value]="null">{{ 'common.all' | transloco }}</mat-option>
            @for (s of statuses; track s) {
              <mat-option [value]="s">{{ 'enums.SaleStatus.' + s | transloco }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'common.from' | transloco }}</mat-label>
          <input matInput type="date" [formControl]="from" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'common.to' | transloco }}</mat-label>
          <input matInput type="date" [formControl]="to" />
        </mat-form-field>
      </div>
      <div class="table-wrap">
        <table class="data">
          <thead><tr>
            <th>{{ 'sales.saleNo' | transloco }}</th><th>{{ 'sales.date' | transloco }}</th><th>{{ 'sales.customer' | transloco }}</th>
            <th>{{ 'sales.type' | transloco }}</th><th>{{ 'sales.status' | transloco }}</th><th>{{ 'sales.totalPayable' | transloco }}</th><th>{{ 'sales.outstanding' | transloco }}</th>
          </tr></thead>
          <tbody>
            @for (s of page()?.items ?? []; track s.id) {
              <tr>
                <td><a [routerLink]="['/sales', s.id]">{{ s.saleNo }}</a></td>
                <td>{{ s.saleDate | day }}</td>
                <td>{{ s.customerName ?? '—' }}</td>
                <td>{{ 'enums.SaleType.' + s.saleType | transloco }}{{ s.isLegacy ? ' · ' + ('sales.legacy' | transloco) : '' }}</td>
                <td><span class="badge" [class]="'badge s-' + s.status">{{ 'enums.SaleStatus.' + s.status | transloco }}</span></td>
                <td>{{ s.totalPayable | money }}</td>
                <td>{{ s.outstanding | money }}</td>
              </tr>
            } @empty {
              <tr><td colspan="7" class="empty">{{ 'common.noData' | transloco }}</td></tr>
            }
          </tbody>
        </table>
      </div>
      <mat-paginator [length]="page()?.totalCount ?? 0" [pageSize]="20" [pageIndex]="pageIndex" (page)="paginate($event)" />
    </mat-card>
  `,
})
export class SalesPage {
  private readonly api = inject(ApiService);
  private readonly notify = inject(Notify);
  protected readonly statuses: SaleStatus[] = ['Active', 'Completed', 'Settled', 'Cancelled'];
  protected readonly page = signal<Paged<SaleListItem> | null>(null);
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly type = new FormControl<SaleType | null>(null);
  protected readonly status = new FormControl<SaleStatus | null>(null);
  protected readonly from = new FormControl('', { nonNullable: true });
  protected readonly to = new FormControl('', { nonNullable: true });
  protected pageIndex = 0;

  constructor() {
    this.load();
    merge(this.search.valueChanges.pipe(debounceTime(300)), this.type.valueChanges, this.status.valueChanges, this.from.valueChanges, this.to.valueChanges).subscribe(() => {
      this.pageIndex = 0;
      this.load();
    });
  }

  load(): void {
    this.api
      .sales({ search: this.search.value, saleType: this.type.value, status: this.status.value, from: this.from.value, to: this.to.value, page: this.pageIndex + 1, pageSize: 20 })
      .subscribe({ next: (p) => this.page.set(p), error: (e) => this.notify.error(e) });
  }

  paginate(e: PageEvent): void {
    this.pageIndex = e.pageIndex;
    this.load();
  }
}

/** Collection list: everything due up to a date, oldest first, with a collect button. */
@Component({
  selector: 'app-collections-page',
  imports: [ReactiveFormsModule, RouterLink, MatCardModule, MatButtonModule, MatIconModule, MatFormFieldModule, MatInputModule, MatCheckboxModule, MatTooltipModule, TranslocoPipe, MoneyPipe, DayPipe],
  template: `
    <div class="page-head"><h1>{{ 'nav.collections' | transloco }}</h1></div>
    <mat-card appearance="outlined">
      <div class="filters">
        <mat-form-field>
          <mat-label>{{ 'collections.searchHint' | transloco }}</mat-label>
          <input matInput [formControl]="search" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'collections.until' | transloco }}</mat-label>
          <input matInput type="date" [formControl]="until" />
        </mat-form-field>
        <mat-checkbox [formControl]="overdueOnly">{{ 'collections.overdueOnly' | transloco }}</mat-checkbox>
        <span class="spacer"></span>
        <b>{{ 'collections.total' | transloco }}: {{ total() | money }}</b>
      </div>
      @if (selected().length) {
        <div class="batch-bar">
          <span>{{ selectedCustomer() }} · {{ 'collections.selected' | transloco: { count: selected().length, amount: (selectedTotal() | money) } }}</span>
          <span class="spacer"></span>
          <button mat-button (click)="clearSelection()">{{ 'common.cancel' | transloco }}</button>
          <button mat-flat-button (click)="collectSelected()">{{ 'collections.collectSelected' | transloco }}</button>
        </div>
      }
      <div class="table-wrap">
        <table class="data">
          <thead><tr>
            <th></th><th>{{ 'sales.customer' | transloco }}</th><th>{{ 'customers.phone' | transloco }}</th><th>{{ 'sales.saleNo' | transloco }}</th>
            <th>#</th><th>{{ 'quote.dueDate' | transloco }}</th><th>{{ 'payments.remaining' | transloco }}</th><th></th>
          </tr></thead>
          <tbody>
            @for (i of filtered(); track i.installmentId) {
              <tr [class.picked]="isSelected(i)">
                <td>
                  @let blocked = selectBlock(i);
                  <mat-checkbox [checked]="isSelected(i)" [disabled]="!!blocked" (change)="toggle(i)"
                    [matTooltip]="blocked ? ('collections.' + blocked | transloco) : ''" />
                </td>
                <td>{{ i.customerName }}</td>
                <td><a dir="ltr" [href]="'tel:' + i.customerPhone">{{ i.customerPhone }}</a></td>
                <td><a [routerLink]="['/sales', i.saleId]">{{ i.saleNo }}</a></td>
                <td>{{ i.seqNo }}</td>
                <td>{{ i.dueDate | day }} @if (i.daysLate) { <small class="late">{{ 'dashboard.daysLate' | transloco: { days: i.daysLate } }}</small> }</td>
                <td><b>{{ i.remaining | money }}</b></td>
                <td class="row-actions">
                  <span [matTooltip]="hasOlder(i) ? ('collections.olderFirst' | transloco) : ''">
                    <button mat-stroked-button [disabled]="hasOlder(i)" (click)="collect(i)">{{ 'payments.collect' | transloco }}</button>
                  </span>
                  @let sent = wasReminded(i);
                  <button mat-icon-button (click)="remind(i)" [class.sent]="sent"
                    [matTooltip]="(sent ? 'share.reminded' : 'share.remind') | transloco" [attr.aria-label]="'share.remind' | transloco">
                    <mat-icon>{{ sent ? 'mark_chat_read' : 'chat' }}</mat-icon>
                  </button>
                </td>
              </tr>
            } @empty {
              <tr><td colspan="8" class="empty">{{ 'dashboard.nothingDue' | transloco }}</td></tr>
            }
          </tbody>
        </table>
      </div>
    </mat-card>
  `,
  styles: `
    .late { color: var(--mat-sys-error); margin-inline-start: 6px; }
    .batch-bar { display: flex; align-items: center; gap: 8px; padding: 8px 12px; margin: 0 8px 8px; border-radius: 8px; background: var(--mat-sys-secondary-container); }
    tr.picked { background: color-mix(in srgb, var(--mat-sys-primary) 8%, transparent); }
    .row-actions { white-space: nowrap; }
    .row-actions .sent { color: #25d366; }
  `,
})
export class CollectionsPage {
  private readonly api = inject(ApiService);
  private readonly auth = inject(AuthService);
  private readonly whatsApp = inject(WhatsAppShare);
  /** Customers reminded from this page in this visit (only a visual tick: WhatsApp does not report back). */
  private readonly reminded = signal<ReadonlySet<string>>(new Set());
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(Notify);
  protected readonly items = signal<DueItem[]>([]);
  protected readonly search = new FormControl('', { nonNullable: true });
  private readonly query = toSignal(this.search.valueChanges.pipe(debounceTime(200)), { initialValue: '' });
  /** Matches phone (digits only, so spaces/+ don't matter), customer name or sale no. */
  protected readonly filtered = computed(() => {
    const q = this.query().trim().toLowerCase();
    if (!q) return this.items();
    const digits = q.replace(/\D/g, '');
    return this.items().filter(
      (i) =>
        (digits && (i.customerPhone ?? '').replace(/\D/g, '').includes(digits)) ||
        (i.customerName ?? '').toLowerCase().includes(q) ||
        (i.saleNo ?? '').toLowerCase().includes(q),
    );
  });
  protected readonly total = computed(() => this.filtered().reduce((s, i) => s + i.remaining, 0));
  protected readonly until = new FormControl(todayIso(), { nonNullable: true });
  protected readonly overdueOnly = new FormControl(false, { nonNullable: true });

  constructor() {
    this.load();
    merge(this.until.valueChanges, this.overdueOnly.valueChanges).subscribe(() => this.load());
  }

  /** Installments ticked for a batch collection: all of one customer. */
  private readonly selectedIds = signal<ReadonlySet<number>>(new Set());
  protected readonly selected = computed(() => this.items().filter((i) => this.selectedIds().has(i.installmentId)));
  protected readonly selectedTotal = computed(() => this.selected().reduce((s, i) => s + i.remaining, 0));
  protected readonly selectedCustomer = computed(() => this.selected()[0]?.customerName ?? '');

  isSelected(i: DueItem): boolean {
    return this.selectedIds().has(i.installmentId);
  }

  /** Open installments of the same customer that fell due before this one (same-day ones may go in any order). */
  private older(i: DueItem): DueItem[] {
    return this.items().filter((o) => o.customerId === i.customerId && o.dueDate < i.dueDate);
  }

  /** A customer pays oldest-first, so a row can only be collected on its own when nothing older is open. */
  hasOlder(i: DueItem): boolean {
    return this.older(i).length > 0;
  }

  /** Why the row can't be ticked (an i18n key under collections), or null. Unticking is always allowed. */
  selectBlock(i: DueItem): string | null {
    if (this.isSelected(i)) return null;
    const first = this.selected()[0];
    if (first && first.customerId !== i.customerId) return 'sameCustomer';
    return this.older(i).every((o) => this.isSelected(o)) ? null : 'olderFirst';
  }

  /** Ticking keeps the oldest-first order: unticking a row also unticks the customer's later rows. */
  toggle(i: DueItem): void {
    const next = new Set(this.selectedIds());
    if (next.has(i.installmentId)) {
      for (const o of this.items()) {
        if (o.customerId === i.customerId && o.dueDate >= i.dueDate) next.delete(o.installmentId);
      }
    } else {
      next.add(i.installmentId);
    }
    this.selectedIds.set(next);
  }

  clearSelection(): void {
    this.selectedIds.set(new Set());
  }

  /** One dialog for all ticked installments, grouped per contract (oldest-first allocation does the rest). */
  collectSelected(): void {
    const bySale = new Map<number, { saleId: number; saleNo: string; suggested: number }>();
    for (const i of this.selected()) {
      const line = bySale.get(i.saleId) ?? { saleId: i.saleId, saleNo: i.saleNo, suggested: 0 };
      line.suggested = Math.round((line.suggested + i.remaining) * 100) / 100;
      bySale.set(i.saleId, line);
    }
    openBatchCollect(this.dialog, { customerName: this.selectedCustomer(), lines: [...bySale.values()] }).subscribe((r) => {
      if (!r) return;
      this.notify.okWithAction('payments.batchSaved', 'payments.printReceipts', () => printReceipts(r.map((x) => x.id)));
      this.clearSelection();
      this.load();
    });
  }

  load(): void {
    this.api.due(this.until.value || null, this.overdueOnly.value).subscribe({
      next: (items) => {
        this.items.set(items);
        // Drop ticks for installments no longer listed (paid, or outside the new filter).
        const listed = new Set(items.map((i) => i.installmentId));
        this.selectedIds.set(new Set([...this.selectedIds()].filter((id) => listed.has(id))));
      },
      error: (e) => this.notify.error(e),
    });
  }

  collect(i: DueItem): void {
    openCollect(this.dialog, { saleId: i.saleId, saleNo: i.saleNo, customerName: i.customerName, suggested: i.remaining }).subscribe((r) => {
      if (!r) return;
      this.notify.okWithAction('payments.saved', 'payments.printReceipt', () => printReceipt(r.id));
      this.load();
    });
  }

  /** One WhatsApp message per customer with all of their installments in the current list (not only the filtered rows). */
  remind(i: DueItem): void {
    this.whatsApp.reminder(this.items(), i, this.auth.user()?.tenantName ?? '');
    this.reminded.set(new Set(this.reminded()).add(reminderKey(i)));
  }

  wasReminded(i: DueItem): boolean {
    return this.reminded().has(reminderKey(i));
  }
}

@Component({
  selector: 'app-payments-page',
  imports: [ReactiveFormsModule, RouterLink, MatCardModule, MatButtonModule, MatIconModule, MatFormFieldModule, MatInputModule, MatCheckboxModule, MatPaginatorModule, TranslocoPipe, MoneyPipe, DayPipe],
  template: `
    <div class="page-head"><h1>{{ 'nav.payments' | transloco }}</h1></div>
    <mat-card appearance="outlined">
      <div class="filters">
        <mat-form-field>
          <mat-label>{{ 'common.search' | transloco }}</mat-label>
          <input matInput [formControl]="search" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'common.from' | transloco }}</mat-label>
          <input matInput type="date" [formControl]="from" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'common.to' | transloco }}</mat-label>
          <input matInput type="date" [formControl]="to" />
        </mat-form-field>
        <mat-checkbox [formControl]="includeVoided">{{ 'payments.includeVoided' | transloco }}</mat-checkbox>
      </div>
      <div class="table-wrap">
        <table class="data">
          <thead><tr>
            <th>{{ 'payments.receiptNo' | transloco }}</th><th>{{ 'payments.date' | transloco }}</th><th>{{ 'sales.customer' | transloco }}</th>
            <th>{{ 'sales.saleNo' | transloco }}</th><th>{{ 'payments.type' | transloco }}</th><th>{{ 'payments.amount' | transloco }}</th><th></th>
          </tr></thead>
          <tbody>
            @for (p of page()?.items ?? []; track p.id) {
              <tr [class.voided]="p.isVoided">
                <td>{{ p.receiptNo }}</td><td>{{ p.paymentDate | day }}</td><td>{{ p.customerName ?? '—' }}</td>
                <td><a [routerLink]="['/sales', p.saleId]">{{ p.saleNo }}</a></td>
                <td>{{ 'enums.PaymentType.' + p.paymentType | transloco }}</td>
                <td>{{ p.amount | money }}</td>
                <td><button mat-icon-button (click)="print(p)" [attr.aria-label]="'payments.printReceipt' | transloco"><mat-icon>receipt_long</mat-icon></button></td>
              </tr>
            } @empty {
              <tr><td colspan="7" class="empty">{{ 'common.noData' | transloco }}</td></tr>
            }
          </tbody>
        </table>
      </div>
      <mat-paginator [length]="page()?.totalCount ?? 0" [pageSize]="20" [pageIndex]="pageIndex" (page)="paginate($event)" />
    </mat-card>
  `,
  styles: `.voided { opacity: 0.55; text-decoration: line-through; }`,
})
export class PaymentsPage {
  private readonly api = inject(ApiService);
  private readonly notify = inject(Notify);
  protected readonly page = signal<Paged<PaymentListItem> | null>(null);
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly from = new FormControl('', { nonNullable: true });
  protected readonly to = new FormControl('', { nonNullable: true });
  protected readonly includeVoided = new FormControl(false, { nonNullable: true });
  protected pageIndex = 0;

  constructor() {
    this.load();
    merge(this.search.valueChanges.pipe(debounceTime(300)), this.from.valueChanges, this.to.valueChanges, this.includeVoided.valueChanges).subscribe(() => {
      this.pageIndex = 0;
      this.load();
    });
  }

  load(): void {
    this.api
      .payments({ search: this.search.value, from: this.from.value, to: this.to.value, includeVoided: this.includeVoided.value || null, page: this.pageIndex + 1, pageSize: 20 })
      .subscribe({ next: (p) => this.page.set(p), error: (e) => this.notify.error(e) });
  }

  paginate(e: PageEvent): void {
    this.pageIndex = e.pageIndex;
    this.load();
  }

  print(p: PaymentListItem): void {
    printReceipt(p.id);
  }
}
