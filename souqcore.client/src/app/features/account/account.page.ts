import { Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { I18nService } from '../../core/i18n/i18n.service';
import { AccountSettingsDto, CustomerAddressDto, ProductSummary } from '../../core/models/api.models';
import { AccountService } from '../../core/services/account.service';
import { AuthService } from '../../core/services/auth.service';
import { CartService } from '../../core/services/cart.service';
import { ToastService } from '../../core/services/toast.service';

@Component({
  selector: 'app-account-page',
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './account.page.html',
  styleUrl: './account.page.css'
})
export class AccountPage implements OnInit {
  readonly i18n = inject(I18nService);
  readonly auth = inject(AuthService);
  readonly account = inject(AccountService);
  private readonly cart = inject(CartService);
  private readonly toast = inject(ToastService);

  readonly activeTab = signal<'profile' | 'addresses' | 'wishlist' | 'security'>('profile');
  readonly loading = signal(true);
  readonly saving = signal(false);
  readonly settings = signal<AccountSettingsDto | null>(null);

  fullName = '';
  phoneNumber = '';
  preferredLanguage: 'en' | 'ar' = 'en';
  notifyOrderUpdates = true;
  notifyPromotions = false;

  addrLabel = 'Home';
  addrRecipient = '';
  addrPhone = '';
  addrCity = 'Cairo';
  addrStreet = '';
  addrPostal = '';
  addrDefault = false;

  currentPassword = '';
  newPassword = '';

  ngOnInit(): void {
    this.loadSettings();
  }

  loadSettings(): void {
    this.loading.set(true);
    this.account.getSettings().subscribe({
      next: (dto) => {
        this.settings.set(dto);
        this.fullName = dto.fullName;
        this.phoneNumber = dto.phoneNumber ?? '';
        this.preferredLanguage = dto.preferredLanguage;
        this.notifyOrderUpdates = dto.notifyOrderUpdates;
        this.notifyPromotions = dto.notifyPromotions;
        this.addrRecipient = dto.fullName;
        this.addrPhone = dto.phoneNumber ?? '';
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.show(this.i18n.t().accountTitle, 'error', this.i18n.resolveError(err));
      }
    });
  }

  saveProfile(): void {
    this.saving.set(true);
    this.account
      .updateSettings({
        fullName: this.fullName,
        phoneNumber: this.phoneNumber || null,
        preferredLanguage: this.preferredLanguage,
        notifyOrderUpdates: this.notifyOrderUpdates,
        notifyPromotions: this.notifyPromotions
      })
      .subscribe({
        next: (updated) => {
          this.saving.set(false);
          this.settings.set(updated);
          this.auth.user.update((cur) => (cur ? { ...cur, fullName: updated.fullName } : cur));
          this.i18n.setLanguage(updated.preferredLanguage);
          this.toast.show(
            this.i18n.t().accountTitle,
            'success',
            this.i18n.pick('Profile & notification settings saved.', 'تم حفظ بيانات الحساب والتنبيهات.')
          );
        },
        error: (err) => {
          this.saving.set(false);
          this.toast.show(this.i18n.t().accountTitle, 'error', this.i18n.resolveError(err));
        }
      });
  }

  addAddress(): void {
    this.saving.set(true);
    this.account
      .addAddress({
        label: this.addrLabel,
        recipientName: this.addrRecipient,
        phone: this.addrPhone,
        city: this.addrCity,
        streetAddress: this.addrStreet,
        postalCode: this.addrPostal || null,
        isDefault: this.addrDefault
      })
      .subscribe({
        next: (addresses) => {
          this.saving.set(false);
          const cur = this.settings();
          if (cur) this.settings.set({ ...cur, addresses });
          this.addrStreet = '';
          this.addrPostal = '';
          this.toast.show(
            this.i18n.t().tabAddresses,
            'success',
            this.i18n.pick('Address added.', 'تمت إضافة العنوان بنجاح.')
          );
        },
        error: (err) => {
          this.saving.set(false);
          this.toast.show(this.i18n.t().tabAddresses, 'error', this.i18n.resolveError(err));
        }
      });
  }

  setDefaultAddress(addr: CustomerAddressDto): void {
    this.account
      .updateAddress(addr.id, {
        label: addr.label,
        recipientName: addr.recipientName,
        phone: addr.phone,
        city: addr.city,
        streetAddress: addr.streetAddress,
        postalCode: addr.postalCode,
        isDefault: true
      })
      .subscribe({
        next: (addresses) => {
          const cur = this.settings();
          if (cur) this.settings.set({ ...cur, addresses });
        },
        error: (err) => this.toast.show(this.i18n.t().tabAddresses, 'error', this.i18n.resolveError(err))
      });
  }

  deleteAddress(addressId: string): void {
    this.account.deleteAddress(addressId).subscribe({
      next: (addresses) => {
        const cur = this.settings();
        if (cur) this.settings.set({ ...cur, addresses });
        this.toast.show(
          this.i18n.t().tabAddresses,
          'info',
          this.i18n.pick('Address removed.', 'تم حذف العنوان.')
        );
      },
      error: (err) => this.toast.show(this.i18n.t().tabAddresses, 'error', this.i18n.resolveError(err))
    });
  }

  changePassword(): void {
    const email = this.auth.user()?.email ?? this.settings()?.email ?? '';
    const nextPassword = this.newPassword;
    this.saving.set(true);
    this.account.changePassword(this.currentPassword, nextPassword).subscribe({
      next: () => {
        this.currentPassword = '';
        this.newPassword = '';
        const finish = () => {
          this.saving.set(false);
          this.account.refreshNotifications();
          this.toast.show(
            this.i18n.t().tabSecurity,
            'success',
            this.i18n.pick('Password updated successfully.', 'تم تحديث كلمة المرور بنجاح.')
          );
        };
        if (email && nextPassword) {
          this.auth.login(email, nextPassword).subscribe({
            next: () => finish(),
            error: () => finish()
          });
        } else {
          finish();
        }
      },
      error: (err) => {
        this.saving.set(false);
        this.toast.show(this.i18n.t().tabSecurity, 'error', this.i18n.resolveError(err));
      }
    });
  }

  moveWishlistToCart(product: ProductSummary): void {
    this.cart.addItem(product.id, 1).subscribe({
      next: () =>
        this.toast.show(
          this.i18n.pick(product.nameEn, product.nameAr),
          'success',
          this.i18n.pick('Added to shopping bag.', 'تمت الإضافة للسلة.')
        ),
      error: (err) => this.toast.show(this.i18n.t().navCart, 'error', this.i18n.resolveError(err))
    });
  }

  removeWishlist(productId: string): void {
    this.account.toggleWishlist(productId).subscribe();
  }
}
