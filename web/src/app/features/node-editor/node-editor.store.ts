import { Injectable, computed, signal } from '@angular/core';
import {
  Asset,
  JobProgressEvent,
  OutputClip,
  PipelineDiagnosticDto,
  PipelineEdgeDto,
  PipelineGraphDetail,
  PipelineGraphJson,
  PipelineGraphSummary,
  PipelineNodeChangedEvent,
  PipelineNodeDto,
  PipelineNodeRunDto,
  PipelineRunChangedEvent,
  PipelineRunDto,
  PipelineScope,
  PipelineStarterDto,
  PipelineValidationResult,
  PipelineViewportDto,
  WorkflowTemplate,
} from '../../core/models';
import {
  PIPELINE_NODE_TYPES,
  PIPELINE_SCHEMA_VERSION,
  arePortsCompatible,
  filterActiveTemplates,
  getStaticNodeDefinition,
  resolveNodePorts,
} from './node-type-registry';

export interface SourceBootstrapInput {
  kind: 'asset' | 'clip';
  id: string;
  label: string;
  mediaType: 'Image' | 'Video' | 'Audio';
  durationMs?: number;
}

export interface ConnectOutcome {
  ok: boolean;
  edge?: PipelineEdgeDto;
  reason?: string;
}

interface GraphHistorySnapshot {
  nodes: PipelineNodeDto[];
  edges: PipelineEdgeDto[];
}

const MAX_HISTORY_ENTRIES = 50;

@Injectable({ providedIn: 'root' })
export class NodeEditorStore {
  readonly scope = signal<PipelineScope>('Generic');
  readonly graphs = signal<PipelineGraphSummary[]>([]);
  readonly starters = signal<PipelineStarterDto[]>([]);
  readonly activeGraphId = signal<string | null>(null);
  readonly graphName = signal<string>('Untitled Pipeline');
  readonly graphDescription = signal<string>('');
  readonly sceneBoardId = signal<string | null>(null);
  readonly materialKitId = signal<string | null>(null);
  readonly reelDraftId = signal<string | null>(null);
  readonly filmSequenceId = signal<string | null>(null);

  readonly viewport = signal<PipelineViewportDto>({ x: 0, y: 0, zoom: 1 });
  readonly nodes = signal<PipelineNodeDto[]>([]);
  readonly edges = signal<PipelineEdgeDto[]>([]);

  readonly selectedNodeId = signal<string | null>(null);
  readonly selectedNodeIds = signal<string[]>([]);
  readonly selectedEdgeId = signal<string | null>(null);
  readonly pendingConnectFrom = signal<{ nodeId: string; portName: string } | null>(null);

  private readonly undoStack = signal<GraphHistorySnapshot[]>([]);
  private readonly redoStack = signal<GraphHistorySnapshot[]>([]);
  readonly canUndo = computed(() => this.undoStack().length > 0);
  readonly canRedo = computed(() => this.redoStack().length > 0);

  readonly isDirty = signal(false);
  readonly validationResult = signal<PipelineValidationResult | null>(null);
  readonly activeRun = signal<PipelineRunDto | null>(null);

  // Catalog data (loaded by shell/page or injected in tests)
  readonly templates = signal<WorkflowTemplate[]>([]);
  readonly assets = signal<Asset[]>([]);
  readonly clips = signal<OutputClip[]>([]);

  readonly nodeRunsByNodeId = computed<Partial<Record<string, PipelineNodeRunDto>>>(() => {
    const run = this.activeRun();
    if (!run) return {};
    const map: Partial<Record<string, PipelineNodeRunDto>> = {};
    for (const nr of run.nodeRuns) {
      map[nr.nodeId] = nr;
    }
    return map;
  });

  readonly isRunActive = computed(() => {
    const st = this.activeRun()?.status;
    return st === 'Queued' || st === 'Running';
  });

