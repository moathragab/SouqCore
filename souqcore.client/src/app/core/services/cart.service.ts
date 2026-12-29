import { HttpClient } from '@angular/common/http';
import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { Observable, firstValueFrom, tap } from 'rxjs';
import { CartDto } from '../models/api.models';
import { AuthService } from './auth.service';

@Injectable({ providedIn: 'root' })
export class CartService {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);

  readonly cart = signal<CartDto | null>(null);
  readonly loading = signal(false);
  readonly itemCount = computed(() => this.cart()?.totalItemCount ?? 0);

  constructor() {
    effect(() => {
      const user = this.auth.user();
      if (user?.role === 'Customer' && this.auth.accessToken()) {
        void this.refresh();
      } else {
        this.cart.set(null);
      }
    });
  }

  async refresh(): Promise<void> {
    if (this.auth.role() !== 'Customer') {
      this.cart.set(null);
      return;
    }
    this.loading.set(true);
    try {
      const dto = await firstValueFrom(this.http.get<CartDto>('/api/v1/cart'));
      this.cart.set(dto);
    } catch {
      // Handled gracefully by callers
    } finally {
      this.loading.set(false);
    }
  }

  addItem(productId: string, quantity = 1): Observable<CartDto> {
    return this.http
      .post<CartDto>('/api/v1/cart/items', { productId, quantity })
      .pipe(tap((dto) => this.cart.set(dto)));
  }

  updateQuantity(productId: string, quantity: number): Observable<CartDto> {
    return this.http
      .put<CartDto>(`/api/v1/cart/items/${productId}`, { quantity })
      .pipe(tap((dto) => this.cart.set(dto)));
  }

  clear(): Observable<void> {
    return this.http.delete<void>('/api/v1/cart').pipe(tap(() => this.cart.set(null)));
  }
}
