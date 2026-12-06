import { Component, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Router, RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { AuthService } from '../../core/auth/auth.service';
import { Logo } from '../../shared/logo';
import { LanguageService } from '../../core/i18n/language.service';

@Component({
  selector: 'app-login-page',
  imports: [ReactiveFormsModule, RouterLink, MatCardModule, MatFormFieldModule, MatInputModule, MatButtonModule, TranslocoPipe, Logo],
  template: `
    <button mat-button class="lang" (click)="language.toggle()">{{ 'app.language' | transloco }}</button>
    <app-logo layout="stacked" [size]="72" />
    <mat-card appearance="outlined">
      <mat-card-header>
        <mat-card-title>{{ 'auth.login' | transloco }}</mat-card-title>
      </mat-card-header>
      <mat-card-content>
        <form [formGroup]="form" (ngSubmit)="submit()">
          <mat-form-field>
            <mat-label>{{ 'auth.email' | transloco }}</mat-label>
            <input matInput type="email" formControlName="email" autocomplete="email" dir="ltr" />
          </mat-form-field>
          <mat-form-field>
            <mat-label>{{ 'auth.password' | transloco }}</mat-label>
            <input matInput type="password" formControlName="password" autocomplete="current-password" />
          </mat-form-field>
          @if (failed()) {
            <p class="error">{{ 'auth.failed' | transloco }}</p>
          }
          <div class="actions">
            <a mat-button routerLink="/register">{{ 'auth.noAccount' | transloco }} {{ 'auth.register' | transloco }}</a>
            <button mat-flat-button type="submit" [disabled]="form.invalid || busy()">{{ 'auth.login' | transloco }}</button>
          </div>
        </form>
      </mat-card-content>
    </mat-card>
  `,
  styleUrl: './auth-page.scss',
})
export class LoginPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  protected readonly language = inject(LanguageService);

  protected readonly busy = signal(false);
  protected readonly failed = signal(false);

  protected readonly form = inject(NonNullableFormBuilder).group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', Validators.required],
  });

  submit(): void {
    if (this.form.invalid) return;
    this.busy.set(true);
    this.failed.set(false);
    this.auth.login(this.form.getRawValue()).subscribe({
      next: () => void this.router.navigate([this.auth.isPlatformAdmin() ? '/admin' : '/']),
      error: () => {
        this.failed.set(true);
        this.busy.set(false);
      },
    });
  }
}