  readonly runSummary = computed(() => {
    const run = this.activeRun();
    if (!run) return null;
    const total = run.nodeRuns.length;
    const done = run.nodeRuns.filter(n => n.status === 'Succeeded' || n.status === 'Cached' || n.status === 'Bypassed').length;
    const cached = run.nodeRuns.filter(n => n.status === 'Cached').length;
    const failed = run.nodeRuns.filter(n => n.status === 'Failed').length;
    return { status: run.status, total, done, cached, failed, errorSummary: run.errorSummary ?? null };
  });

  readonly selectedNode = computed(() => {
    const id = this.selectedNodeId();
    return id ? this.nodes().find(n => n.id === id) ?? null : null;
  });

  readonly selectedEdge = computed(() => {
    const id = this.selectedEdgeId();
    return id ? this.edges().find(e => e.id === id) ?? null : null;
  });

  readonly diagnosticsByNode = computed(() => {
    const res = this.validationResult();
    const map = new Map<string, PipelineDiagnosticDto[]>();
    if (!res) return map;
    for (const d of [...res.errors, ...res.warnings]) {
      if (!d.nodeId) continue;
      const list = map.get(d.nodeId) ?? [];
      list.push(d);
      map.set(d.nodeId, list);
    }
    return map;
  });

  setScope(scope: PipelineScope): void {
    this.scope.set(scope);
  }

  newBlank(scope: PipelineScope = this.scope()): void {
    this.scope.set(scope);
    this.activeGraphId.set(null);
    this.graphName.set('Untitled Pipeline');
    this.graphDescription.set('');
    this.sceneBoardId.set(null);
    this.materialKitId.set(null);
    this.reelDraftId.set(null);
    this.filmSequenceId.set(null);
    this.viewport.set({ x: 0, y: 0, zoom: 1 });
    this.nodes.set([]);
    this.edges.set([]);
    this.selectedNodeId.set(null);
    this.selectedNodeIds.set([]);
    this.selectedEdgeId.set(null);
    this.pendingConnectFrom.set(null);
    this.validationResult.set(null);
    this.activeRun.set(null);
    this.clearHistory();
    this.isDirty.set(false);
  }

  loadDetail(detail: PipelineGraphDetail): void {
    this.scope.set(detail.scope);
    this.activeGraphId.set(detail.id);
    this.graphName.set(detail.name);
    this.graphDescription.set(detail.description ?? '');
    this.sceneBoardId.set(detail.sceneBoardId ?? null);
    this.materialKitId.set(detail.materialKitId ?? null);
    this.reelDraftId.set(detail.reelDraftId ?? null);
    this.filmSequenceId.set(detail.filmSequenceId ?? null);
    this.viewport.set(detail.graph?.viewport ?? { x: 0, y: 0, zoom: 1 });
    this.nodes.set((detail.graph?.nodes ?? []).map(n => ({ ...n, position: { ...n.position }, params: { ...n.params } })));
    this.edges.set((detail.graph?.edges ?? []).map(e => ({ ...e })));
    this.selectedNodeId.set(null);
    this.selectedNodeIds.set([]);
    this.selectedEdgeId.set(null);
    this.pendingConnectFrom.set(null);
    this.validationResult.set(null);
    this.activeRun.set(null);
    this.clearHistory();
    this.isDirty.set(false);
  }

  loadStarter(starter: PipelineStarterDto): void {
    this.scope.set(starter.scope);
    this.activeGraphId.set(null);
    this.graphName.set(starter.name);
    this.graphDescription.set(starter.description);
    this.viewport.set(starter.graph.viewport ?? { x: 0, y: 0, zoom: 1 });
    this.nodes.set(starter.graph.nodes.map(n => ({ ...n, position: { ...n.position }, params: { ...n.params } })));
    this.edges.set(starter.graph.edges.map(e => ({ ...e })));
    this.selectedNodeId.set(null);
    this.selectedNodeIds.set([]);
    this.selectedEdgeId.set(null);
    this.pendingConnectFrom.set(null);
    this.validationResult.set(null);
    this.activeRun.set(null);
    this.clearHistory();
    this.isDirty.set(true);
  }

