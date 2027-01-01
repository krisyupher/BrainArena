import { Component, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { TranslocoPipe, TranslocoService } from '@jsverse/transloco';
import { AuthService } from '../../core/services/auth.service';
import { StoreService } from '../../core/services/store.service';
import { StoreCatalog, StoreProduct, freeMinutesLeft } from '../../core/models/store.model';
import { ThemeService } from '../../core/services/theme.service';
import { FREE_THEMES, ThemeKey, themeForProduct } from '../../core/themes';

/** One card in the styles section: a free style has no product. */
export interface StyleOffer {
  theme: ThemeKey;
  product: StoreProduct | null;
  owned: boolean;
}
import { ErrorBanner } from '../../shared/error-banner/error-banner';
import { LoadingSkeleton } from '../../shared/loading-skeleton/loading-skeleton';

const PAYMENT_POLL_INTERVAL_MS = 2000;
const PAYMENT_POLL_ATTEMPTS = 5;

@Component({
  imports: [TranslocoPipe, RouterLink, ErrorBanner, LoadingSkeleton],
  selector: 'app-store',
  styleUrl: './store.scss',
  templateUrl: './store.html'
})
export class StorePage implements OnInit, OnDestroy {
  protected readonly auth = inject(AuthService);
  private readonly storeService = inject(StoreService);
  private readonly transloco = inject(TranslocoService);
  private readonly route = inject(ActivatedRoute);
  protected readonly theme = inject(ThemeService);

  readonly catalog = signal<StoreCatalog | null>(null);
  readonly checkoutEnabled = computed(() => {
    const mode = this.catalog()?.paymentMode;
    return mode === 'Simulated' || mode === 'MercadoPago';
  });
  readonly everythingFree = computed(() => this.catalog()?.paymentMode === 'Free');
  readonly loading = signal(true);
  readonly busyKey = signal<string | null>(null);
  readonly errorMessage = signal<string | null>(null);
  readonly notice = signal<string | null>(null);

  /** Games: free for a while each day, unlimited once bought. */
  readonly games = computed(() => (this.catalog()?.products ?? []).filter((p) => p.kind !== 'Theme'));

  /** Free styles first, then the ones on sale (unknown style keys from the server are skipped). */
  readonly styles = computed<StyleOffer[]>(() => {
    const offers: StyleOffer[] = FREE_THEMES.map((theme) => ({ theme, product: null, owned: true }));
    for (const product of this.catalog()?.products ?? []) {
      const theme = themeForProduct(product.key);
      if (theme) {
        offers.push({ theme, product, owned: product.owned });
      }
    }
    return offers;
  });

  /** A style bought just now is applied as soon as the catalog confirms it's owned. */
  private applyWhenOwned: ThemeKey | null = null;

  private pollTimer?: ReturnType<typeof setTimeout>;

  ngOnInit(): void {
    this.load();

    // Mercado Pago sends the buyer back here; the purchase is confirmed by webhook, so poll until it lands.
    const returned = this.route.snapshot.queryParamMap.get('pago');
    if (returned) {
      this.notice.set(this.transloco.translate(`store.payment.${returned}`));
      this.pollCatalog(PAYMENT_POLL_ATTEMPTS);
    }
  }

  ngOnDestroy(): void {
    clearTimeout(this.pollTimer);
  }

  buy(productKey: string): void {
    if (!this.checkoutEnabled() || !this.auth.isRegistered() || this.busyKey()) {
      return;
    }

    this.busyKey.set(productKey);
    this.applyWhenOwned = themeForProduct(productKey);
    this.errorMessage.set(null);
    this.notice.set(null);

    this.storeService.purchase(productKey).subscribe({
      next: (result) => {
        if (result.checkoutUrl) {
          // The payment provider takes over; the purchase completes when its webhook confirms payment.
          window.location.href = result.checkoutUrl;
          return;
        }

        this.busyKey.set(null);
        this.notice.set(this.transloco.translate(this.applyWhenOwned ? 'store.stylePurchased' : 'store.purchased'));
        this.load();
      },
      error: (err) => {
        this.busyKey.set(null);
        this.errorMessage.set(err?.error?.title ?? null);
      }
    });
  }

  minutesLeft(product: StoreProduct): number {
    return freeMinutesLeft(product);
  }

  applyStyle(theme: ThemeKey): void {
    this.theme.setTheme(theme);
  }

  formatPrice(priceCop: number): string {
    const locale = this.transloco.getActiveLang() === 'en' ? 'en-US' : 'es-CO';
    return new Intl.NumberFormat(locale, { style: 'currency', currency: 'COP', maximumFractionDigits: 0 }).format(priceCop);
  }

  private pollCatalog(remaining: number): void {
    if (remaining <= 0) {
      return;
    }

    this.pollTimer = setTimeout(() => {
      this.load();
      this.pollCatalog(remaining - 1);
    }, PAYMENT_POLL_INTERVAL_MS);
  }

  private load(): void {
    this.storeService.getCatalog().subscribe({
      next: (catalog) => {
        this.catalog.set(catalog);
        this.loading.set(false);
        this.theme.syncOwnership(catalog);
        const pending = this.applyWhenOwned;
        if (pending && this.theme.isAvailable(pending)) {
          this.applyWhenOwned = null;
          this.theme.setTheme(pending);
        }
      },
      error: () => {
        this.loading.set(false);
        this.errorMessage.set(this.transloco.translate('store.loadFailed'));
      }
    });
  }
}
