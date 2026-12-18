import { DecimalPipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  input,
  output,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { FilmSequenceShotDto, OutputClip } from '../../core/models';

@Component({
  selector: 'app-sequence-clip-inspector',
  standalone: true,
  imports: [FormsModule, DecimalPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <aside class="card inspector-card" data-testid="seq-clip-inspector">
      <div class="insp-head">
        <h3>Clip Inspector</h3>
        @if (selectedShot(); as shot) {
          <span class="badge accent">#{{ selectedIndex() + 1 }} · {{ isStill() ? 'Still' : 'Video' }}</span>
        }
      </div>

      @if (!selectedShot()) {
        <p class="muted">Select a shot on the timeline or storyboard to inspect trim points, alternate takes, and director notes.</p>
      } @else {
        @let shot = selectedShot()!;

        <div class="insp-preview">
          @if (shot.clip?.posterUrl) {
            <img [src]="shot.clip!.posterUrl" [alt]="shot.shotCode || 'Selected shot'" />
          }
          <div class="insp-specs">
            <strong>{{ shot.shotCode || 'Shot #' + (selectedIndex() + 1) }}</strong>
            <span class="muted">{{ shot.clip?.width }}×{{ shot.clip?.height }} · {{ activeDurationSec() | number:'1.2-2' }}s active</span>
            @if (!isStill() && shot.clip?.durationMs) {
              <span class="muted">Source length: {{ (shot.clip!.durationMs / 1000) | number:'1.2-2' }}s</span>
            }
          </div>
        </div>

        <!-- Alternate Sibling Take Switcher -->
        @if (siblingTakes().length > 1) {
          <div class="field">
            <label for="insp-take-sel">Alternate Takes for {{ shot.shotCode }} ({{ siblingTakes().length }})</label>
            <select
              id="insp-take-sel"
              class="input"
              data-testid="inspector-take-switcher"
              [ngModel]="shot.outputClipId"
              (ngModelChange)="onSiblingSelected($event)">
              @for (c of siblingTakes(); track c.id; let v = $index) {
                <option [value]="c.id">
                  v{{ v + 1 }} · [{{ c.status }}] {{ c.mediaType === 'Image' ? 'Still' : (c.durationMs / 1000).toFixed(2) + 's' }} (seed {{ c.seed ?? '—' }})
                </option>
              }
            </select>
          </div>
        }

        <div class="field">
          <label for="insp-shotcode">Shot Code</label>
          <input
            id="insp-shotcode"
            class="input"
            data-testid="inspector-shotcode-input"
            [ngModel]="shot.shotCode ?? ''"
            (ngModelChange)="fieldChanged.emit({ field: 'shotCode', value: $event })"
            placeholder="SC01_010" />
        </div>

        @if (isStill()) {
          <div class="field">
            <label for="insp-hold">Still Hold Duration (s)</label>
            <div class="slider-row">
              <input
                type="range"
                min="0.4"
                max="15"
                step="0.2"
                [ngModel]="shot.holdDurationSec"
                (ngModelChange)="numberChanged.emit({ field: 'hold', value: +$event })" />
              <input
                id="insp-hold"
                type="number"
                step="0.2"
                min="0.2"
                class="input num-in"
                data-testid="inspector-hold-input"
                [ngModel]="shot.holdDurationSec"
                (ngModelChange)="numberChanged.emit({ field: 'hold', value: +$event })" />
            </div>
          </div>
        } @else {
          <div class="trim-box">
            <div class="trim-visual">
              <div
                class="trim-active-bar"
                [style.left.%]="trimInPct()"
                [style.width.%]="trimWidthPct()"></div>
            </div>
            <div class="two-col">
              <div class="field">
                <label for="insp-trim-in">Trim In (s)</label>
                <input
                  id="insp-trim-in"
                  type="number"
                  step="0.1"
                  min="0"
                  class="input"
                  data-testid="inspector-trim-in"
                  [ngModel]="shot.trimStartSec"
                  (ngModelChange)="numberChanged.emit({ field: 'start', value: +$event })" />
              </div>
              <div class="field">
                <label for="insp-trim-out">Trim Out (s)</label>
                <input
                  id="insp-trim-out"
                  type="number"
                  step="0.1"
                  min="0.1"
                  class="input"
                  data-testid="inspector-trim-out"
                  [ngModel]="shot.trimEndSec"
                  (ngModelChange)="numberChanged.emit({ field: 'end', value: +$event })" />
              </div>
            </div>
          </div>
        }

        <div class="field">
          <label for="insp-note">Director Note / Slate Caption</label>
          <input
            id="insp-note"
            class="input"
            data-testid="inspector-note-input"
            [ngModel]="shot.directorNote ?? ''"
            (ngModelChange)="fieldChanged.emit({ field: 'directorNote', value: $event })"
            placeholder="Push in to key light..." />
        </div>

        <div class="insp-actions">
          <button type="button" class="btn sm" data-testid="inspector-swap-btn" (click)="swapRequested.emit()">Swap Clip…</button>
          <button type="button" class="btn sm" data-testid="inspector-dup-btn" (click)="duplicateRequested.emit()">Duplicate</button>
          <button type="button" class="btn sm danger" data-testid="inspector-remove-btn" (click)="removeRequested.emit()">Remove</button>
        </div>
      }
    </aside>
  `,
  styles: [`
    .inspector-card { display: flex; flex-direction: column; gap: 10px; padding: 12px; height: 100%; }
    .insp-head { display: flex; justify-content: space-between; align-items: center; gap: 8px; h3 { margin: 0; font-size: 15px; } }
    .insp-preview {
      display: flex; gap: 10px; align-items: center; padding: 8px;
      border: 1px solid var(--border); border-radius: 8px; background: var(--bg);
      img { width: 64px; height: 48px; object-fit: cover; border-radius: 6px; background: #000; flex-shrink: 0; }
    }
    .insp-specs { display: flex; flex-direction: column; gap: 2px; min-width: 0; font-size: 12px; }
    .field { display: flex; flex-direction: column; gap: 4px; label { font-size: 11px; color: var(--muted); font-weight: 600; } }
    .two-col { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
    .slider-row { display: flex; align-items: center; gap: 8px; input[type="range"] { flex: 1; accent-color: var(--accent); } }
    .num-in { width: 76px; }
    .trim-box { display: flex; flex-direction: column; gap: 6px; }
    .trim-visual {
      position: relative; height: 10px; border-radius: 999px;
      background: rgba(255, 255, 255, 0.1); overflow: hidden;
    }
    .trim-active-bar { position: absolute; top: 0; bottom: 0; background: var(--accent); border-radius: 999px; }
    .insp-actions { display: flex; gap: 6px; flex-wrap: wrap; margin-top: auto; padding-top: 6px; border-top: 1px solid var(--border); }
    .muted { color: var(--muted); font-size: 12px; margin: 0; }
  `],
})
export class SequenceClipInspectorComponent {
  readonly shots = input.required<FilmSequenceShotDto[]>();
  readonly selectedIndex = input<number>(0);
  readonly sceneClips = input<OutputClip[]>([]);

  readonly fieldChanged = output<{ field: 'shotCode' | 'directorNote'; value: string }>();
  readonly numberChanged = output<{ field: 'start' | 'end' | 'hold'; value: number }>();
  readonly siblingTakeChosen = output<OutputClip>();
  readonly swapRequested = output<void>();
  readonly duplicateRequested = output<void>();
  readonly removeRequested = output<void>();

  readonly selectedShot = computed<FilmSequenceShotDto | null>(() => {
    const list = this.shots();
    const idx = this.selectedIndex();
    return idx >= 0 && idx < list.length ? list[idx] : null;
  });

  readonly isStill = computed(() => this.selectedShot()?.clip?.mediaType === 'Image');

  readonly activeDurationSec = computed(() => {
    const s = this.selectedShot();
    if (!s) return 0;
    if (s.clip?.mediaType === 'Image') return Math.max(0.2, s.holdDurationSec);
    return Math.max(0.1, s.trimEndSec - s.trimStartSec);
  });

  readonly sourceDurationSec = computed(() => {
    const s = this.selectedShot();
    if (!s || s.clip?.mediaType === 'Image') return 1;
    return Math.max(0.5, (s.clip?.durationMs ?? 3000) / 1000);
  });

  readonly trimInPct = computed(() => {
    const s = this.selectedShot();
    if (!s) return 0;
    return Math.min(95, Math.max(0, (s.trimStartSec / this.sourceDurationSec()) * 100));
  });

  readonly trimWidthPct = computed(() => {
    const s = this.selectedShot();
    if (!s) return 100;
    const width = ((s.trimEndSec - s.trimStartSec) / this.sourceDurationSec()) * 100;
    return Math.min(100 - this.trimInPct(), Math.max(5, width));
  });

  readonly siblingTakes = computed<OutputClip[]>(() => {
    const s = this.selectedShot();
    const code = s?.shotCode?.trim();
    if (!code) return [];
    return this.sceneClips().filter(c => c.shotCode?.trim() === code && c.status !== 'Archived');
  });

  onSiblingSelected(clipId: string): void {
    const found = this.siblingTakes().find(c => c.id === clipId);
    if (found) this.siblingTakeChosen.emit(found);
  }
}
