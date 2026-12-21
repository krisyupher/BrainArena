/**
 * The app's visual styles. Dark and light are free for everyone; the rest are sold in the store as
 * products keyed "theme-<name>" (see ProductSeeder) and are styled in src/themes.scss. Keep this
 * list, themes.scss and the list in index.html's inline script in sync.
 */
export const FREE_THEMES = ['dark', 'light'] as const;
export const PREMIUM_THEMES = ['ocean', 'forest', 'sunset', 'neon', 'royal', 'sakura'] as const;
export const THEMES = [...FREE_THEMES, ...PREMIUM_THEMES] as const;

export type ThemeKey = (typeof THEMES)[number];
export type PremiumTheme = (typeof PREMIUM_THEMES)[number];

export const THEME_PRODUCT_PREFIX = 'theme-';

export function isThemeKey(value: unknown): value is ThemeKey {
  return typeof value === 'string' && (THEMES as readonly string[]).includes(value);
}

export function isPremiumTheme(value: ThemeKey): value is PremiumTheme {
  return (PREMIUM_THEMES as readonly string[]).includes(value);
}

/** The style a store product unlocks, or null when the product isn't a known style. */
export function themeForProduct(productKey: string): PremiumTheme | null {
  if (!productKey.startsWith(THEME_PRODUCT_PREFIX)) {
    return null;
  }
  const name = productKey.slice(THEME_PRODUCT_PREFIX.length);
  return (PREMIUM_THEMES as readonly string[]).includes(name) ? (name as PremiumTheme) : null;
}
