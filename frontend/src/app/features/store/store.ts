import { Component, OnDestroy, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { TranslocoPipe, TranslocoService } from '@jsverse/transloco';
import { AuthService } from '../../core/services/auth.service';
import { StoreService } from '../../core/services/store.service';
import { StoreCatalog } from '../../core/models/store.model';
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

  readonly catalog = signal<StoreCatalog | null>(null);
  readonly loading = signal(true);
  readonly busyKey = signal<string | null>(null);
  readonly errorMessage = signal<string | null>(null);
  readonly notice = signal<string | null>(null);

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
    if (!this.auth.isRegistered() || this.busyKey()) {
      return;
    }

    this.busyKey.set(productKey);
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
        this.notice.set(this.transloco.translate('store.purchased'));
        this.load();
      },
      error: (err) => {
        this.busyKey.set(null);
        this.errorMessage.set(err?.error?.title ?? null);
      }
    });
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
      },
      error: () => {
        this.loading.set(false);
        this.errorMessage.set(this.transloco.translate('store.loadFailed'));
      }
    });
  }
}
