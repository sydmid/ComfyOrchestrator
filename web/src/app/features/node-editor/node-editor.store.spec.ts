import { describe, expect, it } from 'vitest';
import { WorkflowTemplate } from '../../core/models';
import { NodeEditorStore } from './node-editor.store';
import { PIPELINE_NODE_TYPES } from './node-type-registry';

const i2vV1: WorkflowTemplate = {
  id: 'i2v-v1',
  key: 'hero-i2v',
  version: 1,
  kind: 'i2v',
  displayName: 'Hero I2V',
  isActive: false,
  workflowSha256: 'sha-1',
  createdAt: '2026-12-22T00:00:00Z',
  descriptor: {
    schemaVersion: 1,
    key: 'hero-i2v',
    kind: 'i2v',
    bindings: [
      { name: 'prompt', type: 'text', required: true },
      { name: 'start_image', type: 'media', required: true, media: { accepts: ['Image'], cardinality: { min: 1, max: 1 } } },
    ],
    outputs: [{ name: 'video', mediaType: 'Video' }],
  },
};

const i2vV2: WorkflowTemplate = {
  ...i2vV1,
  id: 'i2v-v2',
  version: 2,
  isActive: true,
  workflowSha256: 'sha-2',
  descriptor: {
    ...i2vV1.descriptor,
    bindings: [
      { name: 'prompt', type: 'text', required: true },
      // start_image removed to test pruning during upgrade
      { name: 'ref_image', type: 'media', required: true, media: { accepts: ['Image'], cardinality: { min: 1, max: 1 } } },
    ],
  },
};

