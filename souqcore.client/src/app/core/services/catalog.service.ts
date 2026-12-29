import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  CouponPreviewDto,
  InfrastructureHealthReport,
  PagedResult,
  ProductDetail,
  ProductReviewsSummaryDto,
  ProductSummary,
  VendorSummary
} from '../models/api.models';

export interface ProductSearchFilter {
  searchText?: string;
  category?: string;
  vendorStoreId?: string;
  minPrice?: number | null;
  maxPrice?: number | null;
  inStockOnly?: boolean;
  sortBy?: string;
  page?: number;
  pageSize?: number;
}

@Injectable({ providedIn: 'root' })
export class CatalogService {
  private readonly http = inject(HttpClient);

  searchProducts(filter: ProductSearchFilter): Observable<PagedResult<ProductSummary>> {
    let params = new HttpParams();
    if (filter.searchText?.trim()) params = params.set('searchText', filter.searchText.trim());
    if (filter.category) params = params.set('category', filter.category);
    if (filter.vendorStoreId) params = params.set('vendorStoreId', filter.vendorStoreId);
    if (filter.minPrice !== null && filter.minPrice !== undefined) {
      params = params.set('minPrice', String(filter.minPrice));
    }
    if (filter.maxPrice !== null && filter.maxPrice !== undefined) {
      params = params.set('maxPrice', String(filter.maxPrice));
    }
    if (filter.inStockOnly) params = params.set('inStockOnly', 'true');
    if (filter.sortBy) params = params.set('sortBy', filter.sortBy);
    params = params.set('page', String(filter.page ?? 1));
    params = params.set('pageSize', String(filter.pageSize ?? 20));

    return this.http.get<PagedResult<ProductSummary>>('/api/v1/catalog/products', { params });
  }

  getProduct(productId: string): Observable<ProductDetail> {
    return this.http.get<ProductDetail>(`/api/v1/catalog/products/${productId}`);
  }

  getApprovedVendors(): Observable<VendorSummary[]> {
    return this.http.get<VendorSummary[]>('/api/v1/catalog/vendors');
  }

  getProductReviews(productId: string): Observable<ProductReviewsSummaryDto> {
    return this.http.get<ProductReviewsSummaryDto>(`/api/v1/catalog/products/${productId}/reviews`);
  }

  submitProductReview(
    productId: string,
    payload: { rating: number; title: string; comment: string }
  ): Observable<ProductReviewsSummaryDto> {
    return this.http.post<ProductReviewsSummaryDto>(`/api/v1/catalog/products/${productId}/reviews`, payload);
  }

  validateCoupon(code: string, subtotalUsd: number): Observable<CouponPreviewDto> {
    const params = new HttpParams().set('code', code).set('subtotalUsd', String(subtotalUsd));
    return this.http.get<CouponPreviewDto>('/api/v1/catalog/coupons/validate', { params });
  }

  getHealth(): Observable<InfrastructureHealthReport> {
    return this.http.get<InfrastructureHealthReport>('/api/health');
  }
}
