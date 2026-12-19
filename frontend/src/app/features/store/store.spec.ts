import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap } from '@angular/router';
import { provideTransloco } from '@jsverse/transloco';
import { StorePage } from './store';
import { StoreCatalog } from '../../core/models/store.model';

const AUTH_STORAGE_KEY = 'brainarena.auth';

const catalog: StoreCatalog = {
  paymentMode: 'Simulated',
  products: [
    { key: 'flash-arithmetic', name: 'Suma rápida', priceCop: 9900, owned: true },
    { key: 'equations', name: 'Resolver ecuaciones', priceCop: 14900, owned: false }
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
    vi.useRealTimers();
  });

  it('shows owned products without a buy button and offers buy for the rest', async () => {
    const { fixture, http } = await createStore();
    http.expectOne('/api/store/products').flush(catalog);
    fixture.detectChanges();

    const cards = (fixture.nativeElement as HTMLElement).querySelectorAll('.product-card');
    expect(cards.length).toBe(2);
    expect(cards[0].querySelector('.owned-tag')).not.toBeNull();
    expect(cards[0].querySelector('button')).toBeNull();
    expect(cards[1].querySelector('button')).not.toBeNull();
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
});
