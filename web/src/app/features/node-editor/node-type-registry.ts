import {
  Asset,
  OutputClip,
  PipelineEdgeDto,
  PipelineNodeDto,
  PipelineScope,
  WorkflowTemplate,
} from '../../core/models';

export const EXTERNAL_IMPORT_TEMPLATE_KEY = '__external-import';
export const PIPELINE_SCHEMA_VERSION = 1;

export type NodeCategory = 'Sources' | 'Active Templates' | 'Media & FFmpeg' | 'Context' | 'Outputs & Sinks';

export type PortDataType =
  | 'Image'
  | 'Video'
  | 'Audio'
  | 'Media'
  | 'Text'
  | 'String'
  | 'Int'
  | 'Float'
  | 'Bool'
  | 'Enum'
  | 'Seed';

export interface NodePortSpec {
  name: string;
  label: string;
  type: PortDataType;
  required: boolean;
  accepts?: ('Image' | 'Video' | 'Audio')[];
  maxCardinality: number;
  isMulti: boolean;
}

export interface NodeTypeDefinition {
  type: string;
  label: string;
  shortTag: string;
  category: NodeCategory;
  description: string;
  scopeOnly?: 'Film' | 'Reels';
  canBypass: boolean;
  defaultParams: Record<string, unknown>;
  inputs: NodePortSpec[];
  outputs: NodePortSpec[];
}

export interface PortVisualStyle {
  color: string;
  shape: 'circle' | 'diamond' | 'square' | 'hexagon' | 'triangle';
}

export interface TemplateDriftInfo {
  templateMissing: boolean;
  hasNewerActive: boolean;
  shaChanged: boolean;
  currentTemplate?: WorkflowTemplate;
  latestActiveTemplate?: WorkflowTemplate;
  missingInputPorts: string[];
  missingOutputPorts: string[];
}

export const PIPELINE_NODE_TYPES = {
  SourceAsset: 'source.asset',
  SourceClip: 'source.clip',
  SourcePrompt: 'source.prompt',
  SourceParam: 'source.param',
  TemplateRun: 'template.run',
  MediaFrameCapture: 'media.frame_capture',
  MediaTrim: 'media.trim',
  MediaAssemble: 'media.assemble',
  ContextLookbook: 'context.lookbook',
  ContextSceneBoard: 'context.scene_board',
  ContextMaterialKit: 'context.material_kit',
  SinkSaveAsset: 'sink.save_asset',
  SinkSceneTake: 'sink.scene_take',
  SinkSequenceClip: 'sink.sequence_clip',
  SinkReelSlot: 'sink.reel_slot',
} as const;

export function makeInputConnectorId(nodeId: string, portName: string): string {
  return `${nodeId}::in::${portName}`;
}

export function makeOutputConnectorId(nodeId: string, portName: string): string {
  return `${nodeId}::out::${portName}`;
}

export function parseConnectorId(connectorId: string): { nodeId: string; dir: 'in' | 'out'; portName: string } | null {
  const match = /^(.+?)::(in|out)::(.+)$/.exec(connectorId);
  if (!match) return null;
  return { nodeId: match[1], dir: match[2] as 'in' | 'out', portName: match[3] };
}

export function normalizePortType(raw: string): PortDataType {
  switch (raw.trim().toLowerCase()) {
    case 'image': return 'Image';
    case 'video': return 'Video';
    case 'audio': return 'Audio';
    case 'media': return 'Media';
    case 'text': return 'Text';
    case 'string': return 'String';
    case 'int': return 'Int';
    case 'float': return 'Float';
    case 'bool': return 'Bool';
    case 'enum': return 'Enum';
    case 'seed': return 'Seed';
    default: return 'String';
  }
}

export function getPortVisualStyle(type: PortDataType): PortVisualStyle {
  switch (type) {
    case 'Video': return { color: 'var(--cyan)', shape: 'circle' };
    case 'Image': return { color: 'var(--ok)', shape: 'circle' };
    case 'Audio': return { color: 'var(--warn)', shape: 'circle' };
    case 'Media': return { color: '#94a3b8', shape: 'circle' };
    case 'Text':
    case 'String': return { color: '#a78bfa', shape: 'diamond' };
    case 'Int':
    case 'Float': return { color: '#60a5fa', shape: 'square' };
    case 'Seed': return { color: '#f472b6', shape: 'hexagon' };
    case 'Bool': return { color: '#cbd5e1', shape: 'triangle' };
    case 'Enum': return { color: '#fb923c', shape: 'square' };
  }
}

