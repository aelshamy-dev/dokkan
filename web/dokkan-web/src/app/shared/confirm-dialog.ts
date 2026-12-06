import { Component, inject } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialog, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { TranslocoPipe } from '@jsverse/transloco';
import { Observable } from 'rxjs';

export interface ConfirmData {
  title: string;
  message?: string;
  /** Asks for a reason (required) and returns it instead of `true`. */
  reasonLabel?: string;
  confirmLabel?: string;
  danger?: boolean;
}

/** Yes/no confirmation, optionally asking for a reason. Strings are translation keys or plain text. */
@Component({
  selector: 'app-confirm-dialog',
  imports: [ReactiveFormsModule, MatDialogModule, MatButtonModule, MatFormFieldModule, MatInputModule, TranslocoPipe],
  template: `
    <h2 mat-dialog-title>{{ data.title | transloco }}</h2>
    <mat-dialog-content>
      @if (data.message) {
        <p class="pre">{{ data.message | transloco }}</p>
      }
      @if (data.reasonLabel) {
        <mat-form-field class="full">
          <mat-label>{{ data.reasonLabel | transloco }}</mat-label>
          <textarea matInput [formControl]="reason" rows="3"></textarea>
        </mat-form-field>
      }
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'common.cancel' | transloco }}</button>
      <button mat-flat-button [class.danger]="data.danger" [disabled]="data.reasonLabel && reason.invalid" (click)="confirm()">
        {{ (data.confirmLabel ?? 'common.confirm') | transloco }}
      </button>
    </mat-dialog-actions>
  `,
})
export class ConfirmDialog {
  protected readonly data = inject<ConfirmData>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<ConfirmDialog, string | boolean>);
  protected readonly reason = new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(500)] });

  confirm(): void {
    this.ref.close(this.data.reasonLabel ? this.reason.value.trim() : true);
  }
}

/** Opens the confirm dialog; emits `true` (or the reason) when confirmed, `undefined` when cancelled. */
export function confirmDialog(dialog: MatDialog, data: ConfirmData): Observable<string | boolean | undefined> {
  return dialog.open<ConfirmDialog, ConfirmData, string | boolean>(ConfirmDialog, { data, width: '440px' }).afterClosed();
}
