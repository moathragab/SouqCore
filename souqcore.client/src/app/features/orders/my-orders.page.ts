import { Component, OnInit, effect, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { I18nService } from '../../core/i18n/i18n.service';
import { MasterOrderDto, VendorOrderDto } from '../../core/models/api.models';
import { AccountService } from '../../core/services/account.service';
import { CartService } from '../../core/services/cart.service';
import { ConfigService } from '../../core/services/config.service';
import { OrdersService } from '../../core/services/orders.service';
import { RealtimeService } from '../../core/services/realtime.service';
import { ToastService } from '../../core/services/toast.service';

@Component({
  selector: 'app-my-orders-page',
  standalone: true,
  imports: [RouterLink],
  templateUrl: './my-orders.page.html',
  styleUrl: './my-orders.page.css'
})
export class MyOrdersPage implements OnInit {
  readonly i18n = inject(I18nService);
  readonly config = inject(ConfigService);
  private readonly orders = inject(OrdersService);
  private readonly cart = inject(CartService);
  private readonly account = inject(AccountService);
  private readonly realtime = inject(RealtimeService);
  private readonly toast = inject(ToastService);

  readonly ordersList = signal<MasterOrderDto[]>([]);
  readonly loading = signal(true);
  readonly busyOrderId = signal<string | null>(null);

  private lastSeenMaster = this.realtime.lastMasterEvent();
  private lastSeenVendor = this.realtime.lastVendorOrderEvent();

  constructor() {
    effect(() => {
      const m = this.realtime.lastMasterEvent();
      const v = this.realtime.lastVendorOrderEvent();
      if (m !== this.lastSeenMaster || v !== this.lastSeenVendor) {
        this.lastSeenMaster = m;
        this.lastSeenVendor = v;
        this.loadOrders(false);
      }
    });
  }

  ngOnInit(): void {
    this.loadOrders();
  }

  loadOrders(showSpinner = true): void {
    if (showSpinner) this.loading.set(true);
    this.orders.getMyOrders().subscribe({
      next: (list) => {
        this.ordersList.set(list);
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.show(this.i18n.t().ordersTitle, 'error', this.i18n.resolveError(err));
      }
    });
  }

  canSimulatePayment(order: MasterOrderDto): boolean {
    return (
      Boolean(order.stripePaymentIntentId?.startsWith('pi_sim_')) &&
      this.config.config().demoAuthEnabled &&
      this.config.config().enabledPaymentProviders.includes('Simulation')
    );
  }

  simulatePaid(masterOrderId: string): void {
    this.busyOrderId.set(masterOrderId);
    this.orders.simulatePayment(masterOrderId, true).subscribe({
      next: () => {
        this.busyOrderId.set(null);
        this.cart.refresh();
        this.account.refreshNotifications();
        this.toast.show(
          this.i18n.t().ordersTitle,
          'success',
          this.i18n.pick('Payment confirmed and order placed.', 'تم تأكيد الدفع واعتماد الطلب بنجاح.')
        );
        this.loadOrders(false);
      },
      error: (err) => {
        this.busyOrderId.set(null);
        this.toast.show(this.i18n.t().ordersTitle, 'error', this.i18n.resolveError(err));
      }
    });
  }

  cancelOrder(masterOrderId: string): void {
    this.busyOrderId.set(masterOrderId);
    this.orders.cancelOrder(masterOrderId).subscribe({
      next: () => {
        this.busyOrderId.set(null);
        this.cart.refresh();
        this.account.refreshNotifications();
        this.toast.show(this.i18n.t().ordersTitle, 'info', this.i18n.pick('Order cancelled', 'تم إلغاء الطلب'));
        this.loadOrders(false);
      },
      error: (err) => {
        this.busyOrderId.set(null);
        this.toast.show(this.i18n.t().ordersTitle, 'error', this.i18n.resolveError(err));
      }
    });
  }

  refundSubOrder(vendorOrderId: string): void {
    this.busyOrderId.set(vendorOrderId);
    this.orders.refundVendorOrder(vendorOrderId).subscribe({
      next: () => {
        this.busyOrderId.set(null);
        this.account.refreshNotifications();
        this.toast.show(this.i18n.t().ordersTitle, 'success', this.i18n.pick('Refund processed', 'تم تنفيذ الاسترداد المالي'));
        this.loadOrders(false);
      },
      error: (err) => {
        this.busyOrderId.set(null);
        this.toast.show(this.i18n.t().ordersTitle, 'error', this.i18n.resolveError(err));
      }
    });
  }

  canRefund(sub: VendorOrderDto): boolean {
    return sub.status === 'Paid' || sub.status === 'Processing' || sub.status === 'Shipped' || sub.status === 'Delivered';
  }

  statusClass(status: string): string {
    switch (status) {
      case 'Paid':
      case 'Delivered':
      case 'Completed':
        return 'sc-badge sc-badge-success';
      case 'Processing':
      case 'Shipped':
        return 'sc-badge sc-badge-brand';
      case 'Reserved':
      case 'Pending':
        return 'sc-badge sc-badge-warning';
      default:
        return 'sc-badge sc-badge-danger';
    }
  }
}
