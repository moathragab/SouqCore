import { Component, HostListener, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive } from '@angular/router';
import { I18nService } from '../../../core/i18n/i18n.service';
import { UserNotificationDto } from '../../../core/models/api.models';
import { AccountService } from '../../../core/services/account.service';
import { AuthService } from '../../../core/services/auth.service';
import { CartService } from '../../../core/services/cart.service';
import { ConfigService } from '../../../core/services/config.service';

@Component({
  selector: 'app-navbar',
  standalone: true,
  imports: [RouterLink, RouterLinkActive],
  templateUrl: './navbar.component.html',
  styleUrl: './navbar.component.css'
})
export class NavbarComponent {
  readonly i18n = inject(I18nService);
  readonly auth = inject(AuthService);
  readonly cart = inject(CartService);
  readonly config = inject(ConfigService);
  readonly account = inject(AccountService);
  private readonly router = inject(Router);

  readonly notifOpen = signal(false);

  toggleNotifications(event: Event): void {
    event.stopPropagation();
    const next = !this.notifOpen();
    this.notifOpen.set(next);
    if (next) {
      this.account.refreshNotifications();
    }
  }

  openNotification(note: UserNotificationDto): void {
    if (!note.isRead) {
      this.account.markNotificationRead(note.id);
    }
    this.notifOpen.set(false);
    if (note.actionUrl) {
      void this.router.navigateByUrl(note.actionUrl);
    }
  }

  @HostListener('document:click')
  closeDropdown(): void {
    this.notifOpen.set(false);
  }
}
