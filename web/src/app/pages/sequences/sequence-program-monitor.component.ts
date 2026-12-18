import { DecimalPipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnDestroy,
  ViewChild,
  computed,
  effect,
  input,
  output,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { FilmSequenceShotDto } from '../../core/models';
import { normalizeAspectProfile } from '../../shared/aspect-frame.utils';

export interface RoughCutSegment {
  index: number;
  shot: FilmSequenceShotDto;
  startSec: number;
  endSec: number;
  durationSec: number;
  isStill: boolean;
}

export function buildRoughCutSegments(shots: FilmSequenceShotDto[]): RoughCutSegment[] {
  let cursor = 0;
  return shots.map((shot, index) => {
    const isStill = shot.clip?.mediaType === 'Image';
    const durationSec = isStill
      ? Math.max(0.2, shot.holdDurationSec || 2.0)
      : Math.max(0.1, (shot.trimEndSec || 0) - (shot.trimStartSec || 0));
    const startSec = Math.round(cursor * 1000) / 1000;
    const endSec = Math.round((cursor + durationSec) * 1000) / 1000;
    cursor = endSec;
    return { index, shot, startSec, endSec, durationSec, isStill };
  });
}

export function formatSmpteTimecode(sec: number, fps = 24): string {
  const safeFps = Math.max(1, Math.round(fps || 24));
  const clamped = Math.max(0, sec || 0);
  const totalFrames = Math.floor(clamped * safeFps + 1e-6);
  const frames = totalFrames % safeFps;
  const totalSeconds = Math.floor(totalFrames / safeFps);
  const s = totalSeconds % 60;
  const m = Math.floor(totalSeconds / 60) % 60;
  const h = Math.floor(totalSeconds / 3600);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${pad(h)}:${pad(m)}:${pad(s)}:${pad(frames)}`;
}

@Component({
  selector: 'app-sequence-program-monitor',
  standalone: true,
  imports: [FormsModule, DecimalPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card monitor-card" data-testid="seq-program-monitor">
      <div class="mon-top">
        <div class="mode-pills" role="group" aria-label="Program monitor source">
          <button
            type="button"
            class="btn sm"
            [class.primary]="effectiveMode() === 'rough'"
            data-testid="mon-mode-rough"
            (click)="setMode('rough')">
            Instant Rough Cut
          </button>
          <button
            type="button"
            class="btn sm"
            [class.primary]="effectiveMode() === 'assembled'"
            [disabled]="!canShowAssembled()"
            data-testid="mon-mode-assembled"
            (click)="setMode('assembled')">
            Assembled Animatic MP4
          </button>
        </div>

        <div class="mon-badges">
          <span class="badge accent">{{ normalizedAspect() }} · {{ targetFps() }}fps</span>
          <button
            type="button"
            class="btn sm"
            [class.primary]="showSafeGuides()"
            data-testid="mon-safe-guides-btn"
            (click)="showSafeGuides.set(!showSafeGuides())">
            Safe Guides
          </button>
        </div>
      </div>

      <div class="mon-stage-wrap">
        <div class="mon-stage" [attr.data-aspect]="normalizedAspect()" data-testid="mon-stage">
          @if (effectiveMode() === 'assembled' && canShowAssembled()) {
            <video
              data-testid="seq-preview-video"
              [src]="assembledSrc()"
              controls
              playsinline
              preload="auto"></video>
          } @else if (segments().length === 0) {
            <div class="mon-empty muted">Add shots to preview instant rough-cut playback.</div>
          } @else if (currentSegment(); as seg) {
            @if (seg.isStill) {
              <img
                data-testid="mon-rough-still"
                [src]="seg.shot.clip?.mediaUrl || seg.shot.clip?.videoUrl || seg.shot.clip?.posterUrl"
                [alt]="seg.shot.shotCode || 'Still shot'" />
            } @else {
              <div
                class="rough-video-frame"
                [attr.data-testid]="activePreviewIndex() === seg.index ? 'seq-shot-video-' + seg.index : null">
                <video
                  #activeVideo
                  data-testid="mon-rough-video"
                  [src]="seg.shot.clip?.videoUrl"
                  [poster]="seg.shot.clip?.posterUrl"
                  muted
                  playsinline
                  preload="auto"
                  (loadedmetadata)="onVideoMetadataLoaded()"
                  (timeupdate)="onVideoTimeUpdate()"
                  (ended)="advanceToNextSegment()"></video>
              </div>
            }

            <!-- Hidden standby video buffer to pre-warm the next video clip -->
            @if (nextVideoUrl(); as preloadUrl) {
              <video class="standby-buffer" [src]="preloadUrl" muted preload="auto" aria-hidden="true"></video>
            }

            <div class="mon-hud">
              <span class="badge accent">#{{ seg.index + 1 }} {{ seg.shot.shotCode || 'Shot' }}</span>
              <span class="badge">{{ seg.isStill ? 'Still (' + (seg.durationSec | number:'1.1-1') + 's)' : 'Video' }}</span>
            </div>
          }

          @if (showSafeGuides()) {
            <div class="safe-guides-overlay" data-testid="mon-safe-guides"></div>
          }
        </div>
      </div>

      @if (effectiveMode() === 'rough') {
        <div class="mon-transport" data-testid="mon-transport">
          <div class="transport-left">
            <button type="button" class="btn sm" title="Previous Shot" data-testid="mon-prev-shot" [disabled]="activeSegIdx() <= 0" (click)="jumpToShot(activeSegIdx() - 1)">⏮</button>
            <button type="button" class="btn sm primary" data-testid="mon-play-btn" [disabled]="segments().length === 0" (click)="togglePlay()">
              {{ playing() ? '⏸ Pause' : '▶ Play' }}
            </button>
            <button type="button" class="btn sm" title="Next Shot" data-testid="mon-next-shot" [disabled]="activeSegIdx() >= segments().length - 1" (click)="jumpToShot(activeSegIdx() + 1)">⏭</button>
            <button type="button" class="btn sm" title="Cycle Shuttle Speed (L)" data-testid="mon-rate-btn" (click)="cycleRate()">
              {{ playbackRate() }}×
            </button>
          </div>

          <input
            type="range"
            class="mon-scrubber"
            data-testid="mon-scrubber"
            min="0"
            [max]="totalDurationSec() || 1"
            step="0.04"
            [ngModel]="playheadSec()"
            (ngModelChange)="scrubToGlobalSec(+$event)" />

          <div class="transport-right">
            @if (currentSegment() && !currentSegment()!.isStill) {
              <button
                type="button"
                class="btn sm"
                title="Mark Trim In (I)"
                [attr.data-testid]="'seq-set-in-' + currentSegment()!.index"
                (click)="emitMarkIn()">
                [I] Set In
              </button>
              <button
                type="button"
                class="btn sm"
                title="Mark Trim Out (O)"
                [attr.data-testid]="'seq-set-out-' + currentSegment()!.index"
                (click)="emitMarkOut()">
                Set Out [O]
              </button>
            }
            <span class="tc-readout" data-testid="mon-timecode">
              {{ formattedPlayhead() }} / {{ formattedTotal() }}
            </span>
          </div>
        </div>
      }
    </section>
  `,
  styles: [`
    .monitor-card { display: flex; flex-direction: column; gap: 10px; padding: 12px; }
    .mon-top { display: flex; justify-content: space-between; align-items: center; gap: 8px; flex-wrap: wrap; }
    .mode-pills, .mon-badges { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
    .mon-stage-wrap {
      background: #05070c; border: 1px solid var(--border); border-radius: 10px;
      padding: 8px; display: grid; place-items: center; min-height: 240px;
    }
    .mon-stage {
      position: relative; background: #000; border-radius: 6px; overflow: hidden;
      aspect-ratio: var(--media-aspect, 16 / 9);
      max-height: 44vh; max-width: 100%; height: auto; width: auto;
      min-height: 210px; display: grid; place-items: center;
      &[data-aspect="16:9"], &[data-aspect="2.39:1"], &[data-aspect="1.85:1"] { width: 100%; }
      &[data-aspect="9:16"] { height: 42vh; width: auto; }
      .rough-video-frame { width: 100%; height: 100%; display: grid; place-items: center; }
      video, img { width: 100%; height: 100%; max-height: 44vh; object-fit: contain; display: block; }
    }
    .standby-buffer { display: none !important; }
    .mon-hud { position: absolute; top: 8px; left: 8px; display: flex; gap: 6px; pointer-events: none; }
    .mon-empty { padding: 28px; text-align: center; }
    .mon-transport { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; }
    .transport-left, .transport-right { display: flex; align-items: center; gap: 5px; }
    .mon-scrubber { flex: 1; min-width: 120px; accent-color: var(--accent); }
    .tc-readout { font-family: monospace; font-size: 11px; color: var(--muted); white-space: nowrap; }
    .muted { color: var(--muted); font-size: 12px; }
  `],
})
export class SequenceProgramMonitorComponent implements OnDestroy {
  @ViewChild('activeVideo') activeVideoRef?: ElementRef<HTMLVideoElement>;