  private captureSnapshot(): GraphHistorySnapshot {
    return {
      nodes: this.nodes().map(n => ({ ...n, position: { ...n.position }, params: structuredClone(n.params) })),
      edges: this.edges().map(e => ({ ...e })),
    };
  }

  pushHistorySnapshot(): void {
    const snap = this.captureSnapshot();
    this.undoStack.update(stack => {
      const next = [...stack, snap];
      return next.length > MAX_HISTORY_ENTRIES ? next.slice(next.length - MAX_HISTORY_ENTRIES) : next;
    });
    this.redoStack.set([]);
  }

  clearHistory(): void {
    this.undoStack.set([]);
    this.redoStack.set([]);
  }

  undo(): boolean {
    const stack = this.undoStack();
    if (stack.length === 0) return false;
    const prev = stack[stack.length - 1];
    this.redoStack.update(r => [...r, this.captureSnapshot()]);
    this.undoStack.set(stack.slice(0, -1));
    this.restoreSnapshot(prev);
    return true;
  }

  redo(): boolean {
    const stack = this.redoStack();
    if (stack.length === 0) return false;
    const next = stack[stack.length - 1];
    this.undoStack.update(u => [...u, this.captureSnapshot()]);
    this.redoStack.set(stack.slice(0, -1));
    this.restoreSnapshot(next);
    return true;
  }

  private restoreSnapshot(snap: GraphHistorySnapshot): void {
    this.nodes.set(snap.nodes.map(n => ({ ...n, position: { ...n.position }, params: structuredClone(n.params) })));
    this.edges.set(snap.edges.map(e => ({ ...e })));
    const validIds = new Set(snap.nodes.map(n => n.id));
    this.selectedNodeIds.update(ids => ids.filter(id => validIds.has(id)));
    if (this.selectedNodeId() && !validIds.has(this.selectedNodeId()!)) {
      this.selectedNodeId.set(this.selectedNodeIds()[0] ?? null);
    }
    if (this.selectedEdgeId() && !snap.edges.some(e => e.id === this.selectedEdgeId())) {
      this.selectedEdgeId.set(null);
    }
    this.isDirty.set(true);
  }

  setSelection(nodeIds: string[], edgeId: string | null = null): void {
    this.selectedNodeIds.set(nodeIds);
    this.selectedNodeId.set(nodeIds.length > 0 ? nodeIds[0] : null);
    this.selectedEdgeId.set(edgeId);
  }

  setActiveRun(run: PipelineRunDto | null): void {
    this.activeRun.set(run);
  }

  applyRunChangedEvent(ev: PipelineRunChangedEvent): boolean {
    const cur = this.activeRun();
    if (!cur || cur.id !== ev.runId) return false;
    this.activeRun.set({
      ...cur,
      status: ev.status,
      errorSummary: ev.errorSummary ?? (ev.status === 'Running' ? null : cur.errorSummary),
    });
    return true;
  }

  applyNodeChangedEvent(ev: PipelineNodeChangedEvent): boolean {
    const cur = this.activeRun();
    if (!cur || cur.id !== ev.runId) return false;
    const idx = cur.nodeRuns.findIndex(n => n.nodeId === ev.nodeId);
    if (idx < 0) return false;

    const prev = cur.nodeRuns[idx];
    const nextNodeRun: PipelineNodeRunDto = {
      ...prev,
      status: ev.status,
      progressPct: ev.progressPct ?? prev.progressPct,
      jobId: ev.jobId ?? prev.jobId,
      outputAssetId: ev.outputAssetId ?? prev.outputAssetId,
      outputClipId: ev.outputClipId ?? prev.outputClipId,
      previewUrl: ev.previewUrl ?? prev.previewUrl,
      errorMessage: ev.error ?? (ev.status === 'Running' || ev.status === 'Succeeded' || ev.status === 'Cached' ? null : prev.errorMessage),
    };
    const nextList = [...cur.nodeRuns];
    nextList[idx] = nextNodeRun;
    this.activeRun.set({ ...cur, nodeRuns: nextList });
    return true;
  }

