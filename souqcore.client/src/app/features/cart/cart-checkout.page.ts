import { Component, OnDestroy, OnInit, computed, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { I18nService } from '../../core/i18n/i18n.service';
import {
  CartItem,
  CheckoutResponse,
  CouponPreviewDto,
  CustomerAddressDto,
  MasterOrderDto
} from '../../core/models/api.models';
import { AccountService } from '../../core/services/account.service';
import { AuthService } from '../../core/services/auth.service';
import { CartService } from '../../core/services/cart.service';
import { CatalogService } from '../../core/services/catalog.service';
import { ConfigService } from '../../core/services/config.service';
import { OrdersService } from '../../core/services/orders.service';
import { ToastService } from '../../core/services/toast.service';

@Component({
  selector: 'app-cart-checkout-page',
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './cart-checkout.page.html',
  styleUrl: './cart-checkout.page.css'
})
export class CartCheckoutPage implements OnInit, OnDestroy {
  readonly i18n = inject(I18nService);
  readonly cart = inject(CartService);
  readonly config = inject(ConfigService);
  private readonly auth = inject(AuthService);
  private readonly account = inject(AccountService);
  private readonly catalog = inject(CatalogService);
  private readonly orders = inject(OrdersService);
  private readonly toast = inject(ToastService);

  readonly updatingId = signal<string | null>(null);
  readonly submitting = signal(false);
  readonly processingCard = signal(false);
  readonly checkoutError = signal<string | null>(null);
  readonly checkoutWarning = signal<string | null>(null);
  readonly cardError = signal<string | null>(null);
  readonly pendingCardCheckout = signal<CheckoutResponse | null>(null);
  readonly confirmedOrder = signal<MasterOrderDto | null>(null);
  readonly selectedProvider = signal<string>(this.resolveDefaultProvider());
  readonly holdRemainingLabel = signal<string>('');
  private holdTimer: ReturnType<typeof setInterval> | null = null;

  readonly savedAddresses = signal<CustomerAddressDto[]>([]);
  readonly selectedAddressId = signal<string>('custom');

  promoInput = '';
  readonly appliedCoupon = signal<CouponPreviewDto | null>(null);
  readonly couponError = signal<string | null>(null);
  readonly checkingCoupon = signal(false);

  shippingCity = '';
  shippingAddress = '';

  readonly cardHolder = signal(this.auth.user()?.fullName ?? '');
  readonly cardNumber = signal('');
  readonly cardExpiry = signal('');
  readonly cardCvv = signal('');

  readonly supportedProviders = computed<string[]>(() => {
    const cfg = this.config.config();
    const out: string[] = [];
    if (cfg.paymobEnabled && cfg.enabledPaymentProviders.includes('Paymob')) out.push('Paymob');
    if (cfg.enabledPaymentProviders.includes('Simulation')) out.push('Simulation');
    return out;
  });

  readonly isHoldExpired = computed(() => this.holdRemainingLabel() === '00:00');

  readonly netPayableUsd = computed(() => {
    const raw = this.cart.cart()?.totalAmount ?? 0;
    const discount =
      this.config.config().promoCodesEnabled !== false
        ? (this.appliedCoupon()?.discountAmountUsd ?? 0)
        : 0;
    return Math.max(0, raw - discount);
  });

  readonly cardBrand = computed<'VISA' | 'MASTERCARD' | 'CARD'>(() => {
    const digits = this.cardNumber().replace(/\D/g, '');
    if (digits.startsWith('4')) return 'VISA';
    if (digits.startsWith('5') || digits.startsWith('2')) return 'MASTERCARD';
    return 'CARD';
  });

  readonly cardDisplayNumber = computed(() => {
    const digits = this.cardNumber().replace(/\D/g, '').padEnd(16, '•');
    return `${digits.slice(0, 4)} ${digits.slice(4, 8)} ${digits.slice(8, 12)} ${digits.slice(12, 16)}`;
  });

  constructor() {
    effect(() => {
      const supported = this.supportedProviders();
      const current = this.selectedProvider();
      if (supported.length > 0 && !supported.includes(current)) {
        this.selectedProvider.set(supported[0]);
      }
    });

    effect(() => {
      if (this.config.config().promoCodesEnabled === false && this.appliedCoupon() !== null) {
        this.appliedCoupon.set(null);
        this.couponError.set(null);
        this.promoInput = '';
      }
    });
  }

  private resolveDefaultProvider(): string {
    const cfg = this.config.config();
    if (cfg.paymobEnabled && cfg.enabledPaymentProviders.includes('Paymob')) return 'Paymob';
    if (cfg.enabledPaymentProviders.includes('Simulation')) return 'Simulation';
    return '';
  }

  ngOnDestroy(): void {
    this.stopHoldTimer();
  }

  private startHoldTimer(expiresIso: string): void {
    this.stopHoldTimer();
    const tick = () => {
      const ms = new Date(expiresIso).getTime() - Date.now();
      if (Number.isNaN(ms) || ms <= 0) {
        this.holdRemainingLabel.set('00:00');
        this.stopHoldTimer();
        return;
      }
      const totalSec = Math.floor(ms / 1000);
      const mins = Math.floor(totalSec / 60);
      const secs = totalSec % 60;
      this.holdRemainingLabel.set(`${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}`);
    };
    tick();
    this.holdTimer = setInterval(tick, 1000);
  }

  private stopHoldTimer(): void {
    if (this.holdTimer) {
      clearInterval(this.holdTimer);
      this.holdTimer = null;
    }
  }

  ngOnInit(): void {
    this.account.getSettings().subscribe({
      next: (s) => {
        this.savedAddresses.set(s.addresses);
        const def = s.addresses.find((a) => a.isDefault) ?? s.addresses[0];
        if (def) {
          this.selectedAddressId.set(def.id);
          this.shippingCity = def.city;
          this.shippingAddress = def.streetAddress;
        }
      },
      error: () => {}
    });
  }

  onSelectAddress(addressId: string): void {
    this.selectedAddressId.set(addressId);
    if (addressId === 'custom') {
      this.shippingCity = '';
      this.shippingAddress = '';
      return;
    }
    const match = this.savedAddresses().find((a) => a.id === addressId);
    if (match) {
      this.shippingCity = match.city;
      this.shippingAddress = match.streetAddress;
    }
  }

  applyPromo(): void {
    const subtotal = this.cart.cart()?.totalAmount ?? 0;
    if (!this.promoInput.trim()) return;
    this.couponError.set(null);
    this.checkingCoupon.set(true);

    this.catalog.validateCoupon(this.promoInput.trim(), subtotal).subscribe({
      next: (preview) => {
        this.checkingCoupon.set(false);
        this.appliedCoupon.set(preview);
        this.toast.show(preview.code, 'success', `-${this.i18n.formatUsd(preview.discountAmountUsd)}`);
      },
      error: (err) => {
        this.checkingCoupon.set(false);
        this.appliedCoupon.set(null);
        this.couponError.set(this.i18n.resolveError(err));
      }
    });
  }

  removePromo(): void {
    this.appliedCoupon.set(null);
    this.couponError.set(null);
    this.promoInput = '';
  }

  changeQty(item: CartItem, nextQty: number): void {
    this.updatingId.set(item.productId);
    this.cart.updateQuantity(item.productId, Math.max(0, nextQty)).subscribe({
      next: () => {
        this.updatingId.set(null);
        const subtotal = this.cart.cart()?.totalAmount ?? 0;
        if (this.appliedCoupon()) {
          if (subtotal > 0) {
            this.applyPromo();
          } else {
            this.appliedCoupon.set(null);
            this.couponError.set(null);
          }
        }
      },
      error: (err) => {
        this.updatingId.set(null);
        this.toast.show(this.i18n.t().navCart, 'error', this.i18n.resolveError(err));
      }
    });
  }

  clearBag(): void {
    this.cart.clear().subscribe({
      next: () => {
        this.checkoutWarning.set(null);
        this.appliedCoupon.set(null);
        this.toast.show(this.i18n.t().navCart, 'info', this.i18n.t().cartEmptyTitle);
      },
      error: (err) => this.toast.show(this.i18n.t().navCart, 'error', this.i18n.resolveError(err))
    });
  }

  submitCheckout(): void {
    this.checkoutError.set(null);
    this.checkoutWarning.set(null);
    this.cardError.set(null);

    const provider = this.selectedProvider();
    if (!provider || !this.supportedProviders().includes(provider)) {
      this.checkoutError.set(
        this.i18n.pick(
          'All payment gateways are temporarily paused by system administration.',
          'جميع بوابات الدفع متوقفة مؤقتاً من إدارة النظام.'
        )
      );
      return;
    }

    this.submitting.set(true);
    const idempotencyKey = `web-${Date.now()}-${Math.random().toString(36).slice(2, 10)}`;
    const returnUrl = typeof window !== 'undefined' ? `${window.location.origin}/checkout/paymob-callback` : undefined;

    this.orders
      .checkout({
        shippingCity: this.shippingCity,
        shippingAddress: this.shippingAddress,
        idempotencyKey,
        paymentProvider: provider,
        returnUrl,
        couponCode: this.config.config().promoCodesEnabled !== false ? (this.appliedCoupon()?.code ?? null) : null
      })
      .subscribe({
        next: (res) => {
          this.submitting.set(false);

          if (res.paymentProvider === 'Paymob' && res.checkoutUrl) {
            this.toast.show(res.order.orderNumber, 'info', this.i18n.t().paymobRedirecting);
            window.location.assign(res.checkoutUrl);
            return;
          }

          if (!this.cardHolder()) {
            this.cardHolder.set(this.auth.user()?.fullName ?? 'Omar Hassan');
          }
          this.pendingCardCheckout.set(res);
          this.startHoldTimer(res.order.reservationExpiresAtUtc);
        },
        error: (err) => {
          this.submitting.set(false);
          this.checkoutError.set(this.i18n.resolveError(err));
        }
      });
  }

  onCardNumberInput(raw: string): void {
    const digits = raw.replace(/\D/g, '').slice(0, 16);
    const grouped = digits.replace(/(.{4})/g, '$1 ').trim();
    this.cardNumber.set(grouped);
    this.cardError.set(null);
  }

  onExpiryInput(raw: string): void {
    const digits = raw.replace(/\D/g, '').slice(0, 4);
    const formatted = digits.length > 2 ? `${digits.slice(0, 2)}/${digits.slice(2)}` : digits;
    this.cardExpiry.set(formatted);
    this.cardError.set(null);
  }

  onCvvInput(raw: string): void {
    this.cardCvv.set(raw.replace(/\D/g, '').slice(0, 4));
    this.cardError.set(null);
  }

  fillTestCard(mode: 'approve' | 'decline'): void {
    this.cardHolder.set(this.auth.user()?.fullName ?? 'Omar Hassan');
    this.cardNumber.set(mode === 'approve' ? '4242 4242 4242 4242' : '4000 0000 0000 0002');
    this.cardExpiry.set('12/29');
    this.cardCvv.set(mode === 'approve' ? '424' : '123');
    this.cardError.set(null);
  }

  submitCardPayment(): void {
    const checkout = this.pendingCardCheckout();
    if (!checkout) return;

    const digits = this.cardNumber().replace(/\D/g, '');
    const expiryMatch = /^(0[1-9]|1[0-2])\/(\d{2})$/.exec(this.cardExpiry());
    const cvvValid = /^\d{3,4}$/.test(this.cardCvv());
    const holderValid = this.cardHolder().trim().length >= 2;
    let expiryNotPast = false;
    if (expiryMatch) {
      const mm = Number(expiryMatch[1]);
      const yy = 2000 + Number(expiryMatch[2]);
      const now = new Date();
      expiryNotPast = yy > now.getFullYear() || (yy === now.getFullYear() && mm >= now.getMonth() + 1);
    }

    if (!holderValid || digits.length !== 16 || !expiryMatch || !expiryNotPast || !cvvValid) {
      this.cardError.set(this.i18n.t().cardValidationError);
      return;
    }

    const shouldSucceed = digits !== '4000000000000002' && !digits.endsWith('0002');
    this.cardError.set(null);
    this.processingCard.set(true);

    this.orders.simulatePayment(checkout.order.id, shouldSucceed).subscribe({
      next: () => {
        this.processingCard.set(false);
        this.stopHoldTimer();
        this.pendingCardCheckout.set(null);
        this.cart.refresh();
        this.account.refreshNotifications();

        if (shouldSucceed) {
          this.confirmedOrder.set(checkout.order);
          this.toast.show(checkout.order.orderNumber, 'success', this.i18n.t().orderConfirmedTitle);
        } else {
          this.checkoutWarning.set(this.i18n.t().paymentDeclinedNotice);
          this.toast.show(this.i18n.t().navCart, 'warning', this.i18n.t().paymentDeclinedNotice);
        }
      },
      error: (err) => {
        this.processingCard.set(false);
        this.cardError.set(this.i18n.resolveError(err));
      }
    });
  }

  cancelCardCheckout(): void {
    const checkout = this.pendingCardCheckout();
    if (!checkout) return;

    this.processingCard.set(true);
    this.orders.cancelOrder(checkout.order.id).subscribe({
      next: () => this.finishCancelToBag(),
      error: () => this.finishCancelToBag()
    });
  }

  private finishCancelToBag(): void {
    this.processingCard.set(false);
    this.stopHoldTimer();
    this.pendingCardCheckout.set(null);
    this.cart.refresh();
    this.checkoutWarning.set(this.i18n.t().paymentCancelledNotice);
    this.toast.show(this.i18n.t().navCart, 'warning', this.i18n.t().paymentCancelledNotice);
  }
}
