import { JsonPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { WorkflowTemplate } from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';

@Component({
  selector: 'app-templates-page',
  standalone: true,
  imports: [FormsModule, JsonPipe, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="tpl-grid">
      <section class="card">
        <h2>Import Workflow Template (API Format)</h2>
        <div class="field">
          <div class="label-row">
            <label for="wf-json">Workflow API JSON</label>
            <label class="btn sm drop-btn" (dragover)="$event.preventDefault()" (drop)="onDropJson($event, 'workflow')">
              Drop / Load .json
              <input type="file" hidden accept=".json,application/json" data-testid="wf-file-input" (change)="onFileJson($event, 'workflow')" />
            </label>
          </div>
          <textarea id="wf-json" class="input mono" rows="8" [ngModel]="workflowJson()" (ngModelChange)="workflowJson.set($event)" data-testid="tpl-workflow-input"></textarea>
        </div>
        <div class="field">
          <div class="label-row">
            <label for="desc-json">Descriptor JSON (Parameter Bindings)</label>
            <label class="btn sm drop-btn" (dragover)="$event.preventDefault()" (drop)="onDropJson($event, 'descriptor')">
              Drop / Load .json
              <input type="file" hidden accept=".json,application/json" data-testid="desc-file-input" (change)="onFileJson($event, 'descriptor')" />
            </label>
          </div>
          <textarea id="desc-json" class="input mono" rows="8" [ngModel]="descriptorJson()" (ngModelChange)="descriptorJson.set($event)" data-testid="tpl-descriptor-input"></textarea>
        </div>
        <div class="actions">
          <button type="button" class="btn" (click)="validate()">Validate</button>
          <button type="button" class="btn primary" data-testid="tpl-import-btn" (click)="importTpl()">Import & Activate</button>
        </div>
        @if (validationMsg()) {
          <div class="msg" [class.err]="!validationOk()" data-testid="tpl-validation-msg">{{ validationMsg() }}</div>
        }
      </section>

      <section class="card">
        <h2>Installed Templates</h2>
        <div class="tpl-list">
          @for (t of templates(); track t.id) {
            <div class="tpl-item-wrap">
              <div class="tpl-item">
                <div>
                  <strong>{{ t.displayName }}</strong>
                  <span class="badge">{{ t.key }} v{{ t.version }}</span>
                  @if (t.isActive) {
                    <span class="badge ok">Active</span>
                  } @else {
                    <span class="badge warn" data-testid="tpl-inactive-badge">Inactive</span>
                  }
                </div>
                <div class="actions">
                  <button
                    type="button"
                    class="btn sm"
                    data-testid="tpl-toggle-active-btn"
                    (click)="toggleActive(t)">
                    {{ t.isActive ? 'Deactivate' : 'Activate' }}
                  </button>
                  <button type="button" class="btn sm" (click)="dryRun(t)" data-testid="tpl-dryrun-btn">Dry-Run Diff</button>
                  <button type="button" class="btn sm" (click)="checkServer(t)">Check Server</button>
                  @if (t.isActive) {
                    <a class="btn sm primary" [routerLink]="['/compose']" [queryParams]="{ templateId: t.id }" data-testid="tpl-use-compose-btn">
                      Use in Compose →
                    </a>
                  }
                </div>
              </div>
              <details class="bindings-details" data-testid="tpl-bindings-summary">
                <summary>Bindings Summary ({{ t.descriptor.bindings.length }})</summary>
                <div class="bindings-list">
                  @for (b of t.descriptor.bindings; track b.name) {
                    <div class="binding-row">
                      <code>{{ b.name }}</code>
                      <span class="badge">{{ b.type }}</span>
                      @if (b.required) { <span class="badge warn">required</span> }
                      @if (b.media?.accepts?.length) { <span class="muted">{{ b.media!.accepts.join('/') }}</span> }
                    </div>
                  }
                </div>
              </details>
            </div>
          }
        </div>

        @if (dryRunResult(); as dr) {
          <div class="dry-run" data-testid="tpl-dryrun-result">
            <h3>Dry-Run Writes</h3>
            <pre class="mono">{{ dr.writes | json }}</pre>
          </div>
        }
        @if (serverCheckMsg()) {
          <div class="msg">{{ serverCheckMsg() }}</div>
        }
      </section>
    </div>
  `,
  styles: [`
    .tpl-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; }
    @media (max-width: 980px) { .tpl-grid { grid-template-columns: 1fr; } }
    h2, h3 { margin: 0 0 10px; font-size: 16px; }
    .field { display: flex; flex-direction: column; gap: 5px; margin-bottom: 10px; }
    label { font-size: 12px; color: var(--muted); font-weight: 600; }
    .mono { font-family: ui-monospace, SFMono-Regular, Consolas, monospace; font-size: 12px; }
    .actions { display: flex; gap: 8px; margin-top: 8px; }
    .msg { margin-top: 10px; padding: 8px; border-radius: 6px; background: var(--bg); border: 1px solid var(--border); font-size: 12px; }
    .msg.err { border-color: rgba(239, 68, 68, 0.5); color: #fca5a5; }
    .tpl-list { display: flex; flex-direction: column; gap: 8px; }
    .tpl-item-wrap { display: flex; flex-direction: column; gap: 6px; padding: 8px; background: var(--bg); border-radius: 8px; border: 1px solid var(--border); }
    .tpl-item { display: flex; justify-content: space-between; align-items: center; gap: 8px; flex-wrap: wrap; }
    .label-row { display: flex; justify-content: space-between; align-items: center; gap: 8px; }
    .drop-btn { border-style: dashed; }
    .bindings-details { font-size: 12px; summary { cursor: pointer; color: var(--muted); } }
    .bindings-list { display: flex; flex-wrap: wrap; gap: 6px; padding-top: 6px; }
    .binding-row { display: inline-flex; align-items: center; gap: 4px; padding: 3px 6px; border-radius: 6px; background: var(--surface); border: 1px solid var(--border); }
    .dry-run pre { background: var(--bg); padding: 10px; border-radius: 8px; max-height: 280px; overflow: auto; }
  `],
})
export class TemplatesPage implements OnInit {
  private readonly api = inject(StudioApiService);
  private readonly fb = inject(StudioFeedbackService);
  readonly templates = signal<WorkflowTemplate[]>([]);
  readonly workflowJson = signal('');
  readonly descriptorJson = signal('');
  readonly validationMsg = signal('');
  readonly validationOk = signal(true);
  readonly dryRunResult = signal<{ writes: unknown[] } | null>(null);
  readonly serverCheckMsg = signal('');

  ngOnInit(): void {
    this.load();
  }

  onFileJson(ev: Event, target: 'workflow' | 'descriptor'): void {
    const input = ev.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    this.readJsonFile(file, target);
    input.value = '';
  }

  onDropJson(ev: DragEvent, target: 'workflow' | 'descriptor'): void {
    ev.preventDefault();
    const file = ev.dataTransfer?.files?.[0];
    if (file) this.readJsonFile(file, target);
  }

  private async readJsonFile(file: File, target: 'workflow' | 'descriptor'): Promise<void> {
    try {
      const text = await file.text();
      if (target === 'workflow') this.workflowJson.set(text);
      else this.descriptorJson.set(text);
      this.fb.ok(`Loaded ${file.name}`);
    } catch {
      this.fb.error(`Failed to read ${file.name}`);
    }
  }

  load(): void {
    this.api.getTemplates(false, true).subscribe({
      next: list => this.templates.set(list),
      error: err => this.fb.error(this.fb.extractError(err, 'Failed to load templates')),
    });
  }

  toggleActive(t: WorkflowTemplate): void {
    const nextState = !t.isActive;
    this.api.setTemplateActive(t.id, nextState).subscribe({
      next: res => {
        this.templates.update(list =>
          list.map(x => (x.id === res.id ? { ...x, isActive: res.isActive } : x))
        );
        this.fb.ok(`${t.displayName} ${res.isActive ? 'activated' : 'deactivated'}`);
      },
      error: err => this.fb.error(this.fb.extractError(err, 'Failed to update template state')),
    });
  }

  validate(): void {
    this.api.validateTemplate(this.workflowJson(), this.descriptorJson()).subscribe({
      next: res => {
        this.validationOk.set(res.isValid);
        this.validationMsg.set(res.isValid ? 'Valid!' : res.errors.join(' | '));
      },
      error: err => {
        this.validationOk.set(false);
        this.validationMsg.set(err?.error?.error ?? 'Validation error');
      },
    });
  }

  importTpl(): void {
    this.api.importTemplate(this.workflowJson(), this.descriptorJson(), true).subscribe({
      next: tpl => {
        this.validationOk.set(true);
        this.validationMsg.set(`Imported ${tpl.key} v${tpl.version}`);
        this.load();
      },
      error: err => {
        this.validationOk.set(false);
        this.validationMsg.set((err?.error?.errors ?? [err?.error?.error ?? 'Import failed']).join(' | '));
      },
    });
  }

  dryRun(t: WorkflowTemplate): void {
    const params: Record<string, unknown> = { prompt: 'dry-run test prompt', seed: 42 };
    const assets: Record<string, string[]> = {};
    this.api.dryRunTemplate(t.id, params, assets).subscribe({
      next: res => this.dryRunResult.set({ writes: res.writes }),
      error: err => this.validationMsg.set(err?.error?.error ?? 'Dry-run requires required media assets'),
    });
  }

  checkServer(t: WorkflowTemplate): void {
    this.api.checkTemplateServer(t.id).subscribe(res => {
      this.serverCheckMsg.set(res.compatible ? 'Compatible with connected ComfyUI server.' : `Missing nodes: ${res.missingClasses.join(', ')}`);
    });
  }
}