  applyJobProgressEvent(ev: JobProgressEvent): boolean {
    const cur = this.activeRun();
    if (!cur) return false;
    const idx = cur.nodeRuns.findIndex(n => n.jobId && n.jobId === ev.jobId);
    if (idx < 0) return false;
    const prev = cur.nodeRuns[idx];
    if (prev.status === 'Succeeded' || prev.status === 'Cached' || prev.status === 'Failed') return false;
    const nextList = [...cur.nodeRuns];
    nextList[idx] = {
      ...prev,
      status: 'Running',
      progressPct: Math.max(0, Math.min(100, Math.round(ev.overallPct))),
    };
    this.activeRun.set({ ...cur, nodeRuns: nextList });
    return true;
  }

  /**
   * Builds a ready-to-run Generic revision graph pre-bound to a Library Asset or OutputClip.
   * Falls back cleanly to direct media -> sink wiring if no compatible active template exists.
   */
  bootstrapFromSource(source: SourceBootstrapInput, availableTemplates: WorkflowTemplate[]): void {
    this.newBlank('Generic');
    const shortName = source.label.length > 36 ? `${source.label.slice(0, 36)}…` : source.label;
    this.graphName.set(`Revision · ${shortName}`);

    const srcNode: PipelineNodeDto = {
      id: 'src_media',
      type: source.kind === 'asset' ? PIPELINE_NODE_TYPES.SourceAsset : PIPELINE_NODE_TYPES.SourceClip,
      label: source.label || (source.kind === 'asset' ? 'Source Asset' : 'Source Clip'),
      position: { x: 40, y: 120 },
      bypass: false,
      params:
        source.kind === 'asset'
          ? { assetId: source.id, mediaType: source.mediaType }
          : { clipId: source.id, mediaType: source.mediaType },
    };

    const nodes: PipelineNodeDto[] = [srcNode];
    const edges: PipelineEdgeDto[] = [];
    let upstreamId = srcNode.id;
    let upstreamPort = 'media';
    let upstreamType: 'Image' | 'Video' | 'Audio' = source.mediaType;
    let nextX = 330;
    let selectedId = srcNode.id;

    if (source.mediaType === 'Video') {
      const safeAtMs = source.durationMs && source.durationMs > 200 ? Math.min(500, Math.floor(source.durationMs / 2)) : 200;
      const fcNode: PipelineNodeDto = {
        id: 'frame_grab',
        type: PIPELINE_NODE_TYPES.MediaFrameCapture,
        label: 'Frame Capture',
        position: { x: nextX, y: 120 },
        bypass: false,
        params: { at_ms: safeAtMs },
      };
      nodes.push(fcNode);
      edges.push({ id: 'e_src_fc', sourceNodeId: upstreamId, sourcePort: upstreamPort, targetNodeId: fcNode.id, targetPort: 'video' });
      upstreamId = fcNode.id;
      upstreamPort = 'image';
      upstreamType = 'Image';
      nextX += 290;
    }

    // Attach first compatible active non-__external-import template accepting upstreamType
    if (upstreamType === 'Image') {
      const activeTpls = filterActiveTemplates(availableTemplates);
      let matchedTpl: WorkflowTemplate | undefined;
      let matchedInputPort: string | undefined;
      let matchedOutputPort = 'video';

      for (const tpl of activeTpls) {
        const mediaBinding = (tpl.descriptor?.bindings ?? []).find(
          b => b.type === 'media' && (!b.media?.accepts?.length || b.media.accepts.includes('Image')),
        );
        if (mediaBinding) {
          matchedTpl = tpl;
          matchedInputPort = mediaBinding.name;
          matchedOutputPort = tpl.descriptor?.outputs?.[0]?.name ?? (tpl.kind === 'other' ? 'image' : 'video');
          break;
        }
      }

      if (matchedTpl && matchedInputPort) {
        const defaultParams: Record<string, unknown> = {};
        for (const b of matchedTpl.descriptor?.bindings ?? []) {
          if (b.type === 'media') continue;
          if (b.type === 'seed') {
            defaultParams[b.name] = 42; // deterministic fixed seed for cacheable revisions
          } else if (b.default !== undefined && b.default !== null) {
            defaultParams[b.name] = b.default;
          } else if (b.name === 'prompt' || b.type === 'text') {
            defaultParams[b.name] = 'refined cinematic motion';
          }
        }
        const tplNode: PipelineNodeDto = {
          id: 'tpl_stage',
          type: PIPELINE_NODE_TYPES.TemplateRun,
          label: matchedTpl.displayName || matchedTpl.key,
          position: { x: nextX, y: 120 },
          bypass: false,
          templateId: matchedTpl.id,
          templateKey: matchedTpl.key,
          templateSha256: matchedTpl.workflowSha256 ?? null,
          params: defaultParams,
        };
        nodes.push(tplNode);
        edges.push({
          id: 'e_up_tpl',
          sourceNodeId: upstreamId,
          sourcePort: upstreamPort,
          targetNodeId: tplNode.id,
          targetPort: matchedInputPort,
        });
        upstreamId = tplNode.id;
        upstreamPort = matchedOutputPort;
        selectedId = tplNode.id;
        nextX += 300;
      }
    }

    const sinkNode: PipelineNodeDto = {
      id: 'sink_save',
      type: PIPELINE_NODE_TYPES.SinkSaveAsset,
      label: 'Save Revision to Library',
      position: { x: nextX, y: 120 },
      bypass: false,
      params: {},
    };
    nodes.push(sinkNode);
    edges.push({ id: 'e_up_sink', sourceNodeId: upstreamId, sourcePort: upstreamPort, targetNodeId: sinkNode.id, targetPort: 'media' });

    this.nodes.set(nodes);
    this.edges.set(edges);
    this.selectedNodeId.set(selectedId);
    this.isDirty.set(true);
  }

