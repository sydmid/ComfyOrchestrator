import { ChangeDetectionStrategy, Component, ElementRef, OnInit, ViewChild, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { TemplateDetail, WorkflowTemplate } from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';
import { TemplateCardComponent } from './template-card.component';
import { TemplateDiscoveryWizardComponent } from './template-discovery-wizard.component';
import { TemplateVisualBuilderComponent } from './template-visual-builder.component';
import { TemplateWorkbenchHelperComponent } from './template-workbench-helper.component';
import {
  AiPromptMode,
  buildExternalAiTemplatePrompt,
  copyTextWithFallback,
} from './template-ai-prompt.utils';
import {
  ParsedAiTemplateResponse,
  parseExternalAiResponse,
  readClipboardTextSafe,
} from './template-smart-paste.utils';
import {
  BUILTIN_TEMPLATE_LIBRARY,
  EditableBinding,
  ParsedDescriptorModel,
  STARTER_DESCRIPTORS,
  TemplateLibraryItem,
  WorkflowInputInfo,
  WorkflowNodeInfo,
  classifyValidationRule,
  createBindingForWorkflowInput,
  deleteFromLibrary,
  extractBindingNamesFromJson,
  generateDraftDescriptor,
  loadSavedLibrary,
  parseWorkflowApiJson,
  saveToLibrary,
} from './template-workflow.utils';

@Component({
  selector: 'app-templates-page',
  standalone: true,
  imports: [
    FormsModule,
    TemplateCardComponent,
    TemplateDiscoveryWizardComponent,
    TemplateVisualBuilderComponent,
    TemplateWorkbenchHelperComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="tpl-shell">
      <!-- INSTALLED TEMPLATES (FULL-WIDTH TOP) -->
      @if (templates().length > 0) {
        <section class="installed-section">
          <div class="sec-bar">
            <h2>Installed Templates ({{ templates().length }})</h2>
            <button type="button" class="btn sm primary" data-testid="tpl-discover-btn" (click)="discoveryOpen.set(true)">
              ⚡ Discover from ComfyUI
            </button>
          </div>
          <div class="installed-grid">
            @for (t of templates(); track t.id) {
              <app-template-card
                [template]="t"
                [initialSmokeJobId]="smokeJobsByTemplate()[t.id] || null"
                (toggleActive)="toggleActive($event)"
                (loadIntoImporter)="loadFromDetail($event)" />
            }
          </div>
        </section>
      } @else if (loaded()) {
        <div class="empty-strip">
          <span class="badge accent">Ready</span>
          <span>No templates installed yet — import a template below or discover models from your connected server.</span>
          <button type="button" class="btn sm primary" data-testid="tpl-discover-btn" (click)="discoveryOpen.set(true)">
            ⚡ Discover from ComfyUI
          </button>
        </div>
      }

      <!-- TEMPLATE LIBRARY SHELF (VISIBLE BY DEFAULT WHEN EMPTY, COLLAPSIBLE WHEN TEMPLATES EXIST) -->
      <section class="card lib-shelf">
        <div class="lib-head">
          <div class="lib-title-group">
            <strong>Template Library</strong>
            <div class="seg-group">
              <button
                type="button"
                class="seg-btn"
                [class.active]="libraryFilter() === 'builtin'"
                (click)="setLibraryTab('builtin')">
                Presets
              </button>
              <button
                type="button"
                class="seg-btn"
                [class.active]="libraryFilter() === 'saved'"
                (click)="setLibraryTab('saved')">
                Saved ({{ savedLibrary().length }})
              </button>
              <button
                type="button"
                class="seg-btn"
                [class.active]="libraryFilter() === 'installed'"
                (click)="setLibraryTab('installed')">
                Installed ({{ templates().length }})
              </button>
            </div>
          </div>
          <button type="button" class="btn sm" (click)="libraryOpen.set(!libraryOpen())">
            {{ libraryOpen() ? 'Collapse' : 'Expand Library' }}
          </button>
        </div>

        @if (libraryOpen()) {
          <div class="lib-grid">
            @if (libraryFilter() === 'builtin' || libraryFilter() === 'saved') {
              @for (item of activeLocalLibrary(); track item.id) {
                <div class="lib-card">
                  <div class="lib-card-top">
                    <strong>{{ item.title }}</strong>
                    <span class="badge kind-badge">{{ item.kind.toUpperCase() }}</span>
                  </div>
                  <div class="chip-row">
                    @for (p of bindingChips(item.descriptorJson); track p) {
                      <span class="param-chip">{{ p }}</span>
                    }
                  </div>
                  <div class="lib-card-actions">
                    <button type="button" class="btn sm primary" (click)="insertLibraryItem(item, true)">Use Template</button>
                    <button type="button" class="btn sm" (click)="insertLibraryItem(item, false)">Descriptor Only</button>
                    @if (item.source === 'saved') {
                      <button type="button" class="btn sm danger" (click)="removeSavedItem(item.id)">Delete</button>
                    }
                  </div>
                </div>
              } @empty {
                <div class="lib-empty muted">No saved templates yet. Use "Save to Library" in the workbench below to bookmark one.</div>
              }
            } @else {
              @for (t of templates(); track t.id) {
                <div class="lib-card">
                  <div class="lib-card-top">
                    <strong>{{ t.displayName }}</strong>
                    <span class="badge kind-badge">{{ t.kind.toUpperCase() }}</span>
                  </div>
                  <div class="chip-row">
                    @for (b of t.descriptor.bindings.slice(0, 5); track b.name) {
                      <span class="param-chip">{{ b.name }}</span>
                    }
                  </div>
                  <div class="lib-card-actions">
                    <button type="button" class="btn sm primary" (click)="insertInstalledTemplate(t, true)">Use Template</button>
                    <button type="button" class="btn sm" (click)="insertInstalledTemplate(t, false)">Descriptor Only</button>
                  </div>
                </div>
              } @empty {
                <div class="lib-empty muted">No installed templates yet.</div>
              }
            }
          </div>
        }
      </section>

      <!-- IMPORTER WORKBENCH (60% LEFT / 40% RIGHT) -->
      <section class="workbench-wrap">
        <!-- Slim 1-line 3-Step Progress Bar -->
        <header class="wb-header card">
          <h2>Import &amp; Bind Template</h2>
          <div class="wb-header-right">
            <div class="step-strip" aria-label="Import progress">
              <span class="step-pill" [class.ok]="step1State() === 'valid'" [class.err]="step1State() === 'error'">
                1. Workflow JSON
              </span>
              <span class="step-sep">→</span>
              <span class="step-pill" [class.ok]="step2State() === 'ready'" [class.err]="step2State() === 'error'">
                2. Map Parameters
              </span>
              <span class="step-sep">→</span>
              <span class="step-pill" [class.ok]="step3State() === 'valid'" [class.err]="step3State() === 'error'">
                3. Validate &amp; Activate
              </span>
            </div>
            <button
              type="button"
              class="btn sm"
              [disabled]="aiPromptLoading()"
              (click)="copyAiPrompt()"
              title="Tip: paste a ComfyUI API workflow in Step 1 first to copy a mapping prompt against your exact node IDs">
              {{ aiPromptLoading() ? 'Loading Schema…' : 'Copy AI Prompt' }}
            </button>
            <button
              type="button"
              class="btn sm"
              (click)="smartPaste()"
              title="Paste a full external AI Markdown response to auto-fill Workflow, Descriptor, and Version Notes">
              Smart Paste
            </button>
          </div>
        </header>

        @if (aiPromptNotice() || aiPromptError()) {
          <div class="ai-notice" [class.err]="!!aiPromptError()">
            @if (aiPromptError()) {
              <span>{{ aiPromptError() }}</span>
            } @else {
              <span>{{ aiPromptNotice() }}</span>
              @if (aiModalText()) {
                <button type="button" class="link-btn" (click)="openAiModal()">Preview / Edit</button>
              }
            }
          </div>
        }
        @if (smartPasteWarnings().length > 0) {
          <div class="callout warn">
            <strong>Smart Paste warnings:</strong> {{ smartPasteWarnings().join(' · ') }}
          </div>
        }

        <div class="wb-split">
          <!-- LEFT COLUMN (60%) -->
          <div class="wb-left card">
            <!-- Section 1: ComfyUI Workflow -->
            <div class="wb-sec">
              <div class="drop-header" (dragover)="$event.preventDefault()" (drop)="onDropJson($event, 'workflow')">
                <div class="drop-copy">
                  <label for="wf-json">1. ComfyUI Workflow (API Format)</label>
                  <span class="muted hint" title="In ComfyUI: Settings → Enable Dev Mode → Save (API Format)">
                    Drop ComfyUI API <code>.json</code> here or browse · <em>Dev Mode → Save (API Format)</em>
                  </span>
                </div>
                <label class="btn sm">
                  Browse .json
                  <input type="file" hidden accept=".json,application/json" data-testid="wf-file-input" (change)="onFileJson($event, 'workflow')" />
                </label>
              </div>

              <textarea
                id="wf-json"
                class="input mono"
                rows="7"
                placeholder='Paste ComfyUI API-format JSON (e.g. { "1": { "class_type": "CLIPTextEncode", "inputs": { ... } } })'
                [ngModel]="workflowJson()"
                (ngModelChange)="workflowJson.set($event)"
                data-testid="tpl-workflow-input"></textarea>

              @if (workflowParse().status === 'ui_format') {
                <div class="callout warn">
                  <strong>UI Format Detected:</strong> {{ workflowParse().error }}
                </div>
              } @else if (workflowParse().status === 'invalid_json' || workflowParse().status === 'invalid_api_format') {
                <div class="callout err">{{ workflowParse().error }}</div>
              } @else if (workflowParse().status === 'valid') {
                <div class="wf-ready-bar">
                  <span class="badge ok">✓ Valid API JSON · {{ workflowParse().nodes.length }} nodes found</span>
                  <button type="button" class="btn sm primary" (click)="generateDraft()">
                    Auto-Generate Descriptor
                  </button>
                </div>
              }
            </div>

            <!-- Section 2: Parameter Bindings -->
            <div class="wb-sec">
              <div class="sec-row">
                <div class="sec-title-left">
                  <label for="desc-json">2. Parameter Bindings (Descriptor)</label>
                  <div class="seg-group">
                    <button
                      type="button"
                      class="seg-btn"
                      [class.active]="editorMode() === 'raw'"
                      (click)="editorMode.set('raw')">
                      Raw JSON
                    </button>
                    <button
                      type="button"
                      class="seg-btn"
                      [class.active]="editorMode() === 'visual'"
                      (click)="switchToVisual()">
                      Visual Builder
                    </button>
                  </div>
                </div>
                <label class="btn sm" (dragover)="$event.preventDefault()" (drop)="onDropJson($event, 'descriptor')">
                  Drop / Load .json
                  <input type="file" hidden accept=".json,application/json" data-testid="desc-file-input" (change)="onFileJson($event, 'descriptor')" />
                </label>
              </div>

              @if (visualSwitchError()) {
                <div class="callout err">{{ visualSwitchError() }}</div>
              }

              @if (editorMode() === 'raw') {
                <textarea
                  id="desc-json"
                  class="input mono"
                  rows="9"
                  placeholder='Paste Descriptor JSON, generate from your workflow, or click Copy AI Prompt above to create one externally'
                  [ngModel]="descriptorJson()"
                  (ngModelChange)="onRawDescriptorChange($event)"
                  data-testid="tpl-descriptor-input"></textarea>
                <span class="muted">Paste Descriptor JSON, generate from your workflow, or click Copy AI Prompt above to create one externally.</span>
              } @else if (visualModel(); as vm) {
                <app-template-visual-builder
                  [model]="vm"
                  [bindableRefs]="workflowParse().allBindableRefs"
                  [workflowNodes]="workflowParse().nodes"
                  (modelChange)="onVisualModelChange($event)" />
              }
            </div>

            <!-- Section 3: Smart Action Bar -->
            <div class="wb-sec action-sec">
              <input
                id="tpl-notes"
                class="input notes-in"
                [ngModel]="notes()"
                (ngModelChange)="notes.set($event)"
                placeholder="Optional version notes (e.g. Turbo 8-step profile)"
                aria-label="Version Notes" />

              <div class="action-bar">
                <button
                  type="button"
                  class="btn"
                  [class.primary]="isReadyToImport()"
                  data-testid="tpl-import-btn"
                  (click)="importTpl()">
                  Import &amp; Activate
                </button>
                <button type="button" class="btn" (click)="validate()">Validate</button>
                <button
                  type="button"
                  class="btn"
                  [disabled]="!workflowJson().trim() || !descriptorJson().trim()"
                  (click)="saveCurrentToLibrary()">
                  Save to Library
                </button>
                @if (!workflowJson().trim() && !descriptorJson().trim()) {
                  <span class="muted">Paste a workflow or pick a template above to begin</span>
                }
              </div>

              @if (validationSummary() || validationErrors().length > 0 || validationWarnings().length > 0) {
                <div class="val-panel" data-testid="tpl-validation-msg">
                  @if (validationSummary()) {
                    <div class="val-summary" [class.ok]="validationOk()" [class.err]="!validationOk()">
                      {{ validationSummary() }}
                    </div>
                  }
                  @if (validationErrors().length > 0) {
                    <ul class="val-list">
                      @for (e of validationErrors(); track $index) {
                        <li>
                          <span class="badge err">{{ e.badge }}</span>
                          <span>{{ e.text }}</span>
                        </li>
                      }
                    </ul>
                  }
                  @if (validationWarnings().length > 0) {
                    <div class="callout warn">
                      <strong>Warnings:</strong> {{ validationWarnings().join(' · ') }}
                    </div>
                  }
                </div>
              }
            </div>
          </div>

          <!-- RIGHT COLUMN (40%) -->
          <div class="wb-right">
            <app-template-workbench-helper
              [workflowParse]="workflowParse()"
              [descriptorModel]="visualModel()"
              (insertFullExample)="applyExampleDescriptor($event)"
              (insertBinding)="appendBindingTemplate($event)"
              (bindInput)="bindWorkflowInput($event)" />
          </div>
        </div>
      </section>

      @if (aiModalOpen()) {
        <div class="ai-modal-backdrop" (click)="aiModalOpen.set(false)" role="dialog" aria-modal="true" aria-label="External AI Template Prompt">
          <div class="ai-modal card" (click)="$event.stopPropagation()">
            <div class="ai-modal-head">
              <div>
                <strong>External AI Template Prompt</strong>
                <div class="seg-group" style="margin-left: 10px;">
                  <button
                    type="button"
                    class="seg-btn"
                    [class.active]="aiModalMode() === 'scratch'"
                    (click)="switchAiModalMode('scratch')">
                    From Scratch
                  </button>
                  <button
                    type="button"
                    class="seg-btn"
                    [class.active]="aiModalMode() === 'map'"
                    (click)="switchAiModalMode('map')">
                    Map Current Workflow
                  </button>
                </div>
              </div>
              <div class="ai-modal-actions">
                <button type="button" class="btn sm primary" (click)="copyAiModalText()">Copy</button>
                <button type="button" class="btn sm" (click)="aiModalOpen.set(false)">Close</button>
              </div>
            </div>
            <textarea
              class="input mono ai-modal-ta"
              rows="20"
              [ngModel]="aiModalText()"
              (ngModelChange)="aiModalText.set($event)"
              aria-label="Generated AI Prompt Markdown"></textarea>
          </div>
        </div>
      }

      @if (smartPasteModalOpen()) {
        <div class="ai-modal-backdrop" (click)="smartPasteModalOpen.set(false)" role="dialog" aria-modal="true" aria-label="Smart Paste AI Response">
          <div class="ai-modal card" (click)="$event.stopPropagation()">
            <div class="ai-modal-head">
              <div>
                <strong>Smart Paste AI Response</strong>
                <div class="sp-badges">
                  <span class="badge" [class.ok]="smartPastePreview().detected.workflow">
                    {{ smartPastePreview().detected.workflow ? '✓ Workflow' : 'Workflow' }}
                  </span>
                  <span class="badge" [class.ok]="smartPastePreview().detected.descriptor">
                    {{ smartPastePreview().detected.descriptor ? '✓ Descriptor' : 'Descriptor' }}
                  </span>
                  <span class="badge" [class.ok]="smartPastePreview().detected.notes">
                    {{ smartPastePreview().detected.notes ? '✓ Version Notes' : 'Version Notes' }}
                  </span>
                </div>
              </div>
              <div class="ai-modal-actions">
                <button
                  type="button"
                  class="btn sm primary"
                  [disabled]="!smartPastePreview().detected.workflow && !smartPastePreview().detected.descriptor"
                  (click)="applySmartPasteFromModal()">
                  Extract &amp; Fill
                </button>
                <button type="button" class="btn sm" (click)="smartPasteModalOpen.set(false)">Close</button>
              </div>
            </div>
            <textarea
              #smartPasteTa
              class="input mono ai-modal-ta"
              rows="16"
              placeholder="Paste the external AI's full Markdown response here (Workflow API JSON, Descriptor JSON, Version Notes)..."
              [ngModel]="smartPasteText()"
              (ngModelChange)="smartPasteText.set($event)"
              aria-label="External AI Markdown Response"></textarea>
            @if (smartPastePreview().warnings.length > 0) {
              <div class="callout warn">{{ smartPastePreview().warnings.join(' · ') }}</div>
            }
          </div>
        </div>
      }
      <app-template-discovery-wizard
        [open]="discoveryOpen()"
        (closed)="discoveryOpen.set(false)"
        (draftGenerated)="onDiscoveredDraft($event)"
        (templateImported)="onDiscoveredImported($event)" />
    </div>
  `,
  styles: [`
    .tpl-shell { max-width: 1440px; margin: 0 auto; display: flex; flex-direction: column; gap: 14px; }
    h2 { margin: 0; font-size: 16px; }
    .muted { color: var(--muted); font-size: 12px; }
    .mono { font-family: ui-monospace, SFMono-Regular, Consolas, monospace; font-size: 12px; }

    /* Installed Templates (Full-Width) */
    .installed-section { display: flex; flex-direction: column; gap: 10px; }
    .sec-bar { display: flex; justify-content: space-between; align-items: center; }
    .installed-grid {
      display: grid; grid-template-columns: repeat(auto-fill, minmax(400px, 1fr)); gap: 12px; align-items: start;
    }
    @media (max-width: 520px) { .installed-grid { grid-template-columns: 1fr; } }
    .empty-strip {
      display: flex; align-items: center; gap: 10px; padding: 8px 12px;
      border-radius: 8px; background: var(--surface); border: 1px solid var(--border); font-size: 12.5px;
    }

    /* Template Library Shelf */
    .lib-shelf { display: flex; flex-direction: column; gap: 10px; padding: 10px 14px; }
    .lib-head { display: flex; justify-content: space-between; align-items: center; gap: 10px; flex-wrap: wrap; }
    .lib-title-group { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; }
    .lib-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(260px, 1fr)); gap: 10px; }
    .lib-card {
      background: var(--bg); border: 1px solid var(--border); border-radius: 8px; padding: 10px;
      display: flex; flex-direction: column; gap: 8px; justify-content: space-between;
    }
    .lib-card-top { display: flex; justify-content: space-between; align-items: center; gap: 6px; font-size: 13px; }
    .kind-badge { font-size: 10px; letter-spacing: 0.04em; }
    .chip-row { display: flex; flex-wrap: wrap; gap: 4px; }
    .param-chip {
      padding: 1px 6px; border-radius: 4px; font-size: 11px;
      font-family: ui-monospace, SFMono-Regular, Consolas, monospace;
      background: var(--surface-2); color: var(--muted); border: 1px solid var(--border);
    }
    .lib-card-actions { display: flex; gap: 6px; flex-wrap: wrap; }
    .lib-empty { padding: 10px; }

    /* Workbench Header & Progress Bar */
    .workbench-wrap { display: flex; flex-direction: column; gap: 12px; }
    .wb-header {
      display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap;
      padding: 10px 14px;
    }
    .wb-header-right { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; }
    .ai-notice {
      display: flex; align-items: center; gap: 10px; padding: 7px 12px; border-radius: 8px;
      background: rgba(34, 197, 94, 0.08); border: 1px solid rgba(34, 197, 94, 0.4); color: #86efac; font-size: 12px;
    }
    .ai-notice.err {
      background: rgba(239, 68, 68, 0.08); border-color: rgba(239, 68, 68, 0.45); color: #fca5a5;
    }
    .link-btn {
      background: none; border: none; padding: 0; color: var(--cyan); font-size: 12px;
      font-weight: 600; text-decoration: underline; cursor: pointer;
    }
    .ai-modal-backdrop {
      position: fixed; inset: 0; z-index: 130; background: rgba(0, 0, 0, 0.7);
      display: grid; place-items: center; padding: 16px;
    }
    .ai-modal { width: min(860px, 100%); display: flex; flex-direction: column; gap: 10px; }
    .ai-modal-head { display: flex; justify-content: space-between; align-items: center; gap: 10px; flex-wrap: wrap; }
    .ai-modal-head > div { display: flex; align-items: center; flex-wrap: wrap; gap: 6px; }
    .ai-modal-actions { display: flex; gap: 6px; }
    .ai-modal-ta { min-height: 360px; resize: vertical; }
    .sp-badges { display: inline-flex; gap: 5px; margin-left: 8px; flex-wrap: wrap; }
    .step-strip { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; font-size: 12px; }
    .step-pill {
      padding: 3px 9px; border-radius: 999px; border: 1px solid var(--border);
      background: var(--bg); color: var(--muted); font-weight: 600;
    }
    .step-pill.ok { border-color: rgba(34, 197, 94, 0.45); color: #86efac; background: rgba(34, 197, 94, 0.08); }
    .step-pill.err { border-color: rgba(239, 68, 68, 0.45); color: #fca5a5; background: rgba(239, 68, 68, 0.08); }
    .step-sep { color: var(--muted); }

    /* 60 / 40 Split */
    .wb-split { display: grid; grid-template-columns: minmax(0, 3fr) minmax(0, 2fr); gap: 14px; align-items: start; }
    @media (max-width: 1080px) { .wb-split { grid-template-columns: 1fr; } }
    .wb-left { display: flex; flex-direction: column; gap: 14px; }
    .wb-sec { display: flex; flex-direction: column; gap: 8px; }

    .drop-header {
      display: flex; justify-content: space-between; align-items: center; gap: 10px; flex-wrap: wrap;
      padding: 8px 10px; border: 1px dashed var(--border); border-radius: 8px; background: var(--bg);
    }
    .drop-copy { display: flex; flex-direction: column; gap: 2px; }
    .drop-copy label, .sec-title-left label { font-size: 12.5px; font-weight: 600; color: var(--text); }
    .hint { font-size: 11.5px; }

    .wf-ready-bar {
      display: flex; justify-content: space-between; align-items: center; gap: 8px; flex-wrap: wrap;
    }
    .sec-row { display: flex; justify-content: space-between; align-items: center; gap: 8px; flex-wrap: wrap; }
    .sec-title-left { display: flex; align-items: center; gap: 10px; flex-wrap: wrap; }
    .seg-group {
      display: inline-flex; background: var(--bg); border: 1px solid var(--border); border-radius: 7px; padding: 2px;
    }
    .seg-btn {
      padding: 3px 9px; border: none; border-radius: 5px; background: transparent;
      color: var(--muted); font-size: 11.5px; font-weight: 600;
    }
    .seg-btn.active { background: var(--surface-2); color: var(--text); }

    .callout {
      padding: 8px 10px; border-radius: 7px; font-size: 12px; border: 1px solid var(--border);
    }
    .callout.warn { border-color: rgba(245, 158, 11, 0.45); background: rgba(245, 158, 11, 0.08); color: #fcd34d; }
    .callout.err { border-color: rgba(239, 68, 68, 0.45); background: rgba(239, 68, 68, 0.08); color: #fca5a5; }

    .action-sec { border-top: 1px solid var(--border); padding-top: 12px; }
    .notes-in { font-size: 12.5px; }
    .action-bar { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }

    .val-panel {
      padding: 10px; border-radius: 8px; background: var(--bg); border: 1px solid var(--border);
      display: flex; flex-direction: column; gap: 8px; font-size: 12px;
    }
    .val-summary.ok { color: #86efac; font-weight: 600; }
    .val-summary.err { color: #fca5a5; font-weight: 600; }
    .val-list { margin: 0; padding: 0; list-style: none; display: flex; flex-direction: column; gap: 6px; }
    .val-list li { display: flex; align-items: flex-start; gap: 6px; }
  `],
})
export class TemplatesPage implements OnInit {
  private readonly api = inject(StudioApiService);
  private readonly fb = inject(StudioFeedbackService);

  readonly templates = signal<WorkflowTemplate[]>([]);
  readonly loaded = signal(false);
  readonly discoveryOpen = signal(false);
  readonly smokeJobsByTemplate = signal<Record<string, string>>({});

  readonly libraryOpen = signal(true);
  readonly libraryFilter = signal<'builtin' | 'saved' | 'installed'>('builtin');
  readonly savedLibrary = signal<TemplateLibraryItem[]>(loadSavedLibrary());
  private initialLibraryAutoSet = false;

  readonly activeLocalLibrary = computed(() =>
    this.libraryFilter() === 'saved' ? this.savedLibrary() : BUILTIN_TEMPLATE_LIBRARY
  );

  readonly workflowJson = signal('');
  readonly descriptorJson = signal('');
  readonly notes = signal('');

  readonly editorMode = signal<'raw' | 'visual'>('raw');
  readonly visualSwitchError = signal('');

  readonly validationStatus = signal<'idle' | 'valid' | 'invalid'>('idle');
  readonly validationOk = signal(true);
  readonly validationSummary = signal('');
  readonly validationErrors = signal<{ badge: string; text: string }[]>([]);
  readonly validationWarnings = signal<string[]>([]);

  @ViewChild('smartPasteTa') private smartPasteTa?: ElementRef<HTMLTextAreaElement>;

  private readonly cachedSchema = signal<Record<string, unknown> | null>(null);
  readonly aiPromptLoading = signal(false);
  readonly aiPromptNotice = signal('');
  readonly aiPromptError = signal('');
  readonly aiModalOpen = signal(false);
  readonly aiModalMode = signal<AiPromptMode>('scratch');
  readonly aiModalText = signal('');

  readonly smartPasteModalOpen = signal(false);
  readonly smartPasteText = signal('');
  readonly smartPasteWarnings = signal<string[]>([]);
  readonly smartPastePreview = computed(() => parseExternalAiResponse(this.smartPasteText()));

  readonly workflowParse = computed(() => parseWorkflowApiJson(this.workflowJson()));

  readonly visualModel = computed<ParsedDescriptorModel | null>(() => {
    try {
      const parsed = JSON.parse(this.descriptorJson()) as Partial<ParsedDescriptorModel>;
      if (!parsed || typeof parsed !== 'object' || !Array.isArray(parsed.bindings) || !Array.isArray(parsed.outputs)) {
        return null;
      }
      return parsed as ParsedDescriptorModel;
    } catch {
      return null;
    }
  });

  readonly step1State = computed<'empty' | 'error' | 'valid'>(() => {
    const s = this.workflowParse().status;
    if (s === 'empty') return 'empty';
    return s === 'valid' ? 'valid' : 'error';
  });

  readonly step2State = computed<'empty' | 'error' | 'ready'>(() => {
    if (!this.descriptorJson().trim()) return 'empty';
    return this.visualModel() ? 'ready' : 'error';
  });

  readonly step3State = computed<'idle' | 'valid' | 'error'>(() => {
    if (this.validationStatus() === 'valid') return 'valid';
    if (this.validationStatus() === 'invalid') return 'error';
    return 'idle';
  });

  readonly isReadyToImport = computed(() =>
    this.step1State() === 'valid' && this.step2State() === 'ready'
  );

  ngOnInit(): void {
    this.load();
    this.api.getTemplateSchema().subscribe({
      next: s => this.cachedSchema.set(s),
      error: () => { /* will retry on Copy AI Prompt click */ },
    });
  }

  copyAiPrompt(): void {
    this.aiPromptError.set('');
    const existing = this.cachedSchema();
    if (existing) {
      void this.buildAndCopyAiPrompt(existing);
      return;
    }
    this.aiPromptLoading.set(true);
    this.api.getTemplateSchema().subscribe({
      next: s => {
        this.cachedSchema.set(s);
        this.aiPromptLoading.set(false);
        void this.buildAndCopyAiPrompt(s);
      },
      error: err => {
        this.aiPromptLoading.set(false);
        this.aiPromptError.set(this.fb.extractError(err, 'Failed to fetch live schema from /api/templates/schema.'));
      },
    });
  }

  private async buildAndCopyAiPrompt(schema: Record<string, unknown>): Promise<void> {
    const built = buildExternalAiTemplatePrompt({
      schema,
      workflowJson: this.workflowJson(),
      descriptorJson: this.descriptorJson(),
    });
    this.aiModalMode.set(built.mode);
    this.aiModalText.set(built.prompt);
    const copied = await copyTextWithFallback(built.prompt);
    const label = built.mode === 'map' ? 'Map Current Workflow' : 'Create from Scratch';
    if (copied) {
      this.aiPromptNotice.set(`Copied AI prompt (${label})`);
    } else {
      this.aiPromptNotice.set(`AI prompt ready (${label})`);
      this.aiModalOpen.set(true);
    }
  }

  onDiscoveredDraft(draft: { workflowJson: string; descriptorJson: string; notes: string }): void {
    this.workflowJson.set(draft.workflowJson);
    this.onRawDescriptorChange(draft.descriptorJson);
    this.notes.set(draft.notes);
    this.fb.ok('Loaded discovered workflow & descriptor into workbench');
  }

  onDiscoveredImported(ev: { template: WorkflowTemplate; smokeJobId?: string }): void {
    if (ev.smokeJobId) {
      this.smokeJobsByTemplate.update(m => ({ ...m, [ev.template.id]: ev.smokeJobId! }));
    }
    this.load();
  }

  openAiModal(): void {
    const schema = this.cachedSchema();
    if (schema && !this.aiModalText()) {
      const built = buildExternalAiTemplatePrompt({
        schema,
        workflowJson: this.workflowJson(),
        descriptorJson: this.descriptorJson(),
      });
      this.aiModalMode.set(built.mode);
      this.aiModalText.set(built.prompt);
    }
    this.aiModalOpen.set(true);
  }

  switchAiModalMode(mode: AiPromptMode): void {
    this.aiModalMode.set(mode);
    const schema = this.cachedSchema();
    if (!schema) return;
    const built = buildExternalAiTemplatePrompt({
      schema,
      workflowJson: this.workflowJson(),
      descriptorJson: this.descriptorJson(),
      modeOverride: mode,
    });
    this.aiModalText.set(built.prompt);
  }

  async copyAiModalText(): Promise<void> {
    const ok = await copyTextWithFallback(this.aiModalText());
    if (ok) this.fb.ok('Copied AI prompt to clipboard');
    else this.fb.error('Clipboard copy unavailable; select and copy from the box');
  }

  async smartPaste(): Promise<void> {
    this.aiPromptError.set('');
    const clip = await readClipboardTextSafe();
    if (clip.ok && clip.text.trim()) {
      const parsed = parseExternalAiResponse(clip.text);
      if (parsed.detected.workflow || parsed.detected.descriptor) {
        this.applyParsedAiResponse(parsed);
        return;
      }
      this.smartPasteText.set(clip.text);
    } else {
      this.smartPasteText.set('');
    }
    this.openSmartPasteModal();
  }

  applySmartPasteFromModal(): void {
    const parsed = this.smartPastePreview();
    if (!parsed.detected.workflow && !parsed.detected.descriptor) return;
    this.applyParsedAiResponse(parsed);
    this.smartPasteModalOpen.set(false);
  }

  private openSmartPasteModal(): void {
    this.smartPasteModalOpen.set(true);
    queueMicrotask(() => this.smartPasteTa?.nativeElement.focus());
  }

  private applyParsedAiResponse(parsed: ParsedAiTemplateResponse): void {
    const filled: string[] = [];
    if (parsed.workflowJson) {
      this.workflowJson.set(parsed.workflowJson);
      filled.push('Workflow');
    }
    if (parsed.descriptorJson) {
      this.onRawDescriptorChange(parsed.descriptorJson);
      filled.push('Descriptor');
    }
    if (parsed.notes) {
      this.notes.set(parsed.notes);
      filled.push('Version Notes');
    }
    this.smartPasteWarnings.set(parsed.warnings);
    this.resetValidation();

    const keptWorkflow = !parsed.workflowJson && !!this.workflowJson().trim();
    const listText =
      filled.length === 1
        ? filled[0]
        : `${filled.slice(0, -1).join(', ')}, and ${filled[filled.length - 1]}`;
    this.aiPromptNotice.set(
      `Smart Paste filled ${listText}${keptWorkflow ? ' (kept existing Workflow)' : ''}`
    );
  }

  setLibraryTab(tab: 'builtin' | 'saved' | 'installed'): void {
    this.libraryFilter.set(tab);
    this.libraryOpen.set(true);
  }

  bindingChips(descriptorJson: string): string[] {
    return extractBindingNamesFromJson(descriptorJson).slice(0, 5);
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
      else this.onRawDescriptorChange(text);
      this.fb.ok(`Loaded ${file.name}`);
    } catch {
      this.fb.error(`Failed to read ${file.name}`);
    }
  }

  load(): void {
    this.api.getTemplates(false, true).subscribe({
      next: list => {
        this.templates.set(list);
        this.loaded.set(true);
        if (!this.initialLibraryAutoSet) {
          this.initialLibraryAutoSet = true;
          if (list.length > 0) this.libraryOpen.set(false);
        }
      },
      error: err => {
        this.loaded.set(true);
        this.fb.error(this.fb.extractError(err, 'Failed to load templates'));
      },
    });
  }

  generateDraft(): void {
    const parse = this.workflowParse();
    if (parse.status !== 'valid') return;
    const draft = generateDraftDescriptor(parse.nodes);
    this.descriptorJson.set(JSON.stringify(draft, null, 2));
    this.visualSwitchError.set('');
    this.resetValidation();
    this.fb.ok('Generated draft descriptor from workflow nodes');
  }

  switchToVisual(): void {
    const model = this.visualModel();
    if (!model) {
      this.visualSwitchError.set('Fix Raw JSON syntax (with bindings & outputs arrays) before switching to Visual Builder.');
      return;
    }
    this.visualSwitchError.set('');
    this.editorMode.set('visual');
  }

  onRawDescriptorChange(text: string): void {
    this.descriptorJson.set(text);
    this.visualSwitchError.set('');
  }

  onVisualModelChange(model: ParsedDescriptorModel): void {
    this.descriptorJson.set(JSON.stringify(model, null, 2));
    this.resetValidation();
  }

  loadFromDetail(detail: TemplateDetail): void {
    if (detail.workflow) {
      this.workflowJson.set(JSON.stringify(detail.workflow, null, 2));
    }
    if (detail.descriptor) {
      this.descriptorJson.set(JSON.stringify(detail.descriptor, null, 2));
    }
    this.notes.set(detail.notes ?? '');
    this.visualSwitchError.set('');
    this.resetValidation();
    this.fb.ok(`Loaded ${detail.key} v${detail.version} into importer`);
  }

  insertLibraryItem(item: TemplateLibraryItem, includeWorkflow: boolean): void {
    if (includeWorkflow) {
      this.workflowJson.set(item.workflowJson);
      if (item.notes) this.notes.set(item.notes);
    }
    this.descriptorJson.set(item.descriptorJson);
    this.visualSwitchError.set('');
    this.resetValidation();
    this.fb.ok(includeWorkflow ? `Loaded "${item.title}"` : `Inserted descriptor from "${item.title}"`);
  }

  insertInstalledTemplate(t: WorkflowTemplate, includeWorkflow: boolean): void {
    this.api.getTemplateDetail(t.id).subscribe({
      next: d => {
        if (includeWorkflow && d.workflow) {
          this.workflowJson.set(JSON.stringify(d.workflow, null, 2));
          if (d.notes) this.notes.set(d.notes);
        }
        if (d.descriptor) {
          this.descriptorJson.set(JSON.stringify(d.descriptor, null, 2));
        }
        this.visualSwitchError.set('');
        this.resetValidation();
        this.fb.ok(includeWorkflow ? `Loaded "${t.displayName}"` : `Inserted descriptor from "${t.displayName}"`);
      },
      error: err => this.fb.error(this.fb.extractError(err, 'Failed to load template')),
    });
  }

  saveCurrentToLibrary(): void {
    const wf = this.workflowJson().trim();
    const desc = this.descriptorJson().trim();
    if (!wf || !desc) return;
    let title = 'Saved Template';
    let kind = 'other';
    let bindingCount = 0;
    try {
      const parsed = JSON.parse(desc) as Partial<ParsedDescriptorModel>;
      title = parsed.displayName || parsed.key || title;
      kind = parsed.kind || kind;
      bindingCount = Array.isArray(parsed.bindings) ? parsed.bindings.length : 0;
    } catch {
      /* fallback metadata */
    }
    this.savedLibrary.set(saveToLibrary({
      title,
      kind,
      bindingCount,
      notes: this.notes().trim() || undefined,
      workflowJson: wf,
      descriptorJson: desc,
    }));
    this.libraryFilter.set('saved');
    this.libraryOpen.set(true);
    this.fb.ok(`Saved "${title}" to Library`);
  }

  removeSavedItem(id: string): void {
    this.savedLibrary.set(deleteFromLibrary(id));
    this.fb.ok('Removed from Saved Library');
  }

  applyExampleDescriptor(json: string): void {
    this.descriptorJson.set(json);
    this.visualSwitchError.set('');
    this.resetValidation();
    this.fb.ok('Inserted example descriptor');
  }

  appendBindingTemplate(binding: EditableBinding): void {
    let model: ParsedDescriptorModel;
    const raw = this.descriptorJson().trim();
    if (!raw) {
      model = structuredClone(STARTER_DESCRIPTORS[0].descriptor);
      model.bindings = [];
    } else {
      try {
        const parsed = JSON.parse(raw) as Partial<ParsedDescriptorModel>;
        if (!parsed || typeof parsed !== 'object' || !Array.isArray(parsed.bindings) || !Array.isArray(parsed.outputs)) {
          this.fb.error('Fix Raw JSON syntax (with bindings & outputs arrays) before inserting a binding.');
          return;
        }
        model = parsed as ParsedDescriptorModel;
      } catch {
        this.fb.error('Fix Raw JSON syntax before inserting a binding.');
        return;
      }
    }

    const existingNames = new Set(model.bindings.map(b => b.name));
    let name = binding.name;
    let idx = 2;
    while (existingNames.has(name)) {
      name = `${binding.name}_${idx++}`;
    }
    model.bindings = [...model.bindings, { ...structuredClone(binding), name }];
    this.descriptorJson.set(JSON.stringify(model, null, 2));
    this.visualSwitchError.set('');
    this.resetValidation();
    this.fb.ok(`Inserted "${name}" (${binding.type}) binding`);
  }

  bindWorkflowInput(ev: { node: WorkflowNodeInfo; input: WorkflowInputInfo }): void {
    const binding = createBindingForWorkflowInput(ev.node, ev.input);
    this.appendBindingTemplate(binding);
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
        this.validationStatus.set(res.isValid ? 'valid' : 'invalid');
        this.validationSummary.set(res.isValid ? 'Valid!' : `Validation failed (${res.errors.length} error${res.errors.length === 1 ? '' : 's'}).`);
        this.validationErrors.set((res.errors ?? []).map(classifyValidationRule));
        this.validationWarnings.set(res.warnings ?? []);
      },
      error: err => {
        this.validationOk.set(false);
        this.validationStatus.set('invalid');
        this.validationSummary.set(err?.error?.error ?? 'Validation error');
        this.validationErrors.set([]);
        this.validationWarnings.set([]);
      },
    });
  }

  importTpl(): void {
    this.api.importTemplate(this.workflowJson(), this.descriptorJson(), true, this.notes()).subscribe({
      next: tpl => {
        this.validationOk.set(true);
        this.validationStatus.set('valid');
        this.validationSummary.set(`Imported ${tpl.key} v${tpl.version}`);
        this.validationErrors.set([]);
        this.validationWarnings.set(tpl.warnings ?? []);
        this.load();
      },
      error: err => {
        this.validationOk.set(false);
        this.validationStatus.set('invalid');
        const rawErrors: string[] = err?.error?.errors ?? [err?.error?.error ?? 'Import failed'];
        this.validationSummary.set('Import failed.');
        this.validationErrors.set(rawErrors.map(classifyValidationRule));
        this.validationWarnings.set([]);
      },
    });
  }

  private resetValidation(): void {
    this.validationStatus.set('idle');
    this.validationSummary.set('');
    this.validationErrors.set([]);
    this.validationWarnings.set([]);
  }
}
