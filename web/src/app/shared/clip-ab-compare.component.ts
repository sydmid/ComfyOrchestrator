import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  HostListener,
  ViewChild,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { OutputClip } from '../core/models';
import { StudioApiService } from '../core/studio-api.service';
import { StudioFeedbackService } from '../core/studio-feedback.service';
import { normalizeAspectProfile } from './aspect-frame.utils';

@Component({
  selector: 'app-clip-ab-compare',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="ab-backdrop" data-testid="ab-compare-modal" (click)="closed.emit()">
      <div class="card ab-dialog" (click)="$event.stopPropagation()">
        <div class="ab-head">
          <div class="head-left">
            <h3>2-Up A/B Take Comparison</h3>
            @if (shotCodeLabel()) {
              <span class="badge accent">{{ shotCodeLabel() }}</span>
            }
          </div>
          <div class="head-right">
            <label class="inline-check">
              <input
                type="checkbox"
                data-testid="ab-archive-loser-toggle"
                [ngModel]="archiveLoser()"
                (ngModelChange)="archiveLoser.set($event)" />
              Archive non-selected take on pick
            </label>
            <button type="button" class="btn sm" data-testid="ab-close-btn" (click)="closed.emit()">Close (Esc)</button>
          </div>
        </div>

        <div class="ab-stage" [attr.data-aspect]="normalizedAspect()">
          <!-- Pane A -->
          <div class="ab-pane" data-testid="ab-pane-a">
            <div class="pane-bar">
              <span class="badge accent">TAKE A</span>
              <select
                class="input"
                aria-label="Select Take A"
                data-testid="ab-select-a"
                [ngModel]="clipAId()"
                (ngModelChange)="clipAId.set($event)">
                @for (c of candidates(); track c.id; let i = $index) {
                  <option [value]="c.id">v{{ i + 1 }} · {{ c.shotCode || 'Take' }} · {{ c.status }} (seed {{ c.seed ?? '—' }})</option>
                }
              </select>
            </div>

            @if (clipA(); as a) {
              <div class="pane-media">
                @if (a.mediaType === 'Image') {
                  <img [src]="a.mediaUrl || a.videoUrl" [alt]="a.prompt" />
                } @else {
                  <video
                    #videoA
                    data-testid="ab-video-a"
                    [src]="a.videoUrl"
                    [poster]="a.posterUrl"
                    muted
                    loop
                    playsinline
                    (timeupdate)="onTimeUpdateA()"
                    (loadedmetadata)="onMetaLoaded()"></video>
                }
                <span class="badge status-pill" [class.ok]="a.status === 'Approved'">{{ a.status }}</span>
              </div>
              <div class="pane-foot">
                <div class="meta-line">
                  <span class="muted">{{ a.width }}×{{ a.height }} · seed {{ a.seed ?? '—' }}</span>
                  <button
                    type="button"
                    class="btn sm primary"
                    data-testid="ab-pick-a-btn"
                    [disabled]="saving()"
                    (click)="pickWinner('A')">
                    ✓ Pick A (Approve)
                  </button>
                </div>
                <div class="prompt-trunc" [title]="a.prompt">{{ a.prompt }}</div>
              </div>
            }
          </div>

          <!-- Pane B -->
          <div class="ab-pane" data-testid="ab-pane-b">
            <div class="pane-bar">
              <span class="badge accent">TAKE B</span>
              <select
                class="input"
                aria-label="Select Take B"
                data-testid="ab-select-b"
                [ngModel]="clipBId()"
                (ngModelChange)="clipBId.set($event)">
                @for (c of candidates(); track c.id; let i = $index) {
                  <option [value]="c.id">v{{ i + 1 }} · {{ c.shotCode || 'Take' }} · {{ c.status }} (seed {{ c.seed ?? '—' }})</option>
                }
              </select>
            </div>

            @if (clipB(); as b) {
              <div class="pane-media">
                @if (b.mediaType === 'Image') {
                  <img [src]="b.mediaUrl || b.videoUrl" [alt]="b.prompt" />
                } @else {
                  <video
                    #videoB
                    data-testid="ab-video-b"
                    [src]="b.videoUrl"
                    [poster]="b.posterUrl"
                    muted
                    loop
                    playsinline
                    (loadedmetadata)="onMetaLoaded()"></video>
                }
                <span class="badge status-pill" [class.ok]="b.status === 'Approved'">{{ b.status }}</span>
              </div>
              <div class="pane-foot">
                <div class="meta-line">
                  <span class="muted">{{ b.width }}×{{ b.height }} · seed {{ b.seed ?? '—' }}</span>
                  <button
                    type="button"
                    class="btn sm primary"
                    data-testid="ab-pick-b-btn"
                    [disabled]="saving()"
                    (click)="pickWinner('B')">
                    ✓ Pick B (Approve)
                  </button>
                </div>
                <div class="prompt-trunc" [title]="b.prompt">{{ b.prompt }}</div>
              </div>
            }
          </div>
        </div>

        <!-- Synchronized Lockstep Transport -->
        <div class="ab-transport">
          <button type="button" class="btn sm primary" data-testid="ab-play-toggle" (click)="togglePlayBoth()">
            {{ playing() ? '⏸ Pause Both (Space)' : '▶ Play Both (Space)' }}
          </button>
          <button type="button" class="btn sm" (click)="seekBoth(0)">⏮ 0:00</button>
          <input
            type="range"
            class="ab-scrubber"
            data-testid="ab-scrub-slider"
            min="0"
            [max]="maxDurationSec()"
            step="0.04"
            [ngModel]="currentTimeSec()"
            (ngModelChange)="seekBoth(+$event)" />
          <span class="time-readout">{{ currentTimeSec().toFixed(2) }}s / {{ maxDurationSec().toFixed(2) }}s</span>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .ab-backdrop {
      position: fixed; inset: 0; background: rgba(0, 0, 0, 0.88); z-index: 120;
      display: grid; place-items: center; padding: 16px;
    }
    .ab-dialog {
      width: min(1280px, 100%); max-height: 94vh; overflow-y: auto;
      display: flex; flex-direction: column; gap: 12px; padding: 16px;
    }
    .ab-head { display: flex; justify-content: space-between; align-items: center; gap: 10px; flex-wrap: wrap; h3 { margin: 0; font-size: 16px; } }
    .head-left, .head-right { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .inline-check { display: inline-flex; align-items: center; gap: 6px; font-size: 12px; }
    .ab-stage { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; }
    @media (max-width: 860px) { .ab-stage { grid-template-columns: 1fr; } }
    .ab-pane { border: 1px solid var(--border); border-radius: 10px; background: var(--bg); overflow: hidden; display: flex; flex-direction: column; }
    .pane-bar { padding: 8px 10px; display: flex; align-items: center; gap: 8px; border-bottom: 1px solid var(--border); select { flex: 1; font-size: 12px; padding: 4px 8px; } }
    .pane-media {
      position: relative; background: #000; display: grid; place-items: center;
      max-height: 56vh; aspect-ratio: var(--media-aspect, 16 / 9); margin: 0 auto; width: 100%;
      video, img { width: 100%; height: 100%; max-height: 56vh; object-fit: contain; display: block; }
    }
    .status-pill { position: absolute; top: 8px; left: 8px; }
    .pane-foot { padding: 10px; display: flex; flex-direction: column; gap: 6px; border-top: 1px solid var(--border); }
    .meta-line { display: flex; justify-content: space-between; align-items: center; gap: 8px; }
    .prompt-trunc { font-size: 12px; color: var(--muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .ab-transport {
      display: flex; align-items: center; gap: 10px; padding: 8px 10px;
      border: 1px solid var(--border); border-radius: 8px; background: var(--bg);
    }
    .ab-scrubber { flex: 1; accent-color: var(--accent); }
    .time-readout { font-family: monospace; font-size: 12px; color: var(--muted); min-width: 105px; text-align: right; }
    .muted { color: var(--muted); font-size: 12px; }
  `],
})
export class ClipAbCompareComponent {
  private readonly api = inject(StudioApiService);
  private readonly fb = inject(StudioFeedbackService);

  @ViewChild('videoA') videoARef?: ElementRef<HTMLVideoElement>;
  @ViewChild('videoB') videoBRef?: ElementRef<HTMLVideoElement>;

  readonly candidates = input.required<OutputClip[]>();
  readonly initialAId = input<string | null>(null);
  readonly initialBId = input<string | null>(null);
  readonly aspectProfile = input<string>('16:9');

  readonly clipsUpdated = output<OutputClip[]>();
  readonly closed = output<void>();

  readonly clipAId = signal('');
  readonly clipBId = signal('');
  readonly archiveLoser = signal(false);
  readonly playing = signal(false);
  readonly currentTimeSec = signal(0);
  readonly maxDurationSec = signal(3);
  readonly saving = signal(false);

  readonly normalizedAspect = computed(() => normalizeAspectProfile(this.aspectProfile()));
  readonly clipA = computed(() => this.candidates().find(c => c.id === this.clipAId()) ?? null);
  readonly clipB = computed(() => this.candidates().find(c => c.id === this.clipBId()) ?? null);
  readonly shotCodeLabel = computed(() => this.clipA()?.shotCode || this.clipB()?.shotCode || '');

  constructor() {
    effect(() => {
      const list = this.candidates();
      if (list.length === 0) return;
      const aInit = this.initialAId() && list.some(c => c.id === this.initialAId()) ? this.initialAId()! : list[0].id;
      const bFallback = list.find(c => c.id !== aInit)?.id ?? aInit;
      const bInit = this.initialBId() && list.some(c => c.id === this.initialBId()) ? this.initialBId()! : bFallback;
      if (!this.clipAId()) this.clipAId.set(aInit);
      if (!this.clipBId()) this.clipBId.set(bInit);
    });
  }

  onMetaLoaded(): void {
    const durA = this.videoARef?.nativeElement.duration || ((this.clipA()?.durationMs ?? 3000) / 1000);
    const durB = this.videoBRef?.nativeElement.duration || ((this.clipB()?.durationMs ?? 3000) / 1000);
    const best = Math.max(
      Number.isFinite(durA) && durA > 0 ? durA : 0,
      Number.isFinite(durB) && durB > 0 ? durB : 0,
      1
    );
    this.maxDurationSec.set(Math.round(best * 100) / 100);
  }

  onTimeUpdateA(): void {
    const va = this.videoARef?.nativeElement;
    if (va) this.currentTimeSec.set(va.currentTime);
  }

  togglePlayBoth(): void {
    const va = this.videoARef?.nativeElement;
    const vb = this.videoBRef?.nativeElement;
    if (this.playing()) {
      va?.pause();
      vb?.pause();
      this.playing.set(false);
    } else {
      if (va && vb) vb.currentTime = va.currentTime;
      va?.play().catch(() => {});
      vb?.play().catch(() => {});
      this.playing.set(true);
    }
  }

  seekBoth(sec: number): void {
    const clamped = Math.max(0, Math.min(this.maxDurationSec(), sec));
    this.currentTimeSec.set(clamped);
    if (this.videoARef?.nativeElement) this.videoARef.nativeElement.currentTime = clamped;
    if (this.videoBRef?.nativeElement) this.videoBRef.nativeElement.currentTime = clamped;
  }

  pickWinner(side: 'A' | 'B'): void {
    const winner = side === 'A' ? this.clipA() : this.clipB();
    const loser = side === 'A' ? this.clipB() : this.clipA();
    if (!winner || this.saving()) return;

    this.saving.set(true);
    this.api.patchClip(winner.id, { status: 'Approved' }).subscribe({
      next: updatedWinner => {
        if (this.archiveLoser() && loser && loser.id !== winner.id) {
          this.api.patchClip(loser.id, { status: 'Archived' }).subscribe({
            next: updatedLoser => {
              this.saving.set(false);
              this.fb.ok(`Approved Take ${side} and archived alternate`);
              this.clipsUpdated.emit([updatedWinner, updatedLoser]);
              this.closed.emit();
            },
            error: () => {
              this.saving.set(false);
              this.clipsUpdated.emit([updatedWinner]);
              this.closed.emit();
            },
          });
        } else {
          this.saving.set(false);
          this.fb.ok(`Approved Take ${side}`);
          this.clipsUpdated.emit([updatedWinner]);
          this.closed.emit();
        }
      },
      error: e => {
        this.saving.set(false);
        this.fb.error(this.fb.extractError(e, 'Failed to approve take'));
      },
    });
  }

  @HostListener('window:keydown', ['$event'])
  onKeyDown(ev: KeyboardEvent): void {
    const tag = (ev.target as HTMLElement)?.tagName;
    if (tag === 'INPUT' || tag === 'SELECT' || tag === 'TEXTAREA') return;
    if (ev.key === 'Escape') {
      ev.preventDefault();
      ev.stopPropagation();
      this.closed.emit();
    } else if (ev.key === ' ') {
      ev.preventDefault();
      this.togglePlayBoth();
    } else if (ev.key === '1') {
      this.pickWinner('A');
    } else if (ev.key === '2') {
      this.pickWinner('B');
    }
  }
}
