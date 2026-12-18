import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { StudioApiService } from '../core/studio-api.service';
import { StudioFeedbackService } from '../core/studio-feedback.service';
import { StudioRealtimeService } from '../core/studio-realtime.service';

@Component({
  selector: 'app-queue-health-banner',
  standalone: true,
  imports: [RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (status().queuePaused) {
      <div class="health-banner" role="alert" data-testid="queue-health-banner">
        <div class="hb-info">
          <span class="badge warn">GPU Queue Paused</span>
          @if (details(); as d) {
            <span class="hb-text">
              <strong>Auto-paused ({{ d.consecutiveFailures }} failures)</strong>
              @if (d.templateKey) { · Template <code>{{ d.templateKey }}</code> }
              @if (d.shotCode) { · Shot <code>{{ d.shotCode }}</code> }
              @if (d.lastError) { · {{ d.failureKind || 'Error' }}: {{ shortError() }} }
            </span>
          } @else {
            <span class="hb-text">{{ status().queuePausedReason || 'Queue is currently paused.' }}</span>
          }
        </div>

        <div class="hb-actions">
          <a routerLink="/queue" class="btn sm" data-testid="banner-inspect-queue-btn">Inspect Queue</a>
          @if (details()?.templateId) {
            <a routerLink="/templates" class="btn sm" data-testid="banner-open-templates-btn">Open Templates</a>
          }
          @if (details()) {
            <button
              type="button"
              class="btn sm primary"
              data-testid="banner-retry-resume-btn"
              [disabled]="busy()"
              (click)="retryAndResume()">
              {{ busy() ? 'Resuming…' : 'Retry Failed & Resume ▶' }}
            </button>
          }
          <button
            type="button"
            class="btn sm"
            [class.primary]="!details()"
            data-testid="banner-resume-only-btn"
            [disabled]="busy()"
            (click)="resumeOnly()">
            {{ details() ? 'Resume Only' : 'Resume Queue ▶' }}
          </button>
        </div>
      </div>
    }
  `,
  styles: [`
    .health-banner {
      display: flex; align-items: center; justify-content: space-between; gap: 12px; flex-wrap: wrap;
      margin: 8px 18px 0; padding: 10px 14px; border-radius: 10px;
      border: 1px solid rgba(245, 158, 11, 0.55);
      background: linear-gradient(90deg, rgba(245, 158, 11, 0.14), rgba(239, 68, 68, 0.08));
    }
    .hb-info { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; flex: 1; min-width: 240px; }
    .hb-text { font-size: 12.5px; color: var(--text); word-break: break-word; }
    code { background: rgba(0, 0, 0, 0.35); padding: 1px 6px; border-radius: 4px; font-size: 11.5px; }
    .hb-actions { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
  `],
})
export class QueueHealthBannerComponent {
  private readonly rt = inject(StudioRealtimeService);
  private readonly api = inject(StudioApiService);
  private readonly fb = inject(StudioFeedbackService);

  readonly status = this.rt.serverStatus;
  readonly busy = signal(false);
  readonly details = computed(() => this.status().queuePauseDetails ?? null);

  readonly shortError = computed(() => {
    const raw = (this.details()?.lastError ?? '').trim();
    return raw.length > 140 ? `${raw.slice(0, 140)}…` : raw;
  });

  retryAndResume(): void {
    this.busy.set(true);
    this.api.retryAndResumeQueue({ retryFailedJobs: true }).subscribe({
      next: res => {
        this.busy.set(false);
        this.rt.refreshStatus();
        this.fb.ok(`Resumed queue and retried ${res.retriedCount} failed job(s)`);
      },
      error: e => {
        this.busy.set(false);
        this.fb.error(this.fb.extractError(e, 'Failed to retry & resume queue'));
      },
    });
  }

  resumeOnly(): void {
    this.busy.set(true);
    this.api.resumeQueue().subscribe({
      next: () => {
        this.busy.set(false);
        this.rt.refreshStatus();
        this.fb.ok('Queue resumed');
      },
      error: e => {
        this.busy.set(false);
        this.fb.error(this.fb.extractError(e, 'Failed to resume queue'));
      },
    });
  }
}
