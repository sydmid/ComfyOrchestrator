import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  HostListener,
  OnInit,
  ViewChild,
  computed,
  effect,
  inject,
  input,
  signal,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Location } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import {
  EFLayoutDirection,
  FCanvasChangeEvent,
  FCanvasComponent,
  FCreateConnectionEvent,
  FFlowModule,
  FMoveNodesEvent,
  FSelectionChangeEvent,
} from '@foblex/flow';
import { DagreLayoutEngine, EDagreLayoutAlgorithm } from '@foblex/flow-dagre-layout';
import {
  Asset,
  FilmSequenceSummary,
  ImportPipelineRequest,
  LookbookSubject,
  MaterialKit,
  OutputClip,
  PipelineEdgeDto,
  PipelineNodeRunDto,
  PipelineRunMode,
  PipelineScope,
  PipelineStarterDto,
  PromptPreset,
  ReelDraftSummary,
  SceneBoard,
  WorkflowTemplate,
} from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';
import { StudioRealtimeService } from '../../core/studio-realtime.service';
import { LibraryPreviewModalComponent } from '../../pages/library/library-preview-modal.component';
import { ClipTheatreComponent } from '../../shared/clip-theatre.component';
import { buildFilmStarterGraph } from './adapters/film-pipeline.adapter';
import { buildReelStarterGraph } from './adapters/reel-pipeline.adapter';
import { NodeCardComponent } from './node-card.component';
import { NodeEditorStore } from './node-editor.store';
import { NodeImportModalComponent } from './node-import-modal.component';
import { NodeInspectorComponent } from './node-inspector.component';
import { NodePaletteComponent } from './node-palette.component';
import { NodeQuickAddComponent } from './node-quick-add.component';
import {
  NodePortSpec,
  QuickAddCandidate,
  getQuickAddCandidates,
  makeInputConnectorId,
  makeOutputConnectorId,
  parseConnectorId,
  resolveNodePorts,
} from './node-type-registry';

