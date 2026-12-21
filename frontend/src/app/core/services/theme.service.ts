import { Injectable, computed, signal } from '@angular/core';
import { StoreCatalog } from '../models/store.model';
import { FREE_THEMES, PremiumTheme, ThemeKey, isPremiumTheme, isThemeKey, themeForProduct } from '../themes';

const STORAGE_KEY = 'brainarena.theme';

/**
 * A tiny inline <script> in index.html already set the `data-theme` attribute on <html> before
 * Angular ever loaded (avoids a flash of the wrong theme on first paint) — this service seeds its
 * signal from that attribute rather than recomputing localStorage/prefers-color-scheme a second
 * time, so there's a single source of truth. The independent recompute below only runs as a
 * defensive fallback for an environment where the inline script didn't execute (e.g. a test
 * harness that renders components without loading index.html).
 */
function readInitialTheme(): ThemeKey {
  const fromDom = document.documentElement.getAttribute('data-theme');
  if (isThemeKey(fromDom)) {
    return fromDom;
  }

  const stored = localStorage.getItem(STORAGE_KEY);
  if (isThemeKey(stored)) {
    return stored;
  }

  // matchMedia is absent in some test/SSR environments — default to dark rather than throwing.
  return typeof window.matchMedia === 'function' && window.matchMedia('(prefers-color-scheme: light)').matches
    ? 'light'
    : 'dark';
}

/**
 * The active style. Dark and light are always available; a premium style only once the store
 * says the signed-in user owns it. Until the catalog has been read, a premium style saved on this
 * device is kept (no flash back to dark on every load); once ownership is known, a style the user
 * doesn't own falls back to dark. Styles are cosmetic and rendered on this device only, so this is
 * a purchase gate in the UI, not a security boundary.
 */
@Injectable({ providedIn: 'root' })
export class ThemeService {
  readonly theme = signal<ThemeKey>(readInitialTheme());
  readonly ownedPremium = signal<ReadonlySet<PremiumTheme>>(new Set());
  private ownershipKnown = false;

  /** Free styles plus the premium ones this user owns, in display order. */
  readonly available = computed<ThemeKey[]>(() => [...FREE_THEMES, ...this.ownedPremium()]);

  constructor() {
    document.documentElement.setAttribute('data-theme', this.theme());
  }

  isAvailable(theme: ThemeKey): boolean {
    return !isPremiumTheme(theme) || this.ownedPremium().has(theme);
  }

  /** Applies a style. A premium style the user hasn't bought is ignored. */
  setTheme(theme: ThemeKey): void {
    if (this.ownershipKnown && !this.isAvailable(theme)) {
      return;
    }
    this.theme.set(theme);
    localStorage.setItem(STORAGE_KEY, theme);
    document.documentElement.setAttribute('data-theme', theme);
  }

  /** Switches between dark and light (from a premium style, goes to dark). */
  toggle(): void {
    this.setTheme(this.theme() === 'dark' ? 'light' : 'dark');
  }

  /** Records which premium styles the current user owns, from the store's catalog. */
  syncOwnership(catalog: StoreCatalog): void {
    const owned = new Set<PremiumTheme>();
    for (const product of catalog.products) {
      const theme = themeForProduct(product.key);
      if (theme && product.owned) {
        owned.add(theme);
      }
    }

    this.ownedPremium.set(owned);
    this.ownershipKnown = true;
    if (!this.isAvailable(this.theme())) {
      this.setTheme('dark');
    }
  }
}