  readonly shots = input.required<FilmSequenceShotDto[]>();
  readonly outputProfile = input<string>('16:9');
  readonly targetFps = input<number>(24);
  readonly assembledVideoUrl = input<string | null>(null);
  readonly assembledCacheKey = input<string>('');
  readonly sequenceReady = input<boolean>(false);
  readonly isDirty = input<boolean>(false);
  readonly selectedShotIndex = input<number>(0);
  readonly activePreviewIndex = input<number | null>(null);

  readonly playheadChanged = output<number>();
  readonly shotSelected = output<number>();
  readonly markIn = output<{ shotIndex: number; localTimeSec: number }>();
  readonly markOut = output<{ shotIndex: number; localTimeSec: number }>();

  readonly userMode = signal<'auto' | 'rough' | 'assembled'>('auto');
  readonly showSafeGuides = signal(false);
  readonly playing = signal(false);
  readonly playbackRate = signal<number>(1);
  readonly activeSegIdx = signal(0);
  readonly localOffsetSec = signal(0);

  private stillTimerId: ReturnType<typeof setInterval> | null = null;
  private lastReadyState = false;
  private lastSelectedFromParent = -1;

  readonly normalizedAspect = computed(() => normalizeAspectProfile(this.outputProfile()));
  readonly segments = computed(() => buildRoughCutSegments(this.shots()));
  readonly totalDurationSec = computed(() => {
    const segs = this.segments();
    return segs.length > 0 ? segs[segs.length - 1].endSec : 0;
  });

