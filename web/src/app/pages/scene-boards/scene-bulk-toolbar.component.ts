import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';

@Component({
  selector: 'app-scene-bulk-toolbar',
  standalone: true,
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (selectedCount() > 0) {
      <div class="card bulk-bar" data-testid="sb-bulk-toolbar">
        <div class="bulk-left">
          <span class="badge accent" data-testid="sb-bulk-count">{{ selectedCount() }} selected</span>
          <button type="button" class="btn sm" data-testid="sb-bulk-clear-btn" (click)="clearSelection.emit()">
            Clear
          </button>
        </div>

        <div class="bulk-actions">
          <button type="button" class="btn sm primary" data-testid="sb-bulk-approve-btn" (click)="bulkStatus.emit('Approved')">
            ✓ Approve ({{ selectedCount() }})
          </button>
          <button type="button" class="btn sm" data-testid="sb-bulk-star-btn" (click)="bulkStatus.emit('Starred')">
            ★ Star
          </button>
          <button type="button" class="btn sm" data-testid="sb-bulk-autonumber-btn" (click)="autoNumberShots.emit()">
            # Auto-Number Shots (+10)
          </button>
          @if (selectedCount() >= 2) {
            <button type="button" class="btn sm" data-testid="sb-bulk-compare-btn" (click)="compareSelected.emit()">
              ⊞ Compare A/B
            </button>
          }
          <button type="button" class="btn sm primary" data-testid="sb-bulk-cut-seq-btn" (click)="cutSequenceFromSelected.emit()">
            Cut Sequence from Selected ↗
          </button>
          <button type="button" class="btn sm danger" data-testid="sb-bulk-archive-btn" (click)="bulkStatus.emit('Archived')">
            Archive
          </button>
        </div>
      </div>
    }
  `,
  styles: [`
    .bulk-bar {
      position: sticky; top: 8px; z-index: 25;
      display: flex; justify-content: space-between; align-items: center; gap: 10px; flex-wrap: wrap;
      padding: 10px 14px; border-color: var(--accent);
      background: linear-gradient(90deg, rgba(99, 102, 241, 0.18), rgba(15, 23, 42, 0.96));
      box-shadow: 0 8px 24px rgba(0, 0, 0, 0.45);
    }
    .bulk-left, .bulk-actions { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
  `],
})
export class SceneBulkToolbarComponent {
  readonly selectedCount = input.required<number>();

  readonly bulkStatus = output<'Approved' | 'Starred' | 'Archived'>();
  readonly autoNumberShots = output<void>();
  readonly compareSelected = output<void>();
  readonly cutSequenceFromSelected = output<void>();
  readonly clearSelection = output<void>();
}
