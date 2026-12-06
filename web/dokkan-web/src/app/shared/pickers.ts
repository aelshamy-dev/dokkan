import { Component, inject, input, model, output } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatAutocompleteModule, MatAutocompleteSelectedEvent } from '@angular/material/autocomplete';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { TranslocoPipe } from '@jsverse/transloco';
import { catchError, debounceTime, distinctUntilChanged, map, of, startWith, switchMap } from 'rxjs';
import { ApiService } from '../core/api/api.service';
import { CustomerListItem, Product } from '../core/api/models';
import { MoneyPipe } from './ui';

/** Search-as-you-type customer picker (name, phone or national ID). */
@Component({
  selector: 'app-customer-picker',
  imports: [ReactiveFormsModule, MatAutocompleteModule, MatFormFieldModule, MatInputModule, MatIconModule, MatButtonModule, TranslocoPipe, MoneyPipe],
  template: `
    <mat-form-field class="full">
      <mat-label>{{ label() | transloco }}</mat-label>
      <input matInput [formControl]="search" [matAutocomplete]="auto" />
      @if (selected()) {
        <button matSuffix mat-icon-button type="button" (click)="clear()" [attr.aria-label]="'common.clear' | transloco"><mat-icon>close</mat-icon></button>
      } @else {
        <mat-icon matSuffix>search</mat-icon>
      }
      <mat-autocomplete #auto="matAutocomplete" [displayWith]="display" (optionSelected)="pick($event)">
        @for (c of options(); track c.id) {
          <mat-option [value]="c">
            {{ c.fullName }} · <span dir="ltr">{{ c.phone }}</span>
            @if (c.outstanding) {
              <small class="muted"> · {{ 'customers.outstanding' | transloco }} {{ c.outstanding | money }}</small>
            }
          </mat-option>
        }
      </mat-autocomplete>
    </mat-form-field>
  `,
})
export class CustomerPicker {
  private readonly api = inject(ApiService);
  readonly label = input('sales.customer');
  readonly selected = model<CustomerListItem | null>(null);

  protected readonly search = new FormControl<string | CustomerListItem>('', { nonNullable: true });
  protected readonly options = toSignal(
    this.search.valueChanges.pipe(
      startWith(''),
      debounceTime(250),
      map((v) => (typeof v === 'string' ? v : v.fullName)),
      distinctUntilChanged(),
      switchMap((s) => this.api.customers({ search: s, pageSize: 10 }).pipe(map((r) => r.items), catchError(() => of([])))),
    ),
    { initialValue: [] },
  );

  constructor() {
    toObservable(this.selected).subscribe((c) => {
      if (c && this.search.value !== c) this.search.setValue(c, { emitEvent: false });
    });
  }

  protected display = (c: CustomerListItem | string | null): string => (c && typeof c !== 'string' ? c.fullName : (c ?? ''));

  pick(event: MatAutocompleteSelectedEvent): void {
    this.selected.set(event.option.value as CustomerListItem);
  }

  clear(): void {
    this.selected.set(null);
    this.search.setValue('');
  }
}

/** Product picker (active products only). Emits the chosen product and clears itself. */
@Component({
  selector: 'app-product-picker',
  imports: [ReactiveFormsModule, MatAutocompleteModule, MatFormFieldModule, MatInputModule, MatIconModule, TranslocoPipe, MoneyPipe],
  template: `
    <mat-form-field class="full">
      <mat-label>{{ label() | transloco }}</mat-label>
      <input matInput [formControl]="search" [matAutocomplete]="auto" />
      <mat-icon matSuffix>qr_code_scanner</mat-icon>
      <mat-autocomplete #auto="matAutocomplete" (optionSelected)="pick($event)">
        @for (p of options(); track p.id) {
          <mat-option [value]="p">
            {{ p.name }} · <small dir="ltr">{{ p.sku }}</small> · {{ p.sellingPrice | money }}
            <small class="muted"> · {{ 'products.onHand' | transloco }} {{ p.quantityOnHand }}</small>
          </mat-option>
        }
      </mat-autocomplete>
    </mat-form-field>
  `,
})
export class ProductPicker {
  private readonly api = inject(ApiService);
  readonly label = input('sales.addProduct');
  readonly picked = output<Product>();

  protected readonly search = new FormControl<string | Product>('', { nonNullable: true });
  protected readonly options = toSignal(
    this.search.valueChanges.pipe(
      startWith(''),
      debounceTime(250),
      map((v) => (typeof v === 'string' ? v : '')),
      distinctUntilChanged(),
      switchMap((s) => this.api.products({ search: s, isActive: true, pageSize: 10 }).pipe(map((r) => r.items), catchError(() => of([])))),
    ),
    { initialValue: [] },
  );

  pick(event: MatAutocompleteSelectedEvent): void {
    this.picked.emit(event.option.value as Product);
    this.search.setValue('');
  }
}
