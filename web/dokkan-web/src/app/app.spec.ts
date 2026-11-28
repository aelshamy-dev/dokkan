import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { provideTransloco } from '@jsverse/transloco';
import { App } from './app';
import { LanguageService } from './core/i18n/language.service';

describe('App', () => {
  beforeEach(async () => {
    localStorage.clear();
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        provideTransloco({ config: { availableLangs: ['ar', 'en'], defaultLang: 'ar' } }),
      ],
    }).compileComponents();
  });

  it('starts in Arabic, right-to-left', () => {
    TestBed.createComponent(App);
    expect(document.documentElement.dir).toBe('rtl');
    expect(document.documentElement.lang).toBe('ar');
  });

  it('toggles to English, left-to-right', () => {
    TestBed.createComponent(App);
    const language = TestBed.inject(LanguageService);
    language.toggle();
    expect(language.dir()).toBe('ltr');
    expect(document.documentElement.dir).toBe('ltr');
  });
});
