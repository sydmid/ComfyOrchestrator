import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  model,
  output,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  LookbookSubject,
  PromptPreset,
  SceneBeatInput,
  SceneBoard,
  WorkflowTemplate,
} from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { PresetPickerComponent } from '../../shared/preset-picker.component';

export interface EditableBeatRow {
  id: number;
  shotCode: string;
  prompt: string;
  lookbookSubjectIds: string[];
  presetKeys: string[];
  seedsPerBeat: number;
}

@Component({
  selector: 'app-scene-beat-composer',
  standalone: true,
  imports: [FormsModule, PresetPickerComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section class="card composer-card">
      <details class="composer-details" [open]="expanded()" (toggle)="onDetailsToggle($event)">
        <summary class="composer-summary" data-testid="sb-composer-summary">
          <div class="sum-left">
            <span>{{ beatSheetMode() ? 'Shot-First Beat Sheet' : 'Generate Takes (Quick & Beat Sheet)' }}</span>
            <span class="badge">{{ beatSheetMode() ? beatRows().length + ' beat(s)' : (expShotCode() || board().sceneNumber) }}</span>
          </div>
          <div class="sum-right" (click)="$event.stopPropagation()">
            <button
              type="button"
              class="btn sm"
              data-testid="sb-toggle-presets-btn"
              (click)="openQuickPresets()">
              Presets ({{ presets().length }})
            </button>
            <button
              type="button"
              class="btn sm"
              [class.primary]="beatSheetMode()"
              data-testid="sb-expand-beats-btn"
              (click)="toggleBeatSheetMode()">
              {{ beatSheetMode() ? 'Quick Mode' : 'Expand Full Beat Sheet' }}
            </button>
          </div>
        </summary>

        <!-- Shared Workflow & Reference Options -->
        <div class="shared-workflow-bar">
          <div class="field">
            <label for="exp-tpl">Base Workflow (T2I / T2V)</label>
            <select id="exp-tpl" class="input" data-testid="exp-tpl-select" [ngModel]="expTplId()" (ngModelChange)="expTplId.set($event)">
              @for (t of visibleTemplates(); track t.id) {
                <option [value]="t.id">{{ t.displayName }} ({{ t.kind }})</option>
              }
            </select>
          </div>
          <div class="field">
            <label for="exp-i2v">Optional I2V / Ref Template</label>
            <select id="exp-i2v" class="input" data-testid="exp-i2v-select" [ngModel]="expI2vTplId()" (ngModelChange)="expI2vTplId.set($event)">
              <option value="">(None — use base template)</option>
              @for (t of visibleTemplates(); track t.id) {
                <option [value]="t.id">{{ t.displayName }} ({{ t.kind }})</option>
              }
            </select>
          </div>
          <div class="shared-checks">
            <label class="inline-check">
              <input type="checkbox" [ngModel]="expUseRef()" (ngModelChange)="expUseRef.set($event)" />
              Auto-bind Lookbook Ref
            </label>
            @if (!beatSheetMode()) {
              <label class="inline-check">
                Seeds:
                <input type="number" class="input sm-num" min="1" max="10" [ngModel]="expSeeds()" (ngModelChange)="expSeeds.set(+$event)" />
              </label>
            }
          </div>
        </div>

        @if (!beatSheetMode()) {
          <!-- Quick / E2E-Compatible Exploration Mode -->
          <div class="composer-grid">
            <div class="composer-col">
              <div class="two-col">
                <div class="field">
                  <label for="exp-shotcode">Shot Code (or Start Prefix)</label>
                  <input
                    id="exp-shotcode"
                    class="input"
                    data-testid="exp-shotcode-input"
                    [ngModel]="expShotCode()"
                    (ngModelChange)="expShotCode.set($event)"
                    placeholder="SC01_010" />
                </div>
                <div class="field">
                  <label for="exp-lb">Lookbook Subject</label>
                  <select
                    id="exp-lb"
                    class="input"
                    data-testid="exp-lb-select"
                    [ngModel]="selectedLookbookId()"
                    (ngModelChange)="selectedLookbookId.set($event)">
                    <option value="">(None)</option>
                    @for (lb of lookbooks(); track lb.id) {
                      <option [value]="lb.id">{{ lb.kind }}: {{ lb.name }}</option>
                    }
                  </select>
                </div>
              </div>

              <div class="field">
                <div class="label-row">
                  <label for="exp-prompts">Shot / Beat Prompts (one per line)</label>
                  <label class="inline-check">
                    <input
                      type="checkbox"
                      data-testid="exp-autonumber-toggle"
                      [ngModel]="autoIncrementQuick()"
                      (ngModelChange)="autoIncrementQuick.set($event)" />
                    Auto-number multi-line shots (+10)
                  </label>
                </div>
                <textarea
                  id="exp-prompts"
                  class="input"
                  rows="4"
                  data-testid="exp-prompts-input"
                  [ngModel]="expPromptsText()"
                  (ngModelChange)="expPromptsText.set($event)"
                  placeholder="wide wet alley entrance&#10;medium close-up under neon diner sign"></textarea>
              </div>
            </div>

            <div class="composer-col">
              <app-preset-picker
                [presets]="presets()"
                mode="selection"
                [expandedByDefault]="true"
                [(selectedKeys)]="expPresetKeys"
                (presetsChanged)="presetsChanged.emit($event)" />

              <div class="prompt-preview" data-testid="exp-prompt-preview">
                <div class="preview-label">Combined Prompt Preview</div>
                <div class="preview-text">{{ combinedPromptPreview() }}</div>
              </div>

              <div class="explore-actions">
                <button
                  type="button"
                  class="btn sm"
                  data-testid="sb-split-script-btn"
                  (click)="splitLinesIntoBeatSheet()">
                  Split Lines → Beat Sheet
                </button>
                <button
                  type="button"
                  class="btn primary"
                  data-testid="exp-enqueue-btn"
                  [disabled]="!expTplId() || queueing()"
                  (click)="enqueueQuick()">
                  {{ queueing() ? 'Queueing…' : 'Queue Takes' }}
                </button>
              </div>
            </div>
          </div>
        } @else {
          <!-- Full Structured Shot-First Beat Sheet -->
          <div class="beat-sheet-wrap" data-testid="sb-beat-sheet">
            <div class="script-split-bar">
              <input
                class="input"
                data-testid="sb-script-paste-input"
                [ngModel]="scriptPasteText()"
                (ngModelChange)="scriptPasteText.set($event)"
                placeholder="Paste multi-line shot list or beat descriptions (separated by newline or |) to split into numbered shots…" />
              <button
                type="button"
                class="btn sm"
                data-testid="sb-split-script-btn"
                [disabled]="!scriptPasteText().trim() && !expPromptsText().trim()"
                (click)="splitLinesIntoBeatSheet()">
                Split Script Lines into Beats
              </button>
              <button type="button" class="btn sm" data-testid="sb-renumber-beats-btn" (click)="renumberBeatRows()">
                Auto-Number (+10)
              </button>
            </div>

            <div class="beat-rows">
              @for (row of beatRows(); track row.id; let idx = $index) {
                <div class="beat-row" [attr.data-testid]="'sb-beat-row-' + idx">
                  <div class="beat-row-top">
                    <input
                      class="input shot-code-in"
                      [attr.data-testid]="'sb-beat-shotcode-' + idx"
                      [ngModel]="row.shotCode"
                      (ngModelChange)="updateRow(idx, { shotCode: $event })"
                      placeholder="SC01_010" />
                    <input
                      class="input beat-prompt-in"
                      [attr.data-testid]="'sb-beat-prompt-' + idx"
                      [ngModel]="row.prompt"
                      (ngModelChange)="updateRow(idx, { prompt: $event })"
                      placeholder="Describe framing, subject action, lighting…" />
                    <label class="inline-check" title="Seeds / Variations">
                      ×
                      <input
                        type="number"
                        class="input xs-num"
                        min="1"
                        max="8"
                        [ngModel]="row.seedsPerBeat"
                        (ngModelChange)="updateRow(idx, { seedsPerBeat: +$event || 1 })" />
                    </label>
                    @if (beatRows().length > 1) {
                      <button
                        type="button"
                        class="btn sm danger"
                        [attr.data-testid]="'sb-beat-remove-' + idx"
                        aria-label="Remove beat"
                        (click)="removeBeatRow(idx)">
                        ✕
                      </button>
                    }
                  </div>

                  <div class="beat-row-chips">
                    @if (lookbooks().length > 0) {
                      <div class="chip-strip">
                        <span class="chip-lbl">Lookbooks:</span>
                        @for (lb of lookbooks(); track lb.id) {
                          <button
                            type="button"
                            class="chip-btn"
                            [class.active]="row.lookbookSubjectIds.includes(lb.id)"
                            [attr.data-testid]="'sb-beat-lb-' + idx + '-' + lb.id"
                            (click)="toggleRowLookbook(idx, lb.id)">
                            {{ lb.kind }}: {{ lb.name }}
                          </button>
                        }
                      </div>
                    }
                    @if (presets().length > 0) {
                      <div class="chip-strip">
                        <span class="chip-lbl">Cinematography:</span>
                        @for (p of topPresets(); track p.key) {
                          <button
                            type="button"
                            class="chip-btn"
                            [class.active]="row.presetKeys.includes(p.key)"
                            [attr.data-testid]="'sb-beat-preset-' + idx + '-' + p.key"
                            [title]="p.promptFragment"
                            (click)="toggleRowPreset(idx, p.key)">
                            {{ p.label }}
                          </button>
                        }
                      </div>
                    }
                  </div>
                </div>
              }
            </div>

            <div class="beat-sheet-footer">
              <button type="button" class="btn sm" data-testid="sb-add-beat-btn" (click)="addBeatRow()">
                + Add Shot Beat
              </button>
              <div class="footer-right">
                <span class="muted">{{ validBeatCount() }} active shot(s)</span>
                <button
                  type="button"
                  class="btn primary"
                  data-testid="sb-enqueue-beats-btn"
                  [disabled]="!expTplId() || validBeatCount() === 0 || queueing()"
                  (click)="enqueueBeatSheet()">
                  {{ queueing() ? 'Queueing…' : 'Queue Beat Sheet (' + validBeatCount() + ')' }}
                </button>
              </div>
            </div>
          </div>
        }
      </details>
    </section>
  `,
  styles: [`
    .composer-card { padding: 12px 14px; }
    .composer-summary {
      cursor: pointer; font-size: 14px; font-weight: 600;
      display: flex; justify-content: space-between; align-items: center; gap: 8px; flex-wrap: wrap;
    }
    .sum-left, .sum-right { display: flex; align-items: center; gap: 8px; }
    .shared-workflow-bar {
      display: grid; grid-template-columns: 1fr 1fr auto; gap: 10px; align-items: end;
      margin-top: 12px; padding-bottom: 10px; border-bottom: 1px solid var(--border);
    }
    @media (max-width: 900px) { .shared-workflow-bar { grid-template-columns: 1fr; } }
    .shared-checks { display: flex; gap: 12px; align-items: center; padding-bottom: 6px; flex-wrap: wrap; }
    .composer-grid { display: grid; grid-template-columns: 1fr 1fr; gap: 14px; margin-top: 12px; }
    @media (max-width: 900px) { .composer-grid { grid-template-columns: 1fr; } }
    .composer-col { display: flex; flex-direction: column; gap: 8px; min-width: 0; }
    .two-col { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
    .field { display: flex; flex-direction: column; gap: 4px; label { font-size: 11px; color: var(--muted); font-weight: 600; } }
    .label-row { display: flex; justify-content: space-between; align-items: center; gap: 8px; flex-wrap: wrap; }
    .prompt-preview {
      border: 1px solid var(--border); border-radius: 8px; padding: 8px 10px; background: var(--bg);
      display: flex; flex-direction: column; gap: 4px;
    }
    .preview-label { font-size: 11px; font-weight: 600; color: var(--muted); text-transform: uppercase; letter-spacing: 0.04em; }
    .preview-text { font-size: 12px; color: var(--text); word-break: break-word; }
    .explore-actions { display: flex; justify-content: flex-end; align-items: center; gap: 8px; flex-wrap: wrap; margin-top: 4px; }
    .inline-check { display: inline-flex; align-items: center; gap: 6px; font-size: 12px; }
    .sm-num { width: 62px; }
    .xs-num { width: 50px; padding: 4px 6px; }
    .beat-sheet-wrap { display: flex; flex-direction: column; gap: 10px; margin-top: 12px; }
    .script-split-bar { display: flex; gap: 8px; align-items: center; flex-wrap: wrap; input { flex: 1; min-width: 220px; } }
    .beat-rows { display: flex; flex-direction: column; gap: 8px; }
    .beat-row {
      border: 1px solid var(--border); border-radius: 8px; padding: 8px 10px;
      background: var(--bg); display: flex; flex-direction: column; gap: 6px;
    }
    .beat-row-top { display: flex; gap: 8px; align-items: center; }
    .shot-code-in { width: 120px; flex-shrink: 0; font-family: monospace; font-weight: 600; }
    .beat-prompt-in { flex: 1; min-width: 0; }
    .beat-row-chips { display: flex; flex-direction: column; gap: 5px; }
    .chip-strip { display: flex; gap: 5px; flex-wrap: wrap; align-items: center; }
    .chip-lbl { font-size: 11px; color: var(--muted); font-weight: 600; margin-right: 2px; }
    .chip-btn {
      font-size: 11px; padding: 2px 8px; border-radius: 999px; border: 1px solid var(--border);
      background: rgba(255, 255, 255, 0.03); color: var(--text); cursor: pointer;
      &.active { border-color: var(--accent); background: rgba(99, 102, 241, 0.22); font-weight: 600; }
    }
    .beat-sheet-footer { display: flex; justify-content: space-between; align-items: center; gap: 8px; flex-wrap: wrap; padding-top: 4px; }
    .footer-right { display: flex; align-items: center; gap: 10px; }
    .muted { color: var(--muted); font-size: 12px; }
  `],
})
export class SceneBeatComposerComponent {
  private readonly api = inject(StudioApiService);
  private nextRowId = 1;

  readonly board = input.required<SceneBoard>();
  readonly lookbooks = input<LookbookSubject[]>([]);
  readonly templates = input<WorkflowTemplate[]>([]);
  readonly presets = input<PromptPreset[]>([]);
  readonly nextShotNumberHint = input<number>(10);

  readonly expanded = model<boolean>(true);
  readonly selectedLookbookId = model<string>('');
  readonly expTplId = model<string>('');
  readonly expI2vTplId = model<string>('');

  readonly presetsChanged = output<PromptPreset[]>();
  readonly queued = output<{ enqueuedCount: number; i2vCount: number; t2vCount: number; jobIds: string[] }>();
  readonly queueError = output<string>();

  readonly beatSheetMode = signal(false);
  readonly expShotCode = signal('');
  readonly expPromptsText = signal('');
  readonly expPresetKeys = signal<string[]>([]);
  readonly expUseRef = signal(true);
  readonly expSeeds = signal(1);
  readonly autoIncrementQuick = signal(false);
  readonly scriptPasteText = signal('');
  readonly queueing = signal(false);

  readonly beatRows = signal<EditableBeatRow[]>([]);

  readonly visibleTemplates = computed(() =>
    this.templates().filter(t => t.key !== '__external-import')
  );

  readonly topPresets = computed(() => this.presets().slice(0, 10));

  readonly validBeatCount = computed(() =>
    this.beatRows().filter(r => r.prompt.trim().length > 0).length
  );

  readonly combinedPromptPreview = computed(() => {
    const b = this.board();
    const parts: string[] = [];
    const lb = this.lookbooks().find(l => l.id === this.selectedLookbookId());
    if (lb?.promptAnchorText?.trim()) parts.push(lb.promptAnchorText.trim());

    const firstLine = this.expPromptsText()
      .split(/\r?\n/)
      .map(s => s.trim())
      .find(Boolean);
    parts.push(firstLine || b.synopsis?.trim() || b.title || '(prompt)');

    const selectedKeys = this.expPresetKeys();
    if (selectedKeys.length > 0) {
      const frags = this.presets()
        .filter(p => selectedKeys.includes(p.key))
        .map(p => p.promptFragment);
      if (frags.length > 0) parts.push(...frags);
    }
    return parts.join(', ');
  });

  constructor() {
    effect(() => {
      const b = this.board();
      const hint = this.nextShotNumberHint();
      if (!this.expShotCode() || !this.expShotCode().startsWith(b.sceneNumber)) {
        this.expShotCode.set(this.formatShotCode(b.sceneNumber, hint));
      }
      if (this.beatRows().length === 0) {
        this.beatRows.set([
          this.makeRow(this.formatShotCode(b.sceneNumber, hint), ''),
        ]);
      }
    });
  }

  onDetailsToggle(ev: Event): void {
    const el = ev.target as HTMLDetailsElement;
    this.expanded.set(el.open);
  }

  openQuickPresets(): void {
    this.beatSheetMode.set(false);
    this.expanded.set(true);
  }

  toggleBeatSheetMode(): void {
    const next = !this.beatSheetMode();
    if (next && this.expPromptsText().trim() && this.beatRows().every(r => !r.prompt.trim())) {
      this.splitLinesIntoBeatSheet();
      return;
    }
    this.beatSheetMode.set(next);
    this.expanded.set(true);
  }

  splitLinesIntoBeatSheet(): void {
    const raw = (this.scriptPasteText().trim() || this.expPromptsText().trim());
    const lines = raw
      .split(/\r?\n|\|/)
      .map(s => s.trim())
      .filter(Boolean);
    const b = this.board();
    const start = this.nextShotNumberHint();
    const defaultLbs = this.selectedLookbookId() ? [this.selectedLookbookId()] : [];
    const defaultPresets = [...this.expPresetKeys()];

    if (lines.length > 0) {
      this.beatRows.set(
        lines.map((line, i) => ({
          id: this.nextRowId++,
          shotCode: this.formatShotCode(b.sceneNumber, start + i * 10),
          prompt: line,
          lookbookSubjectIds: [...defaultLbs],
          presetKeys: [...defaultPresets],
          seedsPerBeat: Math.max(1, this.expSeeds()),
        }))
      );
      this.scriptPasteText.set('');
    }
    this.beatSheetMode.set(true);
    this.expanded.set(true);
  }

  addBeatRow(): void {
    const rows = this.beatRows();
    const b = this.board();
    const nextNum = this.nextShotNumberHint() + rows.length * 10;
    this.beatRows.set([...rows, this.makeRow(this.formatShotCode(b.sceneNumber, nextNum), '')]);
  }

  removeBeatRow(index: number): void {
    this.beatRows.update(rows => rows.filter((_, i) => i !== index));
  }

  renumberBeatRows(): void {
    const prefix = this.board().sceneNumber;
    const start = this.nextShotNumberHint();
    this.beatRows.update(rows =>
      rows.map((r, i) => ({
        ...r,
        shotCode: this.formatShotCode(prefix, start + i * 10),
      }))
    );
  }

  updateRow(index: number, patch: Partial<EditableBeatRow>): void {
    this.beatRows.update(rows =>
      rows.map((r, i) => (i === index ? { ...r, ...patch } : r))
    );
  }

  toggleRowLookbook(index: number, lookbookId: string): void {
    this.beatRows.update(rows =>
      rows.map((r, i) => {
        if (i !== index) return r;
        const exists = r.lookbookSubjectIds.includes(lookbookId);
        return {
          ...r,
          lookbookSubjectIds: exists
            ? r.lookbookSubjectIds.filter(id => id !== lookbookId)
            : [...r.lookbookSubjectIds, lookbookId],
        };
      })
    );
  }

  toggleRowPreset(index: number, key: string): void {
    this.beatRows.update(rows =>
      rows.map((r, i) => {
        if (i !== index) return r;
        const exists = r.presetKeys.includes(key);
        return {
          ...r,
          presetKeys: exists
            ? r.presetKeys.filter(k => k !== key)
            : [...r.presetKeys, key],
        };
      })
    );
  }

  enqueueQuick(): void {
    const b = this.board();
    if (!this.expTplId()) return;
    const prompts = this.expPromptsText()
      .split(/\r?\n/)
      .map(s => s.trim())
      .filter(Boolean);

    this.queueing.set(true);
    this.api.enqueueSceneExploration(b.id, {
      workflowTemplateId: this.expTplId(),
      i2vTemplateId: this.expI2vTplId() || undefined,
      lookbookSubjectId: this.selectedLookbookId() || undefined,
      shotCode: this.expShotCode().trim() || undefined,
      prompts,
      presetKeys: this.expPresetKeys(),
      seedsPerPrompt: Math.max(1, this.expSeeds()),
      aspectRatio: b.defaultOutputProfile,
      useLookbookReference: this.expUseRef(),
      autoIncrementShotCodes: this.autoIncrementQuick(),
      startShotNumber: this.parseTrailingShotNumber(this.expShotCode()) ?? this.nextShotNumberHint(),
      shotStep: 10,
    }).subscribe({
      next: res => {
        this.queueing.set(false);
        this.queued.emit(res);
      },
      error: e => {
        this.queueing.set(false);
        this.queueError.emit(e?.error?.error ?? 'Failed to queue exploration');
      },
    });
  }

  enqueueBeatSheet(): void {
    const b = this.board();
    if (!this.expTplId()) return;
    const beats: SceneBeatInput[] = this.beatRows()
      .filter(r => r.prompt.trim().length > 0)
      .map(r => ({
        shotCode: r.shotCode.trim() || null,
        prompt: r.prompt.trim(),
        lookbookSubjectIds: r.lookbookSubjectIds,
        presetKeys: r.presetKeys,
        seedsPerBeat: Math.max(1, r.seedsPerBeat),
      }));
    if (beats.length === 0) return;

    this.queueing.set(true);
    this.api.enqueueSceneExploration(b.id, {
      workflowTemplateId: this.expTplId(),
      i2vTemplateId: this.expI2vTplId() || undefined,
      aspectRatio: b.defaultOutputProfile,
      useLookbookReference: this.expUseRef(),
      beats,
      autoIncrementShotCodes: true,
      startShotNumber: this.nextShotNumberHint(),
      shotStep: 10,
    }).subscribe({
      next: res => {
        this.queueing.set(false);
        this.queued.emit(res);
      },
      error: e => {
        this.queueing.set(false);
        this.queueError.emit(e?.error?.error ?? 'Failed to queue beat sheet');
      },
    });
  }

  private makeRow(shotCode: string, prompt: string): EditableBeatRow {
    return {
      id: this.nextRowId++,
      shotCode,
      prompt,
      lookbookSubjectIds: this.selectedLookbookId() ? [this.selectedLookbookId()] : [],
      presetKeys: [...this.expPresetKeys()],
      seedsPerBeat: 1,
    };
  }

  private formatShotCode(sceneNumber: string, num: number): string {
    return `${sceneNumber}_${String(num).padStart(3, '0')}`;
  }

  private parseTrailingShotNumber(code: string): number | null {
    const m = /_(\d+)$/.exec(code.trim());
    return m ? parseInt(m[1], 10) : null;
  }
}
