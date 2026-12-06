import { BreakpointObserver, Breakpoints } from '@angular/cdk/layout';
import { Component, OnInit, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatListModule } from '@angular/material/list';
import { MatSidenavModule } from '@angular/material/sidenav';
import { MatToolbarModule } from '@angular/material/toolbar';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { map } from 'rxjs';
import { AuthService } from '../core/auth/auth.service';
import { FeatureCodes, FeatureFlagsService } from '../core/features/feature-flags.service';
import { LanguageService } from '../core/i18n/language.service';
import { FeedbackDialog } from '../features/support/feedback';
import { Logo } from '../shared/logo';

/** Signed-in layout: toolbar, side menu (add-on items shown only when the feature is on) and content. */
@Component({
  selector: 'app-shell',
  imports: [RouterOutlet, RouterLink, RouterLinkActive, MatToolbarModule, MatSidenavModule, MatListModule, MatIconModule, MatButtonModule, TranslocoPipe, Logo],
  templateUrl: './shell.html',
  styleUrl: './shell.scss',
})
export class Shell implements OnInit {
  protected readonly auth = inject(AuthService);
  protected readonly language = inject(LanguageService);
  protected readonly features = inject(FeatureFlagsService);
  private readonly dialog = inject(MatDialog);
  protected readonly FeatureCodes = FeatureCodes;
  protected readonly isHandset = toSignal(inject(BreakpointObserver).observe([Breakpoints.Handset]).pipe(map((r) => r.matches)), { initialValue: false });

  ngOnInit(): void {
    if (!this.auth.isPlatformAdmin()) this.features.load();
  }

  openFeedback(): void {
    this.dialog.open(FeedbackDialog, { width: '520px' });
  }
}
