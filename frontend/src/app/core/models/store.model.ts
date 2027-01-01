export interface StoreProduct {
  key: string;
  name: string;
  priceCop: number;
  owned: boolean;
  /** 'Game' unlocks hosting a game mode; 'Theme' unlocks a visual style (key "theme-<name>"). */
  kind: 'Game' | 'Theme';
  /** Games not owned only: seconds of free play left today. Null/absent means no limit. */
  freeSecondsLeft?: number | null;
}

export interface StoreCatalog {
  products: StoreProduct[];
  /** 'Free' = nothing is charged and everything is unlocked. 'Simulated' = purchases complete without a charge (testing). */
  paymentMode: 'Free' | 'Disabled' | 'Simulated' | 'MercadoPago';
  /** Free minutes per game per day before it has to be bought. */
  freeMinutesPerDay: number;
}

/** How the current user can play a game today. 'unknown' until the catalog has loaded. */
export type GameAccessState = 'owned' | 'free' | 'out' | 'unknown';

/** Rounded up, so a few seconds left still read as "1 min". */
export function freeMinutesLeft(product: StoreProduct): number {
  return Math.ceil((product.freeSecondsLeft ?? 0) / 60);
}

export function gameAccessState(product: StoreProduct | undefined): GameAccessState {
  if (!product) {
    return 'unknown';
  }
  if (product.owned || product.freeSecondsLeft == null) {
    return 'owned';
  }
  return product.freeSecondsLeft > 0 ? 'free' : 'out';
}

export interface PurchaseResult {
  status: 'Completed' | 'Pending';
  /** Set only when the buyer must leave the app to pay. */
  checkoutUrl: string | null;
}
