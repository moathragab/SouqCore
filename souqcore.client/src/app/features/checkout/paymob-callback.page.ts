import { Component, OnInit, inject, signal } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { I18nService } from '../../core/i18n/i18n.service';
import { CartService } from '../../core/services/cart.service';
import { OrdersService } from '../../core/services/orders.service';

@Component({
  selector: 'app-paymob-callback-page',
  standalone: true,
  imports: [RouterLink],
  templateUrl: './paymob-callback.page.html',
  styleUrl: './paymob-callback.page.css'
})
export class PaymobCallbackPage implements OnInit {
  readonly i18n = inject(I18nService);
  private readonly route = inject(ActivatedRoute);
  private readonly orders = inject(OrdersService);
  private readonly cart = inject(CartService);

  readonly status = signal<'checking' | 'success' | 'failed'>('checking');
  readonly errorMsg = signal<string | null>(null);

  ngOnInit(): void {
    const paramMap = this.route.snapshot.queryParamMap;
    const payload: Record<string, string> = {};
    for (const key of paramMap.keys) {
      const val = paramMap.get(key);
      if (val !== null) {
        payload[key] = val;
      }
    }

    if (!payload['hmac']) {
      this.cart.refresh();
      this.status.set('failed');
      return;
    }

    this.orders.confirmPaymobCallback(payload).subscribe({
      next: (res) => {
        this.cart.refresh();
        if (res.eventType.includes('succeeded') || res.alreadyProcessed) {
          this.status.set('success');
        } else {
          this.status.set('failed');
        }
      },
      error: (err) => {
        this.cart.refresh();
        this.errorMsg.set(this.i18n.resolveError(err));
        this.status.set('failed');
      }
    });
  }
}
