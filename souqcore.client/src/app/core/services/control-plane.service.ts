import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  ControlPlaneSnapshotDto,
  PlatformSettingsDto,
  RedisProbeResult
} from '../models/api.models';

@Injectable({ providedIn: 'root' })
export class ControlPlaneService {
  private readonly http = inject(HttpClient);

  getSnapshot(): Observable<ControlPlaneSnapshotDto> {
    return this.http.get<ControlPlaneSnapshotDto>('/api/v1/control-plane/snapshot');
  }

  updateSwitches(payload: PlatformSettingsDto): Observable<PlatformSettingsDto> {
    return this.http.put<PlatformSettingsDto>('/api/v1/control-plane/switches', payload);
  }

  probeCache(): Observable<RedisProbeResult> {
    return this.http.post<RedisProbeResult>('/api/v1/control-plane/cache/probe', {});
  }

  runReservationExpiry(): Observable<{ jobName: string; outcome: string; executedAtUtc: string }> {
    return this.http.post<{ jobName: string; outcome: string; executedAtUtc: string }>(
      '/api/v1/control-plane/jobs/release-reservations',
      {}
    );
  }

  runOutboxProcessor(): Observable<{ jobName: string; outcome: string; executedAtUtc: string }> {
    return this.http.post<{ jobName: string; outcome: string; executedAtUtc: string }>(
      '/api/v1/control-plane/jobs/process-outbox',
      {}
    );
  }

  broadcast(payload: {
    titleEn: string;
    titleAr: string;
    messageEn: string;
    messageAr: string;
    targetScope: string;
  }): Observable<{ deliveredCount: number }> {
    return this.http.post<{ deliveredCount: number }>('/api/v1/control-plane/broadcast', payload);
  }
}