export function connectorCategoryForPort(port: Pick<NodePortSpec, 'type' | 'accepts'>): string {
  if (port.type === 'Media' && port.accepts && port.accepts.length > 0) {
    const sorted = [...port.accepts].sort();
    return `cat:Media:${sorted.join(',')}`;
  }
  return `cat:${port.type}`;
}

/**
 * Mirrors backend PipelinePortTypes.AreCompatible 1:1.
 */
export function arePortsCompatible(
  sourceType: PortDataType,
  sourceAccepts: readonly string[] | undefined,
  targetType: PortDataType,
  targetAccepts: readonly string[] | undefined,
): boolean {
  const s = normalizePortType(sourceType);
  const t = normalizePortType(targetType);

  if (s === t) {
    if (s === 'Media' && targetAccepts && targetAccepts.length > 0 && sourceAccepts && sourceAccepts.length > 0) {
      return sourceAccepts.some(a => targetAccepts.some(b => b.toLowerCase() === a.toLowerCase()));
    }
    return true;
  }

  // Numeric widening
  if (s === 'Int' && t === 'Float') return true;
  if (s === 'Seed' && t === 'Int') return true;

  // Text / String compatibility
  if ((s === 'Text' && t === 'String') || (s === 'String' && t === 'Text')) return true;
  if (s === 'Enum' && t === 'String') return true;

  // Concrete media -> Media slot checked against targetAccepts
  if (t === 'Media' && (s === 'Image' || s === 'Video' || s === 'Audio')) {
    if (!targetAccepts || targetAccepts.length === 0) return true;
    return targetAccepts.some(a => a.toLowerCase() === s.toLowerCase());
  }

  // Generic Media output -> concrete media target (only if accepts overlaps)
  if (s === 'Media' && (t === 'Image' || t === 'Video' || t === 'Audio')) {
    if (!sourceAccepts || sourceAccepts.length === 0) return true;
    return sourceAccepts.some(a => a.toLowerCase() === t.toLowerCase());
  }

  return false;
}

export function computeConnectableCategories(
  sourcePort: Pick<NodePortSpec, 'type' | 'accepts'>,
  allTargetPorts: readonly Pick<NodePortSpec, 'type' | 'accepts'>[],
): string[] {
  const allowed = new Set<string>();
  for (const target of allTargetPorts) {
    if (arePortsCompatible(sourcePort.type, sourcePort.accepts, target.type, target.accepts)) {
      allowed.add(connectorCategoryForPort(target));
    }
  }
  return Array.from(allowed);
}

