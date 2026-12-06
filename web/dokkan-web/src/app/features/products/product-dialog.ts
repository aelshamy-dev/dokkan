import { Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoPipe } from '@jsverse/transloco';
import { ApiService } from '../../core/api/api.service';
import { Category, Product } from '../../core/api/models';
import { AuthService } from '../../core/auth/auth.service';
import { Notify } from '../../shared/ui';

export interface ProductDialogData {
  product: Product | null;
  categories: Category[];
}

/** Create / edit a product. Cost price is shown to the Owner only; opening stock only on create. */
@Component({
  selector: 'app-product-dialog',
  imports: [ReactiveFormsModule, MatDialogModule, MatButtonModule, MatFormFieldModule, MatInputModule, MatSelectModule, MatCheckboxModule, MatIconModule, TranslocoPipe],
  template: `
    <h2 mat-dialog-title>{{ (data.product ? 'products.edit' : 'products.new') | transloco }}</h2>
    <mat-dialog-content>
      <form [formGroup]="form" class="grid">
        <mat-form-field>
          <mat-label>{{ 'products.sku' | transloco }}</mat-label>
          <input matInput formControlName="sku" dir="ltr" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'products.name' | transloco }}</mat-label>
          <input matInput formControlName="name" />
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'products.category' | transloco }}</mat-label>
          <mat-select formControlName="categoryId">
            <mat-option [value]="null">—</mat-option>
            @for (c of data.categories; track c.id) {
              <mat-option [value]="c.id">{{ c.name }}</mat-option>
            }
          </mat-select>
        </mat-form-field>
        <mat-form-field>
          <mat-label>{{ 'products.sellingPrice' | transloco }}</mat-label>
          <input matInput type="number" min="0" formControlName="sellingPrice" />
          <span matTextSuffix>{{ 'common.egp' | transloco }}</span>
        </mat-form-field>
        @if (auth.isOwner()) {
          <mat-form-field>
            <mat-label>{{ 'products.costPrice' | transloco }}</mat-label>
            <input matInput type="number" min="0" formControlName="costPrice" />
            <span matTextSuffix>{{ 'common.egp' | transloco }}</span>
          </mat-form-field>
        }
        <mat-form-field>
          <mat-label>{{ 'products.reorderLevel' | transloco }}</mat-label>
          <input matInput type="number" min="0" formControlName="reorderLevel" />
        </mat-form-field>
        @if (!data.product) {
          <mat-form-field>
            <mat-label>{{ 'products.openingQuantity' | transloco }}</mat-label>
            <input matInput type="number" min="0" formControlName="openingQuantity" />
          </mat-form-field>
        }
        <mat-checkbox formControlName="isActive">{{ 'products.active' | transloco }}</mat-checkbox>
      </form>
      <div class="row">
        <button mat-stroked-button type="button" (click)="file.click()"><mat-icon>image</mat-icon>{{ 'products.image' | transloco }}</button>
        <span class="muted">{{ image()?.name }}</span>
        <input #file type="file" accept=".jpg,.jpeg,.png,.webp" hidden (change)="pickImage(file.files)" />
      </div>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'common.cancel' | transloco }}</button>
      <button mat-flat-button [disabled]="form.invalid || busy()" (click)="save()">{{ 'common.save' | transloco }}</button>
    </mat-dialog-actions>
  `,
})
export class ProductDialog {
  protected readonly data = inject<ProductDialogData>(MAT_DIALOG_DATA);
  protected readonly auth = inject(AuthService);
  private readonly ref = inject(MatDialogRef<ProductDialog, Product>);
  private readonly api = inject(ApiService);
  private readonly notify = inject(Notify);
  protected readonly busy = signal(false);
  protected readonly image = signal<File | null>(null);

  protected readonly form = inject(NonNullableFormBuilder).group({
    sku: [this.data.product?.sku ?? '', [Validators.required, Validators.maxLength(50)]],
    name: [this.data.product?.name ?? '', [Validators.required, Validators.maxLength(200)]],
    categoryId: [this.data.product?.categoryId ?? (null as number | null)],
    sellingPrice: [this.data.product?.sellingPrice ?? 0, [Validators.required, Validators.min(0)]],
    costPrice: [this.data.product?.costPrice ?? 0, [Validators.min(0)]],
    reorderLevel: [this.data.product?.reorderLevel ?? 0, [Validators.min(0)]],
    openingQuantity: [0, [Validators.min(0)]],
    isActive: [this.data.product?.isActive ?? true],
  });

  pickImage(files: FileList | null): void {
    this.image.set(files?.item(0) ?? null);
  }

  save(): void {
    const v = this.form.getRawValue();
    this.busy.set(true);
    const body = {
      ...v,
      sellingPrice: Number(v.sellingPrice),
      costPrice: this.auth.isOwner() ? Number(v.costPrice) : null,
      reorderLevel: Number(v.reorderLevel) || 0,
      openingQuantity: this.data.product ? null : Number(v.openingQuantity) || null,
    };
    this.api.saveProduct(body, this.data.product?.id).subscribe({
      next: (product) => {
        const file = this.image();
        if (!file) {
          this.ref.close(product);
          return;
        }
        this.api.uploadProductImage(product.id, file).subscribe({
          next: (p) => this.ref.close(p),
          error: (e) => {
            this.notify.error(e);
            this.ref.close(product);
          },
        });
      },
      error: (e) => {
        this.notify.error(e);
        this.busy.set(false);
      },
    });
  }
}
