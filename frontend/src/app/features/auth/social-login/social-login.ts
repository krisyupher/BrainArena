import { Component, ElementRef, OnInit, effect, inject, output, signal, viewChild } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { TranslocoPipe, TranslocoService } from '@jsverse/transloco';
import { Observable } from 'rxjs';
import { AuthProviders, AuthResponse } from '../../../core/models/user.model';
import { AuthService } from '../../../core/services/auth.service';
import { ErrorBanner } from '../../../shared/error-banner/error-banner';

/* Minimal typings for the two vendor SDKs, loaded at runtime from their official CDNs (no npm deps). */
interface GoogleIdentity {
  accounts: {
    id: {
      initialize(config: { client_id: string; callback: (r: { credential: string }) => void; ux_mode?: 'popup' }): void;
      renderButton(el: HTMLElement, options: Record<string, unknown>): void;
    };
  };
}
interface FacebookSdk {
  init(config: { appId: string; version: string; cookie?: boolean; xfbml?: boolean }): void;
  login(cb: (r: { authResponse?: { accessToken: string } | null }) => void, options: { scope: string }): void;
}
declare global {
  interface Window {
    google?: GoogleIdentity;
    FB?: FacebookSdk;
  }
}

const GOOGLE_SDK = 'https://accounts.google.com/gsi/client';
const FACEBOOK_SDK = 'https://connect.facebook.net/es_LA/sdk.js';
const scriptLoads = new Map<string, Promise<void>>();

function loadScript(src: string): Promise<void> {
  let load = scriptLoads.get(src);
  if (!load) {
    load = new Promise<void>((resolve, reject) => {
      const script = document.createElement('script');
      script.src = src;
      script.async = true;
      script.onload = () => resolve();
      script.onerror = () => {
        scriptLoads.delete(src);
        reject(new Error(`Could not load ${src}`));
      };
      document.head.appendChild(script);
    });
    scriptLoads.set(src, load);
  }
  return load;
}

type PhoneStep = 'closed' | 'number' | 'code';

/**
 * Google / Facebook / phone sign-in, shared by the login and register pages. Each button only appears
 * when the server reports that method as configured (GET /api/auth/providers). The page never decides
 * who the user is: it forwards the provider's token or the SMS code, and the server verifies it.
 */
@Component({
  imports: [ReactiveFormsModule, TranslocoPipe, ErrorBanner],
  selector: 'app-social-login',
  styleUrl: './social-login.scss',
  templateUrl: './social-login.html'
})
export class SocialLogin implements OnInit {
  private readonly auth = inject(AuthService);
  private readonly fb = inject(FormBuilder);
  private readonly transloco = inject(TranslocoService);

  /** Emitted once the user is signed in; the host page decides where to go next. */
  readonly authenticated = output<void>();

  readonly providers = signal<AuthProviders | null>(null);
  readonly facebookReady = signal(false);
  readonly busy = signal(false);
  readonly errorMessage = signal<string | null>(null);
  readonly phoneStep = signal<PhoneStep>('closed');
  readonly sentTo = signal('');

  private readonly googleButton = viewChild<ElementRef<HTMLElement>>('googleButton');
  private googleRendered = false;

  readonly phoneForm = this.fb.nonNullable.group({
    phoneNumber: ['', [Validators.required, Validators.pattern(/^[+\d][\d\s\-().]{6,20}$/)]],
    displayName: ['', [Validators.maxLength(30)]]
  });

  readonly codeForm = this.fb.nonNullable.group({
    code: ['', [Validators.required, Validators.pattern(/^\d{6}$/)]]
  });

  constructor() {
    // The Google button can only be drawn once its container exists and the client id is known.
    effect(() => {
      const el = this.googleButton()?.nativeElement;
      const clientId = this.providers()?.googleClientId;
      if (el && clientId && !this.googleRendered) {
        this.googleRendered = true;
        this.renderGoogle(el, clientId);
      }
    });
  }

  ngOnInit(): void {
    this.auth.getProviders().subscribe({
      next: (providers) => {
        this.providers.set(providers);
        if (providers.facebookAppId) {
          this.prepareFacebook(providers.facebookAppId);
        }
      },
      error: () => this.providers.set({ googleClientId: null, facebookAppId: null, phone: false })
    });
  }

  hasAny(p: AuthProviders): boolean {
    return !!p.googleClientId || !!p.facebookAppId || p.phone;
  }

  loginWithFacebook(): void {
    // Called straight from the click so the browser allows Facebook's popup.
    const sdk = window.FB;
    if (!sdk) {
      return;
    }
    this.errorMessage.set(null);
    sdk.login(
      (response) => {
        const token = response.authResponse?.accessToken;
        if (token) {
          this.finish(this.auth.loginWithFacebook(token));
        }
      },
      { scope: 'public_profile,email' }
    );
  }

  openPhone(): void {
    this.errorMessage.set(null);
    this.phoneStep.set(this.phoneStep() === 'closed' ? 'number' : 'closed');
  }

  sendCode(): void {
    if (this.phoneForm.invalid || this.busy()) {
      return;
    }
    this.errorMessage.set(null);
    this.busy.set(true);
    const phone = this.phoneForm.controls.phoneNumber.value.trim();
    this.auth.startPhoneLogin(phone).subscribe({
      next: () => {
        this.busy.set(false);
        this.sentTo.set(phone);
        this.codeForm.reset();
        this.phoneStep.set('code');
      },
      error: (err) => this.fail(err)
    });
  }

  verifyCode(): void {
    if (this.codeForm.invalid || this.busy()) {
      return;
    }
    const name = this.phoneForm.controls.displayName.value.trim();
    this.finish(this.auth.verifyPhoneLogin(this.sentTo(), this.codeForm.controls.code.value, name || null));
  }

  changeNumber(): void {
    this.errorMessage.set(null);
    this.phoneStep.set('number');
  }

  private renderGoogle(el: HTMLElement, clientId: string): void {
    loadScript(GOOGLE_SDK)
      .then(() => {
        const google = window.google;
        if (!google) {
          return;
        }
        google.accounts.id.initialize({
          client_id: clientId,
          ux_mode: 'popup',
          callback: ({ credential }) => this.finish(this.auth.loginWithGoogle(credential))
        });
        google.accounts.id.renderButton(el, {
          type: 'standard',
          theme: 'filled_black',
          size: 'large',
          shape: 'pill',
          text: 'continue_with',
          width: 300,
          locale: this.transloco.getActiveLang()
        });
      })
      .catch(() => this.errorMessage.set(this.transloco.translate('auth.social.providerUnavailable')));
  }

  private prepareFacebook(appId: string): void {
    loadScript(FACEBOOK_SDK)
      .then(() => {
        window.FB?.init({ appId, version: 'v21.0', cookie: false, xfbml: false });
        this.facebookReady.set(!!window.FB);
      })
      .catch(() => this.facebookReady.set(false));
  }

  private finish(request: Observable<AuthResponse>): void {
    this.errorMessage.set(null);
    this.busy.set(true);
    request.subscribe({
      next: () => {
        this.busy.set(false);
        this.authenticated.emit();
      },
      error: (err) => this.fail(err)
    });
  }

  private fail(err: { error?: { title?: string } } | null): void {
    this.busy.set(false);
    this.errorMessage.set(err?.error?.title ?? this.transloco.translate('auth.errors.generic'));
  }
}
