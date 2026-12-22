import { describe, expect, it } from 'vitest';
import { WorkflowTemplate } from '../../../core/models';
import { PIPELINE_NODE_TYPES } from '../node-type-registry';
import { buildReelStarterGraph } from './reel-pipeline.adapter';

const i2vTpl: WorkflowTemplate = {
  id: 'i2v-1',
  key: 'mock-i2v',
  version: 1,
  kind: 'i2v',
  displayName: 'Mock I2V',
  isActive: true,
  createdAt: '2026-12-22T00:00:00Z',
  descriptor: {
    schemaVersion: 1,
    key: 'mock-i2v',
    kind: 'i2v',
    bindings: [
      { name: 'prompt', type: 'text', required: true, default: null },
      { name: 'start_image', type: 'media', required: true, media: { accepts: ['Image'], cardinality: { min: 1, max: 1 } } },
      { name: 'seed', type: 'seed', required: true, default: null },
    ],
    outputs: [{ name: 'video', mediaType: 'Video' }],
  },
};

describe('reel-pipeline.adapter', () => {
  it('builds material_kit -> i2v -> reel_slot with zero Film nodes and non-null defaults', () => {
    const res = buildReelStarterGraph({
      materialKitId: 'mk-1',
      kitLabel: 'Calacatta',
      reelDraftId: 'reel-1',
      shotArchetype: 'HookMacro',
      hasShowroomImage: true,
      templates: [i2vTpl],
    });

    const types = res.graph.nodes.map(n => n.type);
    expect(types).toContain(PIPELINE_NODE_TYPES.ContextMaterialKit);
    expect(types).toContain(PIPELINE_NODE_TYPES.SinkReelSlot);
    expect(types).not.toContain(PIPELINE_NODE_TYPES.ContextLookbook);
    expect(types).not.toContain(PIPELINE_NODE_TYPES.ContextSceneBoard);
    expect(types).not.toContain(PIPELINE_NODE_TYPES.SinkSceneTake);
    expect(types).not.toContain(PIPELINE_NODE_TYPES.SinkSequenceClip);

    const tplNode = res.graph.nodes.find(n => n.type === PIPELINE_NODE_TYPES.TemplateRun)!;
    expect(tplNode.params['prompt']).toBe('luxury architectural material showroom macro reveal');
    expect(tplNode.params['seed']).toBe(42);
    expect(res.graph.edges.some(e => e.sourceNodeId === 'ctx_kit' && e.targetPort === 'start_image')).toBe(true);
    expect(res.graph.edges.some(e => e.targetNodeId === 'sink_reel')).toBe(true);
  });

  it('falls back to sink.save_asset when launched from Material Kit without a reelDraftId', () => {
    const res = buildReelStarterGraph({
      materialKitId: 'mk-2',
      kitLabel: 'Walnut',
      templates: [],
    });

    expect(res.graph.nodes.map(n => n.type)).toEqual([
      PIPELINE_NODE_TYPES.ContextMaterialKit,
      PIPELINE_NODE_TYPES.SinkSaveAsset,
    ]);
  });
});
