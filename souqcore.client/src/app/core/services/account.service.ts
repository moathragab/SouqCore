import { HttpClient } from '@angular/common/http';
import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { Observable, tap } from 'rxjs';
import {
  AccountSettingsDto,
  CustomerAddressDto,
  NotificationsResponseDto,
  ProductSummary,
  UserNotificationDto
} from '../models/api.models';
import { AuthService } from './auth.service';
import { RealtimeService } from './realtime.service';

export interface SaveAddressPayload {
  label: string;
  recipientName: string;
  phone: string;
  city: string;
  streetAddress: string;
  postalCode?: string | null;
  isDefault: boolean;
}

@Injectable({ providedIn: 'root' })
export class AccountService {
  private readonly http = inject(HttpClient);
  private readonly auth = inject(AuthService);
  private readonly realtime = inject(RealtimeService);

  readonly notifications = signal<UserNotificationDto[]>([]);
  readonly unreadCount = signal(0);
  readonly wishlistIds = signal<Set<string>>(new Set());
  readonly wishlistProducts = signal<ProductSummary[]>([]);
  readonly hasWishlist = computed(() => this.wishlistProducts().length > 0);

  constructor() {
    effect(() => {
      const user = this.auth.user();
      if (user) {
        this.refreshNotifications();
        if (user.role === 'Customer') {
          this.refreshWishlist();
        } else {
          this.wishlistIds.set(new Set());
          this.wishlistProducts.set([]);
        }
      } else {
        this.notifications.set([]);
        this.unreadCount.set(0);
        this.wishlistIds.set(new Set());
        this.wishlistProducts.set([]);
      }
    });

    effect(() => {
      const pulse = this.realtime.notificationPulse();
      if (pulse > 0 && this.auth.isAuthenticated()) {
        this.refreshNotifications();
      }
    });
  }

  refreshNotifications(): void {
    this.http.get<NotificationsResponseDto>('/api/v1/notifications').subscribe({
      next: (res) => {
        this.notifications.set(res.items);
        this.unreadCount.set(res.unreadCount);
      },
      error: () => {}
    });
  }

  markNotificationRead(id: string): void {
    this.http.patch(`/api/v1/notifications/${id}/read`, {}).subscribe({
      next: () => this.refreshNotifications(),
      error: () => {}
    });
  }

  markAllNotificationsRead(): void {
    this.http.post('/api/v1/notifications/read-all', {}).subscribe({
      next: () => this.refreshNotifications(),
      error: () => {}
    });
  }

  refreshWishlist(): void {
    this.http.get<ProductSummary[]>('/api/v1/wishlist').subscribe({
      next: (items) => {
        this.wishlistProducts.set(items);
        this.wishlistIds.set(new Set(items.map((x) => x.id)));
      },
      error: () => {}
    });
  }

  toggleWishlist(productId: string): Observable<{ productId: string; isWishlisted: boolean }> {
    return this.http.post<{ productId: string; isWishlisted: boolean }>(`/api/v1/wishlist/${productId}/toggle`, {}).pipe(
      tap(() => this.refreshWishlist())
    );
  }

  getSettings(): Observable<AccountSettingsDto> {
    return this.http.get<AccountSettingsDto>('/api/v1/account/settings');
  }

  updateSettings(payload: {
    fullName: string;
    phoneNumber: string | null;
    preferredLanguage: 'en' | 'ar';
    notifyOrderUpdates: boolean;
    notifyPromotions: boolean;
  }): Observable<AccountSettingsDto> {
    return this.http.put<AccountSettingsDto>('/api/v1/account/settings', payload).pipe(
      tap((updated) => this.auth.patchUserName(updated.fullName))
    );
  }

  changePassword(currentPassword: string, newPassword: string): Observable<void> {
    return this.http.post<void>('/api/v1/account/change-password', { currentPassword, newPassword });
  }

  addAddress(payload: SaveAddressPayload): Observable<CustomerAddressDto[]> {
    return this.http.post<CustomerAddressDto[]>('/api/v1/account/addresses', payload);
  }

  updateAddress(addressId: string, payload: SaveAddressPayload): Observable<CustomerAddressDto[]> {
    return this.http.put<CustomerAddressDto[]>(`/api/v1/account/addresses/${addressId}`, payload);
  }

  deleteAddress(addressId: string): Observable<CustomerAddressDto[]> {
    return this.http.delete<CustomerAddressDto[]>(`/api/v1/account/addresses/${addressId}`);
  }
}
