import { Component, OnInit, computed, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { I18nService } from '../../core/i18n/i18n.service';
import {
  AdminDashboardDto,
  AdminOrderSummaryDto,
  AdminProductDto,
  AdminUserDto,
  AdminVendorDto,
  CouponDiscountType,
  CouponDto,
  InfrastructureHealthReport,
  PlatformSettingsDto
} from '../../core/models/api.models';
import { AdminService } from '../../core/services/admin.service';
import { AuthService } from '../../core/services/auth.service';
import { CatalogService } from '../../core/services/catalog.service';
import { ConfigService } from '../../core/services/config.service';
import { OrdersService } from '../../core/services/orders.service';
import { RealtimeService } from '../../core/services/realtime.service';
import { ToastService } from '../../core/services/toast.service';

@Component({
  selector: 'app-admin-console-page',
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './admin-console.page.html',
  styleUrl: './admin-console.page.css'
})
export class AdminConsolePage implements OnInit {
  readonly i18n = inject(I18nService);
  readonly auth = inject(AuthService);
  private readonly admin = inject(AdminService);
  private readonly catalog = inject(CatalogService);
  private readonly config = inject(ConfigService);
  private readonly ordersApi = inject(OrdersService);
  private readonly realtime = inject(RealtimeService);
  private readonly toast = inject(ToastService);

  readonly activeTab = signal<'overview' | 'users' | 'studios' | 'catalog' | 'orders' | 'coupons' | 'settings'>('overview');
  readonly dashboard = signal<AdminDashboardDto | null>(null);
  readonly health = signal<InfrastructureHealthReport | null>(null);
  readonly users = signal<AdminUserDto[]>([]);
  readonly products = signal<AdminProductDto[]>([]);
  readonly orders = signal<AdminOrderSummaryDto[]>([]);
  readonly coupons = signal<CouponDto[]>([]);
  readonly loading = signal(true);

  readonly userSearch = signal('');
  readonly productSearch = signal('');
  readonly orderStatusFilter = signal('ALL');

  readonly filteredUsers = computed(() => {
    const q = this.userSearch().trim().toLowerCase();
    if (!q) return this.users();
    return this.users().filter(
      (u) => u.email.toLowerCase().includes(q) || u.fullName.toLowerCase().includes(q) || u.role.toLowerCase().includes(q)
    );
  });

  readonly filteredProducts = computed(() => {
    const q = this.productSearch().trim().toLowerCase();
    if (!q) return this.products();
    return this.products().filter(
      (p) => p.sku.toLowerCase().includes(q) || p.nameEn.toLowerCase().includes(q) || p.nameAr.includes(q)
    );
  });

  readonly filteredOrders = computed(() => {
    const st = this.orderStatusFilter();
    if (st === 'ALL') return this.orders();
    return this.orders().filter((o) => o.order.status === st);
  });

  commissionDrafts: Record<string, number> = {};
  noteDrafts: Record<string, string> = {};

  newCouponCode = '';
  newCouponType: CouponDiscountType = 'Percentage';
  newCouponValue = 15;
  newCouponMin = 50;
  newCouponMaxUses = 100;

  platformSettings: PlatformSettingsDto = {
    defaultCommissionRate: 0.1,
    reservationTimeoutMinutes: 15,
    usdToEgpRate: 50,
    supportEmail: 'concierge@souqcore.com',
    announcementEn: '',
    announcementAr: '',
    announcementEnabled: true
  };
  defaultCommissionPct = 10;

  private lastMasterEvt = this.realtime.lastMasterEvent();
  private lastVendorEvt = this.realtime.lastVendorOrderEvent();
  private lastCatPulse = this.realtime.catalogPulse();
  private lastCfgPulse = this.realtime.publicConfigPulse();

  constructor() {
    effect(() => {
      const m = this.realtime.lastMasterEvent();
      const v = this.realtime.lastVendorOrderEvent();
      const c = this.realtime.catalogPulse();
      const cfg = this.realtime.publicConfigPulse();
      if (m !== this.lastMasterEvt || v !== this.lastVendorEvt || c !== this.lastCatPulse || cfg !== this.lastCfgPulse) {
        this.lastMasterEvt = m;
        this.lastVendorEvt = v;
        this.lastCatPulse = c;
        this.lastCfgPulse = cfg;
        this.loadAll(false);
      }
    });
  }

  ngOnInit(): void {
    this.loadAll();
  }

  loadAll(showSpinner = true): void {
    if (showSpinner) this.loading.set(true);
    this.admin.getDashboard().subscribe({
      next: (dash) => {
        this.dashboard.set(dash);
        for (const v of dash.vendors) {
          this.commissionDrafts[v.id] = Math.round(v.commissionRate * 100);
        }
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.show(this.i18n.t().adminConsoleTitle, 'error', this.i18n.resolveError(err));
      }
    });

    this.catalog.getHealth().subscribe({ next: (h) => this.health.set(h), error: () => {} });
    this.admin.getUsers().subscribe({ next: (u) => this.users.set(u), error: () => {} });
    this.admin.getCatalog().subscribe({ next: (p) => this.products.set(p), error: () => {} });
    this.admin.getOrders().subscribe({ next: (o) => this.orders.set(o), error: () => {} });
    this.admin.getCoupons().subscribe({ next: (c) => this.coupons.set(c), error: () => {} });
    this.admin.getSettings().subscribe({
      next: (s) => {
        this.platformSettings = { ...s };
        this.defaultCommissionPct = Math.round(s.defaultCommissionRate * 100);
      },
      error: () => {}
    });
  }

  review(vendor: AdminVendorDto, approve: boolean): void {
    const pct = this.commissionDrafts[vendor.id];
    const decimalRate = Number.isFinite(pct) ? Math.max(0, Math.min(0.5, pct / 100)) : null;
    const note = this.noteDrafts[vendor.id] || null;

    this.admin.reviewVendor(vendor.id, approve, decimalRate, note).subscribe({
      next: () => {
        this.toast.show(
          this.i18n.pick(vendor.nameEn, vendor.nameAr),
          approve ? 'success' : 'warning',
          this.i18n.statusLabel(approve ? 'Approved' : 'Suspended')
        );
        this.loadAll();
      },
      error: (err) => this.toast.show(this.i18n.t().vendorGovernanceTitle, 'error', this.i18n.resolveError(err))
    });
  }

  toggleUser(user: AdminUserDto): void {
    this.admin.setUserActive(user.id, !user.isActive).subscribe({
      next: (updated) => {
        this.users.update((list) => list.map((u) => (u.id === updated.id ? updated : u)));
        this.toast.show(updated.fullName, updated.isActive ? 'success' : 'warning');
      },
      error: (err) => this.toast.show(this.i18n.t().tabAdminUsers, 'error', this.i18n.resolveError(err))
    });
  }

  toggleProduct(p: AdminProductDto): void {
    this.admin.moderateProduct(p.id, !p.isActive).subscribe({
      next: (updated) => {
        this.products.update((list) => list.map((item) => (item.id === updated.id ? updated : item)));
        this.toast.show(updated.sku, updated.isActive ? 'success' : 'warning');
      },
      error: (err) => this.toast.show(this.i18n.t().tabAdminCatalog, 'error', this.i18n.resolveError(err))
    });
  }

  createCoupon(): void {
    this.admin
      .createCoupon({
        code: this.newCouponCode,
        discountType: this.newCouponType,
        discountValue: Number(this.newCouponValue),
        minimumOrderAmount: Number(this.newCouponMin),
        maxUses: Number(this.newCouponMaxUses),
        validDays: 90
      })
      .subscribe({
        next: (created) => {
          this.coupons.update((list) => [created, ...list]);
          this.newCouponCode = '';
          this.toast.show(created.code, 'success', this.i18n.pick('Promo code created.', 'تم إنشاء كود الخصم.'));
        },
        error: (err) => this.toast.show(this.i18n.t().tabAdminCoupons, 'error', this.i18n.resolveError(err))
      });
  }

  toggleCoupon(c: CouponDto): void {
    this.admin.toggleCoupon(c.id, !c.isActive).subscribe({
      next: (updated) => {
        this.coupons.update((list) => list.map((x) => (x.id === updated.id ? updated : x)));
      },
      error: (err) => this.toast.show(c.code, 'error', this.i18n.resolveError(err))
    });
  }

  savePlatformSettings(): void {
    const payload: PlatformSettingsDto = {
      ...this.platformSettings,
      defaultCommissionRate: Math.max(0, Math.min(0.5, this.defaultCommissionPct / 100))
    };
    this.admin.updateSettings(payload).subscribe({
      next: (saved) => {
        this.platformSettings = { ...saved };
        void this.config.load();
        this.toast.show(
          this.i18n.t().tabAdminSettings,
          'success',
          this.i18n.pick('Platform settings updated.', 'تم تحديث إعدادات المنصة.')
        );
      },
      error: (err) => this.toast.show(this.i18n.t().tabAdminSettings, 'error', this.i18n.resolveError(err))
    });
  }

  refundSubOrder(vendorOrderId: string): void {
    this.ordersApi.refundVendorOrder(vendorOrderId).subscribe({
      next: () => {
        this.toast.show(
          this.i18n.t().tabAdminOrders,
          'success',
          this.i18n.pick('Sub-order refunded and ledger reversed.', 'تم استرداد الطلب الفرعي وعكس القيد المالي.')
        );
        this.loadAll(false);
      },
      error: (err) => this.toast.show(this.i18n.t().tabAdminOrders, 'error', this.i18n.resolveError(err))
    });
  }

  reviewSubOrderRefund(vendorOrderId: string, approve: boolean): void {
    this.admin.reviewOrderRefund(vendorOrderId, approve).subscribe({
      next: () => {
        this.toast.show(
          this.i18n.t().tabAdminOrders,
          approve ? 'success' : 'info',
          approve
            ? this.i18n.pick('Refund approved and settled.', 'تمت الموافقة على الاسترداد وتنفيذه.')
            : this.i18n.pick('Refund request declined.', 'تم رفض طلب الاسترداد.')
        );
        this.loadAll(false);
      },
      error: (err) => this.toast.show(this.i18n.t().tabAdminOrders, 'error', this.i18n.resolveError(err))
    });
  }

  orderStatusClass(status: string): string {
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

  releaseExpired(): void {
    this.admin.releaseExpiredReservations().subscribe({
      next: (res) => {
        this.toast.show(
          this.i18n.t().releaseExpiredBtn,
          'info',
          this.i18n.pick(`Released ${res.releasedCount} expired holds.`, `تم تحرير ${res.releasedCount} حجز منتهي.`)
        );
        this.loadAll();
      },
      error: (err) => this.toast.show(this.i18n.t().releaseExpiredBtn, 'error', this.i18n.resolveError(err))
    });
  }
}