  readonly canShowAssembled = computed(() => this.sequenceReady() && !!this.assembledVideoUrl());

  readonly effectiveMode = computed<'rough' | 'assembled'>(() => {
    const m = this.userMode();
    if (m === 'rough') return 'rough';
    if (m === 'assembled' && this.canShowAssembled()) return 'assembled';
    if (this.canShowAssembled() && !this.isDirty()) return 'assembled';
    return 'rough';
  });

  readonly assembledSrc = computed(() => {
    const url = this.assembledVideoUrl();
    if (!url) return '';
    return `${url}?v=${this.assembledCacheKey()}`;
  });

  readonly currentSegment = computed<RoughCutSegment | null>(() => {
    const segs = this.segments();
    if (segs.length === 0) return null;
    const idx = Math.min(Math.max(0, this.activeSegIdx()), segs.length - 1);
    return segs[idx];
  });

  readonly nextVideoUrl = computed<string | null>(() => {
    const segs = this.segments();
    const startIdx = this.activeSegIdx() + 1;
    for (let i = startIdx; i < segs.length; i++) {
      if (!segs[i].isStill && segs[i].shot.clip?.videoUrl) {
        return segs[i].shot.clip!.videoUrl;
      }
    }
    return null;
  });

  readonly playheadSec = computed(() => {
    const seg = this.currentSegment();
    if (!seg) return 0;
    return Math.min(seg.endSec, seg.startSec + Math.max(0, this.localOffsetSec()));
  });

