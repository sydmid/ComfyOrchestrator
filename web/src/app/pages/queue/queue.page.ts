import { CdkDragDrop, DragDropModule, moveItemInArray } from '@angular/cdk/drag-drop';
import { ChangeDetectionStrategy, Component, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { Subscription, catchError, concatMap, from, map, of, toArray } from 'rxjs';
import { formatEta } from '../../core/format-eta';
import { QueueJob } from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';
import { StudioRealtimeService } from '../../core/studio-realtime.service';

@Component({
  selector: 'app-queue-page',
  standalone: true,
  imports: [DragDropModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="queue-page">
      <div class="toolbar card">
        <div class="left">
          <h2>GPU Queue</h2>
          <span class="badge" [class.warn]="paused()">{{ paused() ? 'Paused' : 'Running' }}</span>
          @if (pausedReason()) {
            <span class="muted">{{ pausedReason() }}</span>
          }
        </div>
        <div class="right">
          @if (paused()) {
            <button type="button" class="btn primary" data-testid="resume-queue-btn" (click)="resume()">Resume Queue</button>
          } @else {
            <button type="button" class="btn" data-testid="pause-queue-btn" (click)="pause()">Pause Queue</button>
          }
          <button type="button" class="btn danger" (click)="clearPending()">Clear Pending</button>
        </div>
      </div>

      @if (activeJob(); as job) {
        <section class="card active-card" data-testid="active-job-card">
          <div class="row">
            <div>
              <span class="badge accent">{{ job.state }}</span>
              <strong class="title">{{ job.label || job.prompt || job.id }}</strong>
              <span class="muted">Attempt {{ job.attemptCount }}/{{ job.maxAttempts }} · Seed {{ job.seed }}</span>
            </div>
            <button type="button" class="btn sm danger" (click)="cancel(job.id)">Cancel</button>
          </div>
          @if (progressFor(job.id); as prog) {
            <div class="progress-wrap" data-testid="active-progress">
              <div class="progress-bar">
                <div class="fill" [style.width.%]="prog.overallPct"></div>
              </div>
              <span class="muted">
                Step {{ prog.step }} / {{ prog.maxStep }} ({{ prog.overallPct }}%)@if (prog.etaSec !== null && prog.etaSec !== undefined) { · ETA ~{{ formatEta(prog.etaSec) }} }
              </span>
            </div>
          } @else {
            <div class="progress-wrap"><span class="muted">Waiting for ComfyUI step progress…</span></div>
          }
        </section>
      }

      <section class="card">
        <h3>Pending ({{ pendingJobs().length }}) <span class="muted">· drag to reorder</span></h3>
        @if (pendingJobs().length === 0) {
          <p class="muted">No pending jobs.</p>
        } @else {
          <div cdkDropList (cdkDropListDropped)="onDrop($event)" class="job-list" data-testid="pending-list">
            @for (job of pendingJobs(); track job.id; let idx = $index) {
              @if (isBatchStart(idx)) {
                <div class="batch-header" [attr.data-testid]="'batch-header-' + job.batchId">
                  <button type="button" class="btn sm" (click)="toggleBatch(job.batchId!)">
                    {{ isBatchCollapsed(job.batchId!) ? '▶' : '▼' }} Batch · {{ batchCount(idx, job.batchId!) }} remaining
                  </button>
                </div>
              }
              <div class="job-row" cdkDrag [class.collapsed-row]="job.batchId && isBatchCollapsed(job.batchId)" [attr.data-testid]="'pending-job-' + job.id">
                <span class="drag-handle" cdkDragHandle title="Drag to reorder">⋮⋮</span>
                <div class="info">
                  <div class="title">{{ job.label || job.prompt || job.id }}</div>
                  <div class="muted">{{ job.templateKey }} · Seed {{ job.seed }}</div>
                </div>
                <div class="row-actions">
                  <button type="button" class="btn sm danger" (click)="cancel(job.id)">Cancel</button>
                </div>
              </div>
            }
          </div>
        }
      </section>

      <section class="card">
        <div class="row history-head">
          <h3>History ({{ filteredHistory().length }})</h3>
          <div class="right">
            <button
              type="button"
              class="btn sm"
              [class.primary]="failedOnly()"
              data-testid="queue-failed-filter-btn"
              (click)="failedOnly.set(!failedOnly())">
              Failed only ({{ failedCount() }})
            </button>
            @if (failedCount() > 0) {
              <button
                type="button"
                class="btn sm primary"
                data-testid="retry-all-failed-btn"
                [disabled]="retryingAll()"
                (click)="retryAllFailed()">
                {{ retryingAll() ? 'Retrying…' : 'Retry All Failed (' + failedCount() + ')' }}
              </button>
            }
          </div>
        </div>
        <div class="job-list" data-testid="history-list">
          @for (job of filteredHistory(); track job.id) {
            <div class="job-row">
              <span
                class="badge"
                [class.ok]="job.state === 'Completed'"
                [class.err]="job.state === 'Failed'"
                [class.warn]="job.state === 'Cancelled'">
                {{ job.state }}
              </span>
              <div class="info">
                <div class="title">{{ job.label || job.prompt || job.id }}</div>
                <div class="muted">
                  {{ job.templateKey }} · Seed {{ job.seed }}
                  @if (job.lastError) { · <span class="err-text">{{ job.failureKind }}: {{ job.lastError }}</span> }
                </div>
              </div>
              <div class="row-actions">
                @if (job.state === 'Failed' || job.state === 'Cancelled') {
                  <button type="button" class="btn sm" (click)="retry(job.id)">Retry</button>
                }
                <button type="button" class="btn sm danger" (click)="remove(job.id)">Delete</button>
              </div>
            </div>
          }
        </div>
      </section>
    </div>
  `,
  styles: [`
    .queue-page { display: flex; flex-direction: column; gap: 14px; }
    .toolbar { display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap; }
    .left, .right { display: flex; align-items: center; gap: 10px; }
    h2, h3 { margin: 0 0 8px; font-size: 16px; }
    .muted { color: var(--muted); font-size: 12px; }
    .row { display: flex; justify-content: space-between; align-items: center; gap: 12px; }
    .title { font-weight: 600; margin: 0 8px; }
    .progress-wrap { margin-top: 10px; display: flex; flex-direction: column; gap: 4px; }
    .progress-bar { height: 8px; background: var(--bg); border-radius: 999px; overflow: hidden; border: 1px solid var(--border); }
    .fill { height: 100%; background: linear-gradient(90deg, var(--accent), var(--cyan)); transition: width 0.15s; }
    .job-list { display: flex; flex-direction: column; gap: 6px; }
    .job-row {
      display: flex; align-items: center; gap: 10px; padding: 8px 10px;
      border-radius: 8px; background: var(--bg); border: 1px solid var(--border);
    }
    .drag-handle { cursor: grab; color: var(--muted); padding: 0 4px; user-select: none; }
    .batch-header { padding: 4px 0 2px; }
    .collapsed-row { display: none; }
    .history-head { margin-bottom: 8px; }
    .info { flex: 1; min-width: 0; }
    .row-actions { display: flex; gap: 6px; }
    .err-text { color: #fca5a5; }
  `],
})
export class QueuePage implements OnInit, OnDestroy {
  private readonly api = inject(StudioApiService);
  private readonly rt = inject(StudioRealtimeService);
  private readonly fb = inject(StudioFeedbackService);
  private sub?: Subscription;

  readonly paused = signal(false);
  readonly pausedReason = signal<string | undefined>(undefined);
  readonly jobs = signal<QueueJob[]>([]);
  readonly failedOnly = signal(false);
  readonly retryingAll = signal(false);
  readonly collapsedBatches = signal<Record<string, boolean>>({});

  readonly activeJob = computed(() =>
    this.jobs().find(j => ['PreparingAssets', 'Submitted', 'Running', 'Ingesting'].includes(j.state)) ?? null
  );
  readonly pendingJobs = computed(() =>
    this.jobs().filter(j => j.state === 'Pending')
  );
  readonly historyJobs = computed(() =>
    this.jobs().filter(j => ['Completed', 'Failed', 'Cancelled'].includes(j.state)).slice(0, 50)
  );
  readonly failedCount = computed(() =>
    this.historyJobs().filter(j => j.state === 'Failed').length
  );
  readonly filteredHistory = computed(() =>
    this.failedOnly() ? this.historyJobs().filter(j => j.state === 'Failed') : this.historyJobs()
  );

  formatEta(sec: number): string {
    return formatEta(sec);
  }

  isBatchStart(idx: number): boolean {
    const list = this.pendingJobs();
    const bid = list[idx]?.batchId;
    if (!bid) return false;
    return idx === 0 || list[idx - 1]?.batchId !== bid;
  }

  batchCount(startIdx: number, batchId: string): number {
    const list = this.pendingJobs();
    let count = 0;
    for (let i = startIdx; i < list.length && list[i].batchId === batchId; i++) {
      count++;
    }
    return count;
  }

  isBatchCollapsed(batchId: string): boolean {
    return !!this.collapsedBatches()[batchId];
  }

  toggleBatch(batchId: string): void {
    this.collapsedBatches.update(m => ({ ...m, [batchId]: !m[batchId] }));
  }

  async retryAllFailed(): Promise<void> {
    const failed = this.historyJobs().filter(j => j.state === 'Failed');
    if (failed.length === 0) return;
    const ok = await this.fb.confirm({
      title: 'Retry All Failed Jobs?',
      message: `Re-queue all ${failed.length} failed job(s)?`,
      confirmLabel: 'Retry All',
    });
    if (!ok) return;

    this.retryingAll.set(true);
    from(failed)
      .pipe(
        concatMap(job =>
          this.api.retryJob(job.id).pipe(
            map(() => true),
            catchError(() => of(false))
          )
        ),
        toArray()
      )
      .subscribe({
        next: results => {
          this.retryingAll.set(false);
          const succeeded = results.filter(Boolean).length;
          if (succeeded === results.length) {
            this.fb.ok(`Retried ${succeeded}/${results.length} failed jobs`);
          } else {
            this.fb.warn(`Retried ${succeeded}/${results.length} failed jobs`);
          }
          this.load();
        },
        error: e => {
          this.retryingAll.set(false);
          this.fb.error(this.fb.extractError(e, 'Failed to retry jobs'));
        },
      });
  }

  ngOnInit(): void {
    this.load();
    this.sub = this.rt.queueDirty$.subscribe(() => this.load());
  }

  ngOnDestroy(): void {
    this.sub?.unsubscribe();
  }

  load(): void {
    this.api.getQueue().subscribe(res => {
      this.paused.set(res.paused);
      this.pausedReason.set(res.pausedReason);
      this.jobs.set(res.items);
    });
  }

  progressFor(jobId: string) {
    return this.rt.progressByJob()[jobId];
  }

  pause(): void {
    this.api.pauseQueue().subscribe({
      next: () => this.load(),
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to pause queue')),
    });
  }

  resume(): void {
    this.api.resumeQueue().subscribe({
      next: () => this.load(),
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to resume queue')),
    });
  }

  async clearPending(): Promise<void> {
    const count = this.pendingJobs().length;
    if (count === 0) return;
    const ok = await this.fb.confirm({
      title: 'Clear Pending Queue?',
      message: `Cancel all ${count} pending job(s) in the queue? This cannot be undone.`,
      confirmLabel: 'Clear Pending',
      danger: true,
    });
    if (!ok) return;
    this.api.clearPending().subscribe({
      next: res => {
        this.fb.ok(`Cleared ${res.cancelled} pending job(s)`);
        this.load();
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to clear pending queue')),
    });
  }

  cancel(id: string): void {
    this.api.cancelJob(id).subscribe({
      next: () => this.load(),
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to cancel job')),
    });
  }

  retry(id: string): void {
    this.api.retryJob(id).subscribe({
      next: () => this.load(),
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to retry job')),
    });
  }

  async remove(id: string): Promise<void> {
    const ok = await this.fb.confirm({
      title: 'Delete Job?',
      message: 'Remove this job from queue history? This cannot be undone.',
      confirmLabel: 'Delete',
      danger: true,
    });
    if (!ok) return;
    this.api.deleteJob(id).subscribe({
      next: () => {
        this.fb.ok('Job deleted');
        this.load();
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to delete job')),
    });
  }

  onDrop(ev: CdkDragDrop<QueueJob[]>): void {
    if (ev.previousIndex === ev.currentIndex) return;
    const list = [...this.pendingJobs()];
    const moved = list[ev.previousIndex];
    moveItemInArray(list, ev.previousIndex, ev.currentIndex);

    const beforeJobId = ev.currentIndex + 1 < list.length ? list[ev.currentIndex + 1].id : null;
    const afterJobId = ev.currentIndex > 0 ? list[ev.currentIndex - 1].id : null;
    this.api.reorderQueue(moved.id, beforeJobId, afterJobId).subscribe({
      next: () => this.load(),
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to reorder queue')),
    });
  }
}
