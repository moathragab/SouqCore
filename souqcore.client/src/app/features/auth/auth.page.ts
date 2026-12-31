import { AfterViewInit, Component, ElementRef, NgZone, OnInit, ViewChild, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { I18nService } from '../../core/i18n/i18n.service';
import { DemoAccount } from '../../core/models/api.models';
import { AuthService } from '../../core/services/auth.service';
import { ConfigService } from '../../core/services/config.service';
import { ToastService } from '../../core/services/toast.service';

declare global {
  interface Window {
    google?: {
      accounts?: {
        id?: {
          initialize(opts: { client_id: string; callback: (resp: { credential?: string }) => void }): void;
          renderButton(el: HTMLElement, opts: Record<string, unknown>): void;
        };
      };
    };
  }
}

type AuthTab = 'login' | 'registerCustomer' | 'registerVendor';

@Component({
  selector: 'app-auth-page',
  standalone: true,
  imports: [FormsModule],
  templateUrl: './auth.page.html',
  styleUrl: './auth.page.css'
})
export class AuthPage implements OnInit, AfterViewInit {
  @ViewChild('googleBtnHost') googleBtnHost?: ElementRef<HTMLDivElement>;

  readonly i18n = inject(I18nService);
  readonly auth = inject(AuthService);
  readonly config = inject(ConfigService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);
  private readonly ngZone = inject(NgZone);

  readonly tab = signal<AuthTab>('login');
  readonly busy = signal(false);
  readonly errorMsg = signal<string | null>(null);

  loginEmail = '';
  loginPassword = '';
  custName = '';
  custEmail = '';
  custPassword = '';
  vFullName = '';
  vEmail = '';
  vPassword = '';
  vSlug = '';
  vNameEn = '';
  vNameAr = '';
  vDescEn = '';
  vDescAr = '';

  private viewReady = false;

  constructor() {
    effect(() => {
      // Re-render Google Sign-In button with updated locale when language toggles
      this.i18n.lang();
      const clientId = this.config.config().googleClientId;
      if (this.viewReady && clientId && this.googleBtnHost) {
        this.initGoogleButton(clientId, this.googleBtnHost.nativeElement);
      }
    });
  }

  ngOnInit(): void {
    const existingRole = this.auth.role();
    if (existingRole) {
      void this.router.navigateByUrl(this.auth.routeByRole(existingRole));
      return;
    }
    if (this.config.config().demoAuthEnabled) {
      void this.auth.loadDemoAccounts();
    }
  }

  ngAfterViewInit(): void {
    this.viewReady = true;
    const clientId = this.config.config().googleClientId;
    if (clientId && this.googleBtnHost) {
      this.initGoogleButton(clientId, this.googleBtnHost.nativeElement);
    }
  }

  switchTab(next: AuthTab): void {
    this.tab.set(next);
    this.errorMsg.set(null);
  }

  submitLogin(): void {
    this.errorMsg.set(null);
    this.busy.set(true);
    this.auth.login(this.loginEmail, this.loginPassword).subscribe({
      next: (s) => this.onAuthSuccess(s.user.role, s.user.fullName),
      error: (err) => this.onAuthError(err)
    });
  }

  submitRegisterCustomer(): void {
    this.errorMsg.set(null);
    this.busy.set(true);
    this.auth
      .registerCustomer({
        fullName: this.custName,
        email: this.custEmail,
        password: this.custPassword
      })
      .subscribe({
        next: (s) => this.onAuthSuccess(s.user.role, s.user.fullName),
        error: (err) => this.onAuthError(err)
      });
  }

  submitRegisterVendor(): void {
    this.errorMsg.set(null);
    this.busy.set(true);
    this.auth
      .registerVendor({
        fullName: this.vFullName,
        email: this.vEmail,
        password: this.vPassword,
        storeSlug: this.vSlug,
        storeNameEn: this.vNameEn,
        storeNameAr: this.vNameAr,
        descriptionEn: this.vDescEn,
        descriptionAr: this.vDescAr
      })
      .subscribe({
        next: (s) => this.onAuthSuccess(s.user.role, s.user.fullName),
        error: (err) => this.onAuthError(err)
      });
  }

  loginDemo(acc: DemoAccount): void {
    this.errorMsg.set(null);
    this.busy.set(true);
    this.auth.demoLogin(acc.role, acc.email).subscribe({
      next: (s) => this.onAuthSuccess(s.user.role, s.user.fullName),
      error: (err) => this.onAuthError(err)
    });
  }

  private onAuthSuccess(role: 'Customer' | 'Vendor' | 'Admin', name: string): void {
    this.busy.set(false);
    const localizedRole = this.i18n.roleLabel(role);
    this.toast.show(name, 'success', this.i18n.pick(`Welcome (${localizedRole})`, `أهلاً بك (${localizedRole})`));
    void this.router.navigateByUrl(this.auth.routeByRole(role));
  }

  private onAuthError(err: unknown): void {
    this.busy.set(false);
    this.errorMsg.set(this.i18n.resolveError(err));
  }

  private initGoogleButton(clientId: string, host: HTMLElement): void {
    const render = () => {
      const gsi = window.google?.accounts?.id;
      if (!gsi) return;
      gsi.initialize({
        client_id: clientId,
        callback: (resp) => {
          if (!resp.credential) return;
          this.ngZone.run(() => {
            this.busy.set(true);
            this.auth.googleLogin(resp.credential!).subscribe({
              next: (s) => this.onAuthSuccess(s.user.role, s.user.fullName),
              error: (err) => this.onAuthError(err)
            });
          });
        }
      });
      const maxBtnWidth = Math.min(320, Math.max(220, (host.parentElement?.clientWidth ?? 320) - 8));
      host.innerHTML = '';
      gsi.renderButton(host, {
        theme: 'outline',
        size: 'large',
        shape: 'pill',
        width: maxBtnWidth,
        locale: this.i18n.lang() === 'ar' ? 'ar' : 'en'
      });
    };

    if (window.google?.accounts?.id) {
      render();
      return;
    }

    if (typeof document === 'undefined') return;
    const desiredLang = this.i18n.lang() === 'ar' ? 'ar' : 'en';
    const existingScript = document.querySelector('script[src*="accounts.google.com/gsi/client"]');
    if (!existingScript) {
      const script = document.createElement('script');
      script.src = `https://accounts.google.com/gsi/client?hl=${desiredLang}`;
      script.async = true;
      script.defer = true;
      script.onload = () => render();
      document.head.appendChild(script);
    } else {
      existingScript.addEventListener('load', () => render(), { once: true });
    }
  }
}
