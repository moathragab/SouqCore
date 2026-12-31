import { Component, OnDestroy, OnInit, effect, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { I18nService } from '../../core/i18n/i18n.service';
import { ControlPlaneSnapshotDto, PlatformSettingsDto, RedisProbeResult } from '../../core/models/api.models';
import { ConfigService } from '../../core/services/config.service';
import { ControlPlaneService } from '../../core/services/control-plane.service';
import { RealtimeService } from '../../core/services/realtime.service';
import { ToastService } from '../../core/services/toast.service';

@Component({
  selector: 'app-system-control-page',
  standalone: true,
  imports: [FormsModule, RouterLink],
  templateUrl: './system-control.page.html',
  styleUrl: './system-control.page.css'
})
export class SystemControlPage implements OnInit, OnDestroy {
  readonly i18n = inject(I18nService);
  private readonly control = inject(ControlPlaneService);
  private readonly config = inject(ConfigService);
  private readonly realtime = inject(RealtimeService);
  private readonly toast = inject(ToastService);

  readonly activeTab = signal<'topology' | 'switches' | 'data' | 'traffic' | 'integrations'>('topology');
  readonly snapshot = signal<ControlPlaneSnapshotDto | null>(null);
  readonly loading = signal(true);
  readonly autoRefresh = signal(false);
  readonly savingSwitches = signal(false);
  readonly probeResult = signal<RedisProbeResult | null>(null);
  readonly lastJobOutcome = signal<string | null>(null);
  readonly switchesDirty = signal(false);

  private pollTimer: ReturnType<typeof setInterval> | null = null;
  private switchesHydrated = false;

  switchesForm: PlatformSettingsDto = {
    defaultCommissionRate: 0.1,
    reservationTimeoutMinutes: 15,
    usdToEgpRate: 50,
    supportEmail: 'concierge@souqcore.com',
    announcementEn: '',
    announcementAr: '',
    announcementEnabled: true,
    maintenanceModeEnabled: false,
    registrationOpen: true,
    reviewsEnabled: true,
    promoCodesEnabled: true,
    paymobCheckoutEnabled: true,
    cardSandboxEnabled: true
  };

  broadcastTitleEn = '';
  broadcastTitleAr = '';
  broadcastMsgEn = '';
  broadcastMsgAr = '';
  broadcastScope = 'All';

  private lastMasterEvt = this.realtime.lastMasterEvent();
  private lastVendorEvt = this.realtime.lastVendorOrderEvent();
  private lastCfgPulse = this.realtime.publicConfigPulse();

  constructor() {
    effect(() => {
      const m = this.realtime.lastMasterEvent();
      const v = this.realtime.lastVendorOrderEvent();
      const cfg = this.realtime.publicConfigPulse();
      if (m !== this.lastMasterEvt || v !== this.lastVendorEvt || cfg !== this.lastCfgPulse) {
        this.lastMasterEvt = m;
        this.lastVendorEvt = v;
        this.lastCfgPulse = cfg;
        this.loadSnapshot(false);
      }
    });
  }

  ngOnInit(): void {
    this.loadSnapshot();
  }

  ngOnDestroy(): void {
    this.stopPolling();
  }

  toggleAutoRefresh(): void {
    const next = !this.autoRefresh();
    this.autoRefresh.set(next);
    if (next) {
      this.pollTimer = setInterval(() => this.loadSnapshot(false), 5000);
    } else {
      this.stopPolling();
    }
  }

  private stopPolling(): void {
    if (this.pollTimer) {
      clearInterval(this.pollTimer);
      this.pollTimer = null;
    }
  }

  loadSnapshot(showSpinner = true): void {
    if (showSpinner) this.loading.set(true);
    this.control.getSnapshot().subscribe({
      next: (snap) => {
        this.snapshot.set(snap);
        if (!this.switchesHydrated || (!this.switchesDirty() && showSpinner)) {
          this.switchesForm = { ...snap.switches };
          this.switchesHydrated = true;
        }
        this.loading.set(false);
      },
      error: (err) => {
        this.loading.set(false);
        this.toast.show(this.i18n.t().navSystemControl, 'error', this.i18n.resolveError(err));
      }
    });
  }

  markSwitchesDirty(): void {
    this.switchesDirty.set(true);
  }

  saveSwitches(): void {
    this.savingSwitches.set(true);
    this.control.updateSwitches(this.switchesForm).subscribe({
      next: (saved) => {
        this.savingSwitches.set(false);
        this.switchesForm = { ...saved };
        this.switchesDirty.set(false);
        void this.config.load();
        this.toast.show(
          this.i18n.t().navSystemControl,
          'success',
          this.i18n.pick('Runtime switches applied live across Backend & UI.', 'تم تطبيق مفاتيح التشغيل فوراً على الخلفية والواجهة.')
        );
        this.loadSnapshot(false);
      },
      error: (err) => {
        this.savingSwitches.set(false);
        this.toast.show(this.i18n.t().navSystemControl, 'error', this.i18n.resolveError(err));
      }
    });
  }

  testRedisCache(): void {
    this.control.probeCache().subscribe({
      next: (res) => {
        this.probeResult.set(res);
        this.toast.show(
          'Redis Probe',
          res.status === 'Healthy' ? 'success' : 'warning',
          `${res.status} · ${res.latencyMs} ms`
        );
        this.loadSnapshot(false);
      },
      error: (err) => this.toast.show('Redis Probe', 'error', this.i18n.resolveError(err))
    });
  }

  runJob(kind: 'reservations' | 'outbox'): void {
    const req$ = kind === 'reservations' ? this.control.runReservationExpiry() : this.control.runOutboxProcessor();
    req$.subscribe({
      next: (res) => {
        this.lastJobOutcome.set(`${res.jobName}: ${res.outcome}`);
        this.toast.show(res.jobName, 'success', res.outcome);
        this.loadSnapshot(false);
      },
      error: (err) => this.toast.show(this.i18n.t().navSystemControl, 'error', this.i18n.resolveError(err))
    });
  }

  sendBroadcast(): void {
    if (!this.broadcastTitleEn.trim() || !this.broadcastMsgEn.trim()) return;
    this.control
      .broadcast({
        titleEn: this.broadcastTitleEn,
        titleAr: this.broadcastTitleAr || this.broadcastTitleEn,
        messageEn: this.broadcastMsgEn,
        messageAr: this.broadcastMsgAr || this.broadcastMsgEn,
        targetScope: this.broadcastScope
      })
      .subscribe({
        next: (res) => {
          this.broadcastTitleEn = '';
          this.broadcastTitleAr = '';
          this.broadcastMsgEn = '';
          this.broadcastMsgAr = '';
          this.toast.show(
            this.i18n.pick('System Broadcast', 'بث إشعار النظام'),
            'success',
            this.i18n.pick(`Delivered to ${res.deliveredCount} user(s).`, `تم الإرسال إلى ${res.deliveredCount} مستخدم.`)
          );
        },
        error: (err) => this.toast.show(this.i18n.t().navSystemControl, 'error', this.i18n.resolveError(err))
      });
  }

  formatUptime(seconds: number): string {
    const h = Math.floor(seconds / 3600);
    const m = Math.floor((seconds % 3600) / 60);
    const s = seconds % 60;
    return `${h}h ${m}m ${s}s`;
  }
}
