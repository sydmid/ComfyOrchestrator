import {
  PipelineEdgeDto,
  PipelineGraphJson,
  PipelineNodeDto,
  WorkflowTemplate,
} from '../../../core/models';
import {
  PIPELINE_NODE_TYPES,
  PIPELINE_SCHEMA_VERSION,
  filterActiveTemplates,
} from '../node-type-registry';

export interface ReelBootstrapOptions {
  materialKitId: string;
  kitLabel?: string;
  reelDraftId?: string | null;
  shotArchetype?: string | null;
  hasShowroomImage?: boolean;
  templates: WorkflowTemplate[];
}

export interface ReelBootstrapResult {
  name: string;
  graph: PipelineGraphJson;
  selectedNodeId: string;
}

/**
 * Pure Reel Factory pipeline graph builder.
 * Generates a ready-to-run Reels-scoped graph (strictly zero Film nodes)
 * using non-null default parameters and a deterministic fixed seed.
 */
export function buildReelStarterGraph(opts: ReelBootstrapOptions): ReelBootstrapResult {
  const nodes: PipelineNodeDto[] = [];
  const edges: PipelineEdgeDto[] = [];
  const archetype = opts.shotArchetype?.trim() || 'HookMacro';

  nodes.push({
    id: 'ctx_kit',
    type: PIPELINE_NODE_TYPES.ContextMaterialKit,
    label: opts.kitLabel || 'Material Kit',
    position: { x: 40, y: 120 },
    bypass: false,
    params: { materialKitId: opts.materialKitId },
  });

  const activeTpls = filterActiveTemplates(opts.templates);
  const i2vTpl = activeTpls.find(t => t.kind === 'i2v');
  const t2vTpl = activeTpls.find(t => t.kind === 't2v');
  const chosenTpl = opts.hasShowroomImage && i2vTpl ? i2vTpl : t2vTpl ?? i2vTpl ?? activeTpls[0];

  let upstreamId = 'ctx_kit';
  let upstreamPort = 'image';
  let selectedNodeId = 'ctx_kit';
  let sinkX = 620;

  if (chosenTpl) {
    const defaultParams: Record<string, unknown> = {};
    for (const b of chosenTpl.descriptor?.bindings ?? []) {
      if (b.type === 'media') continue;
      if (b.type === 'seed') {
        defaultParams[b.name] = 42;
      } else if (b.default !== undefined && b.default !== null) {
        defaultParams[b.name] = b.default;
      } else if (b.name === 'prompt' || b.type === 'text') {
        defaultParams[b.name] = 'luxury architectural material showroom macro reveal';
      }
    }

    const outPort = chosenTpl.descriptor?.outputs?.[0]?.name ?? (chosenTpl.kind === 'other' ? 'image' : 'video');
    const tplNode: PipelineNodeDto = {
      id: 'tpl_reel_shot',
      type: PIPELINE_NODE_TYPES.TemplateRun,
      label: chosenTpl.displayName || chosenTpl.key,
      position: { x: 330, y: 120 },
      bypass: false,
      templateId: chosenTpl.id,
      templateKey: chosenTpl.key,
      templateSha256: chosenTpl.workflowSha256 ?? null,
      params: defaultParams,
    };
    nodes.push(tplNode);
    selectedNodeId = tplNode.id;

    const imageBinding = (chosenTpl.descriptor?.bindings ?? []).find(
      b => b.type === 'media' && (!b.media?.accepts?.length || b.media.accepts.includes('Image')),
    );
    if (imageBinding) {
      edges.push({
        id: 'e_kit_img',
        sourceNodeId: 'ctx_kit',
        sourcePort: 'image',
        targetNodeId: tplNode.id,
        targetPort: imageBinding.name,
      });
    }

    const promptBinding = (chosenTpl.descriptor?.bindings ?? []).find(
      b => b.name === 'prompt' || b.type === 'text',
    );
    if (promptBinding) {
      edges.push({
        id: 'e_kit_prompt',
        sourceNodeId: 'ctx_kit',
        sourcePort: 'text',
        targetNodeId: tplNode.id,
        targetPort: promptBinding.name,
      });
    }

    upstreamId = tplNode.id;
    upstreamPort = outPort;
    sinkX = 640;
  }

  if (opts.reelDraftId) {
    nodes.push({
      id: 'sink_reel',
      type: PIPELINE_NODE_TYPES.SinkReelSlot,
      label: `Reel Slot · ${archetype}`,
      position: { x: sinkX, y: 120 },
      bypass: false,
      params: {
        reelDraftId: opts.reelDraftId,
        shotArchetype: archetype,
      },
    });
    edges.push({
      id: 'e_up_slot',
      sourceNodeId: upstreamId,
      sourcePort: upstreamPort,
      targetNodeId: 'sink_reel',
      targetPort: 'media',
    });
  } else {
    nodes.push({
      id: 'sink_save',
      type: PIPELINE_NODE_TYPES.SinkSaveAsset,
      label: 'Save Reel Asset',
      position: { x: sinkX, y: 120 },
      bypass: false,
      params: {},
    });
    edges.push({
      id: 'e_up_save',
      sourceNodeId: upstreamId,
      sourcePort: upstreamPort,
      targetNodeId: 'sink_save',
      targetPort: 'media',
    });
  }

  return {
    name: `Reel · ${opts.kitLabel || archetype}`,
    selectedNodeId,
    graph: {
      schemaVersion: PIPELINE_SCHEMA_VERSION,
      viewport: { x: 0, y: 0, zoom: 1 },
      nodes,
      edges,
    },
  };
}
