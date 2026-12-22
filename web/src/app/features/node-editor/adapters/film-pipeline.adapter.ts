import {
  LookbookSubject,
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

export interface FilmBootstrapOptions {
  sceneBoardId: string;
  sceneLabel?: string;
  lookbook?: LookbookSubject | null;
  lookbookSubjectId?: string | null;
  shotCode?: string | null;
  sequenceId?: string | null;
  templates: WorkflowTemplate[];
}

export interface FilmBootstrapResult {
  name: string;
  graph: PipelineGraphJson;
  selectedNodeId: string;
}

/**
 * Pure Film Studio pipeline graph builder.
 * Generates a ready-to-run Film-scoped graph (strictly zero Reel nodes)
 * using non-null default parameters and a deterministic fixed seed.
 */
export function buildFilmStarterGraph(opts: FilmBootstrapOptions): FilmBootstrapResult {
  const nodes: PipelineNodeDto[] = [];
  const edges: PipelineEdgeDto[] = [];

  const shotCode = opts.shotCode?.trim() || 'SH010';
  const lookbookId = opts.lookbook?.id ?? opts.lookbookSubjectId ?? '';
  const hasLookbook = Boolean(lookbookId);

  if (hasLookbook) {
    nodes.push({
      id: 'ctx_lookbook',
      type: PIPELINE_NODE_TYPES.ContextLookbook,
      label: opts.lookbook?.name || 'Lookbook Anchor',
      position: { x: 40, y: 40 },
      bypass: false,
      params: { lookbookSubjectId: lookbookId },
    });
  }

  nodes.push({
    id: 'ctx_scene',
    type: PIPELINE_NODE_TYPES.ContextSceneBoard,
    label: opts.sceneLabel ? `Scene ${opts.sceneLabel}` : 'Scene Board',
    position: { x: 40, y: hasLookbook ? 210 : 120 },
    bypass: false,
    params: {
      sceneBoardId: opts.sceneBoardId,
      shotCode,
      prompt: '',
    },
  });

  const activeTpls = filterActiveTemplates(opts.templates);
  const t2vTpl = activeTpls.find(t => t.kind === 't2v');
  const i2vTpl = activeTpls.find(t => t.kind === 'i2v');
  const chosenTpl = hasLookbook && opts.lookbook?.primaryReferenceAssetId && i2vTpl
    ? i2vTpl
    : t2vTpl ?? i2vTpl ?? activeTpls[0];

  let upstreamId = 'ctx_scene';
  let upstreamPort = 'text';
  let selectedNodeId = 'ctx_scene';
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
        defaultParams[b.name] = 'cinematic establishing film shot';
      }
    }

    const outPort = chosenTpl.descriptor?.outputs?.[0]?.name ?? (chosenTpl.kind === 'other' ? 'image' : 'video');
    const tplNode: PipelineNodeDto = {
      id: 'tpl_film_shot',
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

    // Wire prompt from scene board if template accepts prompt/text
    const promptBinding = (chosenTpl.descriptor?.bindings ?? []).find(
      b => b.name === 'prompt' || b.type === 'text',
    );
    if (promptBinding) {
      edges.push({
        id: 'e_scene_prompt',
        sourceNodeId: 'ctx_scene',
        sourcePort: 'text',
        targetNodeId: tplNode.id,
        targetPort: promptBinding.name,
      });
    }

    // Wire lookbook ref image when present and template accepts Image
    const imageBinding = (chosenTpl.descriptor?.bindings ?? []).find(
      b => b.type === 'media' && (!b.media?.accepts?.length || b.media.accepts.includes('Image')),
    );
    if (hasLookbook && opts.lookbook?.primaryReferenceAssetId && imageBinding) {
      edges.push({
        id: 'e_lb_img',
        sourceNodeId: 'ctx_lookbook',
        sourcePort: 'image',
        targetNodeId: tplNode.id,
        targetPort: imageBinding.name,
      });
    }

    upstreamId = tplNode.id;
    upstreamPort = outPort;
    sinkX = 640;
  }

  nodes.push({
    id: 'sink_take',
    type: PIPELINE_NODE_TYPES.SinkSceneTake,
    label: `Scene Take · ${shotCode}`,
    position: { x: sinkX, y: opts.sequenceId ? 50 : 120 },
    bypass: false,
    params: {
      sceneBoardId: opts.sceneBoardId,
      shotCode,
      ...(lookbookId ? { lookbookSubjectId: lookbookId } : {}),
    },
  });

  if (upstreamPort !== 'text') {
    edges.push({
      id: 'e_up_take',
      sourceNodeId: upstreamId,
      sourcePort: upstreamPort,
      targetNodeId: 'sink_take',
      targetPort: 'media',
    });
  }

  if (opts.sequenceId) {
    nodes.push({
      id: 'sink_seq',
      type: PIPELINE_NODE_TYPES.SinkSequenceClip,
      label: 'Append to Sequence',
      position: { x: sinkX, y: 210 },
      bypass: false,
      params: { filmSequenceId: opts.sequenceId },
    });
    if (upstreamPort !== 'text') {
      edges.push({
        id: 'e_up_seq',
        sourceNodeId: upstreamId,
        sourcePort: upstreamPort,
        targetNodeId: 'sink_seq',
        targetPort: 'media',
      });
    }
  }

  return {
    name: `Film · ${opts.sceneLabel || shotCode}`,
    selectedNodeId,
    graph: {
      schemaVersion: PIPELINE_SCHEMA_VERSION,
      viewport: { x: 0, y: 0, zoom: 1 },
      nodes,
      edges,
    },
  };
}
