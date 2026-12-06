import { Component, DestroyRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoPipe } from '@jsverse/transloco';
import { filter, interval, switchMap } from 'rxjs';
import { ApiService } from '../../core/api/api.service';
import { ImportBatch, ImportType } from '../../core/api/models';
import { confirmDialog } from '../../shared/confirm-dialog';
import { DayPipe, Notify, saveBlob } from '../../shared/ui';

/** Excel import: template -> upload -> preview errors -> confirm -> (optional) roll back. */
@Component({
  selector: 'app-imports-page',
  imports: [ReactiveFormsModule, MatCardModule, MatButtonModule, MatIconModule, MatFormFieldModule, MatSelectModule, MatProgressBarModule, TranslocoPipe, DayPipe],
  template: `
    <div class="page-head"><h1>{{ 'nav.imports' | transloco }}</h1></div>
    <mat-card appearance="outlined">
      <p class="muted">{{ 'imports.hint' | transloco }}</p>
      <div class="row">
        <mat-form-field>
          <mat-label>{{ 'imports.type' | transloco }}</mat-label>
          <mat-select [formControl]="type">
            @for (t of types; track t) { <mat-option [value]="t">{{ 'enums.ImportType.' + t | transloco }}</mat-option> }
          </mat-select>
        </mat-form-field>
        <button mat-stroked-button (click)="template()"><mat-icon>download</mat-icon>{{ 'imports.template' | transloco }}</button>
        <button mat-flat-button [disabled]="busy()" (click)="file.click()"><mat-icon>upload_file</mat-icon>{{ 'imports.upload' | transloco }}</button>
        <input #file type="file" accept=".xlsx" hidden (change)="upload(file)" />
      </div>
      <p class="muted">{{ 'imports.typeHint.' + type.value | transloco }}</p>
      @if (busy()) { <mat-progress-bar mode="indeterminate" /> }
    </mat-card>

    @if (current(); as b) {
      <mat-card appearance="outlined">
        <mat-card-header>
          <mat-card-title>{{ b.fileName }} · {{ 'enums.ImportType.' + b.importType | transloco }}</mat-card-title>
          <mat-card-subtitle><span class="badge" [class]="'badge imp-' + b.status">{{ 'enums.ImportStatus.' + b.status | transloco }}</span></mat-card-subtitle>
        </mat-card-header>
        <mat-card-content>
          @if (b.status === 'Validating' || b.status === 'Committing') {
            <mat-progress-bar mode="indeterminate" /><p>{{ 'imports.working' | transloco }}</p>
          }
          @if (b.failureMessage) { <div class="banner error"><mat-icon>error</mat-icon>{{ b.failureMessage }}</div> }
          <div class="stats">
            <div class="stat"><span>{{ 'imports.rows' | transloco }}</span><b>{{ b.totalRows }}</b></div>
            <div class="stat"><span>{{ 'imports.valid' | transloco }}</span><b>{{ b.validRows }}</b></div>
            <div class="stat"><span>{{ 'imports.warnings' | transloco }}</span><b>{{ b.warningRows }}</b></div>
            <div class="stat" [class.accent]="b.errorRows > 0"><span>{{ 'imports.errors' | transloco }}</span><b>{{ b.errorRows }}</b></div>
          </div>
          @if (b.errors.length) {
            <div class="table-wrap">
              <table class="data">
                <thead><tr><th>{{ 'imports.row' | transloco }}</th><th>{{ 'imports.column' | transloco }}</th><th>{{ 'imports.message' | transloco }}</th></tr></thead>
                <tbody>
                  @for (e of b.errors; track $index) {
                    <tr [class.err]="e.severity === 'Error'"><td>{{ e.rowNumber }}</td><td>{{ e.columnName }}</td><td>{{ e.messageAr }}</td></tr>
                  }
                </tbody>
              </table>
            </div>
          }
        </mat-card-content>
        <mat-card-actions align="end">
          @if (b.canCommit) {
            <button mat-flat-button [disabled]="busy()" (click)="commit(b)"><mat-icon>check</mat-icon>{{ 'imports.commit' | transloco: { count: b.validRows } }}</button>
          }
          @if (b.canRollback) {
            <button mat-stroked-button [disabled]="busy()" (click)="rollback(b)"><mat-icon>undo</mat-icon>{{ 'imports.rollback' | transloco }}</button>
          }
        </mat-card-actions>
      </mat-card>
    }

    <mat-card appearance="outlined">
      <mat-card-header><mat-card-title>{{ 'imports.history' | transloco }}</mat-card-title></mat-card-header>
      <div class="table-wrap">
        <table class="data">
          <thead><tr><th>{{ 'sales.date' | transloco }}</th><th>{{ 'imports.type' | transloco }}</th><th>{{ 'imports.file' | transloco }}</th><th>{{ 'sales.status' | transloco }}</th><th>{{ 'imports.rows' | transloco }}</th><th></th></tr></thead>
          <tbody>
            @for (b of batches(); track b.id) {
              <tr>
                <td>{{ b.createdAt | day }}</td><td>{{ 'enums.ImportType.' + b.importType | transloco }}</td><td>{{ b.fileName }}</td>
                <td><span class="badge" [class]="'badge imp-' + b.status">{{ 'enums.ImportStatus.' + b.status | transloco }}</span></td>
                <td>{{ b.totalRows }}</td>
                <td><button mat-button (click)="open(b.id)">{{ 'common.open' | transloco }}</button></td>
              </tr>
            } @empty {
              <tr><td colspan="6" class="empty">{{ 'common.noData' | transloco }}</td></tr>
            }
          </tbody>
        </table>
      </div>
    </mat-card>
  `,
  styles: `.err td { color: var(--mat-sys-error); }`,
})
export class ImportsPage {
  private readonly api = inject(ApiService);
  private readonly dialog = inject(MatDialog);
  private readonly notify = inject(Notify);
  protected readonly types: ImportType[] = ['Products', 'Customers', 'LegacyContracts', 'Payments', 'OneRowContracts'];
  protected readonly type = new FormControl<ImportType>('Products', { nonNullable: true });
  protected readonly batches = signal<ImportBatch[]>([]);
  protected readonly current = signal<ImportBatch | null>(null);
  protected readonly busy = signal(false);

