import { Component, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatChipsModule } from '@angular/material/chips';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoPipe } from '@jsverse/transloco';
import { debounceTime } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import { Category, Paged, Product } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { FeatureCodes, FeatureFlagsService } from '../../core/features/feature-flags.service';
import { confirmDialog } from '../../shared/confirm-dialog';
import { MoneyPipe, Notify } from '../../shared/ui';
import { ProductDialog, ProductDialogData } from './product-dialog';

@Component({
  selector: 'app-products-page',
  imports: [
    ReactiveFormsModule, MatCardModule, MatButtonModule, MatIconModule, MatFormFieldModule, MatInputModule, MatSelectModule,
    MatCheckboxModule, MatChipsModule, MatPaginatorModule, TranslocoPipe, MoneyPipe,
  ],
  template: `
    <div class="page-head">
      <h1>{{ 'nav.products' | transloco }}</h1>
      <span class="spacer"></span>
      <button mat-flat-button (click)="edit(null)"><mat-icon>add</mat-icon>{{ 'products.new' | transloco }}</button>
    </div>

    <mat-card appearance="outlined">
      <div class="filters">
        <mat-form-field>
          <mat-label>{{ 'common.search' | transloco }}</mat-label>
          <input matInput [formControl]="search" />
          <mat-icon matSuffix>search</mat-icon>
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'products.category' | transloco }}</mat-label>
          <mat-select [formControl]="category">
            <mat-option [value]="null">{{ 'common.all' | transloco }}</mat-option>
            @for (c of categories(); track c.id) {
              <mat-option [value]="c.id">{{ c.name }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
        @if (inventoryOn()) {
          <mat-checkbox [formControl]="lowOnly">{{ 'products.lowOnly' | transloco }}</mat-checkbox>
        }
      </div>

      <div class="table-wrap">
        <table class="data">
          <thead>
            <tr>
              <th></th>
              <th>{{ 'products.sku' | transloco }}</th>
              <th>{{ 'products.name' | transloco }}</th>
              <th>{{ 'products.category' | transloco }}</th>
              <th>{{ 'products.sellingPrice' | transloco }}</th>
              @if (auth.isOwner()) {
                <th>{{ 'products.costPrice' | transloco }}</th>
              }
              @if (inventoryOn()) {
                <th>{{ 'products.onHand' | transloco }}</th>
              }
              <th></th>
            </tr>
          </thead>
          <tbody>
            @for (p of page()?.items ?? []; track p.id) {
              <tr [class.inactive]="!p.isActive">
                <td>
                  @if (p.imageUrl) {
                    <img class="thumb" [src]="p.imageUrl" alt="" />
                  }
                </td>
                <td dir="ltr">{{ p.sku }}</td>
                <td>{{ p.name }}</td>
                <td>{{ p.categoryName }}</td>
                <td>{{ p.sellingPrice | money }}</td>
                @if (auth.isOwner()) {
                  <td>{{ p.costPrice | money }}</td>
                }
                @if (inventoryOn()) {
                  <td>
                    <span [class.low]="p.quantityOnHand <= p.reorderLevel">{{ p.quantityOnHand }}</span>
                  </td>
                }
                <td class="actions">
                  <button mat-icon-button (click)="edit(p)" [attr.aria-label]="'common.edit' | transloco"><mat-icon>edit</mat-icon></button>
                  @if (auth.isOwner()) {
                    <button mat-icon-button (click)="remove(p)" [attr.aria-label]="'common.delete' | transloco"><mat-icon>delete</mat-icon></button>
                  }
                </td>
              </tr>
            } @empty {
              <tr><td colspan="8" class="empty">{{ 'common.noData' | transloco }}</td></tr>
            }
          </tbody>
        </table>
      </div>
      <mat-paginator [length]="page()?.totalCount ?? 0" [pageSize]="pageSize" [pageIndex]="pageIndex" (page)="paginate($event)" />
    </mat-card>

    <mat-card appearance="outlined">
      <mat-card-header><mat-card-title>{{ 'products.categories' | transloco }}</mat-card-title></mat-card-header>
      <mat-card-content>
        <mat-chip-set>
          @for (c of categories(); track c.id) {
            <mat-chip (removed)="removeCategory(c)" [removable]="auth.isOwner()">
              {{ c.name }}
              @if (auth.isOwner()) {
                <button matChipRemove [attr.aria-label]="'common.delete' | transloco"><mat-icon>cancel</mat-icon></button>
              }
            </mat-chip>
          }
        </mat-chip-set>
        <div class="row">
          <mat-form-field>
            <mat-label>{{ 'products.newCategory' | transloco }}</mat-label>
            <input matInput [formControl]="newCategory" (keydown.enter)="addCategory()" />
          </mat-form-field>
          <button mat-stroked-button (click)="addCategory()" [disabled]="!newCategory.value.trim()">{{ 'common.add' | transloco }}</button>
        </div>
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .thumb { width: 40px; height: 40px; object-fit: cover; border-radius: 6px; }
    .low { color: var(--mat-sys-error); font-weight: 700; }
    .inactive { opacity: 0.55; }
  `,
})
export class ProductsPage {
  protected readonly auth = inject(AuthService);
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(Notify);
  private readonly features = inject(FeatureFlagsService);

