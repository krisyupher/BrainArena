import { TestBed } from '@angular/core/testing';
import { ThemeService } from './theme.service';
import { StoreCatalog } from '../models/store.model';

const catalog = (ownedNeon: boolean): StoreCatalog => ({
  paymentMode: 'Simulated',
  freeMinutesPerDay: 20,
  products: [
    { key: 'equations', name: 'Ecuaciones', priceCop: 14900, owned: true, kind: 'Game' },
    { key: 'theme-neon', name: 'Neón', priceCop: 11900, owned: ownedNeon, kind: 'Theme' }
  ]
});

describe('ThemeService', () => {
  beforeEach(() => {
    localStorage.removeItem('brainarena.theme');
    document.documentElement.setAttribute('data-theme', 'dark');
  });

  afterEach(() => {
    localStorage.removeItem('brainarena.theme');
    document.documentElement.setAttribute('data-theme', 'dark');
  });

  it('offers dark and light to everyone and toggles between them', () => {
    const service = TestBed.inject(ThemeService);
    service.syncOwnership(catalog(false));

    expect(service.available()).toEqual(['dark', 'light']);
    service.toggle();
    expect(document.documentElement.getAttribute('data-theme')).toBe('light');
    expect(localStorage.getItem('brainarena.theme')).toBe('light');
  });

  it('adds a premium style only once it is owned', () => {
    const service = TestBed.inject(ThemeService);
    service.syncOwnership(catalog(true));

    expect(service.available()).toEqual(['dark', 'light', 'neon']);
    service.setTheme('neon');
    expect(service.theme()).toBe('neon');
  });

  it('keeps a saved premium style until ownership is known, then drops it if not owned', () => {
    document.documentElement.setAttribute('data-theme', 'neon');
    const service = TestBed.inject(ThemeService);
    expect(service.theme()).toBe('neon');

    service.syncOwnership(catalog(false)); // e.g. signed out, or another account
    expect(service.theme()).toBe('dark');
    expect(document.documentElement.getAttribute('data-theme')).toBe('dark');
  });
});
