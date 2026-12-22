import { Injectable, inject, signal } from '@angular/core';
import * as signalR from '@microsoft/signalr';
import { Subject } from 'rxjs';
import {
  JobProgressEvent,
  PipelineNodeChangedEvent,
  PipelineRunChangedEvent,
  QueuePauseDetails,
  ServerStatus,
  StudioAlertEvent,
} from './models';
import { StudioApiService } from './studio-api.service';

@Injectable({ providedIn: 'root' })
export class StudioRealtimeService {
  private readonly api = inject(StudioApiService);
  private connection?: signalR.HubConnection;
  private lastSeq = 0;

  readonly serverStatus = signal<ServerStatus>({
    state: 'Unknown',
    mode: 'Unknown',
    queuePaused: false,
  });
  readonly progressByJob = signal<Record<string, JobProgressEvent>>({});
  readonly alerts = signal<StudioAlertEvent[]>([]);
  readonly hubConnected = signal(false);

  readonly queueDirty$ = new Subject<void>();
  readonly jobProgress$ = new Subject<JobProgressEvent>();
  readonly clipReady$ = new Subject<{ clipId: string; jobId: string; sceneBoardId?: string | null; shotCode?: string | null; mediaType?: string | null }>();
  readonly reelAssembled$ = new Subject<{ reelId: string; status: string; actualDurationSec?: number; videoUrl?: string }>();
  readonly reelFailed$ = new Subject<{ reelId: string; error: string }>();
  readonly clipUpscaled$ = new Subject<{ clipId: string; upscaleStatus: string; upscaledWidth?: number; upscaledHeight?: number }>();
  readonly sequenceAssembled$ = new Subject<{ sequenceId: string; status: string; actualDurationSec?: number; videoUrl?: string }>();
  readonly sequenceFailed$ = new Subject<{ sequenceId: string; error: string }>();
  readonly pipelineRunChanged$ = new Subject<PipelineRunChangedEvent>();
  readonly pipelineNodeChanged$ = new Subject<PipelineNodeChangedEvent>();