  readonly formattedPlayhead = computed(() => formatSmpteTimecode(this.playheadSec(), this.targetFps()));
  readonly formattedTotal = computed(() => formatSmpteTimecode(this.totalDurationSec(), this.targetFps()));

  constructor() {
    effect(() => {
      const ready = this.canShowAssembled();
      const dirty = this.isDirty();
      // When a fresh assembly finishes (ready transitions true while clean), surface assembled MP4 automatically
      if (ready && !dirty && !this.lastReadyState) {
        this.pause();
        this.userMode.set('auto');
      } else if (dirty && this.userMode() === 'auto') {
        // Live timeline edits switch auto monitor back to instant Rough Cut preview
      }
      this.lastReadyState = ready && !dirty;
    });

    effect(() => {
      const sel = this.selectedShotIndex();
      const segs = this.segments();
      if (sel !== this.lastSelectedFromParent && sel >= 0 && sel < segs.length && !this.playing()) {
        this.lastSelectedFromParent = sel;
        this.activeSegIdx.set(sel);
        this.localOffsetSec.set(0);
        this.syncVideoToSegmentStart();
      }
    });

    effect(() => {
      this.playheadChanged.emit(this.playheadSec());
    });
  }

  ngOnDestroy(): void {
    this.clearStillTimer();
  }

  setMode(mode: 'rough' | 'assembled'): void {
    if (mode === 'assembled') this.pause();
    this.userMode.set(mode);
  }

  togglePlay(): void {
    if (this.effectiveMode() !== 'rough') {
      this.setMode('rough');
    }
    if (this.playing()) {
      this.pause();
    } else {
      this.play();
    }
  }

  play(): void {
    const segs = this.segments();
    if (segs.length === 0) return;
    if (this.playheadSec() >= this.totalDurationSec() - 0.02) {
      this.activeSegIdx.set(0);
      this.localOffsetSec.set(0);
    }
    this.playing.set(true);
    this.startCurrentSegmentPlayback();
  }

  pause(): void {
    this.playing.set(false);
    this.clearStillTimer();
    this.activeVideoRef?.nativeElement.pause();
  }

  cycleRate(): void {
    const order = [1, 1.5, 2, 0.5];
    const next = order[(order.indexOf(this.playbackRate()) + 1) % order.length];
    this.playbackRate.set(next);
    if (this.activeVideoRef?.nativeElement) {
      this.activeVideoRef.nativeElement.playbackRate = next;
    }
  }

  jumpToShot(index: number): void {
    const segs = this.segments();
    if (index < 0 || index >= segs.length) return;
    const wasPlaying = this.playing();
    this.clearStillTimer();
    this.activeSegIdx.set(index);
    this.lastSelectedFromParent = index;
    this.localOffsetSec.set(0);
    this.shotSelected.emit(index);
    if (wasPlaying) {
      setTimeout(() => this.startCurrentSegmentPlayback(), 0);
    } else {
      setTimeout(() => this.syncVideoToSegmentStart(), 0);
    }
  }

  scrubToGlobalSec(globalSec: number): void {
    const segs = this.segments();
    if (segs.length === 0) return;
    const clamped = Math.max(0, Math.min(this.totalDurationSec(), globalSec));
    let target = segs[segs.length - 1];
    for (const seg of segs) {
      if (clamped <= seg.endSec) {
        target = seg;
        break;
      }
    }
    const offset = Math.max(0, clamped - target.startSec);
    const changedSeg = target.index !== this.activeSegIdx();
    this.activeSegIdx.set(target.index);
    this.lastSelectedFromParent = target.index;
    this.localOffsetSec.set(offset);
    if (changedSeg) this.shotSelected.emit(target.index);

    if (!target.isStill) {
      setTimeout(() => {
        const vid = this.activeVideoRef?.nativeElement;
        if (vid) vid.currentTime = (target.shot.trimStartSec || 0) + offset;
      }, 0);
    }
  }

