import { Component, OnInit, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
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
  imports: [FormsModule, RouterLink],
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
  refundReasonDrafts: Record<string, string> = {};

  private lastSeenMaster = this.realtime.lastMasterEvent();
  private lastSeenVendor = this.realtime.lastVendorOrderEvent();
  private lastSeenNotif = this.realtime.notificationPulse();

  constructor() {
    effect(() => {
      const m = this.realtime.lastMasterEvent();
      const v = this.realtime.lastVendorOrderEvent();
      const n = this.realtime.notificationPulse();
      if (m !== this.lastSeenMaster || v !== this.lastSeenVendor || n !== this.lastSeenNotif) {
        this.lastSeenMaster = m;
        this.lastSeenVendor = v;
        this.lastSeenNotif = n;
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

  refundSubOrder(sub: VendorOrderDto): void {
    this.busyOrderId.set(sub.id);
    const reason = this.refundReasonDrafts[sub.id] ?? null;
    this.orders.refundVendorOrder(sub.id, reason).subscribe({
      next: (updated) => {
        this.busyOrderId.set(null);
        delete this.refundReasonDrafts[sub.id];
        this.account.refreshNotifications();
        const updatedSub = updated.vendorOrders.find((v) => v.id === sub.id);
        const pendingApproval = updatedSub?.refundRequestStatus === 'PendingApproval';
        this.toast.show(
          this.i18n.t().ordersTitle,
          pendingApproval ? 'info' : 'success',
          pendingApproval
            ? this.i18n.pick('Refund request submitted for vendor or admin approval.', 'تم إرسال طلب الاسترداد بانتظار موافقة التاجر أو الإدارة.')
            : this.i18n.pick('Refund processed immediately.', 'تم تنفيذ الاسترداد المالي فوراً.')
        );
        this.loadOrders(false);
      },
      error: (err) => {
        this.busyOrderId.set(null);
        this.toast.show(this.i18n.t().ordersTitle, 'error', this.i18n.resolveError(err));
      }
    });
  }

  canRefund(sub: VendorOrderDto): boolean {
    return (
      (sub.status === 'Paid' || sub.status === 'Processing' || sub.status === 'Shipped' || sub.status === 'Delivered') &&
      sub.refundRequestStatus !== 'PendingApproval'
    );
  }

  requiresRefundApproval(sub: VendorOrderDto): boolean {
    return sub.status === 'Shipped' || sub.status === 'Delivered';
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
