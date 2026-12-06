import { Component, inject, signal } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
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

/** Sign-up: creates the tenant + Owner on a free trial (all features on). Prices are on /pricing. */
@Component({
  selector: 'app-register-page',
  imports: [ReactiveFormsModule, RouterLink, MatCardModule, MatFormFieldModule, MatInputModule, MatButtonModule, TranslocoPipe, Logo],
  template: `
    <button mat-button class="lang" (click)="language.toggle()">{{ 'app.language' | transloco }}</button>
    <app-logo layout="stacked" [size]="72" />
    <mat-card appearance="outlined">
      <mat-card-header>
        <mat-card-title>{{ 'auth.register' | transloco }}</mat-card-title>
      </mat-card-header>
      <mat-card-content>
        <form [formGroup]="form" (ngSubmit)="submit()">
          <mat-form-field>
            <mat-label>{{ 'auth.businessName' | transloco }}</mat-label>
            <input matInput formControlName="businessName" />
          </mat-form-field>
          <mat-form-field>
            <mat-label>{{ 'auth.ownerName' | transloco }}</mat-label>
            <input matInput formControlName="ownerFullName" />
          </mat-form-field>
          <mat-form-field>
            <mat-label>{{ 'auth.phone' | transloco }}</mat-label>
            <input matInput formControlName="phone" dir="ltr" />
          </mat-form-field>
          <mat-form-field>
            <mat-label>{{ 'auth.email' | transloco }}</mat-label>
            <input matInput type="email" formControlName="email" autocomplete="email" dir="ltr" />
          </mat-form-field>
          <mat-form-field>
            <mat-label>{{ 'auth.password' | transloco }}</mat-label>
            <input matInput type="password" formControlName="password" autocomplete="new-password" />
          </mat-form-field>
          @if (error()) {
            <p class="error">{{ error() }}</p>
          }
          <a mat-button routerLink="/pricing">{{ 'pricing.see' | transloco }}</a>
          <div class="actions">
            <a mat-button routerLink="/login">{{ 'auth.haveAccount' | transloco }} {{ 'auth.login' | transloco }}</a>
            <button mat-flat-button type="submit" [disabled]="form.invalid || busy()">{{ 'auth.register' | transloco }}</button>
          </div>
        </form>
      </mat-card-content>
    </mat-card>
  `,
  styleUrl: './auth-page.scss',
})
export class RegisterPage {
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  protected readonly language = inject(LanguageService);

  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly form = inject(NonNullableFormBuilder).group({
    businessName: ['', Validators.required],
    ownerFullName: ['', Validators.required],
    phone: [''],
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required, Validators.minLength(8)]],
  });

  submit(): void {
    if (this.form.invalid) return;
    this.busy.set(true);
    this.error.set(null);
    const value = this.form.getRawValue();
    this.auth.register({ ...value, phone: value.phone || null }).subscribe({
      next: () => void this.router.navigate(['/']),
      error: (e: HttpErrorResponse) => {
        this.error.set(e.error?.detail ?? e.error?.title ?? e.message);
        this.busy.set(false);
      },
    });
  }
}