export const STATIC_NODE_DEFINITIONS: readonly NodeTypeDefinition[] = [
  {
    type: PIPELINE_NODE_TYPES.SourceAsset,
    label: 'Library Asset',
    shortTag: 'SRC',
    category: 'Sources',
    description: 'Load an Image, Video, or Audio asset from Library.',
    canBypass: false,
    defaultParams: { assetId: '', mediaType: 'Video' },
    inputs: [],
    outputs: [{ name: 'media', label: 'media', type: 'Media', required: false, maxCardinality: 1, isMulti: false }],
  },
  {
    type: PIPELINE_NODE_TYPES.SourceClip,
    label: 'Output Clip',
    shortTag: 'CLIP',
    category: 'Sources',
    description: 'Load a rendered OutputClip from Gallery.',
    canBypass: false,
    defaultParams: { clipId: '', mediaType: 'Video' },
    inputs: [],
    outputs: [{ name: 'media', label: 'media', type: 'Media', required: false, maxCardinality: 1, isMulti: false }],
  },
  {
    type: PIPELINE_NODE_TYPES.SourcePrompt,
    label: 'Prompt Text',
    shortTag: 'TXT',
    category: 'Sources',
    description: 'Reusable text prompt block fed into templates.',
    canBypass: false,
    defaultParams: { text: '' },
    inputs: [],
    outputs: [{ name: 'text', label: 'text', type: 'Text', required: false, maxCardinality: 1, isMulti: false }],
  },
  {
    type: PIPELINE_NODE_TYPES.SourceParam,
    label: 'Typed Parameter',
    shortTag: 'PRM',
    category: 'Sources',
    description: 'Constant seed, integer, float, boolean, or string parameter.',
    canBypass: false,
    defaultParams: { paramType: 'Int', value: 8 },
    inputs: [],
    outputs: [{ name: 'value', label: 'value', type: 'Int', required: false, maxCardinality: 1, isMulti: false }],
  },
  {
    type: PIPELINE_NODE_TYPES.MediaFrameCapture,
    label: 'Frame Capture',
    shortTag: 'FFMPEG',
    category: 'Media & FFmpeg',
    description: 'Extract a PNG frame from a video at a timestamp.',
    canBypass: true,
    defaultParams: { at_ms: 1000 },
    inputs: [
      { name: 'video', label: 'video', type: 'Video', required: true, maxCardinality: 1, isMulti: false },
      { name: 'at_ms', label: 'at_ms', type: 'Int', required: false, maxCardinality: 1, isMulti: false },
    ],
    outputs: [{ name: 'image', label: 'image', type: 'Image', required: false, maxCardinality: 1, isMulti: false }],
  },
  {
    type: PIPELINE_NODE_TYPES.MediaTrim,
    label: 'Trim Video',
    shortTag: 'FFMPEG',
    category: 'Media & FFmpeg',
    description: 'Trim a video clip between start_ms and end_ms.',
    canBypass: true,
    defaultParams: { start_ms: 0, end_ms: 3000 },
    inputs: [
      { name: 'video', label: 'video', type: 'Video', required: true, maxCardinality: 1, isMulti: false },
      { name: 'start_ms', label: 'start_ms', type: 'Int', required: false, maxCardinality: 1, isMulti: false },
      { name: 'end_ms', label: 'end_ms', type: 'Int', required: false, maxCardinality: 1, isMulti: false },
    ],
    outputs: [{ name: 'video', label: 'video', type: 'Video', required: false, maxCardinality: 1, isMulti: false }],
  },
  {
    type: PIPELINE_NODE_TYPES.MediaAssemble,
    label: 'Assemble (-an)',
    shortTag: 'FFMPEG',
    category: 'Media & FFmpeg',
    description: 'Concatenate ordered silent clips/images into an MP4.',
    canBypass: true,
    defaultParams: {},
    inputs: [
      {
        name: 'clips',
        label: 'clips[]',
        type: 'Media',
        required: true,
        accepts: ['Video', 'Image'],
        maxCardinality: 32,
        isMulti: true,
      },
    ],
    outputs: [{ name: 'video', label: 'video', type: 'Video', required: false, maxCardinality: 1, isMulti: false }],
  },
  {
    type: PIPELINE_NODE_TYPES.ContextLookbook,
    label: 'Lookbook Anchor',
    shortTag: 'FILM',
    category: 'Context',
    description: 'Provides Lookbook continuity ref image & prompt anchor.',
    scopeOnly: 'Film',
    canBypass: false,
    defaultParams: { lookbookSubjectId: '' },
    inputs: [],
    outputs: [
      { name: 'image', label: 'image', type: 'Image', required: false, maxCardinality: 1, isMulti: false },
      { name: 'text', label: 'text', type: 'Text', required: false, maxCardinality: 1, isMulti: false },
    ],
  },
  {
    type: PIPELINE_NODE_TYPES.ContextSceneBoard,
    label: 'Scene Board Context',
    shortTag: 'FILM',
    category: 'Context',
    description: 'Provides Scene Board prompt context & shot code.',
    scopeOnly: 'Film',
    canBypass: false,
    defaultParams: { sceneBoardId: '', shotCode: '', prompt: '' },
    inputs: [],
    outputs: [
      { name: 'text', label: 'text', type: 'Text', required: false, maxCardinality: 1, isMulti: false },
      { name: 'shot_code', label: 'shot_code', type: 'String', required: false, maxCardinality: 1, isMulti: false },
    ],
  },
  {
    type: PIPELINE_NODE_TYPES.ContextMaterialKit,
    label: 'Material Kit',
    shortTag: 'REEL',
    category: 'Context',
    description: 'Provides showroom photo & Farsi hook claim.',
    scopeOnly: 'Reels',
    canBypass: false,
    defaultParams: { materialKitId: '' },
    inputs: [],
    outputs: [
      { name: 'image', label: 'image', type: 'Image', required: false, maxCardinality: 1, isMulti: false },
      { name: 'text', label: 'text', type: 'Text', required: false, maxCardinality: 1, isMulti: false },
    ],
  },
  {
    type: PIPELINE_NODE_TYPES.SinkSaveAsset,
    label: 'Save to Library',
    shortTag: 'SINK',
    category: 'Outputs & Sinks',
    description: 'Save final Video, Image, or Audio output into Library.',
    canBypass: false,
    defaultParams: {},
    inputs: [
      {
        name: 'media',
        label: 'media',
        type: 'Media',
        required: true,
        accepts: ['Image', 'Video', 'Audio'],
        maxCardinality: 1,
        isMulti: false,
      },
    ],
    outputs: [],
  },
  {
    type: PIPELINE_NODE_TYPES.SinkSceneTake,
    label: 'Save Scene Take',
    shortTag: 'FILM',
    category: 'Outputs & Sinks',
    description: 'Write output back to a Scene Board shot take.',
    scopeOnly: 'Film',
    canBypass: false,
    defaultParams: { sceneBoardId: '', shotCode: '', lookbookSubjectId: '' },
    inputs: [
      {
        name: 'media',
        label: 'media',
        type: 'Media',
        required: true,
        accepts: ['Video', 'Image'],
        maxCardinality: 1,
        isMulti: false,
      },
    ],
    outputs: [],
  },
  {
    type: PIPELINE_NODE_TYPES.SinkSequenceClip,
    label: 'Append Sequence Clip',
    shortTag: 'FILM',
    category: 'Outputs & Sinks',
    description: 'Append rendered clip to a Film Sequence timeline.',
    scopeOnly: 'Film',
    canBypass: false,
    defaultParams: { filmSequenceId: '' },
    inputs: [
      {
        name: 'media',
        label: 'media',
        type: 'Media',
        required: true,
        accepts: ['Video', 'Image'],
        maxCardinality: 1,
        isMulti: false,
      },
    ],
    outputs: [],
  },
  {
    type: PIPELINE_NODE_TYPES.SinkReelSlot,
    label: 'Assign Reel Slot',
    shortTag: 'REEL',
    category: 'Outputs & Sinks',
    description: 'Assign rendered video to a Reel Draft slot.',
    scopeOnly: 'Reels',
    canBypass: false,
    defaultParams: { reelDraftId: '', shotArchetype: 'HookMacro' },
    inputs: [
      {
        name: 'media',
        label: 'media',
        type: 'Media',
        required: true,
        accepts: ['Video', 'Image'],
        maxCardinality: 1,
        isMulti: false,
      },
    ],
    outputs: [],
  },
];

