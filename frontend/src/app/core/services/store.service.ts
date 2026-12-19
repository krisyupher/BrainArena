import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { PurchaseResult, StoreCatalog } from '../models/store.model';

@Injectable({ providedIn: 'root' })
export class StoreService {
  private readonly http = inject(HttpClient);

  getCatalog(): Observable<StoreCatalog> {
    return this.http.get<StoreCatalog>('/api/store/products');
  }

  purchase(productKey: string): Observable<PurchaseResult> {
    return this.http.post<PurchaseResult>(`/api/store/products/${productKey}/purchase`, {});
  }
}
