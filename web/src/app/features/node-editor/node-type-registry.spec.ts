import { describe, expect, it } from 'vitest';
import { PipelineEdgeDto, PipelineNodeDto, WorkflowTemplate } from '../../core/models';
import {
  EXTERNAL_IMPORT_TEMPLATE_KEY,
  PIPELINE_NODE_TYPES,
  arePortsCompatible,
  buildTemplatePorts,
  computeConnectableCategories,
  detectTemplateDrift,
  filterActiveTemplates,
  getQuickAddCandidates,
  getVisibleStaticNodeTypes,
  resolveNodePorts,
} from './node-type-registry';

const makeTpl = (overrides: Partial<WorkflowTemplate> = {}): WorkflowTemplate => ({
  id: 'tpl-1',
  key: 'hero-i2v',
  version: 1,
  kind: 'i2v',
  displayName: 'Hero I2V',
  isActive: true,
  workflowSha256: 'sha-v1',
  createdAt: '2026-12-22T00:00:00Z',
  descriptor: {
    schemaVersion: 1,
    key: 'hero-i2v',
    kind: 'i2v',
    bindings: [
      { name: 'prompt', label: 'Prompt', type: 'text', required: true },
      {
        name: 'start_image',
        label: 'Start Image',
        type: 'media',
        required: true,
        media: { accepts: ['Image'], cardinality: { min: 1, max: 1 } },
      },
      { name: 'steps', label: 'Steps', type: 'int', default: 8 },
      { name: 'cfg', label: 'CFG', type: 'float', default: 1.0 },
    ],
    outputs: [{ name: 'video', mediaType: 'Video', primary: true }],
  },
  ...overrides,
});

