import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { provideTransloco } from '@jsverse/transloco';
import { StorePage } from './store';
import { StoreCatalog } from '../../core/models/store.model';
import { ThemeService } from '../../core/services/theme.service';

const AUTH_STORAGE_KEY = 'brainarena.auth';

const catalog: StoreCatalog = {
  paymentMode: 'Simulated',
  freeMinutesPerDay: 20,
  products: [
    { key: 'flash-arithmetic', name: 'Suma rápida', priceCop: 9900, owned: true, kind: 'Game', freeSecondsLeft: null },
    { key: 'equations', name: 'Resolver ecuaciones', priceCop: 14900, owned: false, kind: 'Game', freeSecondsLeft: 290 },
    { key: 'theme-neon', name: 'Neón synthwave', priceCop: 11900, owned: false, kind: 'Theme' },
    { key: 'theme-ocean', name: 'Océano profundo', priceCop: 7900, owned: true, kind: 'Theme' }
  ]
};

let returnParams: Record<string, string> = {};

async function createStore(): Promise<{ fixture: ComponentFixture<StorePage>; http: HttpTestingController }> {
  await TestBed.configureTestingModule({
    imports: [StorePage],
    providers: [
      provideHttpClient(),
      provideHttpClientTesting(),
      provideTransloco({ config: { availableLangs: ['es', 'en'], defaultLang: 'es' } }),
      { provide: ActivatedRoute, useFactory: () => ({ snapshot: { queryParamMap: convertToParamMap(returnParams) } }) }
    ]
  }).compileComponents();

  const fixture = TestBed.createComponent(StorePage);
  fixture.detectChanges();
  return { fixture, http: TestBed.inject(HttpTestingController) };
}

