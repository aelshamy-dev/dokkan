import { Component, inject } from '@angular/core';
import { Dir } from '@angular/cdk/bidi';
import { RouterOutlet } from '@angular/router';
import { LanguageService } from './core/i18n/language.service';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet, Dir],
  template: `<div class="app-root" [dir]="language.dir()"><router-outlet /></div>`,
  styles: `.app-root { min-height: 100%; }`,
})
export class App {
  protected readonly language = inject(LanguageService);
}
