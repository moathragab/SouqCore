import { HttpClient, HttpHeaders } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  CheckoutResponse,
  MasterOrderDto,
  WebhookProcessResult
} from '../models/api.models';

export interface CheckoutLineInput {
  productId: string;
  quantity: number;
}

export interface CreateCheckoutPayload {
  shippingCity: string;
  shippingAddress: string;
  idempotencyKey: string;
  explicitLines?: CheckoutLineInput[];
  paymentProvider?: string;
  returnUrl?: string;
  couponCode?: string | null;
}

@Injectable({ providedIn: 'root' })
export class OrdersService {
  private readonly http = inject(HttpClient);

  checkout(payload: CreateCheckoutPayload): Observable<CheckoutResponse> {
    const headers = new HttpHeaders({ 'Idempotency-Key': payload.idempotencyKey });
    return this.http.post<CheckoutResponse>('/api/v1/orders/checkout', payload, { headers });
  }

  getMyOrders(): Observable<MasterOrderDto[]> {
    return this.http.get<MasterOrderDto[]>('/api/v1/orders/my');
  }

  cancelOrder(masterOrderId: string): Observable<MasterOrderDto> {
    return this.http.post<MasterOrderDto>(`/api/v1/orders/${masterOrderId}/cancel`, {});
  }

  simulatePayment(masterOrderId: string, succeeded: boolean): Observable<WebhookProcessResult> {
    return this.http.post<WebhookProcessResult>(`/api/v1/orders/${masterOrderId}/simulate-payment`, { succeeded });
  }

  confirmPaymobCallback(queryParams: Record<string, string>): Observable<WebhookProcessResult> {
    return this.http.post<WebhookProcessResult>('/api/v1/orders/paymob/confirm', queryParams);
  }

  refundVendorOrder(vendorOrderId: string, reason?: string | null): Observable<MasterOrderDto> {
    return this.http.post<MasterOrderDto>(`/api/v1/orders/vendor-orders/${vendorOrderId}/refund`, {
      reason: reason?.trim() || null
    });
  }
}
