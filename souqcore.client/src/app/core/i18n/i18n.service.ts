import { DOCUMENT } from '@angular/common';
import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { ProblemDetailsError } from '../models/api.models';
import {
  AppLang,
  CATEGORY_LABELS,
  ERROR_CODE_LABELS,
  STATUS_LABELS,
  TRANSLATIONS,
  TranslationDictionary
} from './translations';

@Injectable({ providedIn: 'root' })
export class I18nService {
  private readonly doc = inject(DOCUMENT);
  private readonly storageKey = 'souqcore_lang';

  readonly lang = signal<AppLang>(this.readInitialLang());
  readonly isRtl = computed(() => this.lang() === 'ar');
  readonly t = computed<TranslationDictionary>(() => TRANSLATIONS[this.lang()]);

  constructor() {
    effect(() => {
      const current = this.lang();
      const html = this.doc.documentElement;
      html.lang = current;
      html.dir = current === 'ar' ? 'rtl' : 'ltr';
      try {
        localStorage.setItem(this.storageKey, current);
      } catch {
        // Safe no-op in SSR or restricted storage
      }
    });
  }

  toggleLanguage(): void {
    this.lang.update((l) => (l === 'en' ? 'ar' : 'en'));
  }

  setLanguage(lang: AppLang): void {
    this.lang.set(lang);
  }

  pick(en: string, ar: string): string {
    const primary = this.lang() === 'ar' ? ar : en;
    const fallback = this.lang() === 'ar' ? en : ar;
    return primary?.trim() ? primary : (fallback ?? '');
  }

  categoryLabel(category: string): string {
    const entry = CATEGORY_LABELS[category];
    return entry ? this.pick(entry.en, entry.ar) : category;
  }

  statusLabel(status: string): string {
    const entry = STATUS_LABELS[status];
    return entry ? this.pick(entry.en, entry.ar) : status;
  }

  roleLabel(role: string): string {
    switch (role) {
      case 'Customer':
        return this.pick('Customer', 'عميل');
      case 'Vendor':
        return this.pick('Vendor', 'تاجر');
      case 'Admin':
        return this.pick('Admin', 'إدارة');
      case 'Anonymous':
        return this.pick('Guest', 'زائر');
      default:
        return role;
    }
  }

  format(template: string, params: Record<string, string | number>): string {
    let out = template;
    for (const [k, v] of Object.entries(params)) {
      out = out.replaceAll(`{${k}}`, String(v));
    }
    return out;
  }

  formatUsd(amount: number): string {
    return new Intl.NumberFormat('en-US', {
      style: 'currency',
      currency: 'USD',
      minimumFractionDigits: 2,
      maximumFractionDigits: 2
    }).format(amount);
  }

  formatEgp(amountUsd: number, rate: number): string {
    const egp = Math.round(amountUsd * rate * 100) / 100;
    const formatted = new Intl.NumberFormat('en-US', {
      minimumFractionDigits: 2,
      maximumFractionDigits: 2
    }).format(egp);
    return this.lang() === 'ar' ? `${formatted} ج.م` : `${formatted} EGP`;
  }

  formatDate(iso: string | null | undefined): string {
    if (!iso) return '—';
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return iso;
    const locale = this.lang() === 'ar' ? 'ar-EG-u-nu-latn' : 'en-US';
    return new Intl.DateTimeFormat(locale, {
      dateStyle: 'medium',
      timeStyle: 'short'
    }).format(d);
  }

  resolveError(err: unknown): string {
    const httpErr = err as { error?: ProblemDetailsError; message?: string };
    const payload = httpErr?.error;
    if (payload?.errors) {
      const first = Object.values(payload.errors).flat().find((msg) => Boolean(msg?.trim()));
      if (first) {
        if (payload.code === 'VALIDATION_FAILED' && this.lang() === 'ar') {
          const mapped = ERROR_CODE_LABELS['VALIDATION_FAILED'];
          return `${mapped.ar} (${first})`;
        }
        return first;
      }
    }
    if (payload?.code && ERROR_CODE_LABELS[payload.code]) {
      const mapped = ERROR_CODE_LABELS[payload.code];
      return this.pick(mapped.en, mapped.ar);
    }
    if (payload?.detail) return payload.detail;
    if (httpErr?.message && !httpErr.message.startsWith('Http failure')) return httpErr.message;
    return this.pick('Something went wrong. Please try again.', 'حدث خطأ غير متوقع. يرجى المحاولة مرة أخرى.');
  }

  private readInitialLang(): AppLang {
    try {
      const saved = localStorage.getItem(this.storageKey);
      return saved === 'ar' ? 'ar' : 'en';
    } catch {
      return 'en';
    }
  }
}