export function isNodeAllowedInScope(def: Pick<NodeTypeDefinition, 'scopeOnly'>, scope: PipelineScope): boolean {
  if (!def.scopeOnly) return true;
  return def.scopeOnly === scope;
}

export function getVisibleStaticNodeTypes(scope: PipelineScope): NodeTypeDefinition[] {
  return STATIC_NODE_DEFINITIONS.filter(d => isNodeAllowedInScope(d, scope));
}

export function filterActiveTemplates(templates: readonly WorkflowTemplate[]): WorkflowTemplate[] {
  return templates.filter(t => t.isActive && t.key !== EXTERNAL_IMPORT_TEMPLATE_KEY);
}

export function getStaticNodeDefinition(type: string): NodeTypeDefinition | undefined {
  return STATIC_NODE_DEFINITIONS.find(d => d.type === type);
}

export function buildTemplatePorts(tpl: WorkflowTemplate | undefined): {
  inputs: NodePortSpec[];
  outputs: NodePortSpec[];
} {
  if (!tpl) return { inputs: [], outputs: [] };

  const inputs: NodePortSpec[] = (tpl.descriptor?.bindings ?? []).map(b => {
    const isMedia = b.type === 'media';
    const maxCard = isMedia ? Math.max(1, b.media?.cardinality?.max ?? 1) : 1;
    const required = Boolean(b.required && b.default === undefined && b.type !== 'seed');
    return {
      name: b.name,
      label: b.label || b.name,
      type: isMedia ? 'Media' : normalizePortType(b.type),
      required,
      accepts: isMedia && b.media?.accepts?.length ? b.media.accepts : undefined,
      maxCardinality: maxCard,
      isMulti: maxCard > 1,
    };
  });

  const rawOutputs = tpl.descriptor?.outputs;
  const outputs: NodePortSpec[] =
    rawOutputs && rawOutputs.length > 0
      ? rawOutputs.map(o => ({
          name: o.name,
          label: o.name,
          type: normalizePortType(o.mediaType),
          required: false,
          maxCardinality: 1,
          isMulti: false,
        }))
      : [
          {
            name: tpl.kind === 'other' ? 'image' : 'video',
            label: tpl.kind === 'other' ? 'image' : 'video',
            type: tpl.kind === 'other' ? 'Image' : 'Video',
            required: false,
            maxCardinality: 1,
            isMulti: false,
          },
        ];

  return { inputs, outputs };
}

