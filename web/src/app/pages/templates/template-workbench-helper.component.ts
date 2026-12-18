import { JsonPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, ElementRef, OnInit, ViewChild, computed, inject, input, output, signal } from '@angular/core';
import { DomSanitizer } from '@angular/platform-browser';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';
import {
  BINDING_TYPE_TEMPLATES,
  DESCRIPTOR_SCHEMA_TREE,
  EditableBinding,
  ParsedDescriptorModel,
  STARTER_DESCRIPTORS,
  SchemaFieldDoc,
  WorkflowInputInfo,
  WorkflowNodeInfo,
  WorkflowParseResult,
  highlightJsonHtml,
} from './template-workflow.utils';

@Component({
  selector: 'app-template-workbench-helper',
  standalone: true,
  imports: [JsonPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <aside class="helper-shell card" aria-label="Template Workbench Assistant">
      <div class="helper-tabs" role="tablist">
        <button
          type="button"
          role="tab"
          class="h-tab"
          [class.active]="activeTab() === 'swagger'"
          (click)="activeTab.set('swagger')">
          Swagger Reference
        </button>
        <button
          type="button"
          role="tab"
          class="h-tab"
          [class.active]="activeTab() === 'preview'"
          (click)="activeTab.set('preview')">
          Live /compose Preview
        </button>
        <button
          type="button"
          role="tab"
          class="h-tab"
          [class.active]="activeTab() === 'nodes'"
          (click)="activeTab.set('nodes')">
          Workflow Nodes
          @if (workflowParse().status === 'valid') {
            <span class="tab-count">{{ workflowParse().nodes.length }}</span>
          }
        </button>
      </div>

      <div class="helper-body">
        <!-- TAB 1: SWAGGER REFERENCE -->
        @if (activeTab() === 'swagger') {
          <div class="sw-wrap">
            <div class="sw-top-bar">
              <div class="seg-group">
                <button
                  type="button"
                  class="seg-btn"
                  [class.active]="swaggerScope() === 'full'"
                  (click)="setSwaggerScope('full')">
                  Full Template
                </button>
                <button
                  type="button"
                  class="seg-btn"
                  [class.active]="swaggerScope() === 'binding'"
                  (click)="setSwaggerScope('binding')">
                  Single Binding
                </button>
              </div>
              @if (swaggerScope() === 'full') {
                <div class="seg-group">
                  <button
                    type="button"
                    class="seg-btn"
                    [class.active]="topView() === 'example'"
                    (click)="setTopView('example')">
                    Example Value
                  </button>
                  <button
                    type="button"
                    class="seg-btn"
                    [class.active]="topView() === 'schema'"
                    (click)="setTopView('schema')">
                    Schema
                  </button>
                </div>
              }
            </div>

            @if (swaggerScope() === 'full') {
              <div class="sw-top-actions">
                @if (topView() === 'example') {
                  <button type="button" class="btn sm" (click)="copyText(exampleDescriptorJson)">Copy</button>
                  <button type="button" class="btn sm" (click)="insertFullExample.emit(exampleDescriptorJson)">
                    Insert Full Example
                  </button>
                } @else {
                  <button type="button" class="btn sm" (click)="showRawSchema.set(!showRawSchema())">
                    {{ showRawSchema() ? 'Property Tree' : 'Raw JSON Schema' }}
                  </button>
                }
              </div>

              @if (topView() === 'example') {
                <pre #examplePre class="code-surface mono" [innerHTML]="highlightedExample()"></pre>
              } @else if (showRawSchema()) {
                @if (rawSchemaLoading()) {
                  <p class="muted">Loading schema from <code>GET /api/templates/schema</code>…</p>
                } @else if (rawSchemaError()) {
                  <p class="err-txt">{{ rawSchemaError() }}</p>
                } @else {
                  <pre class="code-surface mono">{{ rawSchema() | json }}</pre>
                }
              } @else {
                <div class="schema-tree">
                  @for (field of schemaTree; track field.name) {
                    <div class="tree-item">
                      <div class="tree-head">
                        <code class="prop-key">{{ field.name }}</code>
                        @if (field.required) { <span class="req">* required</span> }
                        <span class="type-badge">{{ field.type }}</span>
                        @if (field.defaultVal) { <span class="meta-chip">default: {{ field.defaultVal }}</span> }
                        @if (field.constraints) { <span class="meta-chip">{{ field.constraints }}</span> }
                      </div>
                      <div class="tree-desc">{{ field.description }}</div>
                      @if (field.enumValues?.length) {
                        <div class="enum-chips">
                          @for (ev of field.enumValues!; track ev) {
                            <span class="enum-chip">{{ ev }}</span>
                          }
                        </div>
                      }
                      @if (field.children?.length) {
                        <details class="tree-sub" [open]="field.name === 'bindings'">
                          <summary>{{ field.name }}[] properties ({{ field.children!.length }})</summary>
                          <div class="tree-sub-list">
                            @for (ch of field.children!; track ch.name) {
                              <div class="tree-item sub">
                                <div class="tree-head">
                                  <code class="prop-key">{{ ch.name }}</code>
                                  @if (ch.required) { <span class="req">* required</span> }
                                  <span class="type-badge">{{ ch.type }}</span>
                                  @if (ch.defaultVal) { <span class="meta-chip">default: {{ ch.defaultVal }}</span> }
                                  @if (ch.constraints) { <span class="meta-chip">{{ ch.constraints }}</span> }
                                </div>
                                <div class="tree-desc">{{ ch.description }}</div>
                                @if (ch.enumValues?.length) {
                                  <div class="enum-chips">
                                    @for (ev of ch.enumValues!; track ev) {
                                      <span class="enum-chip">{{ ev }}</span>
                                    }
                                  </div>
                                }
                              </div>
                            }
                          </div>
                        </details>
                      }
                    </div>
                  }
                </div>
              }
            } @else {
              <!-- Single Binding Parameter Templates (all collapsed by default) -->
              <div class="param-acc">
                <div class="acc-list">
                  @for (bt of bindingTemplates; track bt.type) {
                    <details class="acc-item">
                      <summary class="acc-sum">
                        <span class="acc-left">
                          <span class="type-badge">{{ bt.type }}</span>
                          <span class="muted">{{ bt.summary }}</span>
                        </span>
                      </summary>
                      <div class="acc-body">
                        <div class="sw-top-bar">
                          <div class="seg-group">
                            <button
                              type="button"
                              class="seg-btn"
                              [class.active]="getBindingView(bt.type) === 'example'"
                              (click)="setBindingView(bt.type, 'example')">
                              Example Value
                            </button>
                            <button
                              type="button"
                              class="seg-btn"
                              [class.active]="getBindingView(bt.type) === 'schema'"
                              (click)="setBindingView(bt.type, 'schema')">
                              Schema
                            </button>
                          </div>
                          <button type="button" class="btn sm primary" (click)="insertBinding.emit(bt.example)">
                            + Insert Binding
                          </button>
                        </div>

                        @if (getBindingView(bt.type) === 'example') {
                          <pre class="code-surface mono" [innerHTML]="highlight(bt.example)"></pre>
                        } @else {
                          <div class="schema-tree compact">
                            @for (sf of bt.schemaFields; track sf.name) {
                              <div class="tree-item sub">
                                <div class="tree-head">
                                  <code class="prop-key">{{ sf.name }}</code>
                                  @if (sf.required) { <span class="req">* required</span> }
                                  <span class="type-badge">{{ sf.type }}</span>
                                  @if (sf.defaultVal) { <span class="meta-chip">default: {{ sf.defaultVal }}</span> }
                                  @if (sf.constraints) { <span class="meta-chip">{{ sf.constraints }}</span> }
                                </div>
                                <div class="tree-desc">{{ sf.description }}</div>
                                @if (sf.enumValues?.length) {
                                  <div class="enum-chips">
                                    @for (ev of sf.enumValues!; track ev) {
                                      <span class="enum-chip">{{ ev }}</span>
                                    }
                                  </div>
                                }
                              </div>
                            }
                          </div>
                        }
                      </div>
                    </details>
                  }
                </div>
              </div>
            }
          </div>
        }

        <!-- TAB 2: LIVE /COMPOSE PREVIEW -->
        @if (activeTab() === 'preview') {
          <div class="preview-wrap">
            @if (descriptorModel(); as dm) {
              <div class="preview-head">
                <div>
                  <strong>{{ dm.displayName || dm.key || 'Untitled Template' }}</strong>
                  <span class="badge">{{ dm.kind }}</span>
                </div>
                <span class="muted">Read-only /compose form preview</span>
              </div>

              <div class="preview-form">
                @for (b of dm.bindings; track $index) {
                  <div class="pf-field">
                    <label>
                      {{ b.label || b.name }}
                      @if (b.required) { <span class="req">*</span> }
                      @if (b.ui?.unit) { <span class="muted">({{ b.ui!.unit }})</span> }
                    </label>

                    @if (b.type === 'text') {
                      <textarea class="input pf-in" rows="2" readonly [value]="b.default ?? ''" [placeholder]="'Enter ' + (b.label || b.name)"></textarea>
                    } @else if (b.type === 'media') {
                      <div class="pf-media">
                        <span>Drop or pick {{ (b.media?.accepts ?? ['Image']).join(' / ') }} from Library</span>
                      </div>
                    } @else if (b.type === 'enum') {
                      <select class="input pf-in" disabled>
                        @for (v of b.constraints?.values ?? []; track $index) {
                          <option [selected]="v === b.default">{{ v }}</option>
                        }
                        @if (!(b.constraints?.values?.length)) {
                          <option>No enum values defined</option>
                        }
                      </select>
                    } @else if (b.type === 'bool') {
                      <div class="pf-bool">
                        <input type="checkbox" disabled [checked]="!!b.default" />
                        <span class="muted">{{ b.default ? 'Enabled' : 'Disabled' }}</span>
                      </div>
                    } @else if (b.type === 'int' || b.type === 'float') {
                      <div class="pf-num">
                        <input
                          type="range"
                          disabled
                          [min]="b.constraints?.min ?? 0"
                          [max]="b.constraints?.max ?? 100"
                          [step]="b.constraints?.step ?? (b.type === 'float' ? 0.1 : 1)"
                          [value]="b.default ?? b.constraints?.min ?? 1" />
                        <input class="input pf-in num-box" readonly [value]="b.default ?? b.constraints?.min ?? 1" />
                      </div>
                    } @else if (b.type === 'seed') {
                      <div class="pf-seed">
                        <input class="input pf-in" readonly [value]="b.default ?? 42" />
                        <span class="badge">Randomize</span>
                      </div>
                    } @else {
                      <input class="input pf-in" readonly [value]="b.default ?? ''" [placeholder]="b.name" />
                    }
                  </div>
                }
              </div>

              <div class="preview-outputs">
                <span class="muted">Outputs:</span>
                @for (o of dm.outputs; track $index) {
                  <span class="badge ok">
                    {{ o.name }} · {{ o.mediaType }}
                    @if (o.node?.id) { (#{{ o.node!.id }}) }
                  </span>
                }
              </div>
            } @else {
              <div class="empty-helper">
                <strong>No valid Descriptor yet</strong>
                <p class="muted">Paste a Descriptor JSON, click <strong>Auto-Generate Descriptor</strong>, or pick a template from the Library to see the live <code>/compose</code> form.</p>
              </div>
            }
          </div>
        }

        <!-- TAB 3: WORKFLOW NODES -->
        @if (activeTab() === 'nodes') {
          <div class="nodes-wrap">
            @if (workflowParse().status !== 'valid') {
              <div class="empty-helper">
                <strong>No API-format workflow loaded</strong>
                <p class="muted">Paste or drop a ComfyUI API-format <code>.json</code> in Step 1 to inspect its nodes and one-click bind inputs.</p>
              </div>
            } @else {
              <div class="nodes-stack">
                @for (node of workflowParse().nodes; track node.id) {
                  <div class="wn-card">
                    <div class="wn-head">
                      <span class="badge">#{{ node.id }}</span>
                      <strong>{{ node.classType }}</strong>
                      @if (node.title && node.title !== node.classType) {
                        <span class="muted">{{ node.title }}</span>
                      }
                    </div>
                    <div class="wn-inputs">
                      @for (inp of node.inputs; track inp.key) {
                        <div class="wn-row">
                          <div class="wn-info">
                            <code class="mono">{{ inp.ref }}</code>
                            <span class="muted val-prev">{{ inp.valuePreview }}</span>
                          </div>
                          @if (!inp.isLink) {
                            <div class="wn-btns">
                              <button type="button" class="btn sm" (click)="copyText(inp.ref)">Copy</button>
                              <button type="button" class="btn sm primary" (click)="bindInput.emit({ node, input: inp })">+ Bind</button>
                            </div>
                          } @else {
                            <span class="muted link-tag">node link</span>
                          }
                        </div>
                      }
                    </div>
                  </div>
                }
              </div>
            }
          </div>
        }
      </div>
    </aside>
  `,
  styles: [`
    .helper-shell {
      position: sticky; top: 14px;
      display: flex; flex-direction: column; gap: 10px;
      max-height: calc(100vh - 28px); overflow: hidden;
      background: var(--surface);
    }
    .helper-tabs {
      display: flex; gap: 4px; border-bottom: 1px solid var(--border); padding-bottom: 8px; flex-wrap: wrap;
    }
    .h-tab {
      display: inline-flex; align-items: center; gap: 6px;
      padding: 6px 10px; border-radius: 7px; border: 1px solid transparent;
      background: transparent; color: var(--muted); font-size: 12px; font-weight: 600;
    }
    .h-tab:hover { color: var(--text); background: var(--surface-2); }
    .h-tab.active {
      background: var(--surface-2); color: var(--text); border-color: var(--accent);
    }
    .tab-count {
      padding: 1px 6px; border-radius: 999px; font-size: 11px;
      background: rgba(34, 197, 94, 0.16); color: #86efac;
    }
    .helper-body { overflow: auto; flex: 1; padding-right: 2px; }

    .sw-wrap, .preview-wrap, .nodes-wrap { display: flex; flex-direction: column; gap: 10px; }
    .sw-top-bar { display: flex; justify-content: space-between; align-items: center; gap: 8px; flex-wrap: wrap; }
    .sw-top-actions { display: flex; gap: 6px; }
    .seg-group {
      display: inline-flex; background: var(--bg); border: 1px solid var(--border); border-radius: 7px; padding: 2px;
    }
    .seg-btn {
      padding: 3px 9px; border: none; border-radius: 5px; background: transparent;
      color: var(--muted); font-size: 11.5px; font-weight: 600;
    }
    .seg-btn.active { background: var(--surface-2); color: var(--text); }

    .code-surface {
      margin: 0; background: #090c12; border: 1px solid var(--border); border-radius: 8px;
      padding: 10px; overflow: auto; max-height: 240px; line-height: 1.45; color: #e2e8f0;
    }
    :host ::ng-deep .jk { color: #7dd3fc; }
    :host ::ng-deep .js { color: #86efac; }
    :host ::ng-deep .jn { color: #fbbf24; }
    :host ::ng-deep .jb { color: #c4b5fd; }
    :host ::ng-deep .jnull { color: #94a3b8; }

    .schema-tree { display: flex; flex-direction: column; gap: 6px; max-height: 280px; overflow: auto; }
    .schema-tree.compact { max-height: 200px; }
    .tree-item {
      background: var(--bg); border: 1px solid var(--border); border-radius: 7px;
      padding: 7px 9px; display: flex; flex-direction: column; gap: 3px;
    }
    .tree-item.sub { background: var(--surface); }
    .tree-head { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
    .prop-key { color: #93c5fd; font-weight: 600; font-size: 12px; }
    .req { color: #f87171; font-size: 11px; font-weight: 700; }
    .type-badge {
      padding: 1px 6px; border-radius: 4px; font-size: 11px; font-weight: 600;
      font-family: ui-monospace, SFMono-Regular, Consolas, monospace;
      background: rgba(124, 92, 255, 0.16); color: #c4b5fd; border: 1px solid rgba(124, 92, 255, 0.35);
    }
    .meta-chip {
      padding: 1px 6px; border-radius: 4px; font-size: 10.5px;
      background: var(--surface-2); color: var(--muted); border: 1px solid var(--border);
    }
    .tree-desc { font-size: 11.5px; color: var(--muted); }
    .enum-chips { display: flex; flex-wrap: wrap; gap: 4px; margin-top: 2px; }
    .enum-chip {
      padding: 1px 6px; border-radius: 4px; font-size: 10.5px;
      background: rgba(34, 211, 238, 0.1); color: #67e8f9; border: 1px solid rgba(34, 211, 238, 0.25);
    }
    .tree-sub { margin-top: 4px; summary { cursor: pointer; font-size: 11.5px; color: var(--cyan); } }
    .tree-sub-list { display: flex; flex-direction: column; gap: 5px; margin-top: 5px; padding-left: 8px; border-left: 2px solid var(--border); }

    .param-acc { display: flex; flex-direction: column; gap: 6px; margin-top: 4px; }
    .acc-title { font-size: 12px; font-weight: 600; color: var(--text); }
    .acc-list { display: flex; flex-direction: column; gap: 6px; }
    .acc-item {
      background: var(--bg); border: 1px solid var(--border); border-radius: 7px; padding: 6px 9px;
    }
    .acc-sum { cursor: pointer; list-style: none; display: flex; align-items: center; justify-content: space-between; }
    .acc-left { display: flex; align-items: center; gap: 8px; }
    .acc-body { display: flex; flex-direction: column; gap: 8px; margin-top: 8px; padding-top: 8px; border-top: 1px solid var(--border); }

    .preview-head { display: flex; justify-content: space-between; align-items: center; gap: 8px; flex-wrap: wrap; }
    .preview-head > div { display: flex; align-items: center; gap: 6px; }
    .preview-form { display: flex; flex-direction: column; gap: 9px; background: var(--bg); padding: 10px; border-radius: 8px; border: 1px solid var(--border); }
    .pf-field { display: flex; flex-direction: column; gap: 4px; }
    .pf-field label { font-size: 11.5px; font-weight: 600; color: var(--text); }
    .pf-in { padding: 5px 8px; font-size: 12px; opacity: 0.9; }
    .pf-media {
      padding: 10px; border: 1px dashed var(--border); border-radius: 7px;
      text-align: center; font-size: 11.5px; color: var(--muted); background: var(--surface);
    }
    .pf-bool, .pf-seed, .pf-num { display: flex; align-items: center; gap: 8px; }
    .pf-num input[type="range"] { flex: 1; }
    .num-box { width: 70px; }
    .preview-outputs { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }

    .nodes-stack { display: flex; flex-direction: column; gap: 8px; }
    .wn-card {
      background: var(--bg); border: 1px solid var(--border); border-radius: 8px; padding: 8px 10px;
      display: flex; flex-direction: column; gap: 6px;
    }
    .wn-head { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; font-size: 12.5px; }
    .wn-inputs { display: flex; flex-direction: column; gap: 4px; }
    .wn-row {
      display: flex; justify-content: space-between; align-items: center; gap: 8px;
      padding: 4px 6px; border-radius: 6px; background: var(--surface);
    }
    .wn-info { display: flex; align-items: center; gap: 6px; min-width: 0; overflow: hidden; }
    .val-prev { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .wn-btns { display: flex; gap: 4px; flex-shrink: 0; }
    .link-tag { font-size: 11px; flex-shrink: 0; }

    .empty-helper {
      padding: 18px; text-align: center; background: var(--bg);
      border: 1px dashed var(--border); border-radius: 8px;
      p { margin: 6px 0 0; }
    }
    .muted { color: var(--muted); font-size: 11.5px; }
    .err-txt { color: #fca5a5; font-size: 12px; }
    .mono { font-family: ui-monospace, SFMono-Regular, Consolas, monospace; font-size: 11.5px; }
  `],
})
export class TemplateWorkbenchHelperComponent implements OnInit {
  private readonly api = inject(StudioApiService);
  private readonly fb = inject(StudioFeedbackService);
  private readonly sanitizer = inject(DomSanitizer);

  readonly workflowParse = input.required<WorkflowParseResult>();
  readonly descriptorModel = input<ParsedDescriptorModel | null>(null);

  readonly insertFullExample = output<string>();
  readonly insertBinding = output<EditableBinding>();
  readonly bindInput = output<{ node: WorkflowNodeInfo; input: WorkflowInputInfo }>();

  @ViewChild('examplePre') private examplePre?: ElementRef<HTMLPreElement>;

  readonly activeTab = signal<'swagger' | 'preview' | 'nodes'>('swagger');
  readonly swaggerScope = signal<'full' | 'binding'>('full');
  readonly topView = signal<'example' | 'schema'>('example');
  readonly showRawSchema = signal(false);
  readonly bindingViews = signal<Record<string, 'example' | 'schema'>>({});

  readonly rawSchemaLoading = signal(false);
  readonly rawSchemaError = signal('');
  readonly rawSchema = signal<Record<string, unknown> | null>(null);

  readonly schemaTree: SchemaFieldDoc[] = DESCRIPTOR_SCHEMA_TREE;
  readonly bindingTemplates = BINDING_TYPE_TEMPLATES;
  readonly exampleDescriptorJson = JSON.stringify(STARTER_DESCRIPTORS[0].descriptor, null, 2);

  readonly highlightedExample = computed(() =>
    this.sanitizer.bypassSecurityTrustHtml(highlightJsonHtml(this.exampleDescriptorJson))
  );

  ngOnInit(): void {
    this.rawSchemaLoading.set(true);
    this.api.getTemplateSchema().subscribe({
      next: s => {
        this.rawSchema.set(s);
        this.rawSchemaLoading.set(false);
      },
      error: () => {
        this.rawSchemaError.set('Failed to load schema from /api/templates/schema.');
        this.rawSchemaLoading.set(false);
      },
    });
  }

  setSwaggerScope(scope: 'full' | 'binding'): void {
    this.swaggerScope.set(scope);
    if (scope === 'full' && this.topView() === 'example') {
      this.scrollExampleTop();
    }
  }

  setTopView(view: 'example' | 'schema'): void {
    this.topView.set(view);
    if (view === 'example') {
      this.scrollExampleTop();
    }
  }

  private scrollExampleTop(): void {
    queueMicrotask(() => {
      if (this.examplePre?.nativeElement) {
        this.examplePre.nativeElement.scrollTop = 0;
      }
    });
  }

  getBindingView(type: string): 'example' | 'schema' {
    return this.bindingViews()[type] ?? 'example';
  }

  setBindingView(type: string, view: 'example' | 'schema'): void {
    this.bindingViews.update(v => ({ ...v, [type]: view }));
  }

  highlight(obj: unknown) {
    return this.sanitizer.bypassSecurityTrustHtml(highlightJsonHtml(JSON.stringify(obj, null, 2)));
  }

  async copyText(text: string): Promise<void> {
    try {
      await navigator.clipboard.writeText(text);
      this.fb.ok(`Copied "${text.length > 32 ? 'JSON' : text}"`);
    } catch {
      this.fb.error('Clipboard write unavailable');
    }
  }
}