  start(): void {
    if (this.connection) return;

    this.refreshStatus();

    this.connection = new signalR.HubConnectionBuilder()
      .withUrl('/hubs/studio')
      .withAutomaticReconnect([0, 1000, 2000, 5000, 10000])
      .build();

    this.connection.on('ServerStatus', (ev: {
      seq: number; state: ServerStatus['state']; latencyMs?: number; vramTotal?: number;
      vramFree?: number; comfyVersion?: string; mode: string; ts: string;
    }) => {
      this.trackSeq(ev.seq);
      this.serverStatus.update(prev => ({
        ...prev,
        state: ev.state,
        latencyMs: ev.latencyMs,
        vramTotal: ev.vramTotal,
        vramFree: ev.vramFree,
        comfyVersion: ev.comfyVersion,
        mode: ev.mode,
        lastSeenAt: ev.ts,
      }));
    });

    this.connection.on('QueueState', (ev: { seq: number; paused: boolean; reason?: string; pauseDetails?: QueuePauseDetails | null }) => {
      this.trackSeq(ev.seq);
      this.serverStatus.update(prev => ({
        ...prev,
        queuePaused: ev.paused,
        queuePausedReason: ev.reason ?? null,
        queuePauseDetails: ev.paused ? (ev.pauseDetails ?? prev.queuePauseDetails ?? null) : null,
      }));
      this.queueDirty$.next();
    });

    this.connection.on('JobChanged', (ev: { seq: number; jobId: string; state: string }) => {
      this.trackSeq(ev.seq);
      if (ev.state === 'Completed' || ev.state === 'Failed' || ev.state === 'Cancelled') {
        this.progressByJob.update(map => {
          const copy = { ...map };
          delete copy[ev.jobId];
          return copy;
        });
      }
      this.queueDirty$.next();
    });

    this.connection.on('JobProgress', (ev: JobProgressEvent) => {
      this.trackSeq(ev.seq);
      this.progressByJob.update(map => ({ ...map, [ev.jobId]: ev }));
      this.jobProgress$.next(ev);
    });

    this.connection.on('QueueReordered', (ev: { seq: number }) => {
      this.trackSeq(ev.seq);
      this.queueDirty$.next();
    });

    this.connection.on('ClipReady', (ev: { seq: number; clipId: string; jobId: string; sceneBoardId?: string | null; shotCode?: string | null; mediaType?: string | null }) => {
      this.trackSeq(ev.seq);
      this.clipReady$.next({
        clipId: ev.clipId,
        jobId: ev.jobId,
        sceneBoardId: ev.sceneBoardId,
        shotCode: ev.shotCode,
        mediaType: ev.mediaType,
      });
    });

    this.connection.on('Alert', (ev: StudioAlertEvent) => {
      this.trackSeq(ev.seq);
      this.alerts.update(list => [ev, ...list].slice(0, 10));
    });

    this.connection.on('ReelAssembled', (ev: { seq: number; reelId: string; status: string; actualDurationSec?: number; videoUrl?: string }) => {
      this.trackSeq(ev.seq);
      this.reelAssembled$.next({ reelId: ev.reelId, status: ev.status, actualDurationSec: ev.actualDurationSec, videoUrl: ev.videoUrl });
    });

    this.connection.on('ReelAssemblyFailed', (ev: { seq: number; reelId: string; error: string }) => {
      this.trackSeq(ev.seq);
      this.reelFailed$.next({ reelId: ev.reelId, error: ev.error });
    });

    this.connection.on('ClipUpscaled', (ev: { seq: number; clipId: string; upscaleStatus: string; upscaledWidth?: number; upscaledHeight?: number }) => {
      this.trackSeq(ev.seq);
      this.clipUpscaled$.next({ clipId: ev.clipId, upscaleStatus: ev.upscaleStatus, upscaledWidth: ev.upscaledWidth, upscaledHeight: ev.upscaledHeight });
    });

    this.connection.on('FilmSequenceAssembled', (ev: { seq: number; sequenceId: string; status: string; actualDurationSec?: number; videoUrl?: string }) => {
      this.trackSeq(ev.seq);
      this.sequenceAssembled$.next({ sequenceId: ev.sequenceId, status: ev.status, actualDurationSec: ev.actualDurationSec, videoUrl: ev.videoUrl });
    });

    this.connection.on('FilmSequenceAssemblyFailed', (ev: { seq: number; sequenceId: string; error: string }) => {
      this.trackSeq(ev.seq);
      this.sequenceFailed$.next({ sequenceId: ev.sequenceId, error: ev.error });
    });

    this.connection.on('PipelineRunChanged', (ev: PipelineRunChangedEvent) => {
      this.trackSeq(ev.seq);
      this.pipelineRunChanged$.next(ev);
    });

    this.connection.on('PipelineNodeChanged', (ev: PipelineNodeChangedEvent) => {
      this.trackSeq(ev.seq);
      this.pipelineNodeChanged$.next(ev);
    });

    this.connection.onreconnected(() => {
      this.hubConnected.set(true);
      this.refreshStatus();
      this.queueDirty$.next();
    });

    this.connection.onclose(() => {
      this.hubConnected.set(false);
    });

    this.connection.start()
      .then(() => this.hubConnected.set(true))
      .catch(() => this.hubConnected.set(false));
  }

  dismissAlert(seq: number): void {
    this.alerts.update(list => list.filter(a => a.seq !== seq));
  }

  refreshStatus(): void {
    this.api.getServerStatus().subscribe({
      next: st => this.serverStatus.set(st),
      error: () => { /* ignore */ },
    });
  }

  private trackSeq(seq: number): void {
    if (this.lastSeq > 0 && seq > this.lastSeq + 1) {
      this.queueDirty$.next();
    }
    if (seq > this.lastSeq) this.lastSeq = seq;
  }
}
