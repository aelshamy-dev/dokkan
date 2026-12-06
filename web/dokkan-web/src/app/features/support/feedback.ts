import { Component, inject, input, output, signal } from '@angular/core';
import { FormControl, NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCardModule } from '@angular/material/card';
import { MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { TranslocoPipe } from '@jsverse/transloco';
import { ApiService } from '../../core/api/api.service';
import { Feedback, FeedbackType } from '../../core/api/models';
import { DayPipe, Notify } from '../../shared/ui';

/** The in-app "complaint or suggestion" button opens this. */
@Component({
  selector: 'app-feedback-dialog',
  imports: [ReactiveFormsModule, MatDialogModule, MatButtonModule, MatButtonToggleModule, MatFormFieldModule, MatInputModule, MatIconModule, TranslocoPipe],
  template: `
    <h2 mat-dialog-title>{{ 'feedback.title' | transloco }}</h2>
    <mat-dialog-content>
      <form [formGroup]="form" class="col">
        <mat-button-toggle-group formControlName="type">
          <mat-button-toggle value="Complaint">{{ 'enums.FeedbackType.Complaint' | transloco }}</mat-button-toggle>
          <mat-button-toggle value="Suggestion">{{ 'enums.FeedbackType.Suggestion' | transloco }}</mat-button-toggle>
        </mat-button-toggle-group>
        <mat-form-field>
          <mat-label>{{ 'feedback.description' | transloco }}</mat-label>
          <textarea matInput rows="5" formControlName="description"></textarea>
        </mat-form-field>
      </form>
      <div class="row">
        <button mat-stroked-button type="button" (click)="file.click()"><mat-icon>image</mat-icon>{{ 'feedback.image' | transloco }}</button>
        <span class="muted">{{ image()?.name }}</span>
        <input #file type="file" accept=".jpg,.jpeg,.png,.webp" hidden (change)="image.set(file.files?.item(0) ?? null)" />
      </div>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button mat-dialog-close>{{ 'common.cancel' | transloco }}</button>
      <button mat-flat-button [disabled]="form.invalid || busy()" (click)="send()">{{ 'feedback.send' | transloco }}</button>
    </mat-dialog-actions>
  `,
})
export class FeedbackDialog {
  private readonly api = inject(ApiService);
  private readonly notify = inject(Notify);
  private readonly ref = inject(MatDialogRef<FeedbackDialog>);
  protected readonly busy = signal(false);
  protected readonly image = signal<File | null>(null);
  protected readonly form = inject(NonNullableFormBuilder).group({
    type: ['Complaint' as FeedbackType],
    description: ['', [Validators.required, Validators.maxLength(4000)]],
  });

  send(): void {
    const v = this.form.getRawValue();
    this.busy.set(true);
    this.api.sendFeedback(v.type, v.description, this.image()).subscribe({
      next: () => {
        this.notify.ok('feedback.sent');
        this.ref.close(true);
      },
      error: (e) => {
        this.notify.error(e);
        this.busy.set(false);
      },
    });
  }
}

/** One feedback item with its replies and a reply box (merchant or admin). */
@Component({
  selector: 'app-feedback-thread',
  imports: [ReactiveFormsModule, MatCardModule, MatButtonModule, MatFormFieldModule, MatInputModule, MatIconModule, TranslocoPipe, DayPipe],
  template: `
    @let f = item();
    <mat-card appearance="outlined">
      <mat-card-header>
        <mat-card-title>{{ 'enums.FeedbackType.' + f.type | transloco }} #{{ f.id }} @if (f.tenantName && admin()) { · {{ f.tenantName }} }</mat-card-title>
        <mat-card-subtitle><span class="badge" [class]="'badge fb-' + f.status">{{ 'enums.FeedbackStatus.' + f.status | transloco }}</span> {{ f.createdAt | day }}</mat-card-subtitle>
      </mat-card-header>
      <mat-card-content>
        <p class="pre">{{ f.description }}</p>
        @if (f.hasImage) {
          @if (imageUrl()) { <img class="shot" [src]="imageUrl()" alt="" /> } @else { <button mat-button (click)="loadImage()"><mat-icon>image</mat-icon>{{ 'feedback.showImage' | transloco }}</button> }
        }
        @for (r of f.replies; track r.id) {
          <div class="reply" [class.admin]="r.isFromAdmin">
            <small>{{ (r.isFromAdmin ? 'feedback.support' : 'feedback.you') | transloco }} · {{ r.createdAt | day }}</small>
            <p class="pre">{{ r.body }}</p>
          </div>
        }
        <div class="row">
          <mat-form-field class="grow"><mat-label>{{ 'feedback.reply' | transloco }}</mat-label><textarea matInput rows="2" [formControl]="reply"></textarea></mat-form-field>
          <button mat-stroked-button [disabled]="!reply.value.trim()" (click)="send()">{{ 'feedback.send' | transloco }}</button>
        </div>
        <ng-content />
      </mat-card-content>
    </mat-card>
  `,
  styles: `
    .reply { border-inline-start: 3px solid var(--mat-sys-outline-variant); padding-inline-start: 10px; margin: 8px 0; }
    .reply.admin { border-color: var(--mat-sys-primary); }
    .shot { max-width: 100%; max-height: 320px; border-radius: 8px; }
    .grow { flex: 1; }
  `,
})
export class FeedbackThread {
  readonly item = input.required<Feedback>();
  readonly admin = input(false);
  readonly changed = output<Feedback>();
  private readonly api = inject(ApiService);
  private readonly notify = inject(Notify);
  protected readonly reply = new FormControl('', { nonNullable: true });
  protected readonly imageUrl = signal<string | null>(null);

  send(): void {
    const body = this.reply.value.trim();
    const call = this.admin() ? this.api.adminReply(this.item().id, body) : this.api.replyFeedback(this.item().id, body);
    call.subscribe({
      next: (f) => {
        this.reply.setValue('');
        this.changed.emit(f);
      },
      error: (e) => this.notify.error(e),
    });
  }

  loadImage(): void {
    this.api.feedbackImage(this.item().id, this.admin()).subscribe((blob) => this.imageUrl.set(URL.createObjectURL(blob)));
  }
}

@Component({
  selector: 'app-my-feedback-page',
  imports: [MatButtonModule, MatIconModule, TranslocoPipe, FeedbackThread],
  template: `
    <div class="page-head">
      <h1>{{ 'nav.feedback' | transloco }}</h1>
    </div>
    @for (f of items(); track f.id) {
      <app-feedback-thread [item]="f" (changed)="replace($event)" />
    } @empty {
      <p class="empty">{{ 'feedback.none' | transloco }}</p>
    }
  `,
})
export class MyFeedbackPage {
  private readonly api = inject(ApiService);
  protected readonly items = signal<Feedback[]>([]);

  constructor() {
    this.api.myFeedback().subscribe((f) => this.items.set(f));
  }

  replace(f: Feedback): void {
    this.items.update((items) => items.map((x) => (x.id === f.id ? f : x)));
  }
}