  onVideoMetadataLoaded(): void {
    const seg = this.currentSegment();
    const vid = this.activeVideoRef?.nativeElement;
    if (!seg || seg.isStill || !vid) return;
    vid.playbackRate = this.playbackRate();
    const desired = (seg.shot.trimStartSec || 0) + this.localOffsetSec();
    if (Math.abs(vid.currentTime - desired) > 0.08) {
      vid.currentTime = desired;
    }
    if (this.playing()) {
      vid.play().catch(() => {});
    }
  }

  onVideoTimeUpdate(): void {
    const seg = this.currentSegment();
    const vid = this.activeVideoRef?.nativeElement;
    if (!seg || seg.isStill || !vid) return;
    const trimIn = seg.shot.trimStartSec || 0;
    const trimOut = seg.shot.trimEndSec || trimIn + seg.durationSec;
    const offset = Math.max(0, vid.currentTime - trimIn);
    this.localOffsetSec.set(offset);
    if (this.playing() && vid.currentTime >= trimOut - 0.03) {
      vid.pause();
      this.advanceToNextSegment();
    }
  }

  advanceToNextSegment(): void {
    this.clearStillTimer();
    const segs = this.segments();
    const nextIdx = this.activeSegIdx() + 1;
    if (nextIdx >= segs.length) {
      this.playing.set(false);
      const last = segs[segs.length - 1];
      if (last) this.localOffsetSec.set(last.durationSec);
      return;
    }
    this.activeSegIdx.set(nextIdx);
    this.lastSelectedFromParent = nextIdx;
    this.localOffsetSec.set(0);
    this.shotSelected.emit(nextIdx);
    if (this.playing()) {
      setTimeout(() => this.startCurrentSegmentPlayback(), 0);
    }
  }

  emitMarkIn(): void {
    const seg = this.currentSegment();
    if (!seg || seg.isStill) return;
    const vid = this.activeVideoRef?.nativeElement;
    const local = vid ? vid.currentTime : (seg.shot.trimStartSec || 0) + this.localOffsetSec();
    this.markIn.emit({ shotIndex: seg.index, localTimeSec: Math.round(local * 100) / 100 });
  }

  emitMarkOut(): void {
    const seg = this.currentSegment();
    if (!seg || seg.isStill) return;
    const vid = this.activeVideoRef?.nativeElement;
    const local = vid ? vid.currentTime : (seg.shot.trimStartSec || 0) + this.localOffsetSec();
    this.markOut.emit({ shotIndex: seg.index, localTimeSec: Math.round(local * 100) / 100 });
  }

  private startCurrentSegmentPlayback(): void {
    this.clearStillTimer();
    const seg = this.currentSegment();
    if (!seg) return;
    if (seg.isStill) {
      let lastTick = performance.now();
      this.stillTimerId = setInterval(() => {
        if (!this.playing()) return;
        const now = performance.now();
        const dt = ((now - lastTick) / 1000) * this.playbackRate();
        lastTick = now;
        const nextOffset = this.localOffsetSec() + dt;
        if (nextOffset >= seg.durationSec) {
          this.localOffsetSec.set(seg.durationSec);
          this.advanceToNextSegment();
        } else {
          this.localOffsetSec.set(nextOffset);
        }
      }, 50);
    } else {
      const vid = this.activeVideoRef?.nativeElement;
      if (vid) {
        vid.playbackRate = this.playbackRate();
        const targetTime = (seg.shot.trimStartSec || 0) + this.localOffsetSec();
        if (Math.abs(vid.currentTime - targetTime) > 0.08) {
          vid.currentTime = targetTime;
        }
        vid.play().catch(() => {});
      }
    }
  }

  private syncVideoToSegmentStart(): void {
    const seg = this.currentSegment();
    const vid = this.activeVideoRef?.nativeElement;
    if (!seg || seg.isStill || !vid) return;
    vid.currentTime = seg.shot.trimStartSec || 0;
  }

  private clearStillTimer(): void {
    if (this.stillTimerId !== null) {
      clearInterval(this.stillTimerId);
      this.stillTimerId = null;
    }
  }
}