describe('StorePage', () => {
  beforeEach(() => {
    localStorage.setItem(AUTH_STORAGE_KEY, JSON.stringify({ token: 't', userId: 'u-1', displayName: 'Player', role: 'Player' }));
    returnParams = {};
  });

  afterEach(() => {
    localStorage.removeItem(AUTH_STORAGE_KEY);
    localStorage.removeItem('brainarena.theme');
    document.documentElement.setAttribute('data-theme', 'dark');
    vi.useRealTimers();
  });

  it('keeps owned styles and free play but never offers or submits disabled purchases', async () => {
    const { fixture, http } = await createStore();
    http.expectOne('/api/store/products').flush({ ...catalog, paymentMode: 'Disabled' });
    fixture.detectChanges();

    const page = fixture.nativeElement as HTMLElement;
    expect(page.querySelector('.store-intro')?.textContent).toContain('store.checkoutDisabled');
    expect(page.querySelector('.product-card:not(.owned) button')).toBeNull();
    expect(page.querySelector('.product-card:not(.owned) .product-price')).toBeNull();
    expect(page.querySelector('.style-card.owned button')).not.toBeNull();
    expect(page.querySelector('.free-left')).not.toBeNull();
    fixture.componentInstance.buy('equations');
    http.verify();
  });

  it('shows no prices, limits or purchases while everything is free', async () => {
    const { fixture, http } = await createStore();
    http.expectOne('/api/store/products').flush({
      ...catalog,
      paymentMode: 'Free',
      products: catalog.products.map((p) => ({ ...p, owned: true, priceCop: 0, freeSecondsLeft: null }))
    });
    fixture.detectChanges();

    const page = fixture.nativeElement as HTMLElement;
    expect(page.querySelector('.store-intro')?.textContent).toContain('store.everythingFree');
    expect(page.querySelector('.owned-tag')?.textContent).toContain('store.free');
    expect(page.querySelector('.product-price, .free-left, .store-note, .store-test-banner')).toBeNull();
    // Every style can be applied right away; games have nothing to press.
    expect(page.querySelectorAll('.product-card:not(.style-card) button').length).toBe(0);
    fixture.componentInstance.applyStyle('neon');
    expect(document.documentElement.getAttribute('data-theme')).toBe('neon');
    fixture.componentInstance.buy('equations');
    http.verify();
  });

  it('shows owned products without a buy button and offers buy for the rest', async () => {
    const { fixture, http } = await createStore();
    http.expectOne('/api/store/products').flush(catalog);
    fixture.detectChanges();

    const cards = (fixture.nativeElement as HTMLElement).querySelectorAll('.product-card:not(.style-card)');
    expect(cards.length).toBe(2);
    expect(cards[0].querySelector('.owned-tag')).not.toBeNull();
    expect(cards[0].querySelector('button')).toBeNull();
    expect(cards[1].querySelector('button')).not.toBeNull();
    http.verify();
  });

  it('lists dark and light free, owned styles to apply and the rest to buy', async () => {
    const { fixture, http } = await createStore();
    http.expectOne('/api/store/products').flush(catalog);
    fixture.detectChanges();

    const styles = fixture.componentInstance.styles();
    expect(styles.map((s) => s.theme)).toEqual(['dark', 'light', 'neon', 'ocean']);
    expect(styles.filter((s) => s.product === null).every((s) => s.owned)).toBe(true);

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelectorAll('.style-card').length).toBe(4);
    expect(el.querySelectorAll('.style-card [data-theme-preview]').length).toBe(4);

    // Owned style: applying it switches the whole app.
    fixture.componentInstance.applyStyle('ocean');
    expect(document.documentElement.getAttribute('data-theme')).toBe('ocean');
    // Not owned: refused, the app stays as it was.
    TestBed.inject(ThemeService).setTheme('neon');
    expect(document.documentElement.getAttribute('data-theme')).toBe('ocean');
    http.verify();
  });

  it('applies a style as soon as its purchase is confirmed', async () => {
    const { fixture, http } = await createStore();
    http.expectOne('/api/store/products').flush(catalog);

    fixture.componentInstance.buy('theme-neon');
    http.expectOne('/api/store/products/theme-neon/purchase').flush({ status: 'Completed', checkoutUrl: null });
    http.expectOne('/api/store/products').flush({
      ...catalog,
      products: catalog.products.map((p) => (p.key === 'theme-neon' ? { ...p, owned: true } : p))
    });

    expect(document.documentElement.getAttribute('data-theme')).toBe('neon');
    expect(fixture.componentInstance.notice()).toContain('stylePurchased');
    http.verify();
  });

  it('reloads the catalog after a completed purchase', async () => {
    const { fixture, http } = await createStore();
    http.expectOne('/api/store/products').flush(catalog);
    fixture.detectChanges();

    fixture.componentInstance.buy('equations');
    http.expectOne('/api/store/products/equations/purchase').flush({ status: 'Completed', checkoutUrl: null });

    const refreshed: StoreCatalog = {
      ...catalog,
      products: catalog.products.map((p) => (p.key === 'equations' ? { ...p, owned: true } : p))
    };
    http.expectOne('/api/store/products').flush(refreshed);
    fixture.detectChanges();

    expect(fixture.componentInstance.notice()).not.toBeNull();
    expect(fixture.componentInstance.busyKey()).toBeNull();
    http.verify();
  });

  it('shows the server error when a purchase is refused', async () => {
    const { fixture, http } = await createStore();
    http.expectOne('/api/store/products').flush(catalog);
    fixture.detectChanges();

    fixture.componentInstance.buy('equations');
    http.expectOne('/api/store/products/equations/purchase').flush(
      { title: 'Ese producto no existe.' },
      { status: 404, statusText: 'Not Found' }
    );

    expect(fixture.componentInstance.errorMessage()).toBe('Ese producto no existe.');
    expect(fixture.componentInstance.busyKey()).toBeNull();
    http.verify();
  });

  it('after returning from checkout, shows the payment status and polls until the webhook confirms it', async () => {
    vi.useFakeTimers();
    returnParams = { pago: 'aprobado' };
    const { fixture, http } = await createStore();
    http.expectOne('/api/store/products').flush(catalog);

    expect(fixture.componentInstance.notice()).toContain('store.payment.aprobado');

    vi.advanceTimersByTime(2000);
    http.expectOne('/api/store/products').flush(catalog);
    http.verify();
  });

  it('formats prices in Colombian pesos without decimals', async () => {
    const { fixture, http } = await createStore();
    http.expectOne('/api/store/products').flush(catalog);

    expect(fixture.componentInstance.formatPrice(9900)).toContain('9');
    expect(fixture.componentInstance.formatPrice(9900)).not.toContain(',00');
    http.verify();
  });
  it('shows today\'s free time left only on games not owned', async () => {
    const { fixture, http } = await createStore();
    http.expectOne('/api/store/products').flush(catalog);
    fixture.detectChanges();

    const cards = Array.from(fixture.nativeElement.querySelectorAll('.product-card:not(.style-card)')) as HTMLElement[];
    expect(cards.length).toBe(2);
    expect(cards[0].querySelector('.free-left')).toBeNull();
    expect(cards[1].querySelector('.free-left')).not.toBeNull();
    // 290 seconds read as 5 minutes (rounded up).
    expect(fixture.componentInstance.minutesLeft(catalog.products[1])).toBe(5);
    http.verify();
  });
});
