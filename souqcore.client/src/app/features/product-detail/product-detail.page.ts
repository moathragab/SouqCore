import { Component, DestroyRef, OnInit, computed, effect, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { I18nService } from '../../core/i18n/i18n.service';
import { ProductDetail, ProductReviewsSummaryDto } from '../../core/models/api.models';
import { AccountService } from '../../core/services/account.service';
import { AuthService } from '../../core/services/auth.service';
import { CartService } from '../../core/services/cart.service';
import { CatalogService } from '../../core/services/catalog.service';
import { ConfigService } from '../../core/services/config.service';
import { RealtimeService } from '../../core/services/realtime.service';
import { ToastService } from '../../core/services/toast.service';

@Component({
  selector: 'app-product-detail-page',
  standalone: true,
  imports: [RouterLink, FormsModule],
  templateUrl: './product-detail.page.html',
  styleUrl: './product-detail.page.css'
})
export class ProductDetailPage implements OnInit {
  readonly i18n = inject(I18nService);
  readonly config = inject(ConfigService);
  readonly auth = inject(AuthService);
  readonly account = inject(AccountService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly catalog = inject(CatalogService);
  private readonly cart = inject(CartService);
  private readonly realtime = inject(RealtimeService);
  private readonly toast = inject(ToastService);
  private readonly destroyRef = inject(DestroyRef);

  readonly currentProductId = signal<string | null>(null);
  readonly product = signal<ProductDetail | null>(null);
  readonly reviewsSummary = signal<ProductReviewsSummaryDto | null>(null);
  readonly loading = signal(true);
  readonly qty = signal(1);
  readonly submitting = signal(false);
  readonly submittingReview = signal(false);

  readonly isPreviewRole = computed(() => this.auth.role() === 'Vendor' || this.auth.role() === 'Admin');
  readonly isOwnVendorProduct = computed(() =>
    this.auth.role() === 'Vendor' && !!this.product() && this.product()!.vendorStoreId === this.auth.user()?.vendorStoreId
  );

  reviewRating = 5;
  reviewTitle = '';
  reviewComment = '';
  private lastCatalogPulse = this.realtime.catalogPulse();
  private lastReviewsTs = this.realtime.reviewsPulse()?.ts ?? 0;

  constructor() {
    effect(() => {
      const id = this.currentProductId();
      const catPulse = this.realtime.catalogPulse();
      if (id && catPulse !== this.lastCatalogPulse) {
        this.lastCatalogPulse = catPulse;
        this.catalog.getProduct(id).subscribe({
          next: (dto) => this.product.set(dto),
          error: () => {}
        });
      }
    });

    effect(() => {
      const id = this.currentProductId();
      const revPulse = this.realtime.reviewsPulse();
      if (id && revPulse && revPulse.ts !== this.lastReviewsTs && (!revPulse.productId || revPulse.productId === id)) {
        this.lastReviewsTs = revPulse.ts;
        this.catalog.getProductReviews(id).subscribe({
          next: (rev) => this.reviewsSummary.set(rev),
          error: () => {}
        });
      }
    });
  }

  ngOnInit(): void {
    this.route.paramMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((params) => {
      const id = params.get('id');
      this.currentProductId.set(id);
      this.qty.set(1);
      if (!id) {
        this.product.set(null);
        this.loading.set(false);
        return;
      }

      this.loading.set(true);
      this.catalog.getProduct(id).subscribe({
        next: (dto) => {
          this.product.set(dto);
          this.loading.set(false);
        },
        error: () => {
          this.product.set(null);
          this.loading.set(false);
        }
      });

      this.catalog.getProductReviews(id).subscribe({
        next: (rev) => this.reviewsSummary.set(rev),
        error: () => this.reviewsSummary.set(null)
      });
    });
  }

  onImgError(event: Event): void {
    const img = event.target as HTMLImageElement;
    if (!img.dataset['fallbackApplied']) {
      img.dataset['fallbackApplied'] = '1';
      img.src = '/images/products/aura-headphones.jpg';
    }
  }

  maxSelectable(item: ProductDetail): number {
    return Math.max(1, Math.min(20, item.availableQuantity));
  }

  adjustQty(delta: number): void {
    const item = this.product();
    if (!item) return;
    const next = Math.min(this.maxSelectable(item), Math.max(1, this.qty() + delta));
    this.qty.set(next);
  }

  addToCart(item: ProductDetail, goToCart: boolean): void {
    if (this.auth.role() !== 'Customer') {
      this.toast.show(this.i18n.t().navSignIn, 'info', this.i18n.t().customerRequiredNotice);
      void this.router.navigate(['/auth']);
      return;
    }

    this.submitting.set(true);
    this.cart.addItem(item.id, this.qty()).subscribe({
      next: () => {
        this.submitting.set(false);
        this.toast.show(
          this.i18n.pick(item.nameEn, item.nameAr),
          'success',
          this.i18n.pick('Added to bag', 'تمت الإضافة للسلة')
        );
        if (goToCart) {
          void this.router.navigate(['/cart']);
        }
      },
      error: (err) => {
        this.submitting.set(false);
        this.toast.show(this.i18n.t().navCart, 'error', this.i18n.resolveError(err));
      }
    });
  }

  toggleWishlist(item: ProductDetail): void {
    if (this.auth.role() !== 'Customer') {
      this.toast.show(this.i18n.t().navSignIn, 'info', this.i18n.t().customerRequiredNotice);
      void this.router.navigate(['/auth']);
      return;
    }
    this.account.toggleWishlist(item.id).subscribe({
      next: (res) =>
        this.toast.show(
          this.i18n.pick(item.nameEn, item.nameAr),
          res.isWishlisted ? 'success' : 'info',
          res.isWishlisted ? this.i18n.t().wishlistSaved : this.i18n.pick('Removed from wishlist', 'أُزيل من المفضلة')
        ),
      error: (err) => this.toast.show(this.i18n.t().tabWishlist, 'error', this.i18n.resolveError(err))
    });
  }

  submitReview(item: ProductDetail): void {
    this.submittingReview.set(true);
    this.catalog
      .submitProductReview(item.id, {
        rating: this.reviewRating,
        title: this.reviewTitle,
        comment: this.reviewComment
      })
      .subscribe({
        next: (updated) => {
          this.submittingReview.set(false);
          this.reviewsSummary.set(updated);
          this.reviewTitle = '';
          this.reviewComment = '';
          this.toast.show(
            this.i18n.t().reviewsHeading,
            'success',
            this.i18n.pick('Thank you! Review published.', 'شكراً لك! تم نشر تقييمك.')
          );
        },
        error: (err) => {
          this.submittingReview.set(false);
          this.toast.show(this.i18n.t().reviewsHeading, 'error', this.i18n.resolveError(err));
        }
      });
  }
}