describe('node-type-registry', () => {
  it('synthesizes dynamic typed ports from active WorkflowTemplate descriptors', () => {
    const { inputs, outputs } = buildTemplatePorts(makeTpl());
    expect(inputs.map(p => `${p.name}:${p.type}`)).toEqual([
      'prompt:Text',
      'start_image:Media',
      'steps:Int',
      'cfg:Float',
    ]);
    expect(inputs[1].accepts).toEqual(['Image']);
    expect(outputs).toEqual([
      {
        name: 'video',
        label: 'video',
        type: 'Video',
        required: false,
        maxCardinality: 1,
        isMulti: false,
      },
    ]);
  });

  it('excludes __external-import and inactive templates from palette active list', () => {
    const list = [
      makeTpl({ id: 'a', key: 'valid-i2v', isActive: true }),
      makeTpl({ id: 'b', key: EXTERNAL_IMPORT_TEMPLATE_KEY, isActive: true }),
      makeTpl({ id: 'c', key: 'old-i2v', isActive: false }),
    ];
    expect(filterActiveTemplates(list).map(t => t.id)).toEqual(['a']);
  });

  it('enforces socket compatibility including widening and media.accepts', () => {
    expect(arePortsCompatible('Int', undefined, 'Float', undefined)).toBe(true);
    expect(arePortsCompatible('Seed', undefined, 'Int', undefined)).toBe(true);
    expect(arePortsCompatible('Image', undefined, 'Media', ['Image'])).toBe(true);
    expect(arePortsCompatible('Audio', undefined, 'Media', ['Image'])).toBe(false);
    expect(arePortsCompatible('Text', undefined, 'Int', undefined)).toBe(false);

    const allowed = computeConnectableCategories(
      { type: 'Image' },
      [
        { type: 'Media', accepts: ['Image'] },
        { type: 'Media', accepts: ['Video'] },
        { type: 'Video' },
      ],
    );
    expect(allowed).toEqual(['cat:Media:Image']);
  });

  it('strictly isolates Film and Reels static nodes by scope', () => {
    const filmTypes = getVisibleStaticNodeTypes('Film').map(d => d.type);
    const reelTypes = getVisibleStaticNodeTypes('Reels').map(d => d.type);
    const genericTypes = getVisibleStaticNodeTypes('Generic').map(d => d.type);

    expect(filmTypes).toContain(PIPELINE_NODE_TYPES.ContextLookbook);
    expect(filmTypes).toContain(PIPELINE_NODE_TYPES.SinkSceneTake);
    expect(filmTypes).not.toContain(PIPELINE_NODE_TYPES.ContextMaterialKit);
    expect(filmTypes).not.toContain(PIPELINE_NODE_TYPES.SinkReelSlot);

    expect(reelTypes).toContain(PIPELINE_NODE_TYPES.ContextMaterialKit);
    expect(reelTypes).toContain(PIPELINE_NODE_TYPES.SinkReelSlot);
    expect(reelTypes).not.toContain(PIPELINE_NODE_TYPES.ContextLookbook);
    expect(reelTypes).not.toContain(PIPELINE_NODE_TYPES.SinkSceneTake);

    expect(genericTypes).not.toContain(PIPELINE_NODE_TYPES.ContextLookbook);
    expect(genericTypes).not.toContain(PIPELINE_NODE_TYPES.ContextMaterialKit);
  });

  it('adapts source.asset output port dynamically to selected asset mediaType', () => {
    const node: PipelineNodeDto = {
      id: 'src_1',
      type: PIPELINE_NODE_TYPES.SourceAsset,
      label: 'Clip',
      position: { x: 0, y: 0 },
      bypass: false,
      params: { assetId: 'a1', mediaType: 'Image' },
    };
    const resolved = resolveNodePorts(node, [], [
      {
        id: 'a1',
        mediaType: 'Audio',
        originalFileName: 'vo.wav',
        sha256: 'abc',
        sizeBytes: 10,
        mimeType: 'audio/wav',
        origin: 'Upload',
        createdAt: '2026-12-22T00:00:00Z',
        contentUrl: '',
        tags: [],
      },
    ]);
    expect(resolved.outputs[0].type).toBe('Audio');
  });

  it('detects template version drift, sha mismatch, and missing wired ports', () => {
    const v1 = makeTpl({ id: 'tpl-v1', version: 1, isActive: false, workflowSha256: 'sha-v1' });
    const v2 = makeTpl({ id: 'tpl-v2', version: 2, isActive: true, workflowSha256: 'sha-v2' });
    const node: PipelineNodeDto = {
      id: 'n1',
      type: PIPELINE_NODE_TYPES.TemplateRun,
      label: 'Hero',
      position: { x: 0, y: 0 },
      bypass: false,
      templateId: 'tpl-v1',
      templateKey: 'hero-i2v',
      templateSha256: 'sha-old',
      params: {},
    };
    const edges: PipelineEdgeDto[] = [
      { id: 'e1', sourceNodeId: 's', sourcePort: 'media', targetNodeId: 'n1', targetPort: 'renamed_port' },
    ];

    const drift = detectTemplateDrift(node, [v1, v2], edges);
    expect(drift).not.toBeNull();
    expect(drift!.hasNewerActive).toBe(true);
    expect(drift!.latestActiveTemplate?.id).toBe('tpl-v2');
    expect(drift!.shaChanged).toBe(true);
    expect(drift!.missingInputPorts).toEqual(['renamed_port']);
  });

  it('filters quick-add candidates strictly by scope and dragged source socket compatibility', () => {
    const i2v = makeTpl({ id: 'tpl-i2v', key: 'img-to-vid', isActive: true });
    const imgCandidatesGeneric = getQuickAddCandidates('Generic', [i2v], { type: 'Image' });
    expect(imgCandidatesGeneric.some(c => c.template?.id === 'tpl-i2v' && c.matchedInputPort === 'start_image')).toBe(true);
    expect(imgCandidatesGeneric.some(c => c.staticType === PIPELINE_NODE_TYPES.SinkSaveAsset)).toBe(true);
    expect(imgCandidatesGeneric.some(c => c.staticType === PIPELINE_NODE_TYPES.SinkSceneTake)).toBe(false);
    expect(imgCandidatesGeneric.some(c => c.staticType === PIPELINE_NODE_TYPES.SinkReelSlot)).toBe(false);

    const imgCandidatesFilm = getQuickAddCandidates('Film', [i2v], { type: 'Image' });
    expect(imgCandidatesFilm.some(c => c.staticType === PIPELINE_NODE_TYPES.SinkSceneTake)).toBe(true);
    expect(imgCandidatesFilm.some(c => c.staticType === PIPELINE_NODE_TYPES.SinkReelSlot)).toBe(false);

    const audioCandidatesReels = getQuickAddCandidates('Reels', [i2v], { type: 'Audio' });
    // Audio cannot connect to Image-only template or Reel slot
    expect(audioCandidatesReels.some(c => c.template?.id === 'tpl-i2v')).toBe(false);
    expect(audioCandidatesReels.some(c => c.staticType === PIPELINE_NODE_TYPES.SinkReelSlot)).toBe(false);
    expect(audioCandidatesReels.some(c => c.staticType === PIPELINE_NODE_TYPES.SinkSaveAsset)).toBe(true);
  });
});
