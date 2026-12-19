export interface StoreProduct {
  key: string;
  name: string;
  priceCop: number;
  owned: boolean;
}

export interface StoreCatalog {
  products: StoreProduct[];
  /** 'Simulated' = purchases complete without a charge (testing). */
  paymentMode: 'Simulated' | 'MercadoPago';
}

export interface PurchaseResult {
  status: 'Completed' | 'Pending';
  /** Set only when the buyer must leave the app to pay. */
  checkoutUrl: string | null;
}
