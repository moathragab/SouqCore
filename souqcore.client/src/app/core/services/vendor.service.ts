import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  MasterOrderDto,
  ProductDetail,
  VendorDashboardDto,
  VendorOrderDto,
  VendorOrderStatus
} from '../models/api.models';

export interface CreateProductPayload {
  sku: string;
  nameEn: string;
  nameAr: string;
  category: string;
  descriptionEn: string;
  descriptionAr: string;
  price: number;
  currency: string;
  imageUrl: string;
  initialStock: number;
  lowStockThreshold: number;
}

export interface UpdateProductDetailsPayload {
  nameEn: string;
  nameAr: string;
  category: string;
  descriptionEn: string;
  descriptionAr: string;
  price: number;
  imageUrl: string;
  isActive: boolean;
}

@Injectable({ providedIn: 'root' })
export class VendorService {
  private readonly http = inject(HttpClient);

  getDashboard(): Observable<VendorDashboardDto> {
    return this.http.get<VendorDashboardDto>('/api/v1/vendor/dashboard');
  }

  createProduct(payload: CreateProductPayload): Observable<ProductDetail> {
    return this.http.post<ProductDetail>('/api/v1/vendor/products', payload);
  }

  updateProductDetails(productId: string, payload: UpdateProductDetailsPayload): Observable<ProductDetail> {
    return this.http.put<ProductDetail>(`/api/v1/vendor/products/${productId}`, payload);
  }

  updateProductStock(productId: string, newPrice: number | null, newAvailableStock: number | null): Observable<ProductDetail> {
    return this.http.patch<ProductDetail>(`/api/v1/vendor/products/${productId}/stock`, {
      newPrice,
      newAvailableStock
    });
  }

  uploadMedia(file: File): Observable<{ url: string }> {
    const form = new FormData();
    form.append('file', file);
    return this.http.post<{ url: string }>('/api/v1/vendor/media/upload', form);
  }

  advanceOrderStatus(
    vendorOrderId: string,
    targetStatus: VendorOrderStatus,
    trackingCode?: string | null
  ): Observable<VendorOrderDto> {
    return this.http.patch<VendorOrderDto>(`/api/v1/vendor/orders/${vendorOrderId}/status`, {
      targetStatus,
      trackingCode: trackingCode?.trim() || null
    });
  }

  reviewOrderRefund(
    vendorOrderId: string,
    approve: boolean,
    note?: string | null
  ): Observable<MasterOrderDto> {
    return this.http.post<MasterOrderDto>(`/api/v1/vendor/orders/${vendorOrderId}/refund-decision`, {
      approve,
      note: note?.trim() || null
    });
  }

  updateStoreSettings(payload: {
    nameEn: string;
    nameAr: string;
    descriptionEn: string;
    descriptionAr: string;
    supportEmail: string | null;
    supportPhone: string | null;
    originCity: string | null;
    logoUrl: string | null;
    returnPolicyDays: number;
    estimatedShippingDays: number;
    isAcceptingOrders: boolean;
  }) {
    return this.http.put('/api/v1/vendor/settings', payload);
  }
}
