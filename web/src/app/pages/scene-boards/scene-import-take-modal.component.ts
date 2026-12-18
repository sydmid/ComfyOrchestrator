import {
  ChangeDetectionStrategy,
  Component,
  HostListener,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { LookbookSubject, OutputClip } from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';

@Component({
  selector: 'app-scene-import-take-modal',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="modal-backdrop" (click)="closed.emit()">
      <div
        class="card modal-panel"
        role="dialog"
        aria-modal="true"
        aria-labelledby="import-take-title"
        data-testid="import-take-modal"
        (click)="$event.stopPropagation()">
        <div class="head-row">
          <h3 id="import-take-title">Import External Clip or Still as Take</h3>
          <button type="button" class="btn sm" aria-label="Close modal" (click)="closed.emit()">✕</button>
        </div>

        <p class="muted">
          Upload a reference render, camera test, or external plate directly into this Scene Board as a real Take ready for triage and rough-cut editing.
        </p>

        @if (err()) {
          <div class="badge err" data-testid="import-take-err">{{ err() }}</div>
        }

        <div class="field">
          <label for="import-take-file">Media File (Image or Video)</label>
          <input
            id="import-take-file"
            type="file"
            accept="image/*,video/*"
            class="input"
            data-testid="import-take-file-input"
            (change)="onFileSelected($event)" />
        </div>

        <div class="two-col">
          <div class="field">
            <label for="import-take-shot">Shot Code</label>
            <input
              id="import-take-shot"
              class="input"
              data-testid="import-take-shotcode"
              [ngModel]="shotCode()"
              (ngModelChange)="shotCode.set($event)"
              placeholder="SC01_010" />
          </div>
          <div class="field">
            <label for="import-take-status">Initial Triage Status</label>
            <select
              id="import-take-status"
              class="input"
              data-testid="import-take-status"
              [ngModel]="status()"
              (ngModelChange)="status.set($event)">
              <option value="Approved">Approved</option>
              <option value="Starred">Starred</option>
              <option value="Inbox">Inbox</option>
            </select>
          </div>
        </div>

        <div class="field">
          <label for="import-take-lb">Link Lookbook Subject (optional)</label>
          <select
            id="import-take-lb"
            class="input"
            data-testid="import-take-lb"
            [ngModel]="lookbookId()"
            (ngModelChange)="lookbookId.set($event)">
            <option value="">(None)</option>
            @for (lb of lookbooks(); track lb.id) {
              <option [value]="lb.id">{{ lb.kind }}: {{ lb.name }}</option>
            }
          </select>
        </div>

        <div class="field">
          <label for="import-take-prompt">Take Description / Prompt Label</label>
          <input
            id="import-take-prompt"
            class="input"
            data-testid="import-take-prompt"
            [ngModel]="prompt()"
            (ngModelChange)="prompt.set($event)"
            placeholder="e.g. Live-action reference plate or external matte painting" />
        </div>

        <div class="field">
          <label for="import-take-note">Director Note (optional)</label>
          <input
            id="import-take-note"
            class="input"
            data-testid="import-take-note"
            [ngModel]="note()"
            (ngModelChange)="note.set($event)"
            placeholder="Match sodium color temperature to this plate" />
        </div>

        <div class="actions">
          <button
            type="button"
            class="btn primary"
            data-testid="import-take-submit-btn"
            [disabled]="!selectedFile() || uploading()"
            (click)="submit()">
            {{ uploading() ? 'Importing…' : 'Import Take' }}
          </button>
          <button type="button" class="btn" (click)="closed.emit()">Cancel</button>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .modal-backdrop {
      position: fixed; inset: 0; background: rgba(0, 0, 0, 0.7); z-index: 95;
      display: flex; align-items: center; justify-content: center; padding: 16px;
    }
    .modal-panel {
      width: min(500px, 100%); display: flex; flex-direction: column; gap: 10px; padding: 18px;
    }
    .head-row { display: flex; justify-content: space-between; align-items: center; gap: 8px; h3 { margin: 0; font-size: 16px; } }
    .two-col { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
    .field { display: flex; flex-direction: column; gap: 4px; label { font-size: 11px; color: var(--muted); font-weight: 600; } }
    .actions { display: flex; gap: 8px; justify-content: flex-end; margin-top: 6px; }
    .muted { color: var(--muted); font-size: 12px; margin: 0; }
  `],
})
export class SceneImportTakeModalComponent {
  private readonly api = inject(StudioApiService);

  readonly sceneBoardId = input.required<string>();
  readonly defaultShotCode = input<string>('SC01_010');
  readonly lookbooks = input<LookbookSubject[]>([]);

  readonly imported = output<OutputClip>();
  readonly closed = output<void>();

  readonly selectedFile = signal<File | null>(null);
  readonly shotCode = signal('');
  readonly status = signal<'Approved' | 'Starred' | 'Inbox'>('Approved');
  readonly lookbookId = signal('');
  readonly prompt = signal('');
  readonly note = signal('');
  readonly uploading = signal(false);
  readonly err = signal('');

  ngOnInit(): void {
    this.shotCode.set(this.defaultShotCode());
  }

  @HostListener('window:keydown.escape')
  onEscape(): void {
    this.closed.emit();
  }

  onFileSelected(ev: Event): void {
    const inputEl = ev.target as HTMLInputElement;
    const f = inputEl.files?.[0] ?? null;
    this.selectedFile.set(f);
    if (f && !this.prompt().trim()) {
      this.prompt.set(f.name.replace(/\.[^.]+$/, ''));
    }
  }

  submit(): void {
    const f = this.selectedFile();
    if (!f || this.uploading()) return;
    this.err.set('');
    this.uploading.set(true);
    this.api.importSceneBoardTake(this.sceneBoardId(), f, {
      shotCode: this.shotCode().trim() || undefined,
      status: this.status(),
      prompt: this.prompt().trim() || undefined,
      note: this.note().trim() || undefined,
      lookbookSubjectId: this.lookbookId() || undefined,
    }).subscribe({
      next: clip => {
        this.uploading.set(false);
        this.imported.emit(clip);
      },
      error: e => {
        this.uploading.set(false);
        this.err.set(e?.error?.error ?? 'Failed to import external media take');
      },
    });
  }
}