  constructor() {
    this.loadHistory();
    // Large files run in the background: poll the open batch until it settles.
    interval(3000)
      .pipe(
        filter(() => ['Validating', 'Committing'].includes(this.current()?.status ?? '')),
        switchMap(() => this.api.importBatch(this.current()!.id)),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe((b) => {
        this.current.set(b);
        if (!['Validating', 'Committing'].includes(b.status)) this.loadHistory();
      });
  }

  loadHistory(): void {
    this.api.imports().subscribe((b) => this.batches.set(b));
  }

  template(): void {
    this.api.importTemplate(this.type.value).subscribe({
      next: (blob) => saveBlob(blob, `dokkan-${this.type.value}.xlsx`),
      error: (e) => this.notify.error(e),
    });
  }

  upload(input: HTMLInputElement): void {
    const file = input.files?.item(0);
    input.value = '';
    if (!file) return;
    this.busy.set(true);
    this.api.uploadImport(this.type.value, file).subscribe({
      next: (b) => {
        this.current.set(b);
        this.busy.set(false);
        this.loadHistory();
      },
      error: (e) => {
        this.notify.error(e);
        this.busy.set(false);
      },
    });
  }

  open(id: number): void {
    this.api.importBatch(id).subscribe((b) => this.current.set(b));
  }

  commit(b: ImportBatch): void {
    confirmDialog(this.dialog, { title: 'imports.commitTitle', message: 'imports.commitMessage' }).subscribe((ok) => {
      if (!ok) return;
      this.busy.set(true);
      this.api.commitImport(b.id).subscribe({
        next: (x) => {
          this.current.set(x);
          this.busy.set(false);
          this.loadHistory();
          if (x.status === 'Committed') this.notify.ok('imports.committed');
        },
        error: (e) => {
          this.notify.error(e);
          this.busy.set(false);
          this.open(b.id);
        },
      });
    });
  }

  rollback(b: ImportBatch): void {
    confirmDialog(this.dialog, { title: 'imports.rollbackTitle', message: 'imports.rollbackMessage', danger: true, confirmLabel: 'imports.rollback' }).subscribe((ok) => {
      if (!ok) return;
      this.api.rollbackImport(b.id).subscribe({
        next: (x) => {
          this.current.set(x);
          this.loadHistory();
        },
        error: (e) => this.notify.error(e),
      });
    });
  }
}
