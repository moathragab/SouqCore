import { Component, OnInit, computed, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { I18nService } from '../../core/i18n/i18n.service';
import { ProductDetail, VendorDashboardDto, VendorOrderStatus } from '../../core/models/api.models';
import { RealtimeService } from '../../core/services/realtime.service';
import { ToastService } from '../../core/services/toast.service';
import { VendorService } from '../../core/services/vendor.service';

@Component({
  selector: 'app-vendor-studio-page',
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './vendor-studio.page.html',
  styleUrl: './vendor-studio.page.css'
})
export class VendorStudioPage implements OnInit {
  readonly i18n = inject(I18nService);
  private readonly vendor = inject(VendorService);
  private readonly route = inject(ActivatedRoute);
  private readonly realtime = inject(RealtimeService);
  private readonly toast = inject(ToastService);

  readonly categories = ['Audio', 'Workspace', 'Optics', 'Lighting', 'Coffee'];
  readonly activeTab = signal<'overview' | 'catalog' | 'orders' | 'finance' | 'settings'>('overview');
  readonly dashboard = signal<VendorDashboardDto | null>(null);
  readonly loading = signal(true);
  readonly savingProduct = signal(false);
  readonly savingSettings = signal(false);
  readonly uploading = signal(false);
  readonly editingId = signal<string | null>(null);

  readonly productFilter = signal('');
  readonly orderFilter = signal<string>('ALL');

  readonly filteredProducts = computed(() => {
    const dash = this.dashboard();
    if (!dash) return [];
    const q = this.productFilter().trim().toLowerCase();
    if (!q) return dash.products;
    return dash.products.filter(
      (p) => p.sku.toLowerCase().includes(q) || p.nameEn.toLowerCase().includes(q) || p.nameAr.includes(q)
    );
  });

  readonly filteredSubOrders = computed(() => {
    const dash = this.dashboard();
    if (!dash) return [];
    const status = this.orderFilter();
    if (status === 'ALL') return dash.subOrders;
    return dash.subOrders.filter((s) => s.status === status);
  });

  formSku = '';
  formNameEn = '';
  formNameAr = '';
  formCategory = 'Audio';
  formDescEn = '';
  formDescAr = '';
  formPrice = 99;
  formInitialStock = 10;
  formImageUrl = '/images/products/aura-headphones.jpg';
  formIsActive = true;

  setNameEn = '';
  setNameAr = '';
  setDescEn = '';
  setDescAr = '';
  setSupportEmail = '';
  setSupportPhone = '';
  setOriginCity = '';
  setLogoUrl = '';
  setReturnPolicyDays = 14;
  setEstimatedShippingDays = 2;
  setIsAcceptingOrders = true;

  stockDrafts: Record<string, number> = {};
  trackingDrafts: Record<string, string> = {};
  refundNoteDrafts: Record<string, string> = {};
  private settingsHydrated = false;
  private lastSeenVo = this.realtime.lastVendorOrderEvent();
  private lastSeenLs = this.realtime.lastLowStockEvent();
  private lastSeenCfg = this.realtime.publicConfigPulse();
  private lastSeenCat = this.realtime.catalogPulse();

  constructor() {
    effect(() => {
      const vo = this.realtime.lastVendorOrderEvent();
      const ls = this.realtime.lastLowStockEvent();
      const cfg = this.realtime.publicConfigPulse();
      const cat = this.realtime.catalogPulse();
      if (vo !== this.lastSeenVo || ls !== this.lastSeenLs || cfg !== this.lastSeenCfg || cat !== this.lastSeenCat) {
        this.lastSeenVo = vo;
        this.lastSeenLs = ls;
        this.lastSeenCfg = cfg;
        this.lastSeenCat = cat;
        this.loadDashboard(false);
      }
    });
  }

  ngOnInit(): void {
    this.loadDashboard();
  }

  loadDashboard(showSpinner = true): void {
    if (showSpinner) this.loading.set(true);
    this.vendor.getDashboard().subscribe({
      next: (dash) => {
        this.dashboard.set(dash);
        for (const p of dash.products) {
          this.stockDrafts[p.id] = p.availableQuantity;
        }
        if (!this.settingsHydrated || showSpinner) {
          this.setNameEn = dash.store.nameEn;
          this.setNameAr = dash.store.nameAr;
          this.setDescEn = dash.store.descriptionEn;
          this.setDescAr = dash.store.descriptionAr;
          this.setSupportEmail = dash.store.supportEmail ?? '';
          this.setSupportPhone = dash.store.supportPhone ?? '';
          this.setOriginCity = dash.store.originCity ?? 'Cairo';
          this.setLogoUrl = dash.store.logoUrl ?? '';
          this.setReturnPolicyDays = dash.store.returnPolicyDays ?? 14;
          this.setEstimatedShippingDays = dash.store.estimatedShippingDays ?? 2;
          this.setIsAcceptingOrders = dash.store.isAcceptingOrders ?? true;
          this.settingsHydrated = true;
        }

        const editParam = this.route.snapshot.queryParamMap.get('edit');
        if (editParam && !this.editingId()) {
          const targetProd = dash.products.find((p) => p.id === editParam);
          if (targetProd) {
            this.startEdit(targetProd);
          }
        }
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.show(this.i18n.t().vendorStudioTitle, 'error', this.i18n.resolveError(err));
      }
    });
  }

  onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;

    this.uploading.set(true);
    this.vendor.uploadMedia(file).subscribe({
      next: (res) => {
        this.uploading.set(false);
        this.formImageUrl = res.url;
        this.toast.show(this.i18n.t().uploadImageBtn, 'success', res.url);
      },
      error: (err) => {
        this.uploading.set(false);
        this.toast.show(this.i18n.t().uploadImageBtn, 'error', this.i18n.resolveError(err));
      }
    });
  }

  startEdit(p: ProductDetail): void {
    this.editingId.set(p.id);
    this.formNameEn = p.nameEn;
    this.formNameAr = p.nameAr;
    this.formCategory = p.category;
    this.formDescEn = p.descriptionEn;
    this.formDescAr = p.descriptionAr;
    this.formPrice = p.price;
    this.formImageUrl = p.imageUrl;
    this.formIsActive = p.isActive ?? true;
    this.activeTab.set('catalog');
  }

  resetProductForm(): void {
    this.editingId.set(null);
    this.formSku = '';
    this.formNameEn = '';
    this.formNameAr = '';
    this.formCategory = 'Audio';
    this.formDescEn = '';
    this.formDescAr = '';
    this.formPrice = 99;
    this.formInitialStock = 10;
    this.formImageUrl = '/images/products/aura-headphones.jpg';
    this.formIsActive = true;
  }

  saveProduct(): void {
    this.savingProduct.set(true);
    const editId = this.editingId();
    const request$ = editId
      ? this.vendor.updateProductDetails(editId, {
          nameEn: this.formNameEn,
          nameAr: this.formNameAr,
          category: this.formCategory,
          descriptionEn: this.formDescEn,
          descriptionAr: this.formDescAr,
          price: this.formPrice,
          imageUrl: this.formImageUrl,
          isActive: this.formIsActive
        })
      : this.vendor.createProduct({
          sku: this.formSku,
          nameEn: this.formNameEn,
          nameAr: this.formNameAr,
          category: this.formCategory,
          descriptionEn: this.formDescEn,
          descriptionAr: this.formDescAr,
          price: this.formPrice,
          currency: 'USD',
          imageUrl: this.formImageUrl,
          initialStock: this.formInitialStock,
          lowStockThreshold: 3
        });

    request$.subscribe({
      next: () => {
        this.savingProduct.set(false);
        this.toast.show(this.i18n.t().saveProduct, 'success');
        this.resetProductForm();
        this.loadDashboard(false);
      },
      error: (err) => {
        this.savingProduct.set(false);
        this.toast.show(this.i18n.t().saveProduct, 'error', this.i18n.resolveError(err));
      }
    });
  }

  saveStock(p: ProductDetail): void {
    const qty = this.stockDrafts[p.id];
    this.vendor.updateProductStock(p.id, null, qty).subscribe({
      next: () => {
        this.toast.show(p.sku, 'success', this.i18n.pick('Stock updated', 'تم تحديث المخزون'));
        this.loadDashboard(false);
      },
      error: (err) => this.toast.show(p.sku, 'error', this.i18n.resolveError(err))
    });
  }

  advanceOrder(vendorOrderId: string, status: VendorOrderStatus): void {
    const tracking = this.trackingDrafts[vendorOrderId] ?? null;
    this.vendor.advanceOrderStatus(vendorOrderId, status, tracking).subscribe({
      next: () => {
        this.toast.show(this.i18n.statusLabel(status), 'success');
        this.loadDashboard(false);
      },
      error: (err) => this.toast.show(this.i18n.t().vendorOrdersQueue, 'error', this.i18n.resolveError(err))
    });
  }

  reviewRefund(vendorOrderId: string, approve: boolean): void {
    const note = this.refundNoteDrafts[vendorOrderId] ?? null;
    this.vendor.reviewOrderRefund(vendorOrderId, approve, note).subscribe({
      next: () => {
        delete this.refundNoteDrafts[vendorOrderId];
        this.toast.show(
          this.i18n.t().vendorOrdersQueue,
          approve ? 'success' : 'info',
          approve
            ? this.i18n.pick('Refund approved and settled.', 'تمت الموافقة على الاسترداد وتنفيذه.')
            : this.i18n.pick('Refund request declined.', 'تم رفض طلب الاسترداد.')
        );
        this.loadDashboard(false);
      },
      error: (err) => this.toast.show(this.i18n.t().vendorOrdersQueue, 'error', this.i18n.resolveError(err))
    });
  }

  saveStoreSettings(): void {
    this.savingSettings.set(true);
    this.vendor
      .updateStoreSettings({
        nameEn: this.setNameEn,
        nameAr: this.setNameAr,
        descriptionEn: this.setDescEn,
        descriptionAr: this.setDescAr,
        supportEmail: this.setSupportEmail || null,
        supportPhone: this.setSupportPhone || null,
        originCity: this.setOriginCity || null,
        logoUrl: this.setLogoUrl || null,
        returnPolicyDays: Number(this.setReturnPolicyDays),
        estimatedShippingDays: Number(this.setEstimatedShippingDays),
        isAcceptingOrders: this.setIsAcceptingOrders
      })
      .subscribe({
        next: () => {
          this.savingSettings.set(false);
          this.toast.show(
            this.i18n.t().tabVendorSettings,
            'success',
            this.i18n.pick('Store settings saved.', 'تم حفظ إعدادات المتجر بنجاح.')
          );
          this.loadDashboard(false);
        },
        error: (err) => {
          this.savingSettings.set(false);
          this.toast.show(this.i18n.t().tabVendorSettings, 'error', this.i18n.resolveError(err));
        }
      });
  }
}
