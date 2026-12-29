import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { PublicClientConfig } from '../models/api.models';

@Injectable({ providedIn: 'root' })
export class ConfigService {
  private readonly http = inject(HttpClient);

  readonly config = signal<PublicClientConfig>({
    googleClientId: null,
    demoAuthEnabled: true,
    paymobEnabled: false,
    paymobPublicKey: null,
    paymobCurrency: 'EGP',
    usdToEgpRate: 50,
    stripeEnabled: false,
    stripePublishableKey: null,
    enabledPaymentProviders: ['Simulation']
  });

  readonly loaded = signal(false);

  async load(): Promise<void> {
    try {
      const result = await firstValueFrom(
        this.http.get<PublicClientConfig>('/api/v1/config/public')
      );
      this.config.set(result);
    } catch {
      // Keep graceful defaults when API is unreachable during unit tests
    } finally {
      this.loaded.set(true);
    }
  }
}
