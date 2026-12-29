import { Injectable, effect, inject, signal } from '@angular/core';
import { HubConnection, HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import { I18nService } from '../i18n/i18n.service';
import { AuthService } from './auth.service';
import { ToastService } from './toast.service';

export interface MasterOrderRealtimeEvent {
  masterOrderId: string;
  orderNumber: string;
  status: string;
  updatedAtUtc: string;
}

export interface VendorOrderRealtimeEvent {
  vendorStoreId: string;
  vendorOrderId: string;
  subOrderNumber: string;
  status: string;
  updatedAtUtc: string;
}

export interface LowStockRealtimeEvent {
  vendorStoreId: string;
  productId: string;
  sku: string;
  availableQuantity: number;
  detectedAtUtc: string;
}

@Injectable({ providedIn: 'root' })
export class RealtimeService {
  private readonly auth = inject(AuthService);
  private readonly i18n = inject(I18nService);
  private readonly toast = inject(ToastService);

  private connection: HubConnection | null = null;
  private activeToken: string | null = null;
  private connectGeneration = 0;

  readonly connected = signal(false);
  readonly lastMasterEvent = signal<MasterOrderRealtimeEvent | null>(null);
  readonly lastVendorOrderEvent = signal<VendorOrderRealtimeEvent | null>(null);
  readonly lastLowStockEvent = signal<LowStockRealtimeEvent | null>(null);
  readonly notificationPulse = signal(0);

  constructor() {
    effect(() => {
      const token = this.auth.accessToken();
      if (token && token !== this.activeToken) {
        void this.connect(token);
      } else if (!token && this.connection) {
        void this.disconnect();
      }
    });
  }

  private async connect(token: string): Promise<void> {
    const gen = ++this.connectGeneration;
    await this.disconnect(false);
    if (gen !== this.connectGeneration) return;
    this.activeToken = token;

    if (typeof window === 'undefined' || !('WebSocket' in window) || !window.location?.origin?.startsWith('http')) {
      return;
    }

    try {
      const hub = new HubConnectionBuilder()
        .withUrl(`${window.location.origin}/hubs/souqcore`, {
          accessTokenFactory: () => this.auth.accessToken() ?? ''
        })
        .withAutomaticReconnect([0, 2000, 5000, 10000])
        .configureLogging(LogLevel.Warning)
        .build();

      hub.on('MasterOrderUpdated', (evt: MasterOrderRealtimeEvent) => {
        this.lastMasterEvent.set(evt);
        this.notificationPulse.update((n) => n + 1);
        this.toast.show(
          this.i18n.pick(`Order ${evt.orderNumber}`, `الطلب ${evt.orderNumber}`),
          'success',
          this.i18n.statusLabel(evt.status)
        );
      });

      hub.on('VendorOrderUpdated', (evt: VendorOrderRealtimeEvent) => {
        this.lastVendorOrderEvent.set(evt);
        this.notificationPulse.update((n) => n + 1);
        this.toast.show(
          this.i18n.pick(`Sub-order ${evt.subOrderNumber}`, `الطلب الفرعي ${evt.subOrderNumber}`),
          'info',
          this.i18n.statusLabel(evt.status)
        );
      });

      hub.on('LowStockAlert', (evt: LowStockRealtimeEvent) => {
        this.lastLowStockEvent.set(evt);
        this.notificationPulse.update((n) => n + 1);
        this.toast.show(
          this.i18n.pick(`Low Stock: ${evt.sku}`, `تنبيه مخزون: ${evt.sku}`),
          'warning',
          this.i18n.pick(`${evt.availableQuantity} units left`, `متبقي ${evt.availableQuantity} وحدات`)
        );
      });

      hub.on('NotificationReceived', (evt?: { titleEn?: string; titleAr?: string }) => {
        this.notificationPulse.update((n) => n + 1);
        if (evt?.titleEn || evt?.titleAr) {
          this.toast.show(
            this.i18n.pick(evt.titleEn || 'New Notification', evt.titleAr || evt.titleEn || 'إشعار جديد'),
            'info'
          );
        }
      });

      hub.onreconnected(() => this.connected.set(true));
      hub.onreconnecting(() => this.connected.set(false));
      hub.onclose(() => this.connected.set(false));

      this.connection = hub;
      await hub.start();
      if (gen !== this.connectGeneration) {
        await hub.stop().catch(() => {});
        return;
      }
      if (hub.state === HubConnectionState.Connected) {
        this.connected.set(true);
      }
    } catch {
      this.connected.set(false);
    }
  }

  private async disconnect(bumpGeneration = true): Promise<void> {
    if (bumpGeneration) {
      this.connectGeneration++;
    }
    this.activeToken = null;
    this.connected.set(false);
    if (this.connection) {
      const conn = this.connection;
      this.connection = null;
      try {
        await conn.stop();
      } catch {
        // Ignore teardown failures
      }
    }
  }
}