  toGraphJson(): PipelineGraphJson {
    return {
      schemaVersion: PIPELINE_SCHEMA_VERSION,
      viewport: { ...this.viewport() },
      nodes: this.nodes().map(n => ({
        id: n.id,
        type: n.type,
        label: n.label,
        position: { x: Math.round(n.position.x), y: Math.round(n.position.y) },
        bypass: Boolean(n.bypass),
        templateId: n.templateId ?? null,
        templateKey: n.templateKey ?? null,
        templateSha256: n.templateSha256 ?? null,
        params: { ...n.params },
      })),
      edges: this.edges().map(e => ({
        id: e.id,
        sourceNodeId: e.sourceNodeId,
        sourcePort: e.sourcePort,
        targetNodeId: e.targetNodeId,
        targetPort: e.targetPort,
      })),
    };
  }

  addStaticNode(type: string, position?: { x: number; y: number }): PipelineNodeDto | null {
    const def = getStaticNodeDefinition(type);
    if (!def) return null;

    this.pushHistorySnapshot();
    const pos = position ?? this.computeNextPosition();
    const id = this.generateNodeId(type.replace('.', '_'));
    const node: PipelineNodeDto = {
      id,
      type: def.type,
      label: def.label,
      position: pos,
      bypass: false,
      params: { ...def.defaultParams },
    };
    this.nodes.update(list => [...list, node]);
    this.setSelection([id], null);
    this.isDirty.set(true);
    return node;
  }