describe('NodeEditorStore', () => {
  it('adds, moves, removes nodes and round-trips canonical GraphJson v1', () => {
    const store = new NodeEditorStore();
    store.newBlank('Generic');
    store.templates.set([i2vV1, i2vV2]);

    const src = store.addStaticNode(PIPELINE_NODE_TYPES.SourceAsset, { x: 10, y: 20 })!;
    store.updateNodeParam(src.id, 'mediaType', 'Image');
    const tpl = store.addTemplateNode(i2vV1, { x: 300, y: 20 });

    expect(store.nodes().length).toBe(2);
    expect(store.isDirty()).toBe(true);

    const conn = store.connectPorts(src.id, 'media', tpl.id, 'start_image');
    expect(conn.ok).toBe(true);

    store.moveNode(src.id, 45, 55);
    const json = store.toGraphJson();
    expect(json.schemaVersion).toBe(1);
    expect(json.nodes[0].position).toEqual({ x: 45, y: 55 });
    expect(json.edges.length).toBe(1);

    store.removeNode(src.id);
    expect(store.nodes().length).toBe(1);
    expect(store.edges().length).toBe(0);
  });

  it('prevents self-loops and replaces single-cardinality incoming wires cleanly', () => {
    const store = new NodeEditorStore();
    store.newBlank('Generic');
    store.templates.set([i2vV1]);

    const img1 = store.addStaticNode(PIPELINE_NODE_TYPES.SourceAsset)!;
    store.updateNodeParam(img1.id, 'mediaType', 'Image');
    const img2 = store.addStaticNode(PIPELINE_NODE_TYPES.SourceAsset)!;
    store.updateNodeParam(img2.id, 'mediaType', 'Image');
    const tpl = store.addTemplateNode(i2vV1);

    expect(store.connectPorts(tpl.id, 'video', tpl.id, 'start_image').ok).toBe(false);
    expect(store.connectPorts(img1.id, 'media', tpl.id, 'start_image').ok).toBe(true);
    expect(store.connectPorts(img2.id, 'media', tpl.id, 'start_image').ok).toBe(true);

    // Single-slot input should hold only the latest wire (img2)
    expect(store.edges().length).toBe(1);
    expect(store.edges()[0].sourceNodeId).toBe(img2.id);
  });

  it('upgrades template node version and prunes wires targeting dropped ports', () => {
    const store = new NodeEditorStore();
    store.newBlank('Generic');
    store.templates.set([i2vV1, i2vV2]);

    const img = store.addStaticNode(PIPELINE_NODE_TYPES.SourceAsset)!;
    store.updateNodeParam(img.id, 'mediaType', 'Image');
    const prompt = store.addStaticNode(PIPELINE_NODE_TYPES.SourcePrompt)!;
    const tpl = store.addTemplateNode(i2vV1);

    expect(store.connectPorts(img.id, 'media', tpl.id, 'start_image').ok).toBe(true);
    expect(store.connectPorts(prompt.id, 'text', tpl.id, 'prompt').ok).toBe(true);
    expect(store.edges().length).toBe(2);

    store.upgradeTemplateNode(tpl.id, i2vV2);
    const updated = store.nodes().find(n => n.id === tpl.id)!;
    expect(updated.templateId).toBe('i2v-v2');
    expect(updated.templateSha256).toBe('sha-2');
    // prompt wire kept, dropped start_image wire pruned
    expect(store.edges().map(e => e.targetPort)).toEqual(['prompt']);
  });

  it('applies SignalR node/run/progress events and ignores unrelated runIds', () => {
    const store = new NodeEditorStore();
    store.setActiveRun({
      id: 'run-1',
      pipelineGraphId: 'g-1',
      projectId: 'p-1',
      mode: 'Full',
      status: 'Running',
      graphSnapshot: { schemaVersion: 1, viewport: { x: 0, y: 0, zoom: 1 }, nodes: [], edges: [] },
      startedAt: '2026-12-22T00:00:00Z',
      createdAt: '2026-12-22T00:00:00Z',
      nodeRuns: [
        {
          id: 'nr-1',
          nodeId: 'tpl_stage',
          nodeType: 'template.run',
          inputHash: 'h1',
          status: 'Queued',
          jobId: 'job-99',
          progressPct: 0,
        },
      ],
    });

    // Unrelated run event ignored
    expect(
      store.applyNodeChangedEvent({
        seq: 1,
        runId: 'other-run',
        nodeId: 'tpl_stage',
        status: 'Failed',
      }),
    ).toBe(false);
    expect(store.nodeRunsByNodeId()['tpl_stage']?.status).toBe('Queued');

    // JobProgress updates progressPct smoothly by matching jobId
    expect(
      store.applyJobProgressEvent({
        seq: 2,
        jobId: 'job-99',
        runId: 'jr-1',
        step: 3,
        maxStep: 6,
        overallPct: 50,
      }),
    ).toBe(true);
    expect(store.nodeRunsByNodeId()['tpl_stage']?.status).toBe('Running');
    expect(store.nodeRunsByNodeId()['tpl_stage']?.progressPct).toBe(50);

    // Cached badge reflected in runSummary
    expect(
      store.applyNodeChangedEvent({
        seq: 3,
        runId: 'run-1',
        nodeId: 'tpl_stage',
        status: 'Cached',
        progressPct: 100,
        outputClipId: 'clip-1',
        previewUrl: '/api/clips/clip-1/poster',
      }),
    ).toBe(true);
    expect(store.runSummary()?.cached).toBe(1);
    expect(store.nodeRunsByNodeId()['tpl_stage']?.previewUrl).toBe('/api/clips/clip-1/poster');

    // Run status change ignored for wrong run, applied for matching run
    expect(store.applyRunChangedEvent({ seq: 4, runId: 'other', pipelineGraphId: 'g-1', status: 'Failed' })).toBe(false);
    expect(store.applyRunChangedEvent({ seq: 5, runId: 'run-1', pipelineGraphId: 'g-1', status: 'Completed' })).toBe(true);
    expect(store.activeRun()?.status).toBe('Completed');
  });

  it('bootstraps valid revision graphs from Video and Image sources with and without active templates', () => {
    const store = new NodeEditorStore();

    // Video WITH active I2V template -> src -> frame_grab -> tpl_stage (fixed seed) -> sink_save
    store.bootstrapFromSource(
      { kind: 'asset', id: 'vid-1', label: 'hero.mp4', mediaType: 'Video', durationMs: 4000 },
      [i2vV2],
    );
    expect(store.nodes().map(n => n.id)).toEqual(['src_media', 'frame_grab', 'tpl_stage', 'sink_save']);
    expect(store.edges().length).toBe(3);
    expect(store.selectedNodeId()).toBe('tpl_stage');
    expect(store.isDirty()).toBe(true);

    // Video WITHOUT any active templates -> src -> frame_grab -> sink_save (still valid!)
    store.bootstrapFromSource(
      { kind: 'asset', id: 'vid-2', label: 'raw.mp4', mediaType: 'Video', durationMs: 1000 },
      [],
    );
    expect(store.nodes().map(n => n.id)).toEqual(['src_media', 'frame_grab', 'sink_save']);
    expect(store.edges().length).toBe(2);

    // Image WITH active template -> src -> tpl_stage -> sink_save
    store.bootstrapFromSource(
      { kind: 'clip', id: 'clip-9', label: 'still', mediaType: 'Image' },
      [i2vV2],
    );
    expect(store.nodes().map(n => n.id)).toEqual(['src_media', 'tpl_stage', 'sink_save']);
    expect(store.nodes()[0].type).toBe(PIPELINE_NODE_TYPES.SourceClip);
  });

  it('supports undo/redo with 50-entry cap, duplicate with internal edges, bypass guards, and delete', () => {
    const store = new NodeEditorStore();
    store.newBlank('Generic');
    store.templates.set([i2vV1]);

    const src = store.addStaticNode(PIPELINE_NODE_TYPES.SourceAsset, { x: 0, y: 0 })!;
    store.updateNodeParam(src.id, 'mediaType', 'Video');
    const trim = store.addStaticNode(PIPELINE_NODE_TYPES.MediaTrim, { x: 200, y: 0 })!;
    store.connectPorts(src.id, 'media', trim.id, 'video');

    expect(store.canUndo()).toBe(true);
    expect(store.edges().length).toBe(1);

    // Bypass guard: source cannot be bypassed, intermediate can
    store.setSelection([src.id]);
    expect(store.toggleBypassSelected()).toEqual({ toggled: 0, skipped: 1 });
    expect(store.nodes().find(n => n.id === src.id)?.bypass).toBe(false);

    store.setSelection([trim.id]);
    expect(store.toggleBypassSelected()).toEqual({ toggled: 1, skipped: 0 });
    expect(store.nodes().find(n => n.id === trim.id)?.bypass).toBe(true);

    // Duplicate multi-selected nodes clones internal edge too
    store.setSelection([src.id, trim.id]);
    const clones = store.duplicateSelected();
    expect(clones.length).toBe(2);
    expect(store.nodes().length).toBe(4);
    expect(store.edges().length).toBe(2);

    // Delete selected removes cloned nodes + edge
    expect(store.deleteSelected()).toBe(true);
    expect(store.nodes().length).toBe(2);
    expect(store.edges().length).toBe(1);

    // Undo restores clones, redo removes them again
    expect(store.undo()).toBe(true);
    expect(store.nodes().length).toBe(4);
    expect(store.redo()).toBe(true);
    expect(store.nodes().length).toBe(2);

    // 50-entry history cap check
    for (let i = 0; i < 65; i++) {
      store.applyNodePositions([{ id: src.id, position: { x: i * 10, y: 0 } }]);
    }
    let undoCount = 0;
    while (store.undo()) undoCount++;
    expect(undoCount).toBe(50);
  });
});
