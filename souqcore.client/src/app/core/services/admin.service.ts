import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  AdminDashboardDto,
  AdminOrderSummaryDto,
  AdminProductDto,
  AdminUserDto,
  AdminVendorDto,
  CouponDiscountType,
  CouponDto,
  InfrastructureHealthReport,
  MasterOrderDto,
  PlatformSettingsDto
} from '../models/api.models';

@Injectable({ providedIn: 'root' })
export class AdminService {
  private readonly http = inject(HttpClient);

  getDashboard(): Observable<AdminDashboardDto> {
    return this.http.get<AdminDashboardDto>('/api/v1/admin/dashboard');
  }

  reviewVendor(
    vendorStoreId: string,
    approve: boolean,
    commissionRate?: number | null,
    note?: string | null
  ): Observable<AdminVendorDto> {
    return this.http.patch<AdminVendorDto>(`/api/v1/admin/vendors/${vendorStoreId}/review`, {
      approve,
      commissionRate: commissionRate ?? null,
      note: note ?? null
    });
  }

  getUsers(): Observable<AdminUserDto[]> {
    return this.http.get<AdminUserDto[]>('/api/v1/admin/users');
  }

  setUserActive(userId: string, isActive: boolean): Observable<AdminUserDto> {
    return this.http.patch<AdminUserDto>(`/api/v1/admin/users/${userId}/status`, { isActive });
  }

  getCatalog(): Observable<AdminProductDto[]> {
    return this.http.get<AdminProductDto[]>('/api/v1/admin/catalog');
  }

  moderateProduct(productId: string, isActive: boolean): Observable<AdminProductDto> {
    return this.http.patch<AdminProductDto>(`/api/v1/admin/catalog/${productId}/moderate`, { isActive });
  }

  getOrders(): Observable<AdminOrderSummaryDto[]> {
    return this.http.get<AdminOrderSummaryDto[]>('/api/v1/admin/orders');
  }

  reviewOrderRefund(
    vendorOrderId: string,
    approve: boolean,
    note?: string | null
  ): Observable<MasterOrderDto> {
    return this.http.post<MasterOrderDto>(`/api/v1/admin/orders/vendor-orders/${vendorOrderId}/refund-decision`, {
      approve,
      note: note?.trim() || null
    });
  }

  getCoupons(): Observable<CouponDto[]> {
    return this.http.get<CouponDto[]>('/api/v1/admin/coupons');
  }

  createCoupon(payload: {
    code: string;
    discountType: CouponDiscountType;
    discountValue: number;
    minimumOrderAmount: number;
    maxUses: number;
    validDays: number;
  }): Observable<CouponDto> {
    return this.http.post<CouponDto>('/api/v1/admin/coupons', payload);
  }

  toggleCoupon(couponId: string, isActive: boolean): Observable<CouponDto> {
    return this.http.patch<CouponDto>(`/api/v1/admin/coupons/${couponId}/toggle`, { isActive });
  }

  getSettings(): Observable<PlatformSettingsDto> {
    return this.http.get<PlatformSettingsDto>('/api/v1/admin/settings');
  }

  updateSettings(payload: PlatformSettingsDto): Observable<PlatformSettingsDto> {
    return this.http.put<PlatformSettingsDto>('/api/v1/admin/settings', payload);
  }

  releaseExpiredReservations(): Observable<{ releasedCount: number }> {
    return this.http.post<{ releasedCount: number }>('/api/v1/admin/jobs/release-expired-reservations', {});
  }
}
