import {
  CUSTOM_ELEMENTS_SCHEMA,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  HostListener,
  ViewChild,
  computed,
  effect,
  input,
  output,
  signal,
} from '@angular/core';
import 'media-chrome';
import { Asset } from '../../core/models';

export function formatTimecodeMs(ms: number): string {
  const safe = Math.max(0, Math.round(ms));
  const totalSec = Math.floor(safe / 1000);
  const mins = Math.floor(totalSec / 60);
  const secs = totalSec % 60;
  const millis = safe % 1000;
  return `${String(mins).padStart(2, '0')}:${String(secs).padStart(2, '0')}.${String(millis).padStart(3, '0')}`;
}

@Component({
  selector: 'app-library-preview-modal',
  standalone: true,
  schemas: [CUSTOM_ELEMENTS_SCHEMA],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (asset(); as a) {
      <div class="preview-backdrop" data-testid="library-preview-modal" (click)="closed.emit()">
        <div class="preview-dialog card" (click)="$event.stopPropagation()">
          <header class="preview-header">
            <div class="title-block">
              <h3 [title]="a.originalFileName">{{ a.originalFileName }}</h3>
              <div class="meta-line">
                <span>{{ a.mediaType }}</span>
                @if (a.width && a.height) { <span>· {{ a.width }}×{{ a.height }}</span> }
                @if (a.fps) { <span>· {{ a.fps.toFixed(2).replace('.00', '') }} fps</span> }
                @if (a.durationMs) { <span>· {{ (a.durationMs / 1000).toFixed(2) }}s</span> }
                <span>· {{ formatBytes(a.sizeBytes) }}</span>
                <span>· {{ formatDate(a.createdAt) }}</span>
              </div>
            </div>
            <button type="button" class="btn sm" data-testid="preview-close-btn" (click)="closed.emit()" aria-label="Close preview">✕</button>
          </header>

          <div class="stage" [style.aspect-ratio]="stageAspect()">
            @if (a.mediaType === 'Image') {
              <img class="stage-media" data-testid="preview-image" [src]="a.contentUrl" [alt]="a.originalFileName" />
            } @else if (a.mediaType === 'Audio') {
              <div class="audio-stage">
                <div class="audio-icon">🎵 Audio Asset</div>
                <audio controls [src]="a.contentUrl" data-testid="preview-audio"></audio>
              </div>
            } @else {
              <media-controller class="mc-player" data-testid="preview-video-controller">
                <video
                  #playerVideo
                  slot="media"
                  class="stage-media"
                  data-testid="preview-video"
                  [src]="a.contentUrl"
                  [attr.poster]="a.thumbUrl || null"
                  preload="metadata"
                  playsinline
                  (loadedmetadata)="onLoadedMetadata()"
                  (timeupdate)="onTimeUpdate()"
                  (seeking)="isSeeking.set(true)"
                  (seeked)="onSeeked()"
                  (play)="isPlaying.set(true)"
                  (pause)="isPlaying.set(false)"
                  (ended)="isPlaying.set(false)">
                </video>
                <media-control-bar>
                  <media-play-button></media-play-button>
                  <media-time-range></media-time-range>
                  <media-mute-button></media-mute-button>
                  <media-fullscreen-button></media-fullscreen-button>
                </media-control-bar>
              </media-controller>
            }
          </div>

          @if (a.mediaType === 'Video') {
            <div class="transport-bar" data-testid="preview-transport-bar">
              <div class="transport-left">
                <button type="button" class="btn sm" (click)="togglePlay()" title="Play/Pause (Space)">
                  {{ isPlaying() ? '❚❚ Pause' : '▶ Play' }}
                </button>
                <button type="button" class="btn sm" data-testid="preview-frame-back" (click)="stepFrame(-1)" title="Step -1 frame (,)">
                  -1f
                </button>
                <button type="button" class="btn sm" data-testid="preview-frame-fwd" (click)="stepFrame(1)" title="Step +1 frame (.)">
                  +1f
                </button>
                <span class="timecode" data-testid="preview-timecode">
                  {{ formattedCurrentTime() }} / {{ formattedDuration() }}
                </span>
              </div>
              <div class="transport-right">
                <span class="muted">Speed</span>
                @for (rate of rates; track rate) {
                  <button
                    type="button"
                    class="btn sm"
                    [class.primary]="playbackRate() === rate"
                    (click)="setRate(rate)">
                    {{ rate }}×
                  </button>
                }
              </div>
            </div>
          }

          @if (lastCaptured(); as cap) {
            <div class="modal-capture-banner" data-testid="modal-capture-banner">
              <span>Saved <strong>{{ cap.originalFileName }}</strong> to Library</span>
              <div class="footer-left">
                <button type="button" class="btn sm" data-testid="modal-capture-view-btn" (click)="viewCaptured.emit(cap)">
                  View Image
                </button>
                <button type="button" class="btn sm primary" data-testid="modal-capture-use-btn" (click)="useInTemplate.emit(cap)">
                  Use in Template →
                </button>
              </div>
            </div>
          }

          <footer class="preview-footer">
            <div class="footer-left">
              @if (a.mediaType === 'Video') {
                <button
                  type="button"
                  class="btn primary"
                  data-testid="preview-capture-frame-btn"
                  [disabled]="isSeeking() || capturing()"
                  (click)="onCaptureClick(a)">
                  {{ capturing() ? 'Capturing…' : '📷 Capture Frame to Library (' + formattedCurrentTime() + ')' }}
                </button>
              }
              <button
                type="button"
                class="btn"
                data-testid="preview-use-template-btn"
                (click)="useInTemplate.emit(a)">
                ⚡ Use in Template
              </button>
              <button
                type="button"
                class="btn"
                data-testid="preview-open-node-editor-btn"
                (click)="openInNodeEditor.emit(a)">
                ◆ Open in Node Editor
              </button>
            </div>
            <button
              type="button"
              class="btn danger"
              data-testid="preview-delete-btn"
              (click)="deleteAsset.emit(a)">
              Delete
            </button>
          </footer>
        </div>
      </div>
    }
  `,
  styles: [`
    .preview-backdrop {
      position: fixed; inset: 0; z-index: 1050;
      background: rgba(8, 10, 14, 0.84); backdrop-filter: blur(6px);
      display: grid; place-items: center; padding: 18px;
    }
    .preview-dialog {
      width: min(980px, 100%); max-height: 92vh; overflow-y: auto;
      display: flex; flex-direction: column; gap: 12px; padding: 16px;
    }
    .preview-header { display: flex; justify-content: space-between; align-items: flex-start; gap: 12px; }
    .title-block h3 { margin: 0; font-size: 16px; word-break: break-word; }
    .meta-line { display: flex; flex-wrap: wrap; gap: 6px; font-size: 12px; color: var(--muted); margin-top: 4px; }
    .stage {
      width: 100%; max-height: 60vh; min-height: 240px;
      background: #07090d; border-radius: 10px; overflow: hidden;
      display: grid; place-items: center; margin: 0 auto;
    }
    .stage-media { width: 100%; height: 100%; max-height: 60vh; object-fit: contain; display: block; }
    .mc-player {
      width: 100%; height: 100%; max-height: 60vh;
      --media-control-background: rgba(15, 19, 26, 0.82);
      --media-control-hover-background: rgba(35, 44, 60, 0.92);
      --media-primary-color: #f4f7fb;
      --media-range-track-background: rgba(255, 255, 255, 0.2);
      --media-range-bar-color: var(--accent, #5ea1ff);
    }
    .audio-stage { display: flex; flex-direction: column; align-items: center; gap: 14px; padding: 28px; width: 100%; }
    .audio-icon { font-size: 16px; font-weight: 600; color: var(--muted); }
    .audio-stage audio { width: min(480px, 90%); }
    .transport-bar {
      display: flex; justify-content: space-between; align-items: center; gap: 10px; flex-wrap: wrap;
      padding: 8px 10px; border-radius: 8px; background: var(--bg); border: 1px solid var(--border);
    }
    .transport-left, .transport-right { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
    .timecode { font-family: ui-monospace, SFMono-Regular, Menlo, monospace; font-size: 12px; padding: 0 6px; }
    .preview-footer { display: flex; justify-content: space-between; align-items: center; gap: 10px; flex-wrap: wrap; }
    .modal-capture-banner {
      display: flex; justify-content: space-between; align-items: center; gap: 10px; flex-wrap: wrap;
      padding: 8px 12px; border-radius: 8px;
      background: rgba(94, 161, 255, 0.12); border: 1px solid var(--accent, #5ea1ff);
      font-size: 13px;
    }
    .footer-left { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .muted { font-size: 12px; color: var(--muted); }
  `],
})
export class LibraryPreviewModalComponent {
  @ViewChild('playerVideo') private playerVideoRef?: ElementRef<HTMLVideoElement>;

  readonly asset = input<Asset | null>(null);
  readonly capturing = input(false);
  readonly lastCaptured = input<Asset | null>(null);

  readonly closed = output<void>();
  readonly captureFrame = output<{ asset: Asset; atMs: number }>();
  readonly useInTemplate = output<Asset>();
  readonly openInNodeEditor = output<Asset>();
  readonly deleteAsset = output<Asset>();
  readonly viewCaptured = output<Asset>();

  readonly rates = [0.25, 0.5, 1, 1.5, 2];
  readonly currentMs = signal(0);
  readonly durationMs = signal(0);
  readonly isPlaying = signal(false);
  readonly isSeeking = signal(false);
  readonly playbackRate = signal(1);

  readonly formattedCurrentTime = computed(() => formatTimecodeMs(this.currentMs()));
  readonly formattedDuration = computed(() => formatTimecodeMs(this.durationMs()));

  readonly stageAspect = computed(() => {
    const a = this.asset();
    if (!a?.width || !a?.height) return '16 / 9';
    return `${a.width} / ${a.height}`;
  });

  constructor() {
    effect(() => {
      const a = this.asset();
      this.currentMs.set(0);
      this.durationMs.set(a?.durationMs ?? 0);
      this.isPlaying.set(false);
      this.isSeeking.set(false);
      this.playbackRate.set(1);
    });
  }

  onLoadedMetadata(): void {
    const v = this.playerVideoRef?.nativeElement;
    if (!v) return;
    if (Number.isFinite(v.duration) && v.duration > 0) {
      this.durationMs.set(Math.round(v.duration * 1000));
    }
    this.currentMs.set(Math.round(v.currentTime * 1000));
  }

  onTimeUpdate(): void {
    const v = this.playerVideoRef?.nativeElement;
    if (!v) return;
    this.currentMs.set(Math.round(v.currentTime * 1000));
  }

  onSeeked(): void {
    this.isSeeking.set(false);
    this.onTimeUpdate();
  }

  togglePlay(): void {
    const v = this.playerVideoRef?.nativeElement;
    if (!v) return;
    if (v.paused) {
      void v.play();
    } else {
      v.pause();
    }
  }

  setRate(rate: number): void {
    this.playbackRate.set(rate);
    const v = this.playerVideoRef?.nativeElement;
    if (v) v.playbackRate = rate;
  }

  stepFrame(deltaFrames: number): void {
    const v = this.playerVideoRef?.nativeElement;
    const a = this.asset();
    if (!v || !a) return;
    if (!v.paused) v.pause();
    const fps = a.fps && a.fps > 0 ? a.fps : 24;
    const stepSec = 1 / fps;
    const dur = Number.isFinite(v.duration) && v.duration > 0 ? v.duration : (a.durationMs ?? 0) / 1000;
    const next = Math.max(0, Math.min(dur > 0 ? dur : Number.MAX_SAFE_INTEGER, v.currentTime + deltaFrames * stepSec));
    v.currentTime = next;
    this.currentMs.set(Math.round(next * 1000));
  }

  onCaptureClick(a: Asset): void {
    const v = this.playerVideoRef?.nativeElement;
    const atMs = v ? Math.round(v.currentTime * 1000) : this.currentMs();
    this.captureFrame.emit({ asset: a, atMs });
  }

  @HostListener('document:keydown', ['$event'])
  onKeyDown(ev: KeyboardEvent): void {
    const a = this.asset();
    if (!a) return;
    const tag = (ev.target as HTMLElement | null)?.tagName;
    if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT') return;

    if (ev.key === 'Escape') {
      ev.preventDefault();
      this.closed.emit();
      return;
    }

    if (a.mediaType !== 'Video') return;

    if (ev.code === 'Space' || ev.key === ' ') {
      ev.preventDefault();
      this.togglePlay();
    } else if (ev.key === ',') {
      ev.preventDefault();
      this.stepFrame(-1);
    } else if (ev.key === '.') {
      ev.preventDefault();
      this.stepFrame(1);
    }
  }

  formatBytes(bytes: number): string {
    if (bytes < 1024) return `${bytes} B`;
    if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
    return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
  }

  formatDate(iso: string): string {
    const d = new Date(iso);
    return Number.isNaN(d.getTime()) ? iso : d.toLocaleDateString();
  }
}
