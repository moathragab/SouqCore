import { Component, OnDestroy, OnInit, computed, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { I18nService } from '../../core/i18n/i18n.service';
import { ProductSummary, VendorSummary } from '../../core/models/api.models';
import { AccountService } from '../../core/services/account.service';
import { AuthService } from '../../core/services/auth.service';
import { CartService } from '../../core/services/cart.service';
import { CatalogService } from '../../core/services/catalog.service';
import { ConfigService } from '../../core/services/config.service';
import { RealtimeService } from '../../core/services/realtime.service';
import { ToastService } from '../../core/services/toast.service';

@Component({
  selector: 'app-storefront-page',
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './storefront.page.html',
  styleUrl: './storefront.page.css'
})
export class StorefrontPage implements OnInit, OnDestroy {
  readonly i18n = inject(I18nService);
  readonly auth = inject(AuthService);
  readonly config = inject(ConfigService);
  readonly account = inject(AccountService);
  private readonly catalog = inject(CatalogService);
  private readonly cart = inject(CartService);
  private readonly realtime = inject(RealtimeService);
  private readonly toast = inject(ToastService);
  private readonly router = inject(Router);

  readonly categories = ['', 'Audio', 'Workspace', 'Optics', 'Lighting', 'Coffee'];

  readonly vendors = signal<VendorSummary[]>([]);
  readonly products = signal<ProductSummary[]>([]);
  readonly totalCount = signal(0);
  readonly loading = signal(true);
  readonly addingId = signal<string | null>(null);

  readonly searchText = signal('');
  readonly selectedCategory = signal('');
  readonly selectedVendorId = signal('');
  readonly minPrice = signal<number | null>(null);
  readonly maxPrice = signal<number | null>(null);
  readonly inStockOnly = signal(false);
  readonly sortBy = signal('featured');
  readonly page = signal(1);
  readonly pageSize = 12;

  readonly isPreviewRole = computed(() => this.auth.role() === 'Vendor' || this.auth.role() === 'Admin');
  readonly pausedVendorIds = computed(
    () => new Set(this.vendors().filter((v) => v.isAcceptingOrders === false).map((v) => v.id))
  );
  readonly totalPages = computed(() => Math.max(1, Math.ceil(this.totalCount() / this.pageSize)));
  private searchDebounce: ReturnType<typeof setTimeout> | null = null;
  private lastCatalogPulse = this.realtime.catalogPulse();

  constructor() {
    effect(() => {
      const pulse = this.realtime.catalogPulse();
      if (pulse !== this.lastCatalogPulse) {
        this.lastCatalogPulse = pulse;
        this.loadVendors();
        this.loadProducts();
      }
    });
  }

  private loadVendors(): void {
    this.catalog.getApprovedVendors().subscribe({
      next: (list) => this.vendors.set(list),
      error: () => {}
    });
  }

  ngOnInit(): void {
    this.loadVendors();
    this.loadProducts();
  }

  ngOnDestroy(): void {
    if (this.searchDebounce) {
      clearTimeout(this.searchDebounce);
      this.searchDebounce = null;
    }
  }

  onSearchChange(value: string): void {
    this.searchText.set(value);
    this.scheduleFilteredReload();
  }

  onPriceFilterChange(kind: 'min' | 'max', value: number | null): void {
    if (kind === 'min') this.minPrice.set(value);
    else this.maxPrice.set(value);
    this.scheduleFilteredReload();
  }

  private scheduleFilteredReload(): void {
    if (this.searchDebounce) clearTimeout(this.searchDebounce);
    this.searchDebounce = setTimeout(() => {
      this.page.set(1);
      this.loadProducts();
    }, 280);
  }

  selectCategory(cat: string): void {
    this.selectedCategory.set(cat);
    this.page.set(1);
    this.loadProducts();
  }

  selectVendor(vendorId: string): void {
    this.selectedVendorId.set(vendorId);
    this.page.set(1);
    this.loadProducts();
  }

  resetFilters(): void {
    this.searchText.set('');
    this.selectedCategory.set('');
    this.selectedVendorId.set('');
    this.minPrice.set(null);
    this.maxPrice.set(null);
    this.inStockOnly.set(false);
    this.sortBy.set('featured');
    this.page.set(1);
    this.loadProducts();
  }

  goToPage(nextPage: number): void {
    this.page.set(nextPage);
    this.loadProducts();
  }

  loadProducts(): void {
    this.loading.set(true);
    this.catalog
      .searchProducts({
        searchText: this.searchText(),
        category: this.selectedCategory() || undefined,
        vendorStoreId: this.selectedVendorId() || undefined,
        minPrice: this.minPrice(),
        maxPrice: this.maxPrice(),
        inStockOnly: this.inStockOnly(),
        sortBy: this.sortBy(),
        page: this.page(),
        pageSize: this.pageSize
      })
      .subscribe({
        next: (res) => {
          this.products.set(res.items);
          this.totalCount.set(res.totalCount);
          this.loading.set(false);
        },
        error: (err) => {
          this.loading.set(false);
          this.toast.show(this.i18n.t().navShop, 'error', this.i18n.resolveError(err));
        }
      });
  }

  addToCart(product: ProductSummary): void {
    if (this.auth.role() !== 'Customer') {
      this.toast.show(this.i18n.t().navSignIn, 'info', this.i18n.t().customerRequiredNotice);
      void this.router.navigate(['/auth']);
      return;
    }

    this.addingId.set(product.id);
    this.cart.addItem(product.id, 1).subscribe({
      next: () => {
        this.addingId.set(null);
        this.toast.show(
          this.i18n.pick(product.nameEn, product.nameAr),
          'success',
          this.i18n.pick('Added to shopping bag', 'تمت الإضافة إلى سلة التسوق')
        );
      },
      error: (err) => {
        this.addingId.set(null);
        this.toast.show(this.i18n.t().navCart, 'error', this.i18n.resolveError(err));
      }
    });
  }

  toggleWishlist(product: ProductSummary, event: Event): void {
    event.preventDefault();
    event.stopPropagation();
    if (this.auth.role() !== 'Customer') {
      this.toast.show(this.i18n.t().navSignIn, 'info', this.i18n.t().customerRequiredNotice);
      void this.router.navigate(['/auth']);
      return;
    }

    this.account.toggleWishlist(product.id).subscribe({
      next: (res) => {
        this.toast.show(
          this.i18n.pick(product.nameEn, product.nameAr),
          res.isWishlisted ? 'success' : 'info',
          res.isWishlisted ? this.i18n.t().wishlistSaved : this.i18n.pick('Removed from wishlist', 'أُزيل من المفضلة')
        );
      },
      error: (err) => this.toast.show(this.i18n.t().tabWishlist, 'error', this.i18n.resolveError(err))
    });
  }

  onImgError(event: Event): void {
    const img = event.target as HTMLImageElement;
    if (!img.dataset['fallbackApplied']) {
      img.dataset['fallbackApplied'] = '1';
      img.src = '/images/products/aura-headphones.jpg';
    }
  }
}
