import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, Pipe, PipeTransform, inject } from '@angular/core';
import { MatSnackBar } from '@angular/material/snack-bar';
import { TranslocoService } from '@jsverse/transloco';
import { Observable } from 'rxjs';
import { LanguageService } from '../core/i18n/language.service';

/** Today as 'yyyy-MM-dd' in local time (the API's DateOnly format). */
export function todayIso(): string {
  return toIsoDate(new Date());
}

export function toIsoDate(date: Date): string {
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

export function addMonthsIso(iso: string, months: number): string {
  const [y, m, d] = iso.split('-').map(Number);
  return toIsoDate(new Date(y, m - 1 + months, d));
}

/** First of this month and last of this month as ISO dates. */
export function thisMonthRange(): { from: string; to: string } {
  const now = new Date();
  return { from: toIsoDate(new Date(now.getFullYear(), now.getMonth(), 1)), to: toIsoDate(new Date(now.getFullYear(), now.getMonth() + 1, 0)) };
}

/** Readable message from an API error (ProblemDetails, validation errors or network failure). */
export function problemMessage(error: unknown): string {
  if (!(error instanceof HttpErrorResponse)) return String(error);
  const body = error.error as { detail?: string; title?: string; errors?: Record<string, string[]> } | null;
  if (body?.errors) {
    return Object.values(body.errors).flat().join(' • ');
  }
  if (body?.detail) return body.detail;
  if (error.status === 0) return 'تعذر الاتصال بالخادم / Cannot reach the server';
  return body?.title ?? error.message;
}

/**
 * Shows a downloaded file (an image) in a new tab. The tab is opened during the click and pointed at the file
 * once it is loaded, so popup blockers let it through.
 */
export function openBlob(load: Observable<Blob>, onError: (error: unknown) => void): void {
  const tab = window.open('', '_blank');
  load.subscribe({
    next: (blob) => {
      const url = URL.createObjectURL(blob);
      if (tab) tab.location.href = url;
      else window.open(url, '_blank');
      setTimeout(() => URL.revokeObjectURL(url), 60_000);
    },
    error: (e) => {
      tab?.close();
      onError(e);
    },
  });
}

/** Images the API accepts for screenshots and photos. */
export const IMAGE_ACCEPT = '.jpg,.jpeg,.png,.webp';
export const MAX_IMAGE_BYTES = 5 * 1024 * 1024;

/** Why the picked file cannot be uploaded as an image (an i18n key), or null. */
export function imageProblem(file: File): string | null {
  const ext = file.name.slice(file.name.lastIndexOf('.')).toLowerCase();
  if (!IMAGE_ACCEPT.split(',').includes(ext)) return 'common.imageType';
  return file.size > MAX_IMAGE_BYTES ? 'common.imageSize' : null;
}

/** Saves a downloaded Blob as a file. */
export function saveBlob(blob: Blob, fileName: string): void {
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = fileName;
  a.click();
  URL.revokeObjectURL(url);
}

@Injectable({ providedIn: 'root' })
export class Notify {
  private readonly snack = inject(MatSnackBar);
  private readonly transloco = inject(TranslocoService);

  ok(key: string): void {
    this.snack.open(this.transloco.translate(key), undefined, { duration: 3000 });
  }

  /** Message with one action button (the click is a user gesture, so it may open a print window). */
  okWithAction(key: string, actionKey: string, onAction: () => void): void {
    this.snack
      .open(this.transloco.translate(key), this.transloco.translate(actionKey), { duration: 10000 })
      .onAction()
      .subscribe(onAction);
  }

  error(error: unknown): void {
    this.snack.open(problemMessage(error), this.transloco.translate('common.close'), { duration: 8000, panelClass: 'snack-error' });
  }

  text(message: string): void {
    this.snack.open(message, this.transloco.translate('common.close'), { duration: 8000 });
  }
}

/** Money in EGP with Latin digits; 2 decimals only when needed. Re-renders on language change (impure). */
@Pipe({ name: 'money', pure: false })
export class MoneyPipe implements PipeTransform {
  private readonly language = inject(LanguageService);

  transform(value: number | null | undefined, withCurrency = true): string {
    if (value === null || value === undefined) return '—';
    return formatMoney(value, this.language.lang(), withCurrency);
  }
}

/** Money in EGP with Latin digits; 2 decimals only when needed (same text as the money pipe). */
export function formatMoney(value: number, lang: string, withCurrency = true): string {
  const locale = lang === 'ar' ? 'ar-EG-u-nu-latn' : 'en-EG';
  const text = new Intl.NumberFormat(locale, { minimumFractionDigits: 0, maximumFractionDigits: 2 }).format(value);
  if (!withCurrency) return text;
  return lang === 'ar' ? `${text} ج.م` : `EGP ${text}`;
}

/** 'yyyy-MM-dd' or ISO date-time -> dd/MM/yyyy. */
export function formatDay(value: string | null | undefined): string {
  if (!value) return '—';
  const [y, m, d] = value.slice(0, 10).split('-');
  return `${d}/${m}/${y}`;
}

/** 'yyyy-MM-dd' or ISO date-time -> dd/MM/yyyy. */
@Pipe({ name: 'day' })
export class DayPipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    return formatDay(value);
  }
}