@Component({
  selector: 'app-node-editor-shell',
  standalone: true,
  imports: [
    FormsModule,
    RouterLink,
    FFlowModule,
    NodePaletteComponent,
    NodeCardComponent,
    NodeInspectorComponent,
    NodeQuickAddComponent,
    NodeImportModalComponent,
    LibraryPreviewModalComponent,
    ClipTheatreComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="editor-shell">
      <!-- Top Toolbar -->
      <header class="toolbar">
        <div class="tb-group">
          @if (backLink(); as bl) {
            <a [routerLink]="bl.commands" class="btn sm" data-testid="pipeline-back-link">← {{ bl.label }}</a>
          }
          <select
            class="input tb-select"
            data-testid="pipeline-select"
            aria-label="Select pipeline graph"
            [ngModel]="store.activeGraphId() ?? ''"
            (ngModelChange)="onSelectPipeline($event)">
            <option value="">— Saved Pipelines ({{ store.graphs().length }}) —</option>
            @for (g of store.graphs(); track g.id) {
              <option [value]="g.id">{{ g.name }} ({{ g.nodeCount }}n)</option>
            }
          </select>

          <input
            type="text"
            class="input tb-name"
            data-testid="pipeline-name-input"
            aria-label="Pipeline name"
            placeholder="Pipeline name…"
            [ngModel]="store.graphName()"
            (ngModelChange)="onNameChange($event)" />

          @if (store.isDirty()) {
            <span class="badge warn">Unsaved</span>
          } @else if (store.activeGraphId()) {
            <span class="badge ok">Saved</span>
          }
        </div>

        <div class="tb-group">
          <button type="button" class="btn sm" data-testid="pipeline-new-btn" (click)="onNew()">New</button>
          <button type="button" class="btn sm" data-testid="pipeline-undo-btn" [disabled]="!store.canUndo()" (click)="store.undo()" title="Undo (Ctrl+Z)">Undo</button>
          <button type="button" class="btn sm" data-testid="pipeline-redo-btn" [disabled]="!store.canRedo()" (click)="store.redo()" title="Redo (Ctrl+Shift+Z)">Redo</button>
          <button type="button" class="btn sm" data-testid="pipeline-autolayout-btn" [disabled]="store.nodes().length < 2" (click)="autoLayout()">Auto-Layout</button>
          <button type="button" class="btn sm" data-testid="pipeline-fit-btn" (click)="fitView()">Fit</button>
          <button type="button" class="btn sm" [class.active-toggle]="minimapOpen()" data-testid="pipeline-minimap-toggle" (click)="minimapOpen.set(!minimapOpen())">Map</button>
          <button type="button" class="btn sm" [class.active-toggle]="snapEnabled()" data-testid="pipeline-snap-toggle" (click)="snapEnabled.set(!snapEnabled())">Snap</button>
          <button type="button" class="btn sm" data-testid="pipeline-export-btn" [disabled]="busy() || store.nodes().length === 0" (click)="onExport()">Export</button>
          <button type="button" class="btn sm" data-testid="pipeline-import-btn" [disabled]="busy()" (click)="openImportModal()">Import</button>
          <button
            type="button"
            class="btn sm"
            data-testid="pipeline-validate-btn"
            [disabled]="busy() || !store.activeGraphId()"
            (click)="onValidate()">
            Validate
          </button>
          <button
            type="button"
            class="btn sm primary"
            data-testid="pipeline-save-btn"
            [disabled]="busy()"
            (click)="onSave()">
            {{ busy() ? 'Saving…' : 'Save' }}
          </button>
          @if (store.activeGraphId()) {
            <button type="button" class="btn sm danger" [disabled]="busy()" (click)="onDelete()">Delete</button>
          }
          <span class="tb-sep"></span>
          <button
            type="button"
            class="btn sm primary"
            data-testid="pipeline-run-all-btn"
            [disabled]="busy() || store.isRunActive() || store.nodes().length === 0"
            (click)="onRun('Full')">
            Run All ▶
          </button>
          <button
            type="button"
            class="btn sm"
            data-testid="pipeline-run-from-btn"
            [disabled]="busy() || store.isRunActive() || !store.selectedNodeId()"
            (click)="onRun('FromNode')">
            From Sel
          </button>
          <button
            type="button"
            class="btn sm"
            data-testid="pipeline-run-to-btn"
            [disabled]="busy() || store.isRunActive() || !store.selectedNodeId()"
            (click)="onRun('ToNode')">
            To Sel
          </button>
          @if (store.isRunActive()) {
            <button
              type="button"
              class="btn sm danger"
              data-testid="pipeline-cancel-btn"
              [disabled]="busy()"
              (click)="onCancelRun()">
              Cancel
            </button>
          }
        </div>
      </header>

      @if (store.runSummary(); as rs) {
        <div class="run-status-bar" data-testid="pipeline-run-status">
          <span class="badge" [class.ok]="rs.status === 'Completed'" [class.accent]="rs.status === 'Running' || rs.status === 'Queued'" [class.err]="rs.status === 'Failed'" [class.warn]="rs.status === 'Paused'">
            Run: {{ rs.status }}
          </span>
          <span>{{ rs.done }}/{{ rs.total }} nodes</span>
          @if (rs.cached > 0) {
            <span class="cache-stat">· Cache hits: {{ rs.cached }}</span>
          }
          @if (rs.errorSummary) {
            <span class="err-stat">· {{ rs.errorSummary }}</span>
          }
        </div>
      }

      <!-- Main 3-Pane Studio Layout -->
      <div class="workspace">
        <app-node-palette
          [scope]="scope()"
          [templates]="store.templates()"
          [starters]="store.starters()"
          (addStatic)="onAddStatic($event)"
          (addTemplate)="onAddTemplate($event)"
          (selectStarter)="onLoadStarter($event)" />

        <main
          #canvasPane
          class="canvas-pane"
          tabindex="0"
          aria-label="Pipeline node editor canvas"
          data-testid="node-editor-canvas"
          (mousemove)="onCanvasPointerMove($event)"
          (click)="clearSelection()">
          @if (store.pendingConnectFrom(); as pending) {
            <div class="connect-hint">
              Wiring from <code>{{ pending.nodeId }}.{{ pending.portName }}</code> — click a compatible input socket or
              <button type="button" class="btn sm" (click)="cancelPendingConnect($event)">Cancel</button>
            </div>
          }

          <f-flow
            fDraggable
            [vCellSize]="snapEnabled() ? 16 : 0"
            [hCellSize]="snapEnabled() ? 16 : 0"
            [fCellSizeWhileDragging]="snapEnabled()"
            (fCreateConnection)="onCreateConnection($event)"
            (fMoveNodes)="onMoveNodes($event)"
            (fSelectionChange)="onSelectionChange($event)">
            <f-canvas
              #fCanvas
              fZoom
              [position]="{ x: store.viewport().x, y: store.viewport().y }"
              [scale]="store.viewport().zoom"
              (fCanvasChange)="onCanvasChange($event)">
              <f-connection-for-create fType="bezier" />

              @for (edge of store.edges(); track edge.id) {
                <f-connection
                  fType="bezier"
                  [fConnectionId]="edge.id"
                  [fSourceId]="edgeSourceId(edge)"
                  [fTargetId]="edgeTargetId(edge)"
                  fSourceSide="right"
                  fTargetSide="left"
                  [attr.data-testid]="'edge-' + edge.id" />
              }

              @for (node of store.nodes(); track node.id) {
                <div
                  fNode
                  [fNodeId]="node.id"
                  [fNodePosition]="node.position"
                  (click)="$event.stopPropagation()">
                  <app-node-card
                    [node]="node"
                    [selected]="isNodeSelected(node.id)"
                    [templates]="store.templates()"
                    [assets]="store.assets()"
                    [clips]="store.clips()"
                    [edges]="store.edges()"
                    [allTargetPorts]="allTargetPorts()"
                    [diagnostics]="store.diagnosticsByNode().get(node.id) ?? []"
                    [nodeRun]="store.nodeRunsByNodeId()[node.id] ?? null"
                    [pendingConnectFrom]="store.pendingConnectFrom()"
                    (selectNode)="onSelectNode($event)"
                    (startConnect)="onStartConnect($event)"
                    (completeConnect)="onCompleteConnect($event)"
                    (inspectNode)="onInspectNode($event)"
                    (resumeFrom)="onResumeFrom($event)" />
                </div>
              }
            </f-canvas>

            @if (minimapOpen()) {
              <f-minimap class="minimap-box" data-testid="pipeline-minimap" />
            }
          </f-flow>

          @if (quickAddState(); as qa) {
            <app-node-quick-add
              [candidates]="qa.candidates"
              [x]="qa.screenX"
              [y]="qa.screenY"
              [headerLabel]="qa.source ? 'Add & Connect (' + qa.source.portType + ')' : 'Quick Add Node'"
              (picked)="onQuickAddPick($event)"
              (closed)="quickAddState.set(null)" />
          }

          @if (store.nodes().length === 0) {
            <div class="empty-canvas">
              <div class="empty-title">Empty {{ scope() }} Pipeline</div>
              <div class="empty-sub">Pick a node from the left palette or load a Starter Graph to begin wiring.</div>
            </div>
          }

          @if (store.validationResult(); as v) {
            <div class="validation-bar" [class.ok]="v.isValid" [class.err]="!v.isValid" data-testid="pipeline-validation-panel">
              <span>
                <strong>{{ v.isValid ? 'Valid DAG' : 'Invalid DAG' }}</strong> ·
                {{ v.errors.length }} error(s), {{ v.warnings.length }} warning(s)
              </span>
              @if (v.errors.length > 0) {
                <span class="val-msg">{{ v.errors[0].code }}: {{ v.errors[0].message }}</span>
              } @else if (v.warnings.length > 0) {
                <span class="val-msg">{{ v.warnings[0].code }}: {{ v.warnings[0].message }}</span>
              }
              <button type="button" class="btn sm" (click)="dismissValidation($event)">Dismiss</button>
            </div>
          }
        </main>

        <app-node-inspector
          [scope]="scope()"
          [node]="store.selectedNode()"
          [edges]="store.edges()"
          [templates]="store.templates()"
          [assets]="store.assets()"
          [clips]="store.clips()"
          [presets]="presets()"
          [sceneBoards]="sceneBoards()"
          [lookbooks]="lookbooks()"
          [filmSequences]="filmSequences()"
          [materialKits]="materialKits()"
          [reelDrafts]="reelDrafts()"
          [validation]="store.validationResult()"
          [nodeDiagnostics]="selectedNodeDiagnostics()"
          [nodeRun]="selectedNodeRun()"
          (updateLabel)="store.updateNodeLabel($event.nodeId, $event.label)"
          (updateParam)="store.updateNodeParam($event.nodeId, $event.key, $event.value)"
          (toggleBypass)="store.toggleNodeBypass($event)"
          (deleteNode)="store.removeNode($event)"
          (disconnectInput)="store.disconnectInputPort($event.nodeId, $event.portName)"
          (upgradeTemplate)="onUpgradeTemplate($event)"
          (inspectNode)="onInspectNode($event)"
          (resumeFrom)="onResumeFrom($event)" />
      </div>

      <app-library-preview-modal
        [asset]="inspectAsset()"
        (closed)="inspectAsset.set(null)"
        (openInNodeEditor)="onOpenAssetInEditor($event)" />

      @if (inspectClip(); as clip) {
        <app-clip-theatre
          [clips]="[clip]"
          [activeClipId]="clip.id"
          (closed)="inspectClip.set(null)" />
      }

      @if (importModalOpen()) {
        <app-node-import-modal
          [scope]="scope()"
          [busy]="busy()"
          [serverError]="importError()"
          (submitted)="onImportSubmit($event)"
          (closed)="importModalOpen.set(false)" />
      }
    </div>
  `,
  styles: [`
    :host { display: block; height: calc(100vh - 96px); min-height: 540px; }
    .editor-shell {
      display: flex; flex-direction: column; height: 100%;
      border: 1px solid var(--border); border-radius: 12px; overflow: hidden; background: var(--bg);
    }
    .toolbar {
      display: flex; align-items: center; justify-content: space-between; gap: 10px; flex-wrap: wrap;
      padding: 8px 12px; background: var(--surface); border-bottom: 1px solid var(--border);
    }
    .tb-group { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .tb-select { width: 210px; padding: 5px 8px; font-size: 12.5px; }
    .tb-name { width: 200px; padding: 5px 8px; font-size: 12.5px; }
    .tb-sep { width: 1px; height: 20px; background: var(--border); margin: 0 2px; }
    .btn.active-toggle { border-color: var(--cyan); color: var(--cyan); background: rgba(34, 211, 238, 0.1); }
    .btn.primary { background: #6746e8; border-color: #6746e8; }
    .btn.primary:hover:not(:disabled) { background: #7455ef; border-color: #7455ef; }
    .minimap-box {
      position: absolute; right: 12px; bottom: 52px; width: 170px; height: 112px; z-index: 15;
      border: 1px solid var(--border); border-radius: 8px; background: rgba(20, 24, 33, 0.9); overflow: hidden;
    }
    .run-status-bar {
      display: flex; align-items: center; gap: 8px; flex-wrap: wrap; padding: 5px 12px;
      background: var(--surface-2); border-bottom: 1px solid var(--border); font-size: 12px;
    }
    .cache-stat { color: var(--cyan); font-weight: 600; }
    .err-stat { color: #fca5a5; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .workspace {
      display: grid; grid-template-columns: 230px minmax(0, 1fr) 280px;
      flex: 1; min-height: 0; overflow: hidden;
    }
    .canvas-pane {
      position: relative; width: 100%; height: 100%; overflow: hidden;
      background-color: var(--bg);
      background-image: radial-gradient(rgba(148, 163, 184, 0.14) 1px, transparent 1px);
      background-size: 20px 20px;
    }
    f-flow { display: block; width: 100%; height: 100%; }
    .empty-canvas {
      position: absolute; inset: 0; display: flex; flex-direction: column; align-items: center; justify-content: center;
      pointer-events: none; gap: 6px; text-align: center; padding: 20px;
    }
    .empty-title { font-size: 16px; font-weight: 700; color: var(--text); opacity: 0.72; }
    .empty-sub { font-size: 12.5px; color: var(--muted); max-width: 340px; }
    .connect-hint {
      position: absolute; top: 10px; left: 50%; transform: translateX(-50%); z-index: 20;
      display: flex; align-items: center; gap: 8px; padding: 5px 12px; border-radius: 999px;
      background: var(--surface-2); border: 1px solid var(--cyan); font-size: 12px;
    }
    .validation-bar {
      position: absolute; left: 12px; right: 12px; bottom: 12px; z-index: 20;
      display: flex; align-items: center; justify-content: space-between; gap: 10px; flex-wrap: wrap;
      padding: 8px 12px; border-radius: 8px; background: var(--surface); border: 1px solid var(--border); font-size: 12px;
    }
    .validation-bar.ok { border-color: rgba(34, 197, 94, 0.55); color: #86efac; }
    .validation-bar.err { border-color: rgba(239, 68, 68, 0.55); color: #fca5a5; }
    .val-msg { flex: 1; color: var(--text); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    @media (max-width: 1024px) {
      .workspace { grid-template-columns: 190px minmax(0, 1fr) 230px; }
    }
  `],
})
export class NodeEditorShellComponent implements OnInit {
  protected readonly store = inject(NodeEditorStore);
  private readonly api = inject(StudioApiService);
  private readonly fb = inject(StudioFeedbackService);
  private readonly rt = inject(StudioRealtimeService);
  private readonly router = inject(Router);
  private readonly location = inject(Location);
  private readonly destroyRef = inject(DestroyRef);

  @ViewChild('fCanvas') private fCanvas?: FCanvasComponent;
  @ViewChild('canvasPane') private canvasPane?: ElementRef<HTMLElement>;

  readonly scope = input<PipelineScope>('Generic');
  readonly initialGraphId = input<string | null>(null);
  readonly bootstrapAssetId = input<string | null>(null);
  readonly bootstrapClipId = input<string | null>(null);
  readonly contextSceneBoardId = input<string | null>(null);
  readonly contextSequenceId = input<string | null>(null);
  readonly contextLookbookSubjectId = input<string | null>(null);
  readonly contextShotCode = input<string | null>(null);
  readonly contextMaterialKitId = input<string | null>(null);
  readonly contextReelId = input<string | null>(null);

  readonly busy = signal(false);
  readonly minimapOpen = signal(false);
  readonly snapEnabled = signal(true);
  readonly importModalOpen = signal(false);
  readonly importError = signal('');
  readonly quickAddState = signal<{
    screenX: number;
    screenY: number;
    flowX: number;
    flowY: number;
    candidates: QuickAddCandidate[];
    source?: { nodeId: string; portName: string; portType: string };
  } | null>(null);
  private lastPointerScreen = { x: 240, y: 180 };
  readonly presets = signal<PromptPreset[]>([]);
  readonly sceneBoards = signal<SceneBoard[]>([]);
  readonly lookbooks = signal<LookbookSubject[]>([]);
  readonly filmSequences = signal<FilmSequenceSummary[]>([]);
  readonly materialKits = signal<MaterialKit[]>([]);
  readonly reelDrafts = signal<ReelDraftSummary[]>([]);
  readonly inspectAsset = signal<Asset | null>(null);
  readonly inspectClip = signal<OutputClip | null>(null);
  private bootstrapHandledKey = '';
  private domainBootstrapHandledKey = '';

  readonly backLink = computed<{ label: string; commands: string[] } | null>(() => {
    const sc = this.scope();
    if (sc === 'Film') {
      const seqId = this.contextSequenceId() ?? this.store.filmSequenceId();
      if (seqId) {
        const seq = this.filmSequences().find(s => s.id === seqId);
        return { label: seq ? `Back to ${seq.title}` : 'Back to Sequence', commands: ['/sequences', seqId] };
      }
      const sbId = this.contextSceneBoardId() ?? this.store.sceneBoardId();
      if (sbId) {
        const sb = this.sceneBoards().find(s => s.id === sbId);
        return { label: sb ? `Back to ${sb.sceneNumber}` : 'Back to Scene Board', commands: ['/scene-boards', sbId] };
      }
      return { label: 'Back to Scene Boards', commands: ['/scene-boards'] };
    }
    if (sc === 'Reels') {
      const rId = this.contextReelId() ?? this.store.reelDraftId();
      if (rId) {
        const r = this.reelDrafts().find(x => x.id === rId);
        return { label: r ? `Back to ${r.title}` : 'Back to Reel Draft', commands: ['/reels', rId] };
      }
      const mkId = this.contextMaterialKitId() ?? this.store.materialKitId();
      if (mkId) {
        const kit = this.materialKits().find(k => k.id === mkId);
        return { label: kit ? `Back to ${kit.nameEn}` : 'Back to Material Kits', commands: ['/material-kits'] };
      }
      return { label: 'Back to Material Kits', commands: ['/material-kits'] };
    }
    return null;
  });

  readonly allTargetPorts = computed<NodePortSpec[]>(() => {
    const out: NodePortSpec[] = [];
    for (const node of this.store.nodes()) {
      const resolved = resolveNodePorts(node, this.store.templates(), this.store.assets(), this.store.clips());
      out.push(...resolved.inputs);
    }
    return out;
  });

  readonly selectedNodeDiagnostics = computed(() => {
    const id = this.store.selectedNodeId();
    return id ? this.store.diagnosticsByNode().get(id) ?? [] : [];
  });

  readonly selectedNodeRun = computed(() => {
    const id = this.store.selectedNodeId();
    return id ? this.store.nodeRunsByNodeId()[id] ?? null : null;
  });

  constructor() {
    effect(() => {
      const id = this.initialGraphId();
      if (id && id !== this.store.activeGraphId()) {
        this.loadPipelineById(id);
      }
    });

    effect(() => {
      const aid = this.bootstrapAssetId();
      const cid = this.bootstrapClipId();
      const key = aid ? `a:${aid}` : cid ? `c:${cid}` : '';
      if (key && key !== this.bootstrapHandledKey) {
        this.bootstrapHandledKey = key;
        this.runBootstrap(aid, cid);
      }
    });

    effect(() => {
      const sc = this.scope();
      const gid = this.initialGraphId();
      if (gid) return; // Loading an existing graph takes precedence
      if (sc === 'Film') {
        const sbId = this.contextSceneBoardId();
        const seqId = this.contextSequenceId();
        const lbId = this.contextLookbookSubjectId();
        const shotCode = this.contextShotCode();
        const key = sbId ? `film:${sbId}:${seqId ?? ''}:${lbId ?? ''}:${shotCode ?? ''}` : '';
        if (key && key !== this.domainBootstrapHandledKey) {
          this.domainBootstrapHandledKey = key;
          this.runFilmBootstrap(sbId!, seqId, lbId, shotCode);
        }
      } else if (sc === 'Reels') {
        const mkId = this.contextMaterialKitId();
        const rId = this.contextReelId();
        const key = mkId ? `reels:${mkId}:${rId ?? ''}` : '';
        if (key && key !== this.domainBootstrapHandledKey) {
          this.domainBootstrapHandledKey = key;
          this.runReelBootstrap(mkId!, rId);
        }
      }
    });
  }

  ngOnInit(): void {
    this.store.setScope(this.scope());
    this.loadCatalogs();
    this.loadDomainCatalogs();
    this.loadGraphsList();
    this.api.getPipelineStarters(this.scope()).subscribe({
      next: starters => this.store.starters.set(starters),
      error: () => { /* non-fatal */ },
    });

    // Live SignalR execution updates
    this.rt.pipelineRunChanged$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(ev => {
        if (this.store.applyRunChangedEvent(ev)) {
          if (ev.status === 'Completed' || ev.status === 'Failed' || ev.status === 'Cancelled' || ev.status === 'Paused') {
            this.hydrateRun(ev.runId);
          }
        }
      });

    this.rt.pipelineNodeChanged$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(ev => {
        this.store.applyNodeChangedEvent(ev);
      });

    this.rt.jobProgress$
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(ev => {
        this.store.applyJobProgressEvent(ev);
      });
  }

  private runBootstrap(assetId: string | null, clipId: string | null): void {
    forkJoin({
      templates: this.api.getTemplates(false, true).pipe(catchError(() => of([] as WorkflowTemplate[]))),
      asset: assetId ? this.api.getAsset(assetId).pipe(catchError(() => of(null))) : of(null),
      clipDetail: clipId ? this.api.getClipDetail(clipId).pipe(catchError(() => of(null))) : of(null),
    }).subscribe(({ templates, asset, clipDetail }) => {
      this.store.templates.set(templates);
      if (asset) {
        if (!this.store.assets().some(a => a.id === asset.id)) {
          this.store.assets.update(list => [asset, ...list]);
        }
        this.store.bootstrapFromSource(
          {
            kind: 'asset',
            id: asset.id,
            label: asset.originalFileName,
            mediaType: asset.mediaType,
            durationMs: asset.durationMs,
          },
          templates,
        );
        setTimeout(() => this.fitView(), 80);
      } else if (clipDetail?.clip) {
        const c = clipDetail.clip;
        if (!this.store.clips().some(x => x.id === c.id)) {
          this.store.clips.update(list => [c, ...list]);
        }
        this.store.bootstrapFromSource(
          {
            kind: 'clip',
            id: c.id,
            label: `${c.templateKey} (${c.id.slice(0, 8)})`,
            mediaType: c.mediaType ?? 'Video',
            durationMs: c.durationMs,
          },
          templates,
        );
        setTimeout(() => this.fitView(), 80);
      }
    });
  }

  private hydrateLatestRun(pipelineId: string): void {
    this.api.getPipelineRuns(pipelineId).subscribe({
      next: runs => {
        if (runs.length > 0) this.hydrateRun(runs[0].id);
      },
      error: () => { /* non-fatal */ },
    });
  }

  private hydrateRun(runId: string): void {
    this.api.getPipelineRun(runId).subscribe({
      next: run => this.store.setActiveRun(run),
      error: () => { /* non-fatal */ },
    });
  }

  private loadDomainCatalogs(): void {
    const sc = this.scope();
    if (sc === 'Film') {
      this.api.getSceneBoards().subscribe({
        next: list => this.sceneBoards.set(list),
        error: () => { /* non-fatal */ },
      });
      this.api.getLookbooks().subscribe({
        next: list => this.lookbooks.set(list),
        error: () => { /* non-fatal */ },
      });
      this.api.getFilmSequences().subscribe({
        next: list => this.filmSequences.set(list),
        error: () => { /* non-fatal */ },
      });
    } else if (sc === 'Reels') {
      this.api.getMaterialKits().subscribe({
        next: list => this.materialKits.set(list),
        error: () => { /* non-fatal */ },
      });
      this.api.getReels().subscribe({
        next: list => this.reelDrafts.set(list),
        error: () => { /* non-fatal */ },
      });
    }
  }

  private runFilmBootstrap(sceneBoardId: string, sequenceId: string | null, lookbookId: string | null, shotCode: string | null): void {
    forkJoin({
      templates: this.api.getTemplates(false, true).pipe(catchError(() => of([] as WorkflowTemplate[]))),
      boardDetail: this.api.getSceneBoard(sceneBoardId).pipe(catchError(() => of(null))),
    }).subscribe(({ templates, boardDetail }) => {
      this.store.templates.set(templates);
      if (boardDetail) {
        this.lookbooks.set(boardDetail.lookbooks);
      }
      const chosenLb = lookbookId
        ? boardDetail?.lookbooks.find(l => l.id === lookbookId) ?? null
        : boardDetail?.lookbooks[0] ?? null;

      const built = buildFilmStarterGraph({
        sceneBoardId,
        sceneLabel: boardDetail?.board.sceneNumber,
        lookbook: chosenLb,
        lookbookSubjectId: lookbookId ?? chosenLb?.id ?? null,
        shotCode,
        sequenceId,
        templates,
      });

      this.store.newBlank('Film');
      this.store.graphName.set(built.name);
      this.store.sceneBoardId.set(sceneBoardId);
      this.store.filmSequenceId.set(sequenceId);
      this.store.nodes.set(built.graph.nodes);
      this.store.edges.set(built.graph.edges);
      this.store.selectedNodeId.set(built.selectedNodeId);
      this.store.isDirty.set(true);
      setTimeout(() => this.fitView(), 80);
    });
  }

  private runReelBootstrap(materialKitId: string, reelId: string | null): void {
    forkJoin({
      templates: this.api.getTemplates(false, true).pipe(catchError(() => of([] as WorkflowTemplate[]))),
      kitDetail: this.api.getMaterialKit(materialKitId).pipe(catchError(() => of(null))),
    }).subscribe(({ templates, kitDetail }) => {
      this.store.templates.set(templates);
      const hasShowroomImg = Boolean(kitDetail?.assets.some(a => a.mediaType === 'Image'));
      const built = buildReelStarterGraph({
        materialKitId,
        kitLabel: kitDetail?.kit.nameEn,
        reelDraftId: reelId,
        hasShowroomImage: hasShowroomImg,
        templates,
      });

      this.store.newBlank('Reels');
      this.store.graphName.set(built.name);
      this.store.materialKitId.set(materialKitId);
      this.store.reelDraftId.set(reelId);
      this.store.nodes.set(built.graph.nodes);
      this.store.edges.set(built.graph.edges);
      this.store.selectedNodeId.set(built.selectedNodeId);
      this.store.isDirty.set(true);
      setTimeout(() => this.fitView(), 80);
    });
  }

  private loadCatalogs(): void {
    // Include inactive templates so saved graphs referencing older versions can still detect drift
    this.api.getTemplates(false, true).subscribe({
      next: tpls => this.store.templates.set(tpls),
      error: () => this.fb.error('Failed to load templates for node palette'),
    });
    this.api.getAssets().subscribe({
      next: res => this.store.assets.set(res.items),
      error: () => { /* non-fatal */ },
    });
    this.api.getClips({ limit: 100 }).subscribe({
      next: res => this.store.clips.set(res.items),
      error: () => { /* non-fatal */ },
    });
    this.api.getPresets().subscribe({
      next: list => this.presets.set(list),
      error: () => { /* non-fatal */ },
    });
  }

  private loadGraphsList(): void {
    this.api.getPipelines({ scope: this.scope() }).subscribe({
      next: list => this.store.graphs.set(list),
      error: () => this.fb.error('Failed to load saved pipelines'),
    });
  }

  private loadPipelineById(id: string): void {
    this.api.getPipeline(id).subscribe({
      next: detail => {
        this.store.loadDetail(detail);
        this.hydrateLatestRun(detail.id);
        setTimeout(() => this.fitView(), 80);
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to load pipeline')),
    });
  }

  onSelectPipeline(id: string): void {
    if (!id) {
      this.store.newBlank(this.scope());
      return;
    }
    this.loadPipelineById(id);
  }

  onNameChange(name: string): void {
    this.store.graphName.set(name);
    this.store.isDirty.set(true);
  }

  onNew(): void {
    this.store.newBlank(this.scope());
  }

  onLoadStarter(starter: PipelineStarterDto): void {
    this.store.loadStarter(starter);
    setTimeout(() => this.fitView(), 80);
  }

  onAddStatic(type: string): void {
    this.store.addStaticNode(type);
  }

  onAddTemplate(tpl: WorkflowTemplate): void {
    this.store.addTemplateNode(tpl);
  }

  isNodeSelected(nodeId: string): boolean {
    return this.store.selectedNodeId() === nodeId || this.store.selectedNodeIds().includes(nodeId);
  }

  onSelectNode(nodeId: string): void {
    this.store.setSelection([nodeId], null);
  }

  clearSelection(): void {
    this.store.setSelection([], null);
    this.store.pendingConnectFrom.set(null);
    this.quickAddState.set(null);
  }

  onCanvasPointerMove(ev: MouseEvent): void {
    const rect = this.canvasPane?.nativeElement.getBoundingClientRect();
    if (!rect) return;
    this.lastPointerScreen = {
      x: Math.max(16, Math.min(rect.width - 280, ev.clientX - rect.left)),
      y: Math.max(16, Math.min(rect.height - 260, ev.clientY - rect.top)),
    };
  }

  cancelPendingConnect(ev: MouseEvent): void {
    ev.stopPropagation();
    this.store.pendingConnectFrom.set(null);
  }

  dismissValidation(ev: MouseEvent): void {
    ev.stopPropagation();
    this.store.validationResult.set(null);
  }

  onStartConnect(info: { nodeId: string; portName: string }): void {
    this.store.pendingConnectFrom.set(info);
  }

  onCompleteConnect(target: { nodeId: string; portName: string }): void {
    const src = this.store.pendingConnectFrom();
    if (!src) return;
    const outcome = this.store.connectPorts(src.nodeId, src.portName, target.nodeId, target.portName);
    if (!outcome.ok && outcome.reason) {
      this.fb.warn(outcome.reason);
    }
  }

  onCreateConnection(ev: FCreateConnectionEvent): void {
    if (!ev.targetId) {
      const src = parseConnectorId(ev.sourceId);
      if (!src || src.dir !== 'out') return;
      const srcNode = this.store.nodes().find(n => n.id === src.nodeId);
      if (!srcNode) return;
      const outSpec = resolveNodePorts(srcNode, this.store.templates(), this.store.assets(), this.store.clips()).outputs.find(
        p => p.name === src.portName,
      );
      if (!outSpec) return;

      const candidates = getQuickAddCandidates(this.scope(), this.store.templates(), outSpec);
      const rect = this.canvasPane?.nativeElement.getBoundingClientRect();
      const vp = this.store.viewport();
      const sx = rect ? Math.max(16, Math.min(rect.width - 280, ev.dropPosition.x - rect.left)) : 240;
      const sy = rect ? Math.max(16, Math.min(rect.height - 260, ev.dropPosition.y - rect.top)) : 180;
      const flowX = Math.round((sx - vp.x) / (vp.zoom || 1));
      const flowY = Math.round((sy - vp.y) / (vp.zoom || 1));
      this.quickAddState.set({
        screenX: sx,
        screenY: sy,
        flowX,
        flowY,
        candidates,
        source: { nodeId: src.nodeId, portName: src.portName, portType: outSpec.type },
      });
      return;
    }

    const src = parseConnectorId(ev.sourceId);
    const tgt = parseConnectorId(ev.targetId);
    if (!src || !tgt) return;

    // Normalize in case user dragged from input -> output
    const from = src.dir === 'out' ? src : tgt;
    const to = tgt.dir === 'in' ? tgt : src;
    if (from.dir !== 'out' || to.dir !== 'in') return;

    const outcome = this.store.connectPorts(from.nodeId, from.portName, to.nodeId, to.portName);
    if (!outcome.ok && outcome.reason) {
      this.fb.warn(outcome.reason);
    }
  }

  openQuickAddAtPointer(): void {
    const vp = this.store.viewport();
    const { x, y } = this.lastPointerScreen;
    const candidates = getQuickAddCandidates(this.scope(), this.store.templates(), null);
    this.quickAddState.set({
      screenX: x,
      screenY: y,
      flowX: Math.round((x - vp.x) / (vp.zoom || 1)),
      flowY: Math.round((y - vp.y) / (vp.zoom || 1)),
      candidates,
    });
  }

  onQuickAddPick(candidate: QuickAddCandidate): void {
    const qa = this.quickAddState();
    this.quickAddState.set(null);
    if (!qa) return;

    const pos = { x: qa.flowX, y: qa.flowY };
    const created = candidate.kind === 'template' && candidate.template
      ? this.store.addTemplateNode(candidate.template, pos)
      : candidate.staticType
        ? this.store.addStaticNode(candidate.staticType, pos)
        : null;

    if (created && qa.source && candidate.matchedInputPort) {
      const outcome = this.store.connectPorts(
        qa.source.nodeId,
        qa.source.portName,
        created.id,
        candidate.matchedInputPort,
      );
      if (!outcome.ok && outcome.reason) this.fb.warn(outcome.reason);
    }
  }

  onMoveNodes(ev: FMoveNodesEvent): void {
    if (ev.nodes.length === 0) return;
    this.store.pushHistorySnapshot();
    for (const item of ev.nodes) {
      this.store.moveNode(item.id, item.position.x, item.position.y);
    }
  }

  onCanvasChange(ev: FCanvasChangeEvent): void {
    this.store.viewport.set({ x: Math.round(ev.position.x), y: Math.round(ev.position.y), zoom: ev.scale });
  }

  onSelectionChange(ev: FSelectionChangeEvent): void {
    if (ev.fNodeIds.length > 0 || ev.fConnectionIds.length > 0) {
      this.store.setSelection(ev.fNodeIds, ev.fConnectionIds[0] ?? null);
    }
  }

  async autoLayout(): Promise<void> {
    const nodes = this.store.nodes();
    if (nodes.length < 2) return;
    const engine = new DagreLayoutEngine();
    const res = await engine.calculate(
      nodes.map(n => ({ id: n.id, size: { width: 244, height: 150 } })),
      this.store.edges().map(e => ({ source: e.sourceNodeId, target: e.targetNodeId })),
      {
        direction: EFLayoutDirection.LEFT_RIGHT,
        nodeGap: 52,
        layerGap: 96,
        algorithm: EDagreLayoutAlgorithm.NETWORK_SIMPLEX,
        defaultNodeSize: { width: 244, height: 150 },
      },
    );
    this.store.applyNodePositions(res.nodes);
    setTimeout(() => this.fitView(), 60);
  }

  openImportModal(): void {
    this.importError.set('');
    this.importModalOpen.set(true);
  }

  onImportSubmit(req: ImportPipelineRequest): void {
    this.busy.set(true);
    this.importError.set('');
    this.api.importPipeline(req).subscribe({
      next: detail => {
        this.busy.set(false);
        this.importModalOpen.set(false);
        this.store.loadDetail(detail);
        this.loadGraphsList();
        const qs = this.buildScopeQueryString();
        this.location.replaceState(`/node-editor/${detail.id}${qs}`);
        setTimeout(() => this.fitView(), 80);
        this.fb.ok(`Imported pipeline "${detail.name}"`);
      },
      error: e => {
        this.busy.set(false);
        this.importError.set(this.fb.extractError(e, 'Failed to import pipeline JSON'));
      },
    });
  }

  onExport(): void {
    const activeId = this.store.activeGraphId();
    const triggerDownload = (data: unknown, name: string) => {
      const json = JSON.stringify(data, null, 2);
      const blob = new Blob([json], { type: 'application/json' });
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      const safe = name.replace(/[^a-z0-9-_]+/gi, '_').replace(/^_+|_+$/g, '') || 'pipeline';
      a.href = url;
      a.download = `${safe}.pipeline.json`;
      a.click();
      URL.revokeObjectURL(url);
      this.fb.ok(`Exported ${safe}.pipeline.json`);
    };

    if (activeId && !this.store.isDirty()) {
      this.api.exportPipeline(activeId).subscribe({
        next: exp => triggerDownload(exp, exp.name),
        error: e => this.fb.error(this.fb.extractError(e, 'Export failed')),
      });
    } else {
      triggerDownload(
        {
          format: 'comfy-orchestrator-pipeline',
          schemaVersion: 1,
          name: this.store.graphName(),
          description: this.store.graphDescription() || null,
          scope: this.scope(),
          exportedAt: new Date().toISOString(),
          graph: this.store.toGraphJson(),
        },
        this.store.graphName(),
      );
    }
  }

  @HostListener('window:keydown', ['$event'])
  onWindowKeydown(ev: KeyboardEvent): void {
    if (this.importModalOpen() || this.inspectAsset() || this.inspectClip()) return;

    const target = ev.target as HTMLElement | null;
    const tag = target?.tagName ?? '';
    const isEditable =
      tag === 'INPUT' ||
      tag === 'TEXTAREA' ||
      tag === 'SELECT' ||
      tag === 'BUTTON' ||
      tag === 'A' ||
      Boolean(target?.isContentEditable);

    if (ev.key === 'Escape') {
      if (this.quickAddState()) {
        this.quickAddState.set(null);
        return;
      }
      this.clearSelection();
      return;
    }

    if (isEditable) return;

    const mod = ev.ctrlKey || ev.metaKey;
    const key = ev.key.toLowerCase();

    if (mod && key === 'z' && !ev.shiftKey) {
      ev.preventDefault();
      this.store.undo();
      return;
    }
    if ((mod && key === 'z' && ev.shiftKey) || (mod && key === 'y')) {
      ev.preventDefault();
      this.store.redo();
      return;
    }
    if (mod && key === 'd') {
      ev.preventDefault();
      this.store.duplicateSelected();
      return;
    }
    if (mod && ev.key === 'Enter') {
      ev.preventDefault();
      this.onRun('Full');
      return;
    }
    if (ev.shiftKey && ev.key === 'Enter' && this.store.selectedNodeId()) {
      ev.preventDefault();
      this.onRun('FromNode');
      return;
    }
    if (
      (ev.shiftKey && key === 'a') ||
      ((ev.key === 'Tab' || ev.key === ' ') &&
        (target === this.canvasPane?.nativeElement || target === document.body))
    ) {
      ev.preventDefault();
      this.openQuickAddAtPointer();
      return;
    }
    if (key === 'm' && !mod) {
      const res = this.store.toggleBypassSelected();
      if (res.toggled === 0 && res.skipped > 0) {
        this.fb.warn('Source and sink nodes cannot be bypassed.');
      }
      return;
    }
    if (ev.key === 'Delete' || ev.key === 'Backspace') {
      if (this.store.deleteSelected()) {
        ev.preventDefault();
      }
    }
  }

  onUpgradeTemplate(ev: { nodeId: string; template: WorkflowTemplate }): void {
    this.store.upgradeTemplateNode(ev.nodeId, ev.template);
    this.fb.ok(`Upgraded node to ${ev.template.key} v${ev.template.version}`);
  }

  fitView(): void {
    this.fCanvas?.fitToScreen({ x: 40, y: 40 }, false, false, 1.15);
  }

  onSave(): void {
    this.saveInternal();
  }

  onValidate(): void {
    const id = this.store.activeGraphId();
    if (!id) return;
    this.busy.set(true);
    this.api.validatePipeline(id, this.store.toGraphJson()).subscribe({
      next: res => {
        this.busy.set(false);
        this.store.validationResult.set(res);
        if (res.isValid) {
          this.fb.ok(`Pipeline DAG is valid (${res.warnings.length} warning(s))`);
        } else {
          this.fb.warn(`Pipeline has ${res.errors.length} validation error(s)`);
        }
      },
      error: e => {
        this.busy.set(false);
        this.fb.error(this.fb.extractError(e, 'Validation request failed'));
      },
    });
  }

  onDelete(): void {
    const id = this.store.activeGraphId();
    if (!id) return;
    this.busy.set(true);
    this.api.deletePipeline(id).subscribe({
      next: () => {
        this.busy.set(false);
        this.store.newBlank(this.scope());
        this.loadGraphsList();
        this.fb.ok('Pipeline deleted');
      },
      error: e => {
        this.busy.set(false);
        this.fb.error(this.fb.extractError(e, 'Failed to delete pipeline'));
      },
    });
  }

  edgeSourceId(edge: PipelineEdgeDto): string {
    return makeOutputConnectorId(edge.sourceNodeId, edge.sourcePort);
  }

  edgeTargetId(edge: PipelineEdgeDto): string {
    return makeInputConnectorId(edge.targetNodeId, edge.targetPort);
  }

  onRun(mode: PipelineRunMode): void {
    const targetNodeId = mode === 'Full' ? null : this.store.selectedNodeId();
    if (mode !== 'Full' && !targetNodeId) {
      this.fb.warn('Select a node first.');
      return;
    }

    const startAfterSave = (pipelineId: string) => {
      this.busy.set(true);
      this.api.startPipelineRun(pipelineId, { mode, targetNodeId }).subscribe({
        next: run => {
          this.busy.set(false);
          this.store.setActiveRun(run);
          this.fb.ok(`Started pipeline run (${mode})`);
        },
        error: e => {
          this.busy.set(false);
          this.api.validatePipeline(pipelineId, this.store.toGraphJson()).subscribe({
            next: v => this.store.validationResult.set(v),
            error: () => { /* ignore */ },
          });
          this.fb.error(this.fb.extractError(e, 'Failed to start pipeline run'));
        },
      });
    };

    const existingId = this.store.activeGraphId();
    if (!existingId || this.store.isDirty()) {
      this.saveInternal(detail => startAfterSave(detail.id));
    } else {
      startAfterSave(existingId);
    }
  }

  onCancelRun(): void {
    const runId = this.store.activeRun()?.id;
    if (!runId) return;
    this.busy.set(true);
    this.api.cancelPipelineRun(runId).subscribe({
      next: run => {
        this.busy.set(false);
        this.store.setActiveRun(run);
        this.fb.ok('Pipeline run cancelled');
      },
      error: e => {
        this.busy.set(false);
        this.fb.error(this.fb.extractError(e, 'Failed to cancel run'));
      },
    });
  }

  onResumeFrom(nodeId: string): void {
    const runId = this.store.activeRun()?.id;
    if (!runId) return;

    const doResume = () => {
      this.busy.set(true);
      this.api.resumePipelineRunFrom(runId, nodeId, { retryFailedQueueJobs: true, bypassCacheFromNode: true }).subscribe({
        next: run => {
          this.busy.set(false);
          this.store.setActiveRun(run);
          this.fb.ok(`Resumed pipeline from '${nodeId}'`);
        },
        error: e => {
          this.busy.set(false);
          this.fb.error(this.fb.extractError(e, 'Failed to resume pipeline'));
        },
      });
    };

    if (this.store.isDirty()) {
      this.saveInternal(() => doResume());
    } else {
      doResume();
    }
  }

  onInspectNode(nr: PipelineNodeRunDto): void {
    if (nr.outputAssetId) {
      this.api.getAsset(nr.outputAssetId).subscribe({
        next: a => this.inspectAsset.set(a),
        error: e => this.fb.error(this.fb.extractError(e, 'Failed to load asset preview')),
      });
    } else if (nr.outputClipId) {
      this.api.getClipDetail(nr.outputClipId).subscribe({
        next: d => this.inspectClip.set(d.clip),
        error: e => this.fb.error(this.fb.extractError(e, 'Failed to load clip preview')),
      });
    }
  }

  onOpenAssetInEditor(asset: Asset): void {
    this.inspectAsset.set(null);
    this.router.navigate(['/node-editor'], { queryParams: { sourceAssetId: asset.id } });
  }

  private buildScopeQueryString(): string {
    const params = new URLSearchParams();
    const sc = this.scope();
    if (sc === 'Film') {
      params.set('scope', 'film');
      const sbId = this.contextSceneBoardId() ?? this.store.sceneBoardId();
      const seqId = this.contextSequenceId() ?? this.store.filmSequenceId();
      if (sbId) params.set('sceneBoardId', sbId);
      if (seqId) params.set('sequenceId', seqId);
      if (this.contextLookbookSubjectId()) params.set('lookbookSubjectId', this.contextLookbookSubjectId()!);
      if (this.contextShotCode()) params.set('shotCode', this.contextShotCode()!);
    } else if (sc === 'Reels') {
      params.set('scope', 'reels');
      const mkId = this.contextMaterialKitId() ?? this.store.materialKitId();
      const rId = this.contextReelId() ?? this.store.reelDraftId();
      if (mkId) params.set('materialKitId', mkId);
      if (rId) params.set('reelId', rId);
    }
    const str = params.toString();
    return str ? `?${str}` : '';
  }

  private saveInternal(afterSave?: (detail: { id: string; name: string }) => void): void {
    const name = this.store.graphName().trim();
    if (!name) {
      this.fb.warn('Please enter a pipeline name before saving.');
      return;
    }

    const graph = this.store.toGraphJson();
    this.busy.set(true);
    const activeId = this.store.activeGraphId();

    const obs = activeId
      ? this.api.updatePipeline(activeId, {
          name,
          description: this.store.graphDescription() || null,
          scope: this.scope(),
          sceneBoardId: this.store.sceneBoardId(),
          materialKitId: this.store.materialKitId(),
          reelDraftId: this.store.reelDraftId(),
          filmSequenceId: this.store.filmSequenceId(),
          graph,
        })
      : this.api.createPipeline({
          name,
          description: this.store.graphDescription() || null,
          scope: this.scope(),
          sceneBoardId: this.store.sceneBoardId(),
          materialKitId: this.store.materialKitId(),
          reelDraftId: this.store.reelDraftId(),
          filmSequenceId: this.store.filmSequenceId(),
          graph,
        });

    obs.subscribe({
      next: detail => {
        this.busy.set(false);
        this.store.loadDetail(detail);
        this.loadGraphsList();
        if (!activeId) {
          const qs = this.buildScopeQueryString();
          this.location.replaceState(`/node-editor/${detail.id}${qs}`);
        }
        if (afterSave) afterSave(detail);
        else this.fb.ok(`Saved pipeline "${detail.name}"`);
      },
      error: e => {
        this.busy.set(false);
        this.fb.error(this.fb.extractError(e, 'Failed to save pipeline'));
      },
    });
  }
}