export function resolveNodePorts(
  node: PipelineNodeDto,
  templates: readonly WorkflowTemplate[],
  assets: readonly Asset[] = [],
  clips: readonly OutputClip[] = [],
): { inputs: NodePortSpec[]; outputs: NodePortSpec[]; canBypass: boolean } {
  if (node.type === PIPELINE_NODE_TYPES.TemplateRun) {
    const tpl =
      templates.find(t => node.templateId && t.id === node.templateId) ??
      templates.find(t => node.templateKey && t.key === node.templateKey && t.isActive);
    const { inputs, outputs } = buildTemplatePorts(tpl);
    return { inputs, outputs, canBypass: true };
  }

  const def = getStaticNodeDefinition(node.type);
  if (!def) return { inputs: [], outputs: [], canBypass: false };

  // Dynamic output port type for source.asset / source.clip / source.param
  if (node.type === PIPELINE_NODE_TYPES.SourceAsset) {
    const assetId = typeof node.params['assetId'] === 'string' ? node.params['assetId'] : '';
    const asset = assets.find(a => a.id === assetId);
    const mediaType = asset?.mediaType ?? (typeof node.params['mediaType'] === 'string' ? node.params['mediaType'] : 'Media');
    return {
      inputs: [],
      outputs: [{ ...def.outputs[0], type: normalizePortType(mediaType) }],
      canBypass: false,
    };
  }

  if (node.type === PIPELINE_NODE_TYPES.SourceClip) {
    const clipId = typeof node.params['clipId'] === 'string' ? node.params['clipId'] : '';
    const clip = clips.find(c => c.id === clipId);
    const mediaType = clip?.mediaType ?? (typeof node.params['mediaType'] === 'string' ? node.params['mediaType'] : 'Media');
    return {
      inputs: [],
      outputs: [{ ...def.outputs[0], type: normalizePortType(mediaType) }],
      canBypass: false,
    };
  }

  if (node.type === PIPELINE_NODE_TYPES.SourceParam) {
    const declared = typeof node.params['paramType'] === 'string' ? node.params['paramType'] : 'String';
    return {
      inputs: [],
      outputs: [{ ...def.outputs[0], type: normalizePortType(declared) }],
      canBypass: false,
    };
  }

  return { inputs: def.inputs, outputs: def.outputs, canBypass: def.canBypass };
}

