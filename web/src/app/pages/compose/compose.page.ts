import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { ComposeDraftService } from '../../core/compose-draft.service';
import { Asset, DescriptorBinding, PresetCategory, PromptPreset, WorkflowTemplate } from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';

@Component({
  selector: 'app-compose-page',
  standalone: true,
  imports: [FormsModule, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="compose-grid">
      <section class="card main-panel">
        <div class="header-row">
          <h2>Batch & Job Composer</h2>
          <div class="mode-toggle">
            <button type="button" class="btn sm" [class.primary]="mode() === 'batch'" (click)="mode.set('batch')">Batch Matrix</button>
            <button type="button" class="btn sm" [class.primary]="mode() === 'single'" (click)="mode.set('single')">Single Job</button>
          </div>
        </div>

        @if (templates().length === 0) {
          <p class="empty">
            No active templates yet.
            <a class="btn sm primary" routerLink="/templates" data-testid="compose-empty-templates-cta">Import a Template →</a>
          </p>
        } @else {
          <div class="field">
            <label for="tpl-select">Workflow Template</label>
            <select id="tpl-select" class="input" [ngModel]="selectedTemplateId()" (ngModelChange)="selectTemplate($event)">
              @for (t of templates(); track t.id) {
                <option [value]="t.id">{{ t.displayName }} (v{{ t.version }} · {{ t.kind }})</option>
              }
            </select>
          </div>

          @if (selectedTemplate(); as tpl) {
            <div class="field">
              <label for="prompt-input">
                {{ mode() === 'batch' ? 'Prompt Variations (one per line)' : 'Prompt' }}
              </label>
              <textarea
                id="prompt-input"
                class="input"
                rows="4"
                [ngModel]="promptText()"
                (ngModelChange)="promptText.set($event)"
                placeholder="cinematic vertical shot of neon city..."></textarea>
            </div>

            <details class="preset-bar" data-testid="preset-bar">
              <summary>
                <span>Cinematography Preset Packs</span>
                @if (selectedPresetKeys().length > 0) {
                  <span class="badge accent">{{ selectedPresetKeys().length }} selected</span>
                }
              </summary>
              <div class="preset-body">
                @for (grp of presetGroups(); track grp.category) {
                  @if (grp.items.length > 0) {
                    <div class="preset-group">
                      <div class="preset-cat">{{ grp.label }}</div>
                      <div class="preset-chips">
                        @for (p of grp.items; track p.id) {
                          <button
                            type="button"
                            class="btn sm"
                            [class.primary]="isPresetSelected(p.key)"
                            [attr.data-testid]="'preset-chip-' + p.key"
                            [title]="p.promptFragment"
                            (click)="togglePreset(p.key)">
                            {{ p.label }}
                          </button>
                        }
                      </div>
                    </div>
                  }
                }
                <div class="preset-actions">
                  <button
                    type="button"
                    class="btn sm primary"
                    data-testid="apply-preset-sweep-btn"
                    [disabled]="selectedPresetKeys().length === 0"
                    (click)="applyPresetsToPrompt()">
                    {{ mode() === 'batch' ? 'Expand Prompt × Presets' : 'Append Presets to Prompt' }}
                  </button>
                  @if (previousPromptBeforeExpand() !== null) {
                    <button
                      type="button"
                      class="btn sm"
                      data-testid="undo-preset-expand-btn"
                      (click)="undoPresetExpansion()">
                      Undo Expansion
                    </button>
                  }
                  <button type="button" class="btn sm" (click)="selectedPresetKeys.set([])" [disabled]="selectedPresetKeys().length === 0">Clear Selection</button>
                  <button type="button" class="btn sm" data-testid="preset-custom-toggle" (click)="showCustomPreset.set(!showCustomPreset())">
                    {{ showCustomPreset() ? 'Close Custom' : '+ Custom Preset' }}
                  </button>
                </div>

                @if (showCustomPreset()) {
                  <div class="custom-preset-form" data-testid="custom-preset-form">
                    <select class="input" aria-label="Custom preset category" [ngModel]="customCategory()" (ngModelChange)="customCategory.set($event)">
                      <option value="Framing">Framing</option>
                      <option value="CameraMove">Camera Move</option>
                      <option value="LightingStock">Lighting / Stock</option>
                      <option value="Custom">Custom</option>
                    </select>
                    <input class="input" data-testid="preset-custom-label" [ngModel]="customLabel()" (ngModelChange)="customLabel.set($event)" placeholder="Label (e.g. Moody Rain Neon)" />
                    <input class="input" data-testid="preset-custom-fragment" [ngModel]="customFragment()" (ngModelChange)="customFragment.set($event)" placeholder="Prompt fragment..." />
                    <button type="button" class="btn sm primary" data-testid="preset-custom-save" (click)="saveCustomPreset()">Save Preset</button>
                  </div>
                }
              </div>
            </details>

            <div class="params-grid">
              @for (b of nonPromptNonMediaBindings(); track b.name) {
                <div class="field">
                  <label [for]="'param-' + b.name">
                    {{ b.label || b.name }}
                    @if (b.ui?.unit) { <span class="unit">({{ b.ui?.unit }})</span> }
                  </label>

                  @if (b.type === 'seed') {
                    @if (mode() === 'batch') {
                      <div class="seed-row">
                        <select class="input" aria-label="Seed mode" [ngModel]="seedMode()" (ngModelChange)="seedMode.set($event)">
                          <option value="random">Random N</option>
                          <option value="fixed">Fixed list</option>
                        </select>
                        @if (seedMode() === 'random') {
                          <input [id]="'param-' + b.name" type="number" class="input" min="1" max="50" [ngModel]="randomSeedCount()" (ngModelChange)="randomSeedCount.set(+$event)" />
                        } @else {
                          <input [id]="'param-' + b.name" type="text" class="input" [ngModel]="fixedSeedsText()" (ngModelChange)="fixedSeedsText.set($event)" placeholder="42, 101, 202" />
                        }
                      </div>
                    } @else {
                      <input [id]="'param-' + b.name" type="text" class="input" [ngModel]="paramValues()[b.name] ?? 'random'" (ngModelChange)="setParam(b.name, $event)" placeholder="random or integer" />
                    }
                  } @else if (b.type === 'enum' && b.constraints?.values) {
                    <select [id]="'param-' + b.name" class="input" [ngModel]="paramValues()[b.name]" (ngModelChange)="setParam(b.name, $event)">
                      @for (v of b.constraints!.values!; track v) {
                        <option [value]="v">{{ v }}</option>
                      }
                    </select>
                  } @else if (b.type === 'bool') {
                    <input [id]="'param-' + b.name" type="checkbox" [ngModel]="!!paramValues()[b.name]" (ngModelChange)="setParam(b.name, $event)" />
                  } @else if (b.type === 'int' || b.type === 'float') {
                    <input
                      [id]="'param-' + b.name"
                      type="number"
                      class="input"
                      [attr.min]="b.constraints?.min ?? null"
                      [attr.max]="b.constraints?.max ?? null"
                      [attr.step]="b.constraints?.step ?? (b.type === 'float' ? 0.1 : 1)"
                      [ngModel]="paramValues()[b.name]"
                      (ngModelChange)="setParam(b.name, +$event)" />
                  } @else {
                    <input [id]="'param-' + b.name" type="text" class="input" [ngModel]="paramValues()[b.name]" (ngModelChange)="setParam(b.name, $event)" />
                  }
                </div>
              }
            </div>

            @if (mediaBindings().length > 0) {
              <div class="media-slots">
                <h3>Input Asset Slots (click or drop from Library / disk)</h3>
                <div class="slots-grid">
                  @for (mb of mediaBindings(); track mb.name) {
                    <div
                      class="slot-box"
                      [attr.data-testid]="'slot-' + mb.name"
                      (dragover)="$event.preventDefault()"
                      (drop)="onDropToSlot($event, mb.name)">
                      <div class="slot-head">
                        <span>{{ mb.label || mb.name }} @if (mb.required) { * }</span>
                        <span class="badge">{{ (selectedAssets()[mb.name] || []).length }} selected</span>
                      </div>
                      <div class="slot-chips">
                        @for (aid of selectedAssets()[mb.name] || []; track aid) {
                          <div class="asset-chip">
                            @if (assetById(aid); as a) {
                              @if (a.thumbUrl) { <img [src]="a.thumbUrl" [alt]="a.originalFileName" /> }
                              <span>{{ a.originalFileName }}</span>
                            }
                            <button type="button" class="btn sm" aria-label="Remove asset from slot" (click)="removeAssetFromSlot(mb.name, aid)">×</button>
                          </div>
                        }
                      </div>
                      <div class="slot-hint">Drop asset here or pick from right panel</div>
                    </div>
                  }
                </div>
              </div>
            }

            <div class="actions-bar">
              @if (mode() === 'batch') {
                <button type="button" class="btn" (click)="runPreview()">Preview Matrix</button>
                @if (previewResult(); as prev) {
                  <span class="badge accent" data-testid="batch-preview-count">{{ prev.count }} jobs</span>
                  @for (w of prev.warnings; track w) {
                    <span class="badge warn">{{ w }}</span>
                  }
                }
                @if (estimatedMatrixCount() > 20) {
                  <span class="badge warn" data-testid="batch-large-warn">Large batch (~{{ estimatedMinutes() }}m GPU time)</span>
                }
                <button type="button" class="btn primary" data-testid="enqueue-batch-btn" [disabled]="submitting()" (click)="enqueueBatch()">
                  Queue Batch ({{ estimatedMatrixCount() }} jobs · ~{{ estimatedMinutes() }}m)
                </button>
              } @else {
                <button type="button" class="btn primary" data-testid="enqueue-job-btn" [disabled]="submitting()" (click)="enqueueSingle()">
                  Queue Job
                </button>
              }

              @if (feedback()) {
                <span class="badge ok" data-testid="compose-feedback">{{ feedback() }}</span>
              }
              @if (errorMsg()) {
                <span class="badge err">{{ errorMsg() }}</span>
              }
            </div>
          }
        }
      </section>

      <aside class="card asset-drawer">
        <div class="header-row">
          <h3>Reusable Assets</h3>
          <label class="btn sm">
            + Upload
            <input type="file" hidden multiple (change)="onFileSelected($event)" />
          </label>
        </div>

        <div class="asset-list">
          @for (a of assets(); track a.id) {
            <div
              class="asset-card"
              draggable="true"
              (dragstart)="onDragAssetStart($event, a.id)">
              @if (a.thumbUrl) {
                <img [src]="a.thumbUrl" [alt]="a.originalFileName" />
              } @else {
                <div class="no-thumb">{{ a.mediaType }}</div>
              }
              <div class="asset-meta">
                <div class="name" [title]="a.originalFileName">{{ a.originalFileName }}</div>
                <div class="slot-btns">
                  @for (mb of mediaBindings(); track mb.name) {
                    <button
                      type="button"
                      class="btn sm"
                      [disabled]="!isAssetCompatibleWithSlot(a, mb)"
                      [title]="isAssetCompatibleWithSlot(a, mb) ? 'Bind to ' + mb.name : 'Requires ' + (mb.media?.accepts?.join('/') || 'compatible media')"
                      (click)="toggleAssetInSlot(mb.name, a.id)">
                      {{ isAssetInSlot(mb.name, a.id) ? '✓ ' : '+ ' }}{{ mb.name }}
                    </button>
                  }
                </div>
              </div>
            </div>
          }
        </div>
      </aside>
    </div>
  `,
  styles: [`
    .compose-grid { display: grid; grid-template-columns: 1fr 340px; gap: 16px; align-items: start; }
    @media (max-width: 980px) { .compose-grid { grid-template-columns: 1fr; } }
    .header-row { display: flex; justify-content: space-between; align-items: center; gap: 12px; margin-bottom: 12px; }
    h2, h3 { margin: 0; font-size: 16px; }
    .mode-toggle { display: flex; gap: 6px; }
    .field { display: flex; flex-direction: column; gap: 5px; margin-bottom: 12px; }
    label { font-size: 12px; color: var(--muted); font-weight: 600; }
    .params-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(190px, 1fr)); gap: 12px; }
    .seed-row { display: grid; grid-template-columns: 1fr 1fr; gap: 6px; }
    .slots-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 10px; margin-top: 8px; }
    .slot-box {
      border: 1px dashed var(--border); border-radius: 8px; padding: 10px; background: var(--bg);
      min-height: 92px; display: flex; flex-direction: column; gap: 8px;
    }
    .slot-head { display: flex; justify-content: space-between; font-size: 12px; font-weight: 600; }
    .slot-chips { display: flex; flex-wrap: wrap; gap: 6px; }
    .asset-chip {
      display: inline-flex; align-items: center; gap: 6px; padding: 3px 6px; border-radius: 6px;
      background: var(--surface-2); border: 1px solid var(--border); font-size: 12px;
      img { width: 24px; height: 24px; object-fit: cover; border-radius: 4px; }
    }
    .slot-hint { font-size: 11px; color: var(--muted); }
    .actions-bar { display: flex; align-items: center; gap: 10px; margin-top: 14px; flex-wrap: wrap; }
    .preset-bar {
      border: 1px solid var(--border); border-radius: 8px; padding: 8px 10px; background: var(--bg); margin-bottom: 12px;
      summary { cursor: pointer; font-size: 12px; font-weight: 600; display: flex; align-items: center; gap: 8px; }
    }
    .preset-body { display: flex; flex-direction: column; gap: 8px; margin-top: 10px; }
    .preset-group { display: flex; flex-direction: column; gap: 4px; }
    .preset-cat { font-size: 11px; color: var(--muted); font-weight: 600; }
    .preset-chips { display: flex; flex-wrap: wrap; gap: 5px; }
    .preset-actions { display: flex; flex-wrap: wrap; gap: 6px; padding-top: 4px; }
    .custom-preset-form { display: grid; grid-template-columns: 140px 1fr 1.5fr auto; gap: 6px; padding-top: 6px; }
    @media (max-width: 780px) { .custom-preset-form { grid-template-columns: 1fr; } }
    .asset-list { display: flex; flex-direction: column; gap: 8px; max-height: 70vh; overflow-y: auto; }
    .asset-card {
      display: flex; gap: 10px; padding: 8px; border-radius: 8px; background: var(--bg);
      border: 1px solid var(--border); cursor: grab;
      img, .no-thumb { width: 52px; height: 52px; border-radius: 6px; object-fit: cover; flex-shrink: 0; background: var(--surface-2); display: grid; place-items: center; font-size: 11px; }
    }
    .asset-meta { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 4px; }
    .name { font-size: 12px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .slot-btns { display: flex; flex-wrap: wrap; gap: 4px; }
    .empty { color: var(--muted); }
  `],
})
export class ComposePage implements OnInit {
  private readonly api = inject(StudioApiService);
  private readonly fb = inject(StudioFeedbackService);
  private readonly draft = inject(ComposeDraftService);
  private readonly route = inject(ActivatedRoute);

  readonly mode = this.draft.mode;
  readonly templates = signal<WorkflowTemplate[]>([]);
  readonly selectedTemplateId = this.draft.selectedTemplateId;
  readonly assets = signal<Asset[]>([]);
  readonly promptText = this.draft.promptText;
  readonly previousPromptBeforeExpand = this.draft.previousPromptBeforeExpand;
  readonly seedMode = this.draft.seedMode;
  readonly randomSeedCount = this.draft.randomSeedCount;
  readonly fixedSeedsText = this.draft.fixedSeedsText;
  readonly paramValues = this.draft.paramValues;
  readonly selectedAssets = this.draft.selectedAssets;
  readonly previewResult = signal<{ count: number; warnings: string[] } | null>(null);
  readonly submitting = signal(false);
  readonly feedback = signal('');
  readonly errorMsg = signal('');
  readonly presets = signal<PromptPreset[]>([]);
  readonly selectedPresetKeys = this.draft.selectedPresetKeys;
  readonly showCustomPreset = signal(false);
  readonly customCategory = signal<PresetCategory>('LightingStock');
  readonly customLabel = signal('');
  readonly customFragment = signal('');

  readonly presetGroups = computed(() => {
    const all = this.presets();
    const defs: { category: PresetCategory; label: string }[] = [
      { category: 'Framing', label: 'Framing & Lens' },
      { category: 'CameraMove', label: 'Camera Movement' },
      { category: 'LightingStock', label: 'Lighting & Film Stock' },
      { category: 'Custom', label: 'Custom Presets' },
    ];
    return defs.map(d => ({ ...d, items: all.filter(p => p.category === d.category) }));
  });

  readonly selectedTemplate = computed(() =>
    this.templates().find(t => t.id === this.selectedTemplateId()) ?? null
  );

  readonly nonPromptNonMediaBindings = computed(() =>
    (this.selectedTemplate()?.descriptor.bindings ?? [])
      .filter(b => b.name !== 'prompt' && b.type !== 'media')
      .sort((a, b) => (a.ui?.order ?? 99) - (b.ui?.order ?? 99))
  );

  readonly mediaBindings = computed(() =>
    (this.selectedTemplate()?.descriptor.bindings ?? [])
      .filter(b => b.type === 'media')
  );

  readonly estimatedMatrixCount = computed(() => {
    const promptCount = Math.max(
      1,
      this.promptText().split(/\r?\n/).map(s => s.trim()).filter(Boolean).length
    );
    const seedCount = this.seedMode() === 'random'
      ? Math.max(1, this.randomSeedCount() || 1)
      : Math.max(
          1,
          this.fixedSeedsText().split(/[,\s]+/).map(Number).filter(n => Number.isFinite(n)).length
        );
    let assetFactor = 1;
    const bound = this.selectedAssets();
    for (const mb of this.mediaBindings()) {
      const count = (bound[mb.name] ?? []).length;
      if (count > 0) assetFactor *= count;
    }
    return promptCount * seedCount * assetFactor;
  });

  readonly estimatedMinutes = computed(() => Math.max(1, Math.round(this.estimatedMatrixCount() * 2.4)));

  ngOnInit(): void {
    const startAssetId = this.route.snapshot.queryParamMap.get('startAssetId');
    const templateIdParam = this.route.snapshot.queryParamMap.get('templateId');
    this.api.getTemplates(true).subscribe({
      next: list => {
        this.templates.set(list);
        if (list.length === 0) return;

        if (templateIdParam && list.some(t => t.id === templateIdParam)) {
          this.selectTemplate(templateIdParam);
        } else if (startAssetId) {
          const i2vTpl =
            list.find(t => t.kind === 'i2v' && t.descriptor.bindings.some(b => b.type === 'media'))
            ?? list.find(t => t.descriptor.bindings.some(b => b.type === 'media'))
            ?? list[0];
          this.selectTemplate(i2vTpl.id);
          const mediaSlots = i2vTpl.descriptor.bindings.filter(b => b.type === 'media');
          const targetSlot = mediaSlots.find(b => b.name === 'start_image') ?? mediaSlots[0];
          if (targetSlot) {
            this.selectedAssets.set({ [targetSlot.name]: [startAssetId] });
          }
        } else if (!this.selectedTemplateId() || !list.some(t => t.id === this.selectedTemplateId())) {
          this.selectTemplate(list[0].id);
        }
      },
      error: err => this.fb.error(this.fb.extractError(err, 'Failed to load templates')),
    });
    this.loadAssets();
    this.loadPresets();
  }

  loadPresets(): void {
    this.api.getPresets().subscribe(list => this.presets.set(list));
  }

  isPresetSelected(key: string): boolean {
    return this.selectedPresetKeys().includes(key);
  }

  togglePreset(key: string): void {
    this.selectedPresetKeys.update(cur =>
      cur.includes(key) ? cur.filter(k => k !== key) : [...cur, key]
    );
  }

  applyPresetsToPrompt(): void {
    const selected = this.presets().filter(p => this.selectedPresetKeys().includes(p.key));
    if (selected.length === 0) return;
    this.previousPromptBeforeExpand.set(this.promptText());

    const baseLines = this.promptText()
      .split(/\r?\n/)
      .map(s => s.trim())
      .filter(Boolean);
    const bases = baseLines.length > 0 ? baseLines : [''];

    if (this.mode() === 'single') {
      const frags = selected.map(p => p.promptFragment).join(', ');
      const base = bases[0];
      this.promptText.set(base ? `${base}, ${frags}` : frags);
      return;
    }

    const byCat = new Map<PresetCategory, PromptPreset[]>();
    for (const p of selected) {
      const arr = byCat.get(p.category) ?? [];
      arr.push(p);
      byCat.set(p.category, arr);
    }

    let combos: string[][] = [[]];
    for (const list of byCat.values()) {
      const next: string[][] = [];
      for (const prefix of combos) {
        for (const p of list) {
          next.push([...prefix, p.promptFragment]);
        }
      }
      combos = next;
    }

    const expanded: string[] = [];
    for (const base of bases) {
      for (const combo of combos) {
        const suffix = combo.join(', ');
        expanded.push(base ? `${base}, ${suffix}` : suffix);
      }
    }
    this.promptText.set(expanded.join('\n'));
  }

  undoPresetExpansion(): void {
    const prev = this.previousPromptBeforeExpand();
    if (prev === null) return;
    this.promptText.set(prev);
    this.previousPromptBeforeExpand.set(null);
  }

  saveCustomPreset(): void {
    const label = this.customLabel().trim();
    const frag = this.customFragment().trim();
    if (!label || !frag) return;
    this.api.createPreset({
      category: this.customCategory(),
      label,
      promptFragment: frag,
    }).subscribe({
      next: created => {
        this.presets.update(list => [...list, created]);
        this.selectedPresetKeys.update(cur => [...cur, created.key]);
        this.customLabel.set('');
        this.customFragment.set('');
        this.showCustomPreset.set(false);
      },
      error: err => this.errorMsg.set(err?.error?.error ?? 'Failed to save preset'),
    });
  }

  loadAssets(): void {
    this.api.getAssets().subscribe(res => this.assets.set(res.items));
  }

  selectTemplate(id: string): void {
    this.selectedTemplateId.set(id);
    const tpl = this.templates().find(t => t.id === id);
    if (!tpl) return;
    const defaults: Record<string, unknown> = {};
    for (const b of tpl.descriptor.bindings) {
      if (b.default !== undefined && b.default !== null) defaults[b.name] = b.default;
    }
    this.paramValues.set(defaults);
    this.selectedAssets.set({});
    this.previewResult.set(null);
  }

  setParam(name: string, val: unknown): void {
    this.paramValues.update(p => ({ ...p, [name]: val }));
  }

  assetById(id: string): Asset | undefined {
    return this.assets().find(a => a.id === id);
  }

  isAssetCompatibleWithSlot(asset: Asset, mb: DescriptorBinding): boolean {
    const accepts = mb.media?.accepts;
    if (!accepts || accepts.length === 0) return true;
    return accepts.includes(asset.mediaType);
  }

  isAssetInSlot(role: string, assetId: string): boolean {
    return (this.selectedAssets()[role] ?? []).includes(assetId);
  }

  toggleAssetInSlot(role: string, assetId: string): void {
    this.selectedAssets.update(cur => {
      const list = cur[role] ?? [];
      const next = list.includes(assetId) ? list.filter(x => x !== assetId) : [...list, assetId];
      return { ...cur, [role]: next };
    });
  }

  removeAssetFromSlot(role: string, assetId: string): void {
    this.selectedAssets.update(cur => ({
      ...cur,
      [role]: (cur[role] ?? []).filter(x => x !== assetId),
    }));
  }

  onDragAssetStart(ev: DragEvent, assetId: string): void {
    ev.dataTransfer?.setData('text/asset-id', assetId);
  }

  onDropToSlot(ev: DragEvent, role: string): void {
    ev.preventDefault();
    const assetId = ev.dataTransfer?.getData('text/asset-id');
    if (assetId) {
      this.toggleAssetInSlot(role, assetId);
      return;
    }
    const files = ev.dataTransfer?.files;
    if (files && files.length > 0) {
      for (const f of Array.from(files)) {
        this.api.uploadAsset(f).subscribe({
          next: asset => {
            this.assets.update(list => [asset, ...list]);
            this.toggleAssetInSlot(role, asset.id);
          },
          error: err => this.fb.error(this.fb.extractError(err, `Failed to upload ${f.name}`)),
        });
      }
    }
  }

  onFileSelected(ev: Event): void {
    const input = ev.target as HTMLInputElement;
    if (!input.files) return;
    for (const f of Array.from(input.files)) {
      this.api.uploadAsset(f).subscribe({
        next: asset => this.assets.update(list => [asset, ...list]),
        error: err => this.fb.error(this.fb.extractError(err, `Failed to upload ${f.name}`)),
      });
    }
  }

  private buildMatrixPayload(): Record<string, unknown> {
    const prompts = this.promptText()
      .split(/\r?\n/)
      .map(s => s.trim())
      .filter(Boolean);

    const seedAxis = this.seedMode() === 'random'
      ? { random: Math.max(1, this.randomSeedCount()) }
      : {
          fixed: this.fixedSeedsText()
            .split(/[,\s]+/)
            .map(Number)
            .filter(n => Number.isFinite(n)),
        };

    const assetsAxis: Record<string, string[]> = {};
    for (const [role, ids] of Object.entries(this.selectedAssets())) {
      if (ids.length > 0) assetsAxis[role] = ids;
    }

    return {
      templateId: this.selectedTemplateId(),
      mode: 'cartesian',
      base: this.paramValues(),
      axes: {
        prompt: prompts.length > 0 ? prompts : [''],
        seed: seedAxis,
        assets: assetsAxis,
      },
      order: 'interleave-seeds',
      presetKeys: this.selectedPresetKeys(),
    };
  }

  runPreview(): void {
    this.errorMsg.set('');
    this.api.previewBatch(this.buildMatrixPayload()).subscribe({
      next: res => this.previewResult.set({ count: res.count, warnings: res.warnings }),
      error: err => this.errorMsg.set(err?.error?.error ?? 'Preview failed'),
    });
  }

  enqueueBatch(): void {
    this.submitting.set(true);
    this.errorMsg.set('');
    this.feedback.set('');
    this.api.createBatch(this.buildMatrixPayload()).subscribe({
      next: res => {
        this.submitting.set(false);
        this.feedback.set(`Queued ${res.jobCount} jobs`);
      },
      error: err => {
        this.submitting.set(false);
        this.errorMsg.set(err?.error?.error ?? 'Batch failed');
      },
    });
  }

  enqueueSingle(): void {
    this.submitting.set(true);
    this.errorMsg.set('');
    this.feedback.set('');
    const p: Record<string, unknown> = { ...this.paramValues(), prompt: this.promptText().trim() };
    if (p['seed'] !== undefined && p['seed'] !== 'random' && !Number.isNaN(Number(p['seed']))) {
      p['seed'] = Number(p['seed']);
    }
    this.api.createJob(this.selectedTemplateId(), p, this.selectedAssets(), {
      presetKeys: this.selectedPresetKeys(),
    }).subscribe({
      next: () => {
        this.submitting.set(false);
        this.feedback.set('Queued 1 job');
      },
      error: err => {
        this.submitting.set(false);
        this.errorMsg.set(err?.error?.error ?? 'Enqueue failed');
      },
    });
  }
}