  addTemplateNode(tpl: WorkflowTemplate, position?: { x: number; y: number }): PipelineNodeDto {
    this.pushHistorySnapshot();
    const pos = position ?? this.computeNextPosition();
    const id = this.generateNodeId(`tpl_${tpl.key.replace(/[^a-z0-9]/gi, '_')}`);
    const defaultParams: Record<string, unknown> = {};
    for (const b of tpl.descriptor?.bindings ?? []) {
      if (b.type !== 'media' && b.default !== undefined && b.default !== null) {
        defaultParams[b.name] = b.default;
      }
    }

    const node: PipelineNodeDto = {
      id,
      type: PIPELINE_NODE_TYPES.TemplateRun,
      label: tpl.displayName || tpl.key,
      position: pos,
      bypass: false,
      templateId: tpl.id,
      templateKey: tpl.key,
      templateSha256: tpl.workflowSha256 ?? null,
      params: defaultParams,
    };
    this.nodes.update(list => [...list, node]);
    this.setSelection([id], null);
    this.isDirty.set(true);
    return node;
  }

  removeNode(nodeId: string): void {
    this.pushHistorySnapshot();
    this.nodes.update(list => list.filter(n => n.id !== nodeId));
    this.edges.update(list => list.filter(e => e.sourceNodeId !== nodeId && e.targetNodeId !== nodeId));
    this.selectedNodeIds.update(ids => ids.filter(id => id !== nodeId));
    if (this.selectedNodeId() === nodeId) this.selectedNodeId.set(this.selectedNodeIds()[0] ?? null);
    if (this.pendingConnectFrom()?.nodeId === nodeId) this.pendingConnectFrom.set(null);
    this.isDirty.set(true);
  }

  duplicateSelected(): PipelineNodeDto[] {
    const ids = this.selectedNodeIds().length > 0
      ? this.selectedNodeIds()
      : this.selectedNodeId()
        ? [this.selectedNodeId()!]
        : [];
    if (ids.length === 0) return [];

    const idSet = new Set(ids);
    const originals = this.nodes().filter(n => idSet.has(n.id));
    if (originals.length === 0) return [];

    this.pushHistorySnapshot();
    const idMap = new Map<string, string>();
    const existingIds = new Set(this.nodes().map(n => n.id));
    const clones: PipelineNodeDto[] = [];

    for (const orig of originals) {
      let i = 1;
      let nextId = `${orig.id}_copy`;
      while (existingIds.has(nextId)) {
        i++;
        nextId = `${orig.id}_copy${i}`;
      }
      existingIds.add(nextId);
      idMap.set(orig.id, nextId);
      clones.push({
        ...orig,
        id: nextId,
        position: { x: Math.round(orig.position.x + 32), y: Math.round(orig.position.y + 32) },
        params: structuredClone(orig.params),
      });
    }

    // Clone internal edges between duplicated nodes
    const clonedEdges: PipelineEdgeDto[] = this.edges()
      .filter(e => idMap.has(e.sourceNodeId) && idMap.has(e.targetNodeId))
      .map(e => ({
        id: `e_${Date.now().toString(36)}_${Math.random().toString(36).slice(2, 6)}`,
        sourceNodeId: idMap.get(e.sourceNodeId)!,
        sourcePort: e.sourcePort,
        targetNodeId: idMap.get(e.targetNodeId)!,
        targetPort: e.targetPort,
      }));

    this.nodes.update(list => [...list, ...clones]);
    if (clonedEdges.length > 0) this.edges.update(list => [...list, ...clonedEdges]);
    this.setSelection(clones.map(c => c.id), null);
    this.isDirty.set(true);
    return clones;
  }

  toggleBypassSelected(): { toggled: number; skipped: number } {
    const ids = this.selectedNodeIds().length > 0
      ? this.selectedNodeIds()
      : this.selectedNodeId()
        ? [this.selectedNodeId()!]
        : [];
    if (ids.length === 0) return { toggled: 0, skipped: 0 };

    const idSet = new Set(ids);
    let toggled = 0;
    let skipped = 0;

    for (const n of this.nodes()) {
      if (!idSet.has(n.id)) continue;
      if (resolveNodePorts(n, this.templates(), this.assets(), this.clips()).canBypass) toggled++;
      else skipped++;
    }

    if (toggled === 0) return { toggled, skipped };

    this.pushHistorySnapshot();
    this.nodes.update(list =>
      list.map(n => {
        if (!idSet.has(n.id)) return n;
        const canBypass = resolveNodePorts(n, this.templates(), this.assets(), this.clips()).canBypass;
        return canBypass ? { ...n, bypass: !n.bypass } : n;
      }),
    );
    this.isDirty.set(true);
    return { toggled, skipped };
  }

