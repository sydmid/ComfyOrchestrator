import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import {
  Asset,
  DescriptorBinding,
  FilmSequenceSummary,
  LookbookSubject,
  MaterialKit,
  OutputClip,
  PipelineDiagnosticDto,
  PipelineEdgeDto,
  PipelineNodeDto,
  PipelineNodeRunDto,
  PipelineScope,
  PipelineValidationResult,
  PromptPreset,
  ReelDraftSummary,
  SceneBoard,
  WorkflowTemplate,
} from '../../core/models';
import { PresetPickerComponent } from '../../shared/preset-picker.component';
import {
  PIPELINE_NODE_TYPES,
  detectTemplateDrift,
  getStaticNodeDefinition,
  resolveNodePorts,
} from './node-type-registry';

@Component({
  selector: 'app-node-inspector',
  standalone: true,
  imports: [FormsModule, PresetPickerComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <aside class="inspector" data-testid="node-inspector">
      @if (node(); as n) {
        <div class="insp-head">
          <div class="head-meta">
            <span class="badge accent">{{ n.type }}</span>
            <span class="muted id-label">{{ n.id }}</span>
          </div>
          <button type="button" class="btn danger sm" data-testid="inspector-delete-node" (click)="deleteNode.emit(n.id)">
            Delete
          </button>
        </div>

        <label class="field">
          <span>Node Label</span>
          <input
            type="text"
            class="input"
            [ngModel]="n.label"
            (ngModelChange)="updateLabel.emit({ nodeId: n.id, label: $event })" />
        </label>

        @if (nodeRun(); as nr) {
          <div class="run-box" [attr.data-status]="nr.status">
            <div class="run-box-head">
              <span class="badge" [class.ok]="nr.status === 'Succeeded'" [class.accent]="nr.status === 'Running' || nr.status === 'Cached'" [class.err]="nr.status === 'Failed'" [class.warn]="nr.status === 'Blocked'">
                {{ nr.status }}@if (nr.status === 'Running') { · {{ roundedPct() }}% }
              </span>
              @if (nr.status === 'Cached') {
                <span class="badge accent">⚡ Cache Hit</span>
              }
            </div>
            @if (nr.previewUrl || nr.outputClipId || nr.outputAssetId) {
              <img class="preview-img" [src]="nr.previewUrl || (nr.outputClipId ? '/api/clips/' + nr.outputClipId + '/poster' : '/api/assets/' + nr.outputAssetId + '/thumb')" alt="Node output preview" />
              <button type="button" class="btn sm" (click)="inspectNode.emit(nr)">Inspect Full-Res</button>
            }
            @if (nr.status === 'Failed') {
              <div class="diag-item err">{{ nr.errorMessage || 'Node failed.' }}</div>
              <button type="button" class="btn sm primary" (click)="resumeFrom.emit(n.id)">Fix &amp; Resume From Here</button>
            }
          </div>
        }

        @if (canBypass()) {
          <label class="check-row">
            <input
              type="checkbox"
              [ngModel]="n.bypass"
              (ngModelChange)="toggleBypass.emit(n.id)" />
            <span>Bypass / Mute node (pass-through)</span>
          </label>
        }

        @if (drift(); as d) {
          @if (d.hasNewerActive && d.latestActiveTemplate) {
            <div class="drift-box">
              <span>Newer active version <strong>v{{ d.latestActiveTemplate.version }}</strong> available for <code>{{ d.latestActiveTemplate.key }}</code>.</span>
              <button
                type="button"
                class="btn sm primary"
                data-testid="inspector-upgrade-template"
                (click)="upgradeTemplate.emit({ nodeId: n.id, template: d.latestActiveTemplate })">
                Upgrade to v{{ d.latestActiveTemplate.version }}
              </button>
            </div>
          } @else if (d.templateMissing || d.missingInputPorts.length > 0 || d.missingOutputPorts.length > 0 || d.shaChanged) {
            <div class="drift-box warn">
              @if (d.templateMissing) { <span>Referenced template is missing.</span> }
              @if (d.shaChanged) { <span>Template checksum changed since saved.</span> }
              @if (d.missingInputPorts.length > 0) { <span>Missing inputs: {{ d.missingInputPorts.join(', ') }}</span> }
              @if (d.missingOutputPorts.length > 0) { <span>Missing outputs: {{ d.missingOutputPorts.join(', ') }}</span> }
            </div>
          }
        }

        <!-- Template Run Bindings -->
        @if (n.type === types.TemplateRun && templateBindings().length > 0) {
          <div class="section">
            <div class="section-title">Template Inputs</div>
            @for (b of templateBindings(); track b.name) {
              <div class="binding-row">
                <div class="binding-head">
                  <span class="b-label">{{ b.label || b.name }}</span>
                  @if (wiredEdge(n.id, b.name); as edge) {
                    <span class="badge ok">Wired</span>
                    <button type="button" class="btn sm" (click)="disconnectInput.emit({ nodeId: n.id, portName: b.name })">
                      Unwire
                    </button>
                  } @else if (b.type === 'media') {
                    <span class="badge">Media ({{ (b.media?.accepts ?? []).join('|') }})</span>
                  }
                </div>

                @if (!wiredEdge(n.id, b.name) && b.type !== 'media') {
                  @if (b.type === 'text' || b.type === 'string') {
                    <textarea
                      class="input"
                      rows="2"
                      [ngModel]="stringParam(n, b.name)"
                      (ngModelChange)="setParam(n.id, b.name, $event)">
                    </textarea>
                    @if (presets().length > 0 && (b.name === 'prompt' || b.type === 'text')) {
                      <app-preset-picker
                        [presets]="presets()"
                        mode="compose"
                        [selectedKeys]="presetKeys()"
                        (selectedKeysChange)="onPresetKeysChange(n, b.name, $event)" />
                    }
                  } @else if (b.type === 'bool') {
                    <label class="check-row">
                      <input
                        type="checkbox"
                        [ngModel]="Boolean(n.params[b.name])"
                        (ngModelChange)="setParam(n.id, b.name, $event)" />
                      <span>Enabled</span>
                    </label>
                  } @else if (b.type === 'enum') {
                    <select
                      class="input"
                      [ngModel]="stringParam(n, b.name)"
                      (ngModelChange)="setParam(n.id, b.name, $event)">
                      @for (v of b.constraints?.values ?? []; track v) {
                        <option [value]="'' + v">{{ v }}</option>
                      }
                    </select>
                  } @else if (b.type === 'seed') {
                    <input
                      type="text"
                      class="input"
                      placeholder="random or integer seed"
                      [ngModel]="stringParam(n, b.name)"
                      (ngModelChange)="setSeedParam(n.id, b.name, $event)" />
                  } @else {
                    <input
                      type="number"
                      class="input"
                      [attr.step]="b.constraints?.step ?? (b.type === 'float' ? 0.1 : 1)"
                      [ngModel]="n.params[b.name]"
                      (ngModelChange)="setParam(n.id, b.name, $event)" />
                  }
                }
              </div>
            }
          </div>
        }

        <!-- Source Asset Picker -->
        @if (n.type === types.SourceAsset) {
          <div class="section">
            <div class="section-title">Library Asset</div>
            <input
              type="search"
              class="input"
              placeholder="Filter assets…"
              [ngModel]="mediaSearch()"
              (ngModelChange)="mediaSearch.set($event)" />
            <select
              class="input"
              [ngModel]="stringParam(n, 'assetId')"
              (ngModelChange)="onSelectAsset(n.id, $event)">
              <option value="">— Choose Asset —</option>
              @for (a of filteredAssets(); track a.id) {
                <option [value]="a.id">{{ a.originalFileName }} ({{ a.mediaType }})</option>
              }
            </select>
            @if (selectedAssetThumb(n); as url) {
              <img class="preview-img" [src]="url" alt="Selected asset preview" />
            }
          </div>
        }

        <!-- Source Clip Picker -->
        @if (n.type === types.SourceClip) {
          <div class="section">
            <div class="section-title">Output Clip</div>
            <select
              class="input"
              [ngModel]="stringParam(n, 'clipId')"
              (ngModelChange)="onSelectClip(n.id, $event)">
              <option value="">— Choose Clip —</option>
              @for (c of clips(); track c.id) {
                <option [value]="c.id">{{ c.templateKey }} · {{ c.mediaType ?? 'Video' }} ({{ c.id.slice(0, 8) }})</option>
              }
            </select>
            @if (stringParam(n, 'clipId')) {
              <img class="preview-img" [src]="'/api/clips/' + stringParam(n, 'clipId') + '/poster'" alt="Selected clip poster" />
            }
          </div>
        }

        <!-- Source Prompt / Param -->
        @if (n.type === types.SourcePrompt) {
          <label class="field">
            <span>Prompt Text</span>
            <textarea
              class="input"
              rows="4"
              [ngModel]="stringParam(n, 'text')"
              (ngModelChange)="setParam(n.id, 'text', $event)"></textarea>
          </label>
          @if (presets().length > 0) {
            <app-preset-picker
              [presets]="presets()"
              mode="compose"
              [selectedKeys]="presetKeys()"
              (selectedKeysChange)="onPresetKeysChange(n, 'text', $event)" />
          }
        }

        @if (n.type === types.SourceParam) {
          <label class="field">
            <span>Type</span>
            <select class="input" [ngModel]="stringParam(n, 'paramType') || 'Int'" (ngModelChange)="setParam(n.id, 'paramType', $event)">
              <option value="Int">Int</option>
              <option value="Float">Float</option>
              <option value="Seed">Seed</option>
              <option value="Bool">Bool</option>
              <option value="String">String</option>
            </select>
          </label>
          <label class="field">
            <span>Value</span>
            <input type="text" class="input" [ngModel]="stringParam(n, 'value')" (ngModelChange)="setParam(n.id, 'value', $event)" />
          </label>
        }

        <!-- Media / FFmpeg Ops -->
        @if (n.type === types.MediaFrameCapture) {
          <label class="field">
            <span>Timestamp (ms)</span>
            <input type="number" class="input" min="0" step="100" [ngModel]="n.params['at_ms'] ?? 0" (ngModelChange)="setParam(n.id, 'at_ms', +$event)" />
          </label>
        }

        @if (n.type === types.MediaTrim) {
          <label class="field">
            <span>Start (ms)</span>
            <input type="number" class="input" min="0" step="100" [ngModel]="n.params['start_ms'] ?? 0" (ngModelChange)="setParam(n.id, 'start_ms', +$event)" />
          </label>
          <label class="field">
            <span>End (ms)</span>
            <input type="number" class="input" min="100" step="100" [ngModel]="n.params['end_ms'] ?? 3000" (ngModelChange)="setParam(n.id, 'end_ms', +$event)" />
          </label>
        }

        <!-- Context & Sink Params (strictly domain-scoped entity pickers) -->
        @if (scope() === 'Film' && (n.type === types.ContextLookbook || n.type === types.SinkSceneTake)) {
          <label class="field">
            <span>Lookbook Subject</span>
            <select class="input" data-testid="insp-lookbook-select" [ngModel]="stringParam(n, 'lookbookSubjectId')" (ngModelChange)="setParam(n.id, 'lookbookSubjectId', $event)">
              <option value="">— None / Choose Lookbook —</option>
              @for (lb of lookbooks(); track lb.id) {
                <option [value]="lb.id">{{ lb.name }} ({{ lb.kind }})</option>
              }
            </select>
          </label>
          @if (selectedLookbookThumb(n); as lbUrl) {
            <img class="preview-img" [src]="lbUrl" alt="Lookbook reference preview" />
          }
        }
        @if (scope() === 'Film' && (n.type === types.ContextSceneBoard || n.type === types.SinkSceneTake)) {
          <label class="field">
            <span>Scene Board</span>
            <select class="input" data-testid="insp-sceneboard-select" [ngModel]="stringParam(n, 'sceneBoardId')" (ngModelChange)="setParam(n.id, 'sceneBoardId', $event)">
              <option value="">— Choose Scene Board —</option>
              @for (sb of sceneBoards(); track sb.id) {
                <option [value]="sb.id">{{ sb.sceneNumber }} · {{ sb.title }}</option>
              }
            </select>
          </label>
          <label class="field">
            <span>Shot Code</span>
            <input type="text" class="input" data-testid="insp-shotcode-input" [ngModel]="stringParam(n, 'shotCode')" (ngModelChange)="setParam(n.id, 'shotCode', $event)" />
          </label>
        }
        @if (scope() === 'Film' && n.type === types.SinkSequenceClip) {
          <label class="field">
            <span>Film Sequence</span>
            <select class="input" data-testid="insp-sequence-select" [ngModel]="stringParam(n, 'filmSequenceId')" (ngModelChange)="setParam(n.id, 'filmSequenceId', $event)">
              <option value="">— Choose Sequence —</option>
              @for (seq of filmSequences(); track seq.id) {
                <option [value]="seq.id">{{ seq.title }} ({{ seq.shotCount }} shots)</option>
              }
            </select>
          </label>
        }
        @if (scope() === 'Reels' && n.type === types.ContextMaterialKit) {
          <label class="field">
            <span>Material Kit</span>
            <select class="input" data-testid="insp-materialkit-select" [ngModel]="stringParam(n, 'materialKitId')" (ngModelChange)="setParam(n.id, 'materialKitId', $event)">
              <option value="">— Choose Material Kit —</option>
              @for (kit of materialKits(); track kit.id) {
                <option [value]="kit.id">{{ kit.nameEn }} ({{ kit.nameFa }})</option>
              }
            </select>
          </label>
          @if (selectedKitThumb(n); as kUrl) {
            <img class="preview-img" [src]="kUrl" alt="Material kit showroom preview" />
          }
        }
        @if (scope() === 'Reels' && n.type === types.SinkReelSlot) {
          <label class="field">
            <span>Reel Draft</span>
            <select class="input" data-testid="insp-reel-select" [ngModel]="stringParam(n, 'reelDraftId')" (ngModelChange)="setParam(n.id, 'reelDraftId', $event)">
              <option value="">— Choose Reel Draft —</option>
              @for (r of reelDrafts(); track r.id) {
                <option [value]="r.id">{{ r.title }} ({{ r.slotCount }} slots)</option>
              }
            </select>
          </label>
          <label class="field">
            <span>Shot Archetype</span>
            <input type="text" class="input" data-testid="insp-archetype-input" [ngModel]="stringParam(n, 'shotArchetype')" (ngModelChange)="setParam(n.id, 'shotArchetype', $event)" />
          </label>
        }

        @if (nodeDiagnostics().length > 0) {
          <div class="section">
            <div class="section-title">Diagnostics</div>
            @for (diag of nodeDiagnostics(); track diag.code + diag.message) {
              <div class="diag-item" [class.err]="diag.severity === 'error'" [class.warn]="diag.severity === 'warning'">
                <strong>{{ diag.code }}</strong>: {{ diag.message }}
              </div>
            }
          </div>
        }
      } @else {
        <div class="insp-empty">
          <div class="section-title">Pipeline Inspector</div>
          <p class="muted">Select a node on the canvas to edit its parameters, bypass toggle, or port wires.</p>

          @if (validation(); as v) {
            <div class="summary-card" [class.ok]="v.isValid" [class.err]="!v.isValid">
              <strong>{{ v.isValid ? 'Valid DAG' : 'Validation Failed' }}</strong>
              <span>{{ v.errors.length }} error(s) · {{ v.warnings.length }} warning(s)</span>
            </div>
            @for (e of v.errors; track e.code + e.message) {
              <div class="diag-item err"><strong>{{ e.code }}</strong>: {{ e.message }}</div>
            }
            @for (w of v.warnings; track w.code + w.message) {
              <div class="diag-item warn"><strong>{{ w.code }}</strong>: {{ w.message }}</div>
            }
          }
        </div>
      }
    </aside>
  `,
  styles: [`
    .inspector {
      display: flex; flex-direction: column; gap: 10px; height: 100%; overflow-y: auto;
      background: var(--surface); border-left: 1px solid var(--border); padding: 12px;
    }
    .insp-head { display: flex; align-items: center; justify-content: space-between; gap: 6px; }
    .head-meta { display: flex; flex-direction: column; gap: 2px; min-width: 0; }
    .id-label { font-size: 10.5px; font-family: monospace; overflow: hidden; text-overflow: ellipsis; }
    .field { display: flex; flex-direction: column; gap: 4px; font-size: 12px; color: var(--muted); }
    .check-row { display: flex; align-items: center; gap: 8px; font-size: 12px; color: var(--text); cursor: pointer; }
    .section { display: flex; flex-direction: column; gap: 8px; border-top: 1px solid var(--border); padding-top: 10px; }
    .section-title { font-size: 11px; font-weight: 700; color: var(--muted); text-transform: uppercase; letter-spacing: 0.04em; }
    .binding-row { display: flex; flex-direction: column; gap: 5px; }
    .binding-head { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
    .b-label { font-size: 12px; font-weight: 500; flex: 1; }
    .drift-box {
      display: flex; flex-direction: column; gap: 6px; padding: 8px; border-radius: 8px;
      font-size: 11.5px; border: 1px solid rgba(245, 158, 11, 0.5); background: rgba(245, 158, 11, 0.1);
    }
    .preview-img { width: 100%; max-height: 140px; object-fit: contain; border-radius: 6px; border: 1px solid var(--border); background: #05070a; }
    .summary-card { display: flex; flex-direction: column; gap: 2px; padding: 8px; border-radius: 8px; border: 1px solid var(--border); font-size: 12px; }
    .summary-card.ok { border-color: rgba(34, 197, 94, 0.5); color: #86efac; }
    .summary-card.err { border-color: rgba(239, 68, 68, 0.5); color: #fca5a5; }
    .diag-item { font-size: 11.5px; padding: 6px 8px; border-radius: 6px; border: 1px solid var(--border); word-break: break-word; }
    .diag-item.err { border-color: rgba(239, 68, 68, 0.45); color: #fca5a5; background: rgba(239, 68, 68, 0.08); }
    .diag-item.warn { border-color: rgba(245, 158, 11, 0.45); color: #fcd34d; background: rgba(245, 158, 11, 0.08); }
    .muted { color: var(--muted); font-size: 12px; margin: 0; }
    .insp-empty { display: flex; flex-direction: column; gap: 8px; }
    .run-box { display: flex; flex-direction: column; gap: 6px; padding: 8px; border-radius: 8px; border: 1px solid var(--border); background: var(--surface-2); }
    .run-box-head { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
  `],
})
export class NodeInspectorComponent {
  readonly types = PIPELINE_NODE_TYPES;
  readonly Boolean = Boolean;

  readonly scope = input<PipelineScope>('Generic');
  readonly node = input<PipelineNodeDto | null>(null);
  readonly edges = input<PipelineEdgeDto[]>([]);
  readonly templates = input<WorkflowTemplate[]>([]);
  readonly assets = input<Asset[]>([]);
  readonly clips = input<OutputClip[]>([]);
  readonly presets = input<PromptPreset[]>([]);
  readonly sceneBoards = input<SceneBoard[]>([]);
  readonly lookbooks = input<LookbookSubject[]>([]);
  readonly filmSequences = input<FilmSequenceSummary[]>([]);
  readonly materialKits = input<MaterialKit[]>([]);
  readonly reelDrafts = input<ReelDraftSummary[]>([]);
  readonly validation = input<PipelineValidationResult | null>(null);
  readonly nodeDiagnostics = input<PipelineDiagnosticDto[]>([]);
  readonly nodeRun = input<PipelineNodeRunDto | null>(null);

  readonly updateLabel = output<{ nodeId: string; label: string }>();
  readonly updateParam = output<{ nodeId: string; key: string; value: unknown }>();
  readonly toggleBypass = output<string>();
  readonly deleteNode = output<string>();
  readonly disconnectInput = output<{ nodeId: string; portName: string }>();
  readonly upgradeTemplate = output<{ nodeId: string; template: WorkflowTemplate }>();
  readonly inspectNode = output<PipelineNodeRunDto>();
  readonly resumeFrom = output<string>();

  readonly roundedPct = computed(() => Math.max(0, Math.min(100, Math.round(this.nodeRun()?.progressPct ?? 0))));

  readonly mediaSearch = signal('');
  readonly presetKeys = signal<string[]>([]);

  readonly canBypass = computed(() => {
    const n = this.node();
    if (!n) return false;
    return resolveNodePorts(n, this.templates(), this.assets(), this.clips()).canBypass;
  });

  readonly drift = computed(() => {
    const n = this.node();
    return n ? detectTemplateDrift(n, this.templates(), this.edges()) : null;
  });

  readonly templateBindings = computed<DescriptorBinding[]>(() => {
    const n = this.node();
    if (!n || n.type !== PIPELINE_NODE_TYPES.TemplateRun) return [];
    const tpl = this.templates().find(t => n.templateId && t.id === n.templateId);
    return tpl?.descriptor?.bindings ?? [];
  });

  readonly filteredAssets = computed(() => {
    const q = this.mediaSearch().trim().toLowerCase();
    const list = this.assets();
    if (!q) return list;
    return list.filter(a => a.originalFileName.toLowerCase().includes(q) || a.mediaType.toLowerCase().includes(q));
  });

  wiredEdge(nodeId: string, portName: string): PipelineEdgeDto | undefined {
    return this.edges().find(e => e.targetNodeId === nodeId && e.targetPort === portName);
  }

  stringParam(n: PipelineNodeDto, key: string): string {
    const val = n.params[key];
    return val === null || val === undefined ? '' : String(val);
  }

  setParam(nodeId: string, key: string, value: unknown): void {
    this.updateParam.emit({ nodeId, key, value });
  }

  setSeedParam(nodeId: string, key: string, raw: string): void {
    const trimmed = raw.trim();
    if (!trimmed || trimmed.toLowerCase() === 'random') {
      this.setParam(nodeId, key, 'random');
      return;
    }
    const parsed = Number(trimmed);
    this.setParam(nodeId, key, Number.isFinite(parsed) ? Math.trunc(parsed) : trimmed);
  }

  onSelectAsset(nodeId: string, assetId: string): void {
    const asset = this.assets().find(a => a.id === assetId);
    this.setParam(nodeId, 'assetId', assetId);
    if (asset) this.setParam(nodeId, 'mediaType', asset.mediaType);
  }

  onSelectClip(nodeId: string, clipId: string): void {
    const clip = this.clips().find(c => c.id === clipId);
    this.setParam(nodeId, 'clipId', clipId);
    if (clip?.mediaType) this.setParam(nodeId, 'mediaType', clip.mediaType);
  }

  selectedAssetThumb(n: PipelineNodeDto): string | null {
    const id = this.stringParam(n, 'assetId');
    return id ? `/api/assets/${id}/thumb` : null;
  }

  selectedLookbookThumb(n: PipelineNodeDto): string | null {
    const id = this.stringParam(n, 'lookbookSubjectId');
    const lb = this.lookbooks().find(x => x.id === id);
    return lb?.primaryReferenceThumbUrl ?? (lb?.primaryReferenceAssetId ? `/api/assets/${lb.primaryReferenceAssetId}/thumb` : null);
  }

  selectedKitThumb(n: PipelineNodeDto): string | null {
    const id = this.stringParam(n, 'materialKitId');
    if (!id) return null;
    const asset = this.assets().find(a => a.materialKitId === id && a.mediaType === 'Image');
    return asset ? (asset.thumbUrl || `/api/assets/${asset.id}/thumb`) : null;
  }

  onPresetKeysChange(node: PipelineNodeDto, paramKey: string, keys: string[]): void {
    const prev = this.presetKeys();
    const added = keys.filter(k => !prev.includes(k));
    this.presetKeys.set(keys);
    if (added.length > 0) {
      const frags = added
        .map(k => this.presets().find(p => p.key === k)?.promptFragment)
        .filter((x): x is string => Boolean(x));
      if (frags.length > 0) {
        const cur = this.stringParam(node, paramKey).trim();
        this.setParam(node.id, paramKey, cur ? `${cur}, ${frags.join(', ')}` : frags.join(', '));
      }
    }
  }

  nodeDesc(type: string): string {
    return getStaticNodeDefinition(type)?.description ?? '';
  }
}
