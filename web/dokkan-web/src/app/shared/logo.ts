import { Component, input } from '@angular/core';

/**
 * The Daftar Qest logo (Docs/logos, sheet 04b): a paid receipt with a check badge, plus the wordmark.
 * - layout "horizontal": mark · دفتر قسط | daftar qest (toolbar)
 * - layout "stacked": mark over دفتر قسط over daftar qest (sign-in pages)
 * - layout "mark": the receipt alone
 * Use inverse on indigo backgrounds (white receipt, indigo ring).
 */
@Component({
  selector: 'app-logo',
  template: `
    <img class="mark" [src]="inverse() ? 'brand/logo-mark-inverse.svg' : 'brand/logo-mark.svg'" [style.height.px]="size()" alt="" />
    @if (layout() !== 'mark') {
      <span class="ar" lang="ar">دفتر قسط</span>
      @if (layout() === 'horizontal') { <span class="sep" aria-hidden="true"></span> }
      <span class="en" lang="en">daftar qest</span>
    }
  `,
  host: {
    '[class]': "'logo ' + layout()",
    '[class.inverse]': 'inverse()',
    role: 'img',
    'aria-label': 'دفتر قسط daftar qest',
    '[style.--logo-size.px]': 'size()',
  },
  styles: `
    :host { display: inline-flex; align-items: center; gap: calc(var(--logo-size) * 0.3); color: var(--brand-indigo); line-height: 1; }
    :host(.inverse) { color: #fff; }
    .mark { display: block; width: auto; }
    .ar { font-family: 'Readex Pro', sans-serif; font-weight: 700; font-size: calc(var(--logo-size) * 0.95); }
    .en { font-family: 'Readex Pro', sans-serif; font-weight: 700; font-size: calc(var(--logo-size) * 0.62); letter-spacing: 0.02em; direction: ltr; }
    .sep { width: 1.5px; height: calc(var(--logo-size) * 0.8); background: currentColor; opacity: 0.25; }

    :host(.stacked) { flex-direction: column; gap: calc(var(--logo-size) * 0.12); }
    :host(.stacked) .ar { font-size: calc(var(--logo-size) * 0.75); margin-top: calc(var(--logo-size) * 0.12); line-height: 1.25; }
    :host(.stacked) .en { font-size: calc(var(--logo-size) * 0.32); color: #4b5563; }
    :host(.stacked.inverse) .en { color: #c7d2fe; }
  `,
})
export class Logo {
  readonly layout = input<'horizontal' | 'stacked' | 'mark'>('horizontal');
  readonly inverse = input(false);
  /** Height of the mark in px; the wordmark scales with it. */
  readonly size = input(32);
}