  deleteSelected(): boolean {
    const ids = this.selectedNodeIds().length > 0
      ? this.selectedNodeIds()
      : this.selectedNodeId()
        ? [this.selectedNodeId()!]
        : [];

    if (ids.length > 0) {
      this.pushHistorySnapshot();
      const idSet = new Set(ids);
      this.nodes.update(list => list.filter(n => !idSet.has(n.id)));
      this.edges.update(list => list.filter(e => !idSet.has(e.sourceNodeId) && !idSet.has(e.targetNodeId)));
      this.setSelection([], null);
      this.pendingConnectFrom.set(null);
      this.isDirty.set(true);
      return true;
    }

    const edgeId = this.selectedEdgeId();
    if (edgeId) {
      this.disconnectEdge(edgeId);
      return true;
    }

    return false;
  }

  applyNodePositions(positions: { id: string; position: { x: number; y: number } }[]): void {
    if (positions.length === 0) return;
    this.pushHistorySnapshot();
    const posMap = new Map(positions.map(p => [p.id, { x: Math.round(p.position.x), y: Math.round(p.position.y) }]));
    this.nodes.update(list =>
      list.map(n => {
        const next = posMap.get(n.id);
        return next ? { ...n, position: next } : n;
      }),
    );
    this.isDirty.set(true);
  }

  moveNode(nodeId: string, x: number, y: number): void {
    this.nodes.update(list =>
      list.map(n => (n.id === nodeId ? { ...n, position: { x: Math.round(x), y: Math.round(y) } } : n)),
    );
    this.isDirty.set(true);
  }

  updateNodeLabel(nodeId: string, label: string): void {
    this.nodes.update(list => list.map(n => (n.id === nodeId ? { ...n, label } : n)));
    this.isDirty.set(true);
  }

  updateNodeParam(nodeId: string, key: string, value: unknown): void {
    this.nodes.update(list =>
      list.map(n => (n.id === nodeId ? { ...n, params: { ...n.params, [key]: value } } : n)),
    );
    this.isDirty.set(true);
  }

  toggleNodeBypass(nodeId: string): void {
    const target = this.nodes().find(n => n.id === nodeId);
    if (!target) return;
    const ports = resolveNodePorts(target, this.templates(), this.assets(), this.clips());
    if (!ports.canBypass) return;
    this.pushHistorySnapshot();
    this.nodes.update(list => list.map(n => (n.id === nodeId ? { ...n, bypass: !n.bypass } : n)));
    this.isDirty.set(true);
  }

  upgradeTemplateNode(nodeId: string, targetTemplate: WorkflowTemplate): void {
    this.pushHistorySnapshot();
    const validInputNames = new Set((targetTemplate.descriptor?.bindings ?? []).map(b => b.name));
    const validOutputNames = new Set(
      (targetTemplate.descriptor?.outputs ?? []).map(o => o.name),
    );

    this.nodes.update(list =>
      list.map(n =>
        n.id === nodeId
          ? {
              ...n,
              templateId: targetTemplate.id,
              templateKey: targetTemplate.key,
              templateSha256: targetTemplate.workflowSha256 ?? null,
            }
          : n,
      ),
    );

    // Prune edges pointing to dropped ports on upgrade only if outputs were declared
    this.edges.update(list =>
      list.filter(e => {
        if (e.targetNodeId === nodeId && !validInputNames.has(e.targetPort)) return false;
        if (e.sourceNodeId === nodeId && validOutputNames.size > 0 && !validOutputNames.has(e.sourcePort)) return false;
        return true;
      }),
    );

    this.isDirty.set(true);
  }

