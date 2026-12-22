import { ChangeDetectionStrategy, Component, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ImportPipelineRequest, PipelineGraphJson, PipelineScope } from '../../core/models';

@Component({
  selector: 'app-node-import-modal',
  standalone: true,
  imports: [FormsModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="confirm-backdrop" (click)="closed.emit()" (keydown.escape)="closed.emit()">
      <div
        class="card import-dialog"
        role="dialog"
        aria-modal="true"
        aria-labelledby="import-modal-title"
        data-testid="pipeline-import-modal"
        (click)="$event.stopPropagation()">
        <div class="imp-head">
          <h3 id="import-modal-title">Import Pipeline JSON</h3>
          <button type="button" class="btn sm" aria-label="Close import dialog" (click)="closed.emit()">✕</button>
        </div>

        <label class="field">
          <span>New Pipeline Name</span>
          <input
            type="text"
            class="input"
            data-testid="pipeline-import-name"
            placeholder="Imported Pipeline"
            [ngModel]="name()"
            (ngModelChange)="name.set($event)" />
        </label>

        <div class="file-row">
          <input type="file" accept=".json,application/json" aria-label="Choose pipeline JSON file" (change)="onFileSelected($event)" />
        </div>

        <label class="field">
          <span>Pipeline JSON (export format or raw GraphJson v1)</span>
          <textarea
            class="input code-area"
            rows="8"
            data-testid="pipeline-import-json"
            placeholder='{ "schemaVersion": 1, "nodes": [], "edges": [] }'
            [ngModel]="rawJson()"
            (ngModelChange)="rawJson.set($event); localError.set('')"></textarea>
        </label>

        @if (localError() || serverError()) {
          <div class="err-box" role="alert" data-testid="pipeline-import-error">{{ localError() || serverError() }}</div>
        }

        <div class="confirm-actions">
          <button type="button" class="btn sm" (click)="closed.emit()">Cancel</button>
          <button
            type="button"
            class="btn sm primary"
            data-testid="pipeline-import-submit"
            [disabled]="busy()"
            (click)="submit()">
            {{ busy() ? 'Importing…' : 'Import Pipeline' }}
          </button>
        </div>
      </div>
    </div>
  `,
  styles: [`
    .import-dialog{width:min(540px,100%);display:flex;flex-direction:column;gap:10px}
    .imp-head{display:flex;align-items:center;justify-content:space-between;gap:8px}
    .imp-head h3{margin:0;font-size:15px}
    .field{display:flex;flex-direction:column;gap:4px;font-size:12px;color:var(--muted)}
    .code-area{font-family:ui-monospace,SFMono-Regular,Menlo,monospace;font-size:11.5px;resize:vertical}
    .file-row{font-size:12px;color:var(--muted)}
    .err-box{font-size:12px;padding:7px 10px;border-radius:7px;border:1px solid rgba(239,68,68,.55);color:#fca5a5;background:rgba(239,68,68,.1)}
  `],
})
export class NodeImportModalComponent {
  readonly scope = input<PipelineScope>('Generic');
  readonly busy = input(false);
  readonly serverError = input('');

  readonly submitted = output<ImportPipelineRequest>();
  readonly closed = output<void>();

  readonly name = signal('');
  readonly rawJson = signal('');
  readonly localError = signal('');

  async onFileSelected(ev: Event): Promise<void> {
    const input = ev.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    try {
      const text = await file.text();
      this.rawJson.set(text);
      this.localError.set('');
      const parsed = JSON.parse(text) as { name?: string };
      if (!this.name().trim() && typeof parsed.name === 'string') {
        this.name.set(parsed.name);
      }
    } catch {
      this.localError.set('Could not read file as valid JSON.');
    }
  }

  submit(): void {
    const text = this.rawJson().trim();
    if (!text) {
      this.localError.set('Paste pipeline JSON or select a .json file.');
      return;
    }

    let parsed: Record<string, unknown>;
    try {
      parsed = JSON.parse(text) as Record<string, unknown>;
    } catch {
      this.localError.set('Invalid JSON syntax.');
      return;
    }

    const graph = (parsed['graph'] ?? parsed) as PipelineGraphJson;
    if (typeof graph !== 'object' || graph === null || !Array.isArray(graph.nodes) || !Array.isArray(graph.edges)) {
      this.localError.set('JSON must contain a GraphJson v1 object with nodes[] and edges[].');
      return;
    }

    const finalName =
      this.name().trim() ||
      (typeof parsed['name'] === 'string' && parsed['name'].trim() ? parsed['name'].trim() : 'Imported Pipeline');

    this.localError.set('');
    this.submitted.emit({
      name: finalName,
      description: typeof parsed['description'] === 'string' ? parsed['description'] : null,
      scope: this.scope(),
      graph,
    });
  }
}