export function detectTemplateDrift(
  node: PipelineNodeDto,
  allTemplates: readonly WorkflowTemplate[],
  edges: readonly PipelineEdgeDto[],
): TemplateDriftInfo | null {
  if (node.type !== PIPELINE_NODE_TYPES.TemplateRun) return null;

  const current = allTemplates.find(t => node.templateId && t.id === node.templateId);
  if (!current) {
    const fallbackActive = node.templateKey
      ? allTemplates.find(t => t.key === node.templateKey && t.isActive && t.key !== EXTERNAL_IMPORT_TEMPLATE_KEY)
      : undefined;
    return {
      templateMissing: true,
      hasNewerActive: Boolean(fallbackActive),
      shaChanged: false,
      latestActiveTemplate: fallbackActive,
      missingInputPorts: [],
      missingOutputPorts: [],
    };
  }

  const latestActive = allTemplates.find(
    t => t.key === current.key && t.isActive && t.id !== current.id && t.key !== EXTERNAL_IMPORT_TEMPLATE_KEY,
  );
  const hasNewerActive = !current.isActive && Boolean(latestActive);
  const shaChanged = Boolean(
    node.templateSha256 &&
      current.workflowSha256 &&
      node.templateSha256.toLowerCase() !== current.workflowSha256.toLowerCase(),
  );

  const { inputs, outputs } = buildTemplatePorts(current);
  const inputNames = new Set(inputs.map(p => p.name));
  const outputNames = new Set(outputs.map(p => p.name));

  const missingInputPorts = edges
    .filter(e => e.targetNodeId === node.id && !inputNames.has(e.targetPort))
    .map(e => e.targetPort);
  const missingOutputPorts = edges
    .filter(e => e.sourceNodeId === node.id && !outputNames.has(e.sourcePort))
    .map(e => e.sourcePort);

  return {
    templateMissing: false,
    hasNewerActive,
    shaChanged,
    currentTemplate: current,
    latestActiveTemplate: latestActive,
    missingInputPorts: Array.from(new Set(missingInputPorts)),
    missingOutputPorts: Array.from(new Set(missingOutputPorts)),
  };
}

export interface QuickAddCandidate {
  kind: 'static' | 'template';
  key: string;
  label: string;
  tag: string;
  description: string;
  staticType?: string;
  template?: WorkflowTemplate;
  matchedInputPort?: string;
}

/**
 * Returns scoped quick-add palette candidates.
 * When sourcePort is provided (drag-wire-to-empty-canvas), strictly filters to nodes
 * exposing at least one compatible input port and returns the first matched input port name.
 */
export function getQuickAddCandidates(
  scope: PipelineScope,
  allTemplates: readonly WorkflowTemplate[],
  sourcePort?: Pick<NodePortSpec, 'type' | 'accepts'> | null,
): QuickAddCandidate[] {
  const results: QuickAddCandidate[] = [];

  for (const def of getVisibleStaticNodeTypes(scope)) {
    if (sourcePort) {
      const match = def.inputs.find(inp =>
        arePortsCompatible(sourcePort.type, sourcePort.accepts, inp.type, inp.accepts),
      );
      if (!match) continue;
      results.push({
        kind: 'static',
        key: `static:${def.type}`,
        label: def.label,
        tag: def.shortTag,
        description: def.description,
        staticType: def.type,
        matchedInputPort: match.name,
      });
    } else {
      results.push({
        kind: 'static',
        key: `static:${def.type}`,
        label: def.label,
        tag: def.shortTag,
        description: def.description,
        staticType: def.type,
      });
    }
  }

  for (const tpl of filterActiveTemplates(allTemplates)) {
    const { inputs } = buildTemplatePorts(tpl);
    if (sourcePort) {
      const match = inputs.find(inp =>
        arePortsCompatible(sourcePort.type, sourcePort.accepts, inp.type, inp.accepts),
      );
      if (!match) continue;
      results.push({
        kind: 'template',
        key: `tpl:${tpl.id}`,
        label: tpl.displayName || tpl.key,
        tag: `v${tpl.version}`,
        description: `${tpl.key} (${tpl.kind})`,
        template: tpl,
        matchedInputPort: match.name,
      });
    } else {
      results.push({
        kind: 'template',
        key: `tpl:${tpl.id}`,
        label: tpl.displayName || tpl.key,
        tag: `v${tpl.version}`,
        description: `${tpl.key} (${tpl.kind})`,
        template: tpl,
      });
    }
  }

  return results;
}