  protected readonly page = signal<Paged<Product> | null>(null);
  protected readonly categories = signal<Category[]>([]);
  protected readonly inventoryOn = () => this.features.isEnabled(FeatureCodes.Inventory);
  protected readonly search = new FormControl('', { nonNullable: true });
  protected readonly category = new FormControl<number | null>(null);
  protected readonly lowOnly = new FormControl(false, { nonNullable: true });
  protected readonly newCategory = new FormControl('', { nonNullable: true });
  protected pageIndex = 0;
  protected readonly pageSize = 20;

  constructor() {
    this.load();
    this.loadCategories();
    this.search.valueChanges.pipe(debounceTime(300)).subscribe(() => this.reset());
    this.category.valueChanges.subscribe(() => this.reset());
    this.lowOnly.valueChanges.subscribe(() => this.reset());
  }

  private reset(): void {
    this.pageIndex = 0;
    this.load();
  }

  load(): void {
    this.api
      .products({ search: this.search.value, categoryId: this.category.value, lowStockOnly: this.lowOnly.value || null, page: this.pageIndex + 1, pageSize: this.pageSize })
      .subscribe({ next: (p) => this.page.set(p), error: (e) => this.notify.error(e) });
  }

  loadCategories(): void {
    this.api.categories().subscribe((c) => this.categories.set(c));
  }

  paginate(e: PageEvent): void {
    this.pageIndex = e.pageIndex;
    this.load();
  }

  edit(product: Product | null): void {
    this.dialog
      .open<ProductDialog, ProductDialogData, Product>(ProductDialog, { data: { product, categories: this.categories() }, width: '640px' })
      .afterClosed()
      .subscribe((saved) => {
        if (saved) {
          this.notify.ok('common.saved');
          this.load();
        }
      });
  }

  remove(p: Product): void {
    confirmDialog(this.dialog, { title: 'products.deleteTitle', message: p.name, danger: true, confirmLabel: 'common.delete' }).subscribe((ok) => {
      if (ok) this.api.deleteProduct(p.id).subscribe({ next: () => this.load(), error: (e) => this.notify.error(e) });
    });
  }

  addCategory(): void {
    const name = this.newCategory.value.trim();
    if (!name) return;
    this.api.saveCategory(name).subscribe({
      next: () => {
        this.newCategory.setValue('');
        this.loadCategories();
      },
      error: (e) => this.notify.error(e),
    });
  }

  removeCategory(c: Category): void {
    this.api.deleteCategory(c.id).subscribe({ next: () => this.loadCategories(), error: (e) => this.notify.error(e) });
  }
}
