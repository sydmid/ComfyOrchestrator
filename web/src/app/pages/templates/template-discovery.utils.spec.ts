import { describe, expect, it } from 'vitest';
import {
  buildDiscoveredTemplateDraft,
  chooseDefaultPipeline,
  resolveAspectDimensions,
} from './template-discovery.utils';

describe('template-discovery.utils', () => {
  it('chooses minimax-h3-t2v when detected, or mock-t2v on mock servers', () => {
    expect(
      chooseDefaultPipeline({
        isMockServer: false,
        serverMode: 'RemoteLan',
        unets: ['minimax_h3.safetensors'],
        clips: ['qwen3vl.safetensors'],
        clipTypes: ['minimax'],
        vaes: ['minimax_vae.safetensors'],
        checkpoints: [],
        loras: [],
        samplers: ['euler'],
        schedulers: ['simple'],
        detectedPipelines: ['minimax-h3-t2v'],
      })
    ).toBe('minimax-h3-t2v');

    expect(
      chooseDefaultPipeline({
        isMockServer: true,
        serverMode: 'Http',
        unets: [],
        clips: [],
        clipTypes: [],
        vaes: [],
        checkpoints: [],
        loras: [],
        samplers: [],
        schedulers: [],
        detectedPipelines: ['mock-t2v'],
      })
    ).toBe('mock-t2v');
  });

  it('generates string-valued COMFY_DYNAMICCOMBO_V3 tiling="disabled" for MiniMax H3 9:16', () => {
    const draft = buildDiscoveredTemplateDraft({
      pipeline: 'minimax-h3-t2v',
      aspectRatio: '9:16',
      unetName: 'minimax_h3_fl2va.safetensors',
      steps: 8,
      frames: 73,
    });
    const wf = JSON.parse(draft.workflowJson);
    expect(wf['6'].inputs.width).toBe(384);
    expect(wf['6'].inputs.height).toBe(672);
    expect(wf['9'].inputs.tiling).toBe('disabled');
    expect(typeof wf['9'].inputs.tiling).toBe('string');
  });

  it('resolves 2.39:1 and 9:16 dimensions accurately', () => {
    expect(resolveAspectDimensions('minimax-h3-t2v', '9:16')).toEqual({ width: 384, height: 672 });
    expect(resolveAspectDimensions('checkpoint-t2i', '2.39:1')).toEqual({ width: 1344, height: 576 });
  });
});
