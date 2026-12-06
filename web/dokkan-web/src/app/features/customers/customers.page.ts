import { Component, inject, input, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { Router, RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { debounceTime } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import { Customer, CustomerListItem, Paged, SaleListItem } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { confirmDialog } from '../../shared/confirm-dialog';
import { DayPipe, MoneyPipe, Notify } from '../../shared/ui';
import { openCustomerDialog } from './customer-dialog';

@Component({
  selector: 'app-customers-page',
  imports: [ReactiveFormsModule, MatCardModule, MatButtonModule, MatIconModule, MatFormFieldModule, MatInputModule, MatCheckboxModule, MatPaginatorModule, TranslocoPipe, MoneyPipe],
  template: `
    <div class="page-head">
      <h1>{{ 'nav.customers' | transloco }}</h1>
      <span class="spacer"></span>
      <button mat-flat-button (click)="add()"><mat-icon>person_add</mat-icon>{{ 'customers.new' | transloco }}</button>
    </div>
    <mat-card appearance="outlined">
      <div class="filters">
        <mat-form-field>
          <mat-label>{{ 'customers.searchHint' | transloco }}</mat-label>
          <input matInput [formControl]="search" />
          <mat-icon matSuffix>search</mat-icon>
        </mat-form-field>
        <mat-checkbox [formControl]="activeOnly">{{ 'customers.activeOnly' | transloco }}</mat-checkbox>
      </div>
      <div class="table-wrap">
        <table class="data">
          <thead>
            <tr>
              <th>{{ 'customers.fullName' | transloco }}</th>
              <th>{{ 'customers.phone' | transloco }}</th>
              <th>{{ 'customers.nationalId' | transloco }}</th>
              <th>{{ 'customers.activeContracts' | transloco }}</th>
              <th>{{ 'customers.outstanding' | transloco }}</th>
            </tr>
          </thead>
          <tbody>
            @for (c of page()?.items ?? []; track c.id) {
              <tr class="clickable" (click)="open(c)">
                <td>{{ c.fullName }}</td>
                <td dir="ltr">{{ c.phone }}</td>
                <td dir="ltr">{{ c.nationalId }}</td>
                <td>{{ c.activeContracts }}</td>
                <td>{{ c.outstanding | money }}</td>
              </tr>
            } @empty {
              <tr><td colspan="5" class="empty">{{ 'common.noData' | transloco }}</td></tr>
            }
          </tbody>
        </table>
      </div>
      <mat-paginator [length]="page()?.totalCount ?? 0" [pageSize]="20" [pageIndex]="pageIndex" (page)="paginate($event)" />
    </mat-card>
  `,
})
export class CustomersPage {
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(Notify);
  private readonly router = inject(Router);
  protected readonly page = signal<Paged<CustomerListItem> | null>(null);
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly activeOnly = new FormControl(false, { nonNullable: true });
  protected pageIndex = 0;

  constructor() {
    this.load();
    this.search.valueChanges.pipe(debounceTime(300)).subscribe(() => ((this.pageIndex = 0), this.load()));
    this.activeOnly.valueChanges.subscribe(() => ((this.pageIndex = 0), this.load()));
  }

  load(): void {
    this.api
      .customers({ search: this.search.value, activeOnly: this.activeOnly.value || null, page: this.pageIndex + 1, pageSize: 20 })
      .subscribe({ next: (p) => this.page.set(p), error: (e) => this.notify.error(e) });
  }

  paginate(e: PageEvent): void {
    this.pageIndex = e.pageIndex;
    this.load();
  }

  open(c: CustomerListItem): void {
    void this.router.navigate(['/customers', c.id]);
  }

  add(): void {
    openCustomerDialog(this.dialog, null).subscribe((c) => {
      if (c) void this.router.navigate(['/customers', c.id]);
    });
  }
}

@Component({
  selector: 'app-customer-detail-page',
  imports: [RouterLink, MatCardModule, MatButtonModule, MatIconModule, TranslocoPipe, MoneyPipe, DayPipe],
  template: `
    @if (customer(); as c) {
      <div class="page-head">
        <h1>{{ c.fullName }}</h1>
        <span class="spacer"></span>
        <a mat-flat-button [routerLink]="['/sales/new']" [queryParams]="{ customerId: c.id }"><mat-icon>add_shopping_cart</mat-icon>{{ 'sales.new' | transloco }}</a>
        <a mat-stroked-button [routerLink]="['/sales/legacy']" [queryParams]="{ customerId: c.id }">{{ 'nav.legacy' | transloco }}</a>
        <button mat-stroked-button (click)="edit(c)"><mat-icon>edit</mat-icon>{{ 'common.edit' | transloco }}</button>
        @if (auth.isOwner()) {
          <button mat-icon-button (click)="remove(c)" [attr.aria-label]="'common.delete' | transloco"><mat-icon>delete</mat-icon></button>
        }
      </div>
      <mat-card appearance="outlined">
        <dl class="info">
          <dt>{{ 'customers.phone' | transloco }}</dt><dd><span dir="ltr">{{ c.phone }}</span>@if (c.phone2) { / <span dir="ltr">{{ c.phone2 }}</span>}</dd>
          <dt>{{ 'customers.nationalId' | transloco }}</dt><dd><span dir="ltr">{{ c.nationalId ?? '—' }}</span></dd>
          <dt>{{ 'customers.address' | transloco }}</dt><dd>{{ c.address ?? '—' }}</dd>
          @if (c.notes) {
            <dt>{{ 'common.notes' | transloco }}</dt><dd>{{ c.notes }}</dd>
          }
          @if (c.guarantor; as g) {
            <dt>{{ 'customers.guarantor' | transloco }}</dt>
            <dd>{{ g.fullName }} · <span dir="ltr">{{ g.phone }}</span> · {{ g.relation }} · <span dir="ltr">{{ g.nationalId }}</span></dd>
          }
        </dl>
      </mat-card>
      <mat-card appearance="outlined">
        <mat-card-header><mat-card-title>{{ 'customers.contracts' | transloco }}</mat-card-title></mat-card-header>
        <div class="table-wrap">
          <table class="data">
            <thead>
              <tr>
                <th>{{ 'sales.saleNo' | transloco }}</th>
                <th>{{ 'sales.date' | transloco }}</th>
                <th>{{ 'sales.type' | transloco }}</th>
                <th>{{ 'sales.status' | transloco }}</th>
                <th>{{ 'sales.totalPayable' | transloco }}</th>
                <th>{{ 'sales.outstanding' | transloco }}</th>
              </tr>
            </thead>
            <tbody>
              @for (s of sales(); track s.id) {
                <tr>
                  <td><a [routerLink]="['/sales', s.id]">{{ s.saleNo }}</a></td>
                  <td>{{ s.saleDate | day }}</td>
                  <td>{{ 'enums.SaleType.' + s.saleType | transloco }}{{ s.isLegacy ? ' · ' + ('sales.legacy' | transloco) : '' }}</td>
                  <td><span class="badge" [class]="'badge s-' + s.status">{{ 'enums.SaleStatus.' + s.status | transloco }}</span></td>
                  <td>{{ s.totalPayable | money }}</td>
                  <td>{{ s.outstanding | money }}</td>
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
})
export class CustomerDetailPage {
  readonly id = input.required<string>();
  protected readonly auth = inject(AuthService);
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(Notify);
  private readonly router = inject(Router);
  protected readonly customer = signal<Customer | null>(null);
  protected readonly sales = signal<SaleListItem[]>([]);

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    const id = Number(this.id());
    this.api.customer(id).subscribe({ next: (c) => this.customer.set(c), error: (e) => this.notify.error(e) });
    this.api.sales({ customerId: id, pageSize: 100 }).subscribe((p) => this.sales.set(p.items));
  }

  edit(c: Customer): void {
    openCustomerDialog(this.dialog, c).subscribe((saved) => saved && this.customer.set(saved));
  }

  remove(c: Customer): void {
    confirmDialog(this.dialog, { title: 'customers.deleteTitle', message: c.fullName, danger: true, confirmLabel: 'common.delete' }).subscribe((ok) => {
      if (ok) this.api.deleteCustomer(c.id).subscribe({ next: () => void this.router.navigate(['/customers']), error: (e) => this.notify.error(e) });
    });
  }
}
