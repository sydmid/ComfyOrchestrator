import { describe, expect, it } from 'vitest';
import { WorkflowTemplate } from '../../../core/models';
import { PIPELINE_NODE_TYPES } from '../node-type-registry';
import { buildFilmStarterGraph } from './film-pipeline.adapter';

const t2vTpl: WorkflowTemplate = {
  id: 't2v-1',
  key: 'mock-t2v',
  version: 1,
  kind: 't2v',
  displayName: 'Mock T2V',
  isActive: true,
  createdAt: '2026-12-22T00:00:00Z',
  descriptor: {
    schemaVersion: 1,
    key: 'mock-t2v',
    kind: 't2v',
    bindings: [
      { name: 'prompt', type: 'text', required: true, default: null },
      { name: 'seed', type: 'seed', required: true, default: null },
    ],
    outputs: [{ name: 'video', mediaType: 'Video' }],
  },
};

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

describe('film-pipeline.adapter', () => {
  it('builds lookbook + scene -> i2v -> scene_take + sequence_clip with zero Reel nodes', () => {
    const res = buildFilmStarterGraph({
      sceneBoardId: 'sb-1',
      sceneLabel: 'SC04',
      shotCode: 'SH020',
      sequenceId: 'seq-1',
      lookbook: {
        id: 'lb-1',
        projectId: 'p-1',
        kind: 'Character',
        name: 'Aria',
        slug: 'aria',
        promptAnchorText: 'woman in coat',
        primaryReferenceAssetId: 'asset-1',
        createdAt: '',
        updatedAt: '',
      },
      templates: [t2vTpl, i2vTpl],
    });

    const types = res.graph.nodes.map(n => n.type);
    expect(types).toContain(PIPELINE_NODE_TYPES.ContextLookbook);
    expect(types).toContain(PIPELINE_NODE_TYPES.ContextSceneBoard);
    expect(types).toContain(PIPELINE_NODE_TYPES.SinkSceneTake);
    expect(types).toContain(PIPELINE_NODE_TYPES.SinkSequenceClip);
    expect(types).not.toContain(PIPELINE_NODE_TYPES.ContextMaterialKit);
    expect(types).not.toContain(PIPELINE_NODE_TYPES.SinkReelSlot);

    const tplNode = res.graph.nodes.find(n => n.type === PIPELINE_NODE_TYPES.TemplateRun)!;
    expect(tplNode.templateId).toBe('i2v-1');
    expect(tplNode.params['prompt']).toBe('cinematic establishing film shot');
    expect(tplNode.params['seed']).toBe(42);
    expect(res.graph.edges.some(e => e.sourceNodeId === 'ctx_lookbook' && e.targetPort === 'start_image')).toBe(true);
    expect(res.graph.edges.some(e => e.targetNodeId === 'sink_seq')).toBe(true);
  });

  it('handles missing lookbook and missing active templates cleanly', () => {
    const res = buildFilmStarterGraph({
      sceneBoardId: 'sb-2',
      sceneLabel: 'SC05',
      templates: [],
    });

    expect(res.graph.nodes.map(n => n.type)).toEqual([
      PIPELINE_NODE_TYPES.ContextSceneBoard,
      PIPELINE_NODE_TYPES.SinkSceneTake,
    ]);
    expect(res.graph.nodes.some(n => n.type === PIPELINE_NODE_TYPES.ContextLookbook)).toBe(false);
  });
});
