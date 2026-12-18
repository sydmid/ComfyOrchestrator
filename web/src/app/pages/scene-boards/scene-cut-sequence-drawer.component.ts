import {
  ChangeDetectionStrategy,
  Component,
  HostListener,
  OnInit,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { FilmSequenceDetail, OutputClip, SceneBoard } from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';

const SHOT_COLLATOR = new Intl.Collator(undefined, { numeric: true, sensitivity: 'base' });

interface PlannedShotRow {
  shotCode: string;
  candidates: OutputClip[];
  selectedClipId: string;
  hasApproved: boolean;
}

@Component({
  selector: 'app-scene-cut-sequence-drawer',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="drawer-backdrop" (click)="closed.emit()">
      <aside
        class="card drawer-panel"
        role="dialog"
        aria-modal="true"
        aria-labelledby="cut-seq-title"
        data-testid="cut-seq-drawer"
        (click)="$event.stopPropagation()">
        <div class="head-row">
          <h2 id="cut-seq-title">Cut Sequence from {{ board().sceneNumber }}</h2>
          <button type="button" class="btn sm" aria-label="Close drawer" (click)="closed.emit()">✕</button>
        </div>

        <p class="muted">
          Shots are assembled in ascending story order with the best take pre-selected per shot (<strong>Approved</strong> → <strong>Starred</strong> → latest).
        </p>

        @if (err()) {
          <div class="badge err">{{ err() }}</div>
        }

        <div class="field">
          <label for="cut-seq-title-in">Sequence Title</label>
          <input
            id="cut-seq-title-in"
            class="input"
            data-testid="cut-seq-title-input"
            [ngModel]="seqTitle()"
            (ngModelChange)="seqTitle.set($event)" />
        </div>

        <div class="two-col">
          <div class="field">
            <label for="cut-seq-profile">Output Profile</label>
            <select
              id="cut-seq-profile"
              class="input"
              data-testid="cut-seq-profile-select"
              [ngModel]="outputProfile()"
              (ngModelChange)="outputProfile.set($event)">
              <option value="16:9">16:9 HD (1920×1080)</option>
              <option value="2.39:1">2.39:1 Scope (1920×804)</option>
              <option value="1.85:1">1.85:1 Flat (1920×1038)</option>
              <option value="9:16">9:16 Vertical (1080×1920)</option>
            </select>
          </div>
          <div class="field">
            <label for="cut-seq-scale">Scale Mode</label>
            <select
              id="cut-seq-scale"
              class="input"
              [ngModel]="scaleMode()"
              (ngModelChange)="scaleMode.set($event)">
              <option value="FitLetterbox">Fit / Letterbox</option>
              <option value="FillCrop">Fill / Center Crop</option>
            </select>
          </div>
        </div>

        @if (unapprovedShotCount() > 0) {
          <div class="warn-callout" data-testid="cut-seq-unapproved-warning">
            <span>⚠ {{ unapprovedShotCount() }} shot(s) do not have an Approved take yet (using fallback take).</span>
            <label class="inline-check">
              <input
                type="checkbox"
                data-testid="cut-seq-approved-only-toggle"
                [ngModel]="approvedOnly()"
                (ngModelChange)="onApprovedOnlyToggle($event)" />
              Approved takes only
            </label>
          </div>
        }

        <div class="shot-preview-list" data-testid="cut-seq-shot-list">
          @if (activeRows().length === 0) {
            <p class="muted">No eligible takes found. Approve or generate takes first.</p>
          } @else {
            @for (row of rows(); track row.shotCode; let i = $index) {
              @if (!approvedOnly() || row.hasApproved) {
                <div class="shot-preview-row" [attr.data-testid]="'cut-seq-row-' + row.shotCode">
                  <div class="row-top">
                    <span class="badge accent">{{ i + 1 }}. {{ row.shotCode }}</span>
                    @if (!row.hasApproved) {
                      <span class="badge warn">Unapproved</span>
                    } @else {
                      <span class="badge ok">Approved</span>
                    }
                  </div>
                  <select
                    class="input"
                    [ngModel]="row.selectedClipId"
                    (ngModelChange)="selectTakeForRow(row.shotCode, $event)">
                    <option value="">(Skip this shot)</option>
                    @for (c of row.candidates; track c.id; let v = $index) {
                      <option [value]="c.id">
                        v{{ v + 1 }} · [{{ c.status }}] {{ c.mediaType === 'Image' ? 'Still' : (c.durationMs / 1000).toFixed(1) + 's' }} — {{ c.prompt.slice(0, 48) }}
                      </option>
                    }
                  </select>
                </div>
              }
            }
          }
        </div>

        <div class="drawer-actions">
          <button
            type="button"
            class="btn primary"
            data-testid="cut-seq-confirm-btn"
            [disabled]="selectedClipIds().length === 0 || creating()"
            (click)="createSequence()">
            {{ creating() ? 'Creating Rough Cut…' : 'Create Rough Cut (' + selectedClipIds().length + ' shots) →' }}
          </button>
          <button type="button" class="btn" (click)="closed.emit()">Cancel</button>
        </div>
      </aside>
    </div>
  `,
  styles: [`
    .drawer-backdrop { position: fixed; inset: 0; background: rgba(0, 0, 0, 0.7); z-index: 95; display: flex; justify-content: flex-end; }
    .drawer-panel {
      width: min(500px, 100vw); height: 100%; border-radius: 0;
      overflow-y: auto; display: flex; flex-direction: column; gap: 10px; padding: 18px;
    }
    .head-row { display: flex; justify-content: space-between; align-items: center; gap: 8px; h2 { margin: 0; font-size: 16px; } }
    .two-col { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
    .field { display: flex; flex-direction: column; gap: 4px; label { font-size: 11px; color: var(--muted); font-weight: 600; } }
    .warn-callout {
      border: 1px solid rgba(245, 158, 11, 0.45); background: rgba(245, 158, 11, 0.1);
      border-radius: 8px; padding: 8px 10px; font-size: 12px; display: flex; flex-direction: column; gap: 6px;
    }
    .inline-check { display: inline-flex; align-items: center; gap: 6px; font-size: 12px; }
    .shot-preview-list { display: flex; flex-direction: column; gap: 8px; max-height: 45vh; overflow-y: auto; padding-right: 4px; }
    .shot-preview-row { border: 1px solid var(--border); border-radius: 8px; padding: 8px; background: var(--bg); display: flex; flex-direction: column; gap: 6px; }
    .row-top { display: flex; justify-content: space-between; align-items: center; gap: 6px; }
    .drawer-actions { display: flex; gap: 8px; margin-top: auto; padding-top: 10px; border-top: 1px solid var(--border); }
    .muted { color: var(--muted); font-size: 12px; margin: 0; }
  `],
})
export class SceneCutSequenceDrawerComponent implements OnInit {
  private readonly api = inject(StudioApiService);

  readonly board = input.required<SceneBoard>();
  readonly clips = input.required<OutputClip[]>();
  readonly preselectedClipIds = input<string[]>([]);

  readonly created = output<FilmSequenceDetail>();
  readonly closed = output<void>();

  readonly seqTitle = signal('');
  readonly outputProfile = signal('16:9');
  readonly scaleMode = signal<'FitLetterbox' | 'FillCrop'>('FitLetterbox');
  readonly approvedOnly = signal(false);
  readonly rows = signal<PlannedShotRow[]>([]);
  readonly creating = signal(false);
  readonly err = signal('');

  readonly unapprovedShotCount = computed(() =>
    this.rows().filter(r => !r.hasApproved).length
  );

  readonly activeRows = computed(() =>
    this.approvedOnly() ? this.rows().filter(r => r.hasApproved) : this.rows()
  );

  readonly selectedClipIds = computed(() =>
    this.activeRows()
      .map(r => r.selectedClipId)
      .filter(Boolean)
  );

  ngOnInit(): void {
    const b = this.board();
    this.seqTitle.set(`${b.sceneNumber} — ${b.title} Rough Cut`);
    this.outputProfile.set(b.defaultOutputProfile || '16:9');
    this.buildRows();
  }

  @HostListener('window:keydown.escape')
  onEscape(): void {
    this.closed.emit();
  }

  onApprovedOnlyToggle(val: boolean): void {
    this.approvedOnly.set(val);
  }

  selectTakeForRow(shotCode: string, clipId: string): void {
    this.rows.update(list =>
      list.map(r => (r.shotCode === shotCode ? { ...r, selectedClipId: clipId } : r))
    );
  }

  createSequence(): void {
    const ids = this.selectedClipIds();
    if (ids.length === 0 || this.creating()) return;
    this.creating.set(true);
    this.err.set('');
    const b = this.board();
    this.api.createFilmSequence({
      title: this.seqTitle().trim() || `${b.sceneNumber} Rough Cut`,
      sceneBoardId: b.id,
      outputProfile: this.outputProfile(),
      scaleMode: this.scaleMode(),
      targetFps: b.targetFps || 24,
      burnInSlate: false,
      preferUpscaled: true,
      clipIds: ids,
    }).subscribe({
      next: seq => {
        this.creating.set(false);
        this.created.emit(seq);
      },
      error: e => {
        this.creating.set(false);
        this.err.set(e?.error?.error ?? 'Failed to create film sequence');
      },
    });
  }

  private buildRows(): void {
    const pre = new Set(this.preselectedClipIds());
    const source = this.clips().filter(c => c.status !== 'Archived' && (pre.size === 0 || pre.has(c.id)));
    const byShot = new Map<string, OutputClip[]>();
    for (const c of source) {
      const code = c.shotCode?.trim() || `Take_${c.id.slice(0, 6)}`;
      const arr = byShot.get(code) ?? [];
      arr.push(c);
      byShot.set(code, arr);
    }

    const sortedCodes = Array.from(byShot.keys()).sort((a, b) => SHOT_COLLATOR.compare(a, b));
    const built: PlannedShotRow[] = sortedCodes.map(code => {
      const candidates = byShot.get(code)!;
      const best =
        candidates.find(c => c.status === 'Approved') ??
        candidates.find(c => c.status === 'Starred') ??
        candidates[0];
      return {
        shotCode: code,
        candidates,
        selectedClipId: best?.id ?? '',
        hasApproved: candidates.some(c => c.status === 'Approved'),
      };
    });
    this.rows.set(built);
  }
}
