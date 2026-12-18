import { DecimalPipe } from '@angular/common';
import { CdkDrag, CdkDragDrop, CdkDropList } from '@angular/cdk/drag-drop';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  ViewChild,
  computed,
  input,
  output,
} from '@angular/core';
import { FilmSequenceShotDto, OutputClip } from '../../core/models';
import { buildRoughCutSegments } from './sequence-program-monitor.component';

@Component({
  selector: 'app-sequence-magnetic-timeline',
  standalone: true,
  imports: [DecimalPipe, CdkDropList, CdkDrag],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="mag-timeline" data-testid="seq-magnetic-timeline">
      <!-- Timecode Ruler & Scrubbable Playhead -->
      <div class="ruler-row">
        <div class="track-gutter muted">TC</div>
        <div
          #rulerTrack
          class="ruler-track"
          data-testid="seq-timeline-ruler"
          (click)="onRulerClick($event)">
          @for (tick of rulerTicks(); track tick.sec) {
            <span class="ruler-tick" [style.left.%]="tick.pct">{{ tick.label }}</span>
          }
          <div
            class="playhead-line"
            data-testid="seq-playhead"
            [style.left.%]="playheadPct()">
            <span class="playhead-cap"></span>
          </div>
        </div>
      </div>

      <!-- Magnetic V1 Track -->
      <div class="track-row" data-testid="seq-pacing-bar">
        <div class="track-gutter">
          <strong>V1</strong>
          <span class="muted">SILENT</span>
        </div>

        <div
          class="clip-lane"
          cdkDropList
          cdkDropListOrientation="horizontal"
          data-testid="seq-timeline-strip"
          (cdkDropListDropped)="onDrop($event)">
          @for (seg of segments(); track seg.shot.id; let idx = $index) {
            @let shot = seg.shot;
            <div
              class="timeline-clip"
              cdkDrag
              [class.selected]="selectedIndex() === idx"
              [class.is-still]="seg.isStill"
              [style.flex-grow]="seg.durationSec"
              [attr.data-testid]="'seq-shot-' + idx"
              (click)="selectShot.emit(idx)">
              <!-- Left Trim Handle (Video Trim In) -->
              @if (!seg.isStill) {
                <div
                  class="trim-handle left"
                  title="Drag to adjust Trim In"
                  [attr.data-testid]="'seq-trim-left-' + idx"
                  (pointerdown)="startTrimDrag($event, idx, 'in')"></div>
              }

              <div class="clip-body">
                <div class="clip-top">
                  <div class="clip-badges">
                    <span class="badge">#{{ idx + 1 }}</span>
                    <span class="shot-code-lbl">{{ shot.shotCode || 'Shot' }}</span>
                    <span
                      class="badge"
                      [class.ok]="shot.clip?.upscaleStatus === 'Ready'"
                      [class.accent]="seg.isStill">
                      {{ shotBadge(shot) }}
                    </span>
                    @if (siblingCount(shot) > 1) {
                      <span
                        class="badge accent ver-badge"
                        title="Alternate takes available in Inspector"
                        [attr.data-testid]="'seq-ver-badge-' + idx">
                        {{ siblingCount(shot) }} takes ▾
                      </span>
                    }
                  </div>

                  <div class="clip-btns" (click)="$event.stopPropagation()">
                    @if (!seg.isStill) {
                      <button
                        type="button"
                        class="mini-btn"
                        [attr.data-testid]="'seq-preview-btn-' + idx"
                        title="Cue shot in Program Monitor"
                        (click)="previewShot.emit(idx)">
                        Preview
                      </button>
                    }
                    <button
                      type="button"
                      class="mini-btn"
                      [attr.data-testid]="'seq-swap-shot-' + idx"
                      title="Swap clip"
                      (click)="swapShot.emit(idx)">
                      Swap
                    </button>
                    <button
                      type="button"
                      class="mini-btn"
                      [attr.data-testid]="'seq-dup-shot-' + idx"
                      title="Duplicate shot"
                      (click)="duplicateShot.emit(idx)">
                      Dup
                    </button>
                    <button
                      type="button"
                      class="mini-btn"
                      [disabled]="idx === 0"
                      aria-label="Move shot left ◀"
                      title="Move left"
                      (click)="moveShot.emit({ index: idx, delta: -1 })">
                      ◀
                    </button>
                    <button
                      type="button"
                      class="mini-btn"
                      [disabled]="idx === segments().length - 1"
                      aria-label="Move shot right ▶"
                      title="Move right"
                      (click)="moveShot.emit({ index: idx, delta: 1 })">
                      ▶
                    </button>
                    <button
                      type="button"
                      class="mini-btn danger"
                      aria-label="Remove shot"
                      title="Remove shot"
                      (click)="removeShot.emit(idx)">
                      ×
                    </button>
                  </div>
                </div>

                <div class="clip-mid">
                  @if (shot.clip?.posterUrl) {
                    <img class="clip-thumb" [src]="shot.clip!.posterUrl" [alt]="shot.shotCode || 'thumb'" />
                  }
                  <div class="clip-info">
                    <span class="dur-lbl">{{ seg.durationSec | number:'1.1-2' }}s</span>
                    @if (shot.directorNote) {
                      <span class="note-lbl" [title]="shot.directorNote">{{ shot.directorNote }}</span>
                    } @else if (shot.clip?.prompt) {
                      <span class="note-lbl muted" [title]="shot.clip!.prompt">{{ shot.clip!.prompt }}</span>
                    }
                  </div>
                </div>
              </div>

              <!-- Right Trim Handle (Video Trim Out or Still Hold Duration) -->
              <div
                class="trim-handle right"
                [title]="seg.isStill ? 'Drag to adjust Still Hold Duration' : 'Drag to adjust Trim Out'"
                [attr.data-testid]="'seq-trim-right-' + idx"
                (pointerdown)="startTrimDrag($event, idx, seg.isStill ? 'hold' : 'out')"></div>
            </div>
          }
        </div>
      </div>
    </div>
  `,
  styles: [`
    .mag-timeline {
      display: flex; flex-direction: column; gap: 4px;
      border: 1px solid var(--border); border-radius: 10px; background: #070a12;
      padding: 10px; overflow-x: auto; user-select: none;
    }
    .ruler-row, .track-row { display: grid; grid-template-columns: 54px minmax(520px, 1fr); gap: 8px; align-items: stretch; }
    .track-gutter {
      display: flex; flex-direction: column; justify-content: center; align-items: center;
      border-right: 1px solid var(--border); padding-right: 6px; font-size: 11px; gap: 2px;
    }
    .ruler-track {
      position: relative; height: 22px; background: rgba(255, 255, 255, 0.03);
      border-radius: 4px; cursor: ew-resize; border-bottom: 1px solid var(--border);
    }
    .ruler-tick {
      position: absolute; top: 3px; transform: translateX(-50%);
      font-family: monospace; font-size: 10px; color: var(--muted); pointer-events: none;
    }
    .playhead-line {
      position: absolute; top: 0; height: 112px; width: 2px;
      background: #ef4444; z-index: 15; pointer-events: none;
    }
    .playhead-cap {
      position: absolute; top: -2px; left: -4px; width: 10px; height: 8px;
      background: #ef4444; border-radius: 2px;
    }
    .clip-lane {
      display: flex; gap: 4px; align-items: stretch; min-height: 84px;
    }
    .timeline-clip {
      position: relative; flex-basis: 150px; min-width: 155px;
      border: 1.5px solid rgba(99, 102, 241, 0.45); border-radius: 8px;
      background: linear-gradient(180deg, rgba(30, 41, 59, 0.92), rgba(15, 23, 42, 0.95));
      display: flex; align-items: stretch; cursor: grab; overflow: hidden;
      &.is-still { border-color: rgba(16, 185, 129, 0.5); background: linear-gradient(180deg, rgba(6, 78, 59, 0.45), rgba(15, 23, 42, 0.95)); }
      &.selected { border-color: #f59e0b; box-shadow: 0 0 0 2px rgba(245, 158, 11, 0.35); }
    }
    .cdk-drag-preview {
      border-radius: 8px; border: 2px solid var(--accent); background: #0f172a; opacity: 0.92;
      box-shadow: 0 10px 24px rgba(0, 0, 0, 0.6);
    }
    .cdk-drag-placeholder { opacity: 0.3; }
    .trim-handle {
      width: 8px; flex-shrink: 0; cursor: ew-resize;
      background: rgba(255, 255, 255, 0.08); transition: background 0.15s;
      &:hover { background: #f59e0b; }
      &.left { border-right: 1px solid rgba(255, 255, 255, 0.12); }
      &.right { border-left: 1px solid rgba(255, 255, 255, 0.12); }
    }
    .clip-body { flex: 1; min-width: 0; padding: 6px 8px; display: flex; flex-direction: column; justify-content: space-between; gap: 6px; }
    .clip-top { display: flex; justify-content: space-between; align-items: center; gap: 6px; flex-wrap: wrap; }
    .clip-badges { display: flex; align-items: center; gap: 4px; flex-wrap: wrap; min-width: 0; }
    .shot-code-lbl { font-size: 11px; font-weight: 700; font-family: monospace; white-space: nowrap; }
    .ver-badge { font-size: 10px; }
    .clip-btns { display: flex; gap: 3px; align-items: center; }
    .mini-btn {
      font-size: 10px; padding: 2px 5px; border-radius: 4px; border: 1px solid var(--border);
      background: rgba(0, 0, 0, 0.45); color: var(--text); cursor: pointer;
      &:disabled { opacity: 0.35; cursor: not-allowed; }
      &.danger { color: #fca5a5; border-color: rgba(239, 68, 68, 0.4); }
    }
    .clip-mid { display: flex; align-items: center; gap: 8px; min-width: 0; }
    .clip-thumb { width: 46px; height: 32px; object-fit: cover; border-radius: 4px; flex-shrink: 0; background: #000; }
    .clip-info { display: flex; flex-direction: column; min-width: 0; gap: 1px; }
    .dur-lbl { font-family: monospace; font-size: 11px; font-weight: 600; color: #e2e8f0; }
    .note-lbl { font-size: 11px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .muted { color: var(--muted); font-size: 11px; }
  `],
})
export class SequenceMagneticTimelineComponent {
  @ViewChild('rulerTrack') rulerTrackRef?: ElementRef<HTMLDivElement>;

  readonly shots = input.required<FilmSequenceShotDto[]>();
  readonly sceneClips = input<OutputClip[]>([]);
  readonly selectedIndex = input<number>(0);
  readonly playheadSec = input<number>(0);

  readonly selectShot = output<number>();
  readonly previewShot = output<number>();
  readonly reorder = output<{ previousIndex: number; currentIndex: number }>();
  readonly moveShot = output<{ index: number; delta: -1 | 1 }>();
  readonly swapShot = output<number>();
  readonly duplicateShot = output<number>();
  readonly removeShot = output<number>();
  readonly trimChanged = output<{ index: number; field: 'start' | 'end' | 'hold'; value: number }>();
  readonly playheadScrubbed = output<number>();

  readonly segments = computed(() => buildRoughCutSegments(this.shots()));
  readonly totalDurationSec = computed(() => {
    const segs = this.segments();
    return segs.length > 0 ? segs[segs.length - 1].endSec : 0;
  });

  readonly playheadPct = computed(() => {
    const total = this.totalDurationSec();
    if (total <= 0) return 0;
    return Math.min(100, Math.max(0, (this.playheadSec() / total) * 100));
  });

  readonly rulerTicks = computed(() => {
    const total = Math.max(1, this.totalDurationSec());
    const step = total <= 10 ? 1 : total <= 30 ? 2 : total <= 90 ? 5 : 10;
    const ticks: { sec: number; pct: number; label: string }[] = [];
    for (let s = 0; s <= total; s += step) {
      ticks.push({
        sec: s,
        pct: Math.min(99, (s / total) * 100),
        label: `${s}s`,
      });
    }
    return ticks;
  });

  siblingCount(shot: FilmSequenceShotDto): number {
    const code = shot.shotCode?.trim();
    if (!code) return 0;
    return this.sceneClips().filter(c => c.shotCode?.trim() === code && c.status !== 'Archived').length;
  }

  shotBadge(shot: FilmSequenceShotDto): string {
    if (shot.clip?.mediaType === 'Image') return 'Still';
    const up = shot.clip?.upscaleStatus ?? 'None';
    if (up === 'Ready') return 'HD Upscaled';
    if (up === 'Queued' || up === 'Running') return 'Upscaling…';
    return 'Raw';
  }

  onDrop(ev: CdkDragDrop<FilmSequenceShotDto[]>): void {
    if (ev.previousIndex === ev.currentIndex) return;
    this.reorder.emit({ previousIndex: ev.previousIndex, currentIndex: ev.currentIndex });
  }

  onRulerClick(ev: MouseEvent): void {
    const el = this.rulerTrackRef?.nativeElement;
    if (!el || this.totalDurationSec() <= 0) return;
    const rect = el.getBoundingClientRect();
    const ratio = Math.max(0, Math.min(1, (ev.clientX - rect.left) / Math.max(1, rect.width)));
    this.playheadScrubbed.emit(Math.round(ratio * this.totalDurationSec() * 100) / 100);
  }

  startTrimDrag(ev: PointerEvent, index: number, which: 'in' | 'out' | 'hold'): void {
    ev.preventDefault();
    ev.stopPropagation();
    const shot = this.shots()[index];
    if (!shot) return;
    this.selectShot.emit(index);

    const startX = ev.clientX;
    const startVal =
      which === 'in'
        ? shot.trimStartSec
        : which === 'out'
          ? shot.trimEndSec
          : shot.holdDurationSec;
    const secPerPx = Math.max(0.015, this.totalDurationSec() / 700);

    const onMove = (moveEv: PointerEvent) => {
      const dx = moveEv.clientX - startX;
      const nextVal = Math.round((startVal + dx * secPerPx) * 100) / 100;
      const field = which === 'in' ? 'start' : which === 'out' ? 'end' : 'hold';
      this.trimChanged.emit({ index, field, value: nextVal });
    };

    const onUp = () => {
      window.removeEventListener('pointermove', onMove);
      window.removeEventListener('pointerup', onUp);
    };

    window.addEventListener('pointermove', onMove);
    window.addEventListener('pointerup', onUp);
  }
}