  connectPorts(sourceNodeId: string, sourcePort: string, targetNodeId: string, targetPort: string): ConnectOutcome {
    if (sourceNodeId === targetNodeId) {
      return { ok: false, reason: 'Self-loop connections are not allowed.' };
    }

    const srcNode = this.nodes().find(n => n.id === sourceNodeId);
    const tgtNode = this.nodes().find(n => n.id === targetNodeId);
    if (!srcNode || !tgtNode) {
      return { ok: false, reason: 'Source or target node does not exist.' };
    }

    const srcSpec = resolveNodePorts(srcNode, this.templates(), this.assets(), this.clips()).outputs.find(
      p => p.name === sourcePort,
    );
    const tgtSpec = resolveNodePorts(tgtNode, this.templates(), this.assets(), this.clips()).inputs.find(
      p => p.name === targetPort,
    );
    if (!srcSpec || !tgtSpec) {
      return { ok: false, reason: 'Referenced port does not exist.' };
    }

    if (!arePortsCompatible(srcSpec.type, srcSpec.accepts, tgtSpec.type, tgtSpec.accepts)) {
      return { ok: false, reason: `Incompatible types: ${srcSpec.type} → ${tgtSpec.type}.` };
    }

    const duplicate = this.edges().some(
      e =>
        e.sourceNodeId === sourceNodeId &&
        e.sourcePort === sourcePort &&
        e.targetNodeId === targetNodeId &&
        e.targetPort === targetPort,
    );
    if (duplicate) {
      return { ok: false, reason: 'Connection already exists.' };
    }

    const existingOnTarget = this.edges().filter(
      e => e.targetNodeId === targetNodeId && e.targetPort === targetPort,
    );

    let nextEdges = this.edges();
    if (tgtSpec.maxCardinality === 1 && existingOnTarget.length > 0) {
      // Replace single-slot wire cleanly
      nextEdges = nextEdges.filter(e => !(e.targetNodeId === targetNodeId && e.targetPort === targetPort));
    } else if (existingOnTarget.length >= tgtSpec.maxCardinality) {
      return { ok: false, reason: `Input '${targetPort}' accepts at most ${tgtSpec.maxCardinality} wire(s).` };
    }

    const edge: PipelineEdgeDto = {
      id: `e_${Date.now().toString(36)}_${Math.random().toString(36).slice(2, 6)}`,
      sourceNodeId,
      sourcePort,
      targetNodeId,
      targetPort,
    };

    this.pushHistorySnapshot();
    this.edges.set([...nextEdges, edge]);
    this.pendingConnectFrom.set(null);
    this.isDirty.set(true);
    return { ok: true, edge };
  }

  disconnectEdge(edgeId: string): void {
    this.pushHistorySnapshot();
    this.edges.update(list => list.filter(e => e.id !== edgeId));
    if (this.selectedEdgeId() === edgeId) this.selectedEdgeId.set(null);
    this.isDirty.set(true);
  }

  disconnectInputPort(nodeId: string, portName: string): void {
    this.pushHistorySnapshot();
    this.edges.update(list => list.filter(e => !(e.targetNodeId === nodeId && e.targetPort === portName)));
    this.isDirty.set(true);
  }

  private computeNextPosition(): { x: number; y: number } {
    const count = this.nodes().length;
    const col = count % 4;
    const row = Math.floor(count / 4);
    return { x: 80 + col * 290, y: 80 + row * 210 };
  }

  private generateNodeId(prefix: string): string {
    const existing = new Set(this.nodes().map(n => n.id));
    let i = this.nodes().length + 1;
    let candidate = `${prefix}_${i}`;
    while (existing.has(candidate)) {
      i++;
      candidate = `${prefix}_${i}`;
    }
    return candidate;
  }
}
