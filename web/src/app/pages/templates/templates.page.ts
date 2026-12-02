import { JsonPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { WorkflowTemplate } from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';

@Component({
  selector: 'app-templates-page',
  standalone: true,
  imports: [FormsModule, JsonPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="tpl-grid">
      <section class="card">
        <h2>Import Workflow Template (API Format)</h2>
        <div class="field">
          <label for="wf-json">Workflow API JSON</label>
          <textarea id="wf-json" class="input mono" rows="8" [ngModel]="workflowJson()" (ngModelChange)="workflowJson.set($event)" data-testid="tpl-workflow-input"></textarea>
        </div>
        <div class="field">
          <label for="desc-json">Descriptor JSON (Parameter Bindings)</label>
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
            <div class="tpl-item">
              <div>
                <strong>{{ t.displayName }}</strong>
                <span class="badge">{{ t.key }} v{{ t.version }}</span>
                @if (t.isActive) { <span class="badge ok">Active</span> }
              </div>
              <div class="actions">
                <button type="button" class="btn sm" (click)="dryRun(t)" data-testid="tpl-dryrun-btn">Dry-Run Diff</button>
                <button type="button" class="btn sm" (click)="checkServer(t)">Check Server</button>
              </div>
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
    .tpl-item { display: flex; justify-content: space-between; align-items: center; gap: 8px; padding: 8px; background: var(--bg); border-radius: 8px; border: 1px solid var(--border); }
    .dry-run pre { background: var(--bg); padding: 10px; border-radius: 8px; max-height: 280px; overflow: auto; }
  `],
})
export class TemplatesPage implements OnInit {
  private readonly api = inject(StudioApiService);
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

  load(): void {
    this.api.getTemplates().subscribe(list => this.templates.set(list));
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
