import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { FilmSequenceShotDto } from '../../core/models';

@Component({
  selector: 'app-sequence-pacing-strip',
  standalone: true,
  imports: [DecimalPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (totalDuration() > 0 && shots().length > 0) {
      <div class="pacing-bar" data-testid="seq-pacing-bar" aria-label="Shot pacing timeline">
        @for (shot of shots(); track shot.id; let idx = $index) {
          <button
            type="button"
            class="pacing-seg"
            [class.still]="shot.clip?.mediaType === 'Image'"
            [class.selected]="selectedIndex() === idx"
            [style.flex-grow]="shotDuration(shot)"
            [title]="(shot.shotCode || '#' + (idx + 1)) + ' · ' + shotDuration(shot).toFixed(1) + 's'"
            (click)="shotSelected.emit(idx)">
            <span>#{{ idx + 1 }} · {{ shot.clip?.mediaType === 'Image' ? 'Still' : 'Vid' }} · {{ shotDuration(shot) | number:'1.1-1' }}s</span>
          </button>
        }
      </div>
    }
  `,
  styles: [`
    .pacing-bar {
      display: flex; gap: 3px; width: 100%; overflow-x: auto; padding: 6px; margin-top: 8px;
      background: var(--bg); border: 1px solid var(--border); border-radius: 8px;
    }
    .pacing-seg {
      min-width: 68px; padding: 5px 6px; border-radius: 5px; font-size: 11px; font-weight: 600;
      color: var(--text); cursor: pointer;
      background: rgba(124, 92, 255, 0.22); border: 1px solid rgba(124, 92, 255, 0.55);
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis; text-align: center;
      transition: border-color 0.15s ease, transform 0.15s ease;
      &.still { background: rgba(34, 211, 238, 0.16); border-color: rgba(34, 211, 238, 0.5); }
      &.selected { border-color: #fff; box-shadow: 0 0 0 1px var(--accent); }
      &:hover { border-color: var(--accent); }
    }
  `],
})
export class SequencePacingStripComponent {
  readonly shots = input<FilmSequenceShotDto[]>([]);
  readonly totalDuration = input<number>(0);
  readonly selectedIndex = input<number | null>(null);
  readonly shotSelected = output<number>();

  shotDuration(shot: FilmSequenceShotDto): number {
    if (shot.clip?.mediaType === 'Image') return Math.max(0.2, shot.holdDurationSec);
    return Math.max(0.1, shot.trimEndSec - shot.trimStartSec);
  }
}
