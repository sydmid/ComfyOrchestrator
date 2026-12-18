import { ServerCatalogResponse } from '../../core/models';

export type DiscoveryPipelineKind = 'minimax-h3-t2v' | 'checkpoint-t2i' | 'mock-t2v';

export interface DiscoveryDraftOptions {
  pipeline: DiscoveryPipelineKind;
  key?: string;
  displayName?: string;
  aspectRatio: '9:16' | '16:9' | '2.39:1' | '1:1';
  unetName?: string;
  clipName?: string;
  vaeName?: string;
  checkpointName?: string;
  steps?: number;
  frames?: number;
  headChunks?: number;
}

export function resolveAspectDimensions(
  pipeline: DiscoveryPipelineKind,
  aspect: DiscoveryDraftOptions['aspectRatio']
): { width: number; height: number } {
  if (pipeline === 'minimax-h3-t2v') {
    switch (aspect) {
      case '9:16': return { width: 384, height: 672 };
      case '2.39:1': return { width: 768, height: 320 };
      case '1:1': return { width: 512, height: 512 };
      case '16:9':
      default: return { width: 672, height: 384 };
    }
  }
  switch (aspect) {
    case '9:16': return { width: 768, height: 1344 };
    case '2.39:1': return { width: 1344, height: 576 };
    case '1:1': return { width: 1024, height: 1024 };
    case '16:9':
    default: return { width: 1280, height: 720 };
  }
}

export function chooseDefaultPipeline(catalog: ServerCatalogResponse): DiscoveryPipelineKind {
  if (catalog.detectedPipelines.includes('minimax-h3-t2v')) return 'minimax-h3-t2v';
  if (catalog.detectedPipelines.includes('checkpoint-t2i') || catalog.checkpoints.length > 0) return 'checkpoint-t2i';
  if (catalog.isMockServer || catalog.detectedPipelines.includes('mock-t2v')) return 'mock-t2v';
  return 'minimax-h3-t2v';
}

export function buildDiscoveredTemplateDraft(opts: DiscoveryDraftOptions): {
  workflowJson: string;
  descriptorJson: string;
  notes: string;
} {
  const { width, height } = resolveAspectDimensions(opts.pipeline, opts.aspectRatio);
  const steps = Math.max(1, Math.min(40, opts.steps ?? 8));

  if (opts.pipeline === 'mock-t2v') {
    const frames = opts.frames ?? 73;
    const key = (opts.key?.trim() || `mock-discovered-${opts.aspectRatio.replace(':', 'x')}`).toLowerCase();
    const displayName = opts.displayName?.trim() || `Discovered Mock Video (${opts.aspectRatio})`;
    const wf = {
      '1': { class_type: 'MockTextEncode', inputs: { text: 'cinematic neo-noir neon street in rain' } },
      '2': { class_type: 'MockEmptyLatentVideo', inputs: { width, height, length: frames } },
      '3': { class_type: 'MockSampler', inputs: { seed: 42, steps, positive: ['1', 0], latent: ['2', 0] } },
      '5': { class_type: 'MockSaveVideo', inputs: { filename_prefix: 'orch_discovered', video: ['3', 0] } },
    };
    const desc = {
      schemaVersion: 1,
      key,
      kind: 't2v',
      displayName,
      mediaRefFormat: 'name',
      constants: [{ ref: '5.filename_prefix', value: 'orch_discovered' }],
      bindings: [
        {
          name: 'prompt',
          label: 'Prompt',
          type: 'text',
          required: true,
          constraints: { maxLength: 2000 },
          targets: [{ ref: '1.text' }],
          ui: { group: 'Prompt', order: 1, multiline: true },
        },
        {
          name: 'seed',
          label: 'Seed',
          type: 'seed',
          required: true,
          targets: [{ ref: '3.seed' }],
          ui: { group: 'Sampler', order: 2 },
        },
        {
          name: 'steps',
          label: 'Steps',
          type: 'int',
          default: steps,
          constraints: { min: 1, max: 50 },
          targets: [{ ref: '3.steps' }],
          ui: { group: 'Sampler', order: 3 },
        },
      ],
      outputs: [
        {
          name: 'video',
          mediaType: 'Video',
          node: { id: '5' },
          historyKeys: ['videos', 'images', 'gifs'],
          extensions: ['.mp4', '.webm', '.mov'],
          type: 'output',
          pick: 'last',
          primary: true,
        },
      ],
    };
    return {
      workflowJson: JSON.stringify(wf, null, 2),
      descriptorJson: JSON.stringify(desc, null, 2),
      notes: `Generated from connected MockComfy catalog (${width}×${height}, ${frames}f)`,
    };
  }

  if (opts.pipeline === 'checkpoint-t2i') {
    const ckpt = opts.checkpointName?.trim() || 'v1-5-pruned-emaonly.safetensors';
    const key = (opts.key?.trim() || `discovered-ckpt-still-${opts.aspectRatio.replace(':', 'x')}`).toLowerCase();
    const displayName = opts.displayName?.trim() || `Checkpoint Concept Still (${opts.aspectRatio})`;
    const wf = {
      '1': { class_type: 'CheckpointLoaderSimple', inputs: { ckpt_name: ckpt } },
      '2': { class_type: 'CLIPTextEncode', inputs: { text: 'cinematic film still, moody lighting', clip: ['1', 1] } },
      '3': { class_type: 'CLIPTextEncode', inputs: { text: 'blurry, watermark, text', clip: ['1', 1] } },
      '4': { class_type: 'EmptyLatentImage', inputs: { width, height, batch_size: 1 } },
      '5': {
        class_type: 'KSampler',
        inputs: {
          seed: 42,
          steps: Math.max(4, steps),
          cfg: 7.0,
          sampler_name: 'euler',
          scheduler: 'normal',
          denoise: 1.0,
          model: ['1', 0],
          positive: ['2', 0],
          negative: ['3', 0],
          latent_image: ['4', 0],
        },
      },
      '6': { class_type: 'VAEDecode', inputs: { samples: ['5', 0], vae: ['1', 2] } },
      '7': { class_type: 'SaveImage', inputs: { filename_prefix: 'orch_still', images: ['6', 0] } },
    };
    const desc = {
      schemaVersion: 1,
      key,
      kind: 'other',
      displayName,
      mediaRefFormat: 'name',
      constants: [{ ref: '7.filename_prefix', value: 'orch_still' }],
      bindings: [
        {
          name: 'prompt',
          label: 'Prompt',
          type: 'text',
          required: true,
          constraints: { maxLength: 2000 },
          targets: [{ ref: '2.text' }],
          ui: { group: 'Prompt', order: 1, multiline: true },
        },
        {
          name: 'seed',
          label: 'Seed',
          type: 'seed',
          required: true,
          targets: [{ ref: '5.seed' }],
          ui: { group: 'Sampler', order: 2 },
        },
        {
          name: 'steps',
          label: 'Steps',
          type: 'int',
          default: Math.max(4, steps),
          constraints: { min: 1, max: 60 },
          targets: [{ ref: '5.steps' }],
          ui: { group: 'Sampler', order: 3 },
        },
      ],
      outputs: [
        {
          name: 'image',
          mediaType: 'Image',
          node: { id: '7' },
          historyKeys: ['images'],
          extensions: ['.png', '.jpg', '.webp'],
          type: 'output',
          pick: 'last',
          primary: true,
        },
      ],
    };
    return {
      workflowJson: JSON.stringify(wf, null, 2),
      descriptorJson: JSON.stringify(desc, null, 2),
      notes: `Discovered from ComfyUI /object_info (${ckpt}, ${width}×${height})`,
    };
  }

  // Default: MiniMax H3 Video T2V (COMFY_DYNAMICCOMBO_V3 tiling: 'disabled' safe!)
  const unet = opts.unetName?.trim() || 'minimax_h3_fl2va_pruned_int8_convrot.safetensors';
  const clip = opts.clipName?.trim() || 'qwen3vl_32b_minimax_h3_nvfp4_awq.safetensors';
  const vae = opts.vaeName?.trim() || 'minimax_h3_video_vae_int8_convrot.safetensors';
  const frames = opts.frames ?? 73;
  const headChunks = opts.headChunks ?? 4;
  const key = (opts.key?.trim() || `minimax-h3-${opts.aspectRatio.replace(':', 'x').replace('.', '')}-t2v`).toLowerCase();
  const displayName = opts.displayName?.trim() || `MiniMax H3 Video T2V (${opts.aspectRatio})`;

  const wf = {
    '1': { class_type: 'UNETLoader', inputs: { unet_name: unet, weight_dtype: 'default' } },
    '2': { class_type: 'CLIPLoader', inputs: { clip_name: clip, type: 'minimax' } },
    '3': { class_type: 'VAELoader', inputs: { vae_name: vae } },
    '4': { class_type: 'MiniMaxH3SigmaShift', inputs: { model: ['1', 0], shift_video: 12, shift_audio: 3 } },
    '5': { class_type: 'MiniMaxLowVRAMAttention', inputs: { model: ['4', 0], head_chunks: headChunks } },
    '6': {
      class_type: 'MiniMaxH3ImageToVideo',
      inputs: {
        clip: ['2', 0],
        vae: ['3', 0],
        prompt: 'cinematic neo-noir shot in midnight rain',
        width,
        height,
        length: frames,
      },
    },
    '7': { class_type: 'ConditioningZeroOut', inputs: { conditioning: ['6', 0] } },
    '8': {
      class_type: 'KSampler',
      inputs: {
        model: ['5', 0],
        seed: 42,
        steps,
        cfg: 1.0,
        sampler_name: 'euler',
        scheduler: 'simple',
        positive: ['6', 0],
        negative: ['7', 0],
        latent_image: ['6', 1],
        denoise: 1.0,
      },
    },
    '9': {
      class_type: 'DecodeAndSaveVideo',
      inputs: {
        video_latent: ['8', 0],
        fps: 24,
        filename_prefix: 'orch_minimax',
        format: 'mp4',
        codec: 'h264',
        video_vae: ['3', 0],
        tiling: 'disabled',
      },
    },
  };

  const desc = {
    schemaVersion: 1,
    key,
    kind: 't2v',
    displayName,
    mediaRefFormat: 'name',
    constants: [{ ref: '9.filename_prefix', value: 'orch_minimax' }],
    bindings: [
      {
        name: 'prompt',
        label: 'Prompt',
        type: 'text',
        required: true,
        constraints: { maxLength: 2000 },
        targets: [{ ref: '6.prompt' }],
        ui: { group: 'Prompt', order: 1, multiline: true },
      },
      {
        name: 'seed',
        label: 'Seed',
        type: 'seed',
        required: true,
        targets: [{ ref: '8.seed' }],
        ui: { group: 'Sampler', order: 2 },
      },
      {
        name: 'steps',
        label: 'Steps',
        type: 'int',
        default: steps,
        constraints: { min: 1, max: 30 },
        targets: [{ ref: '8.steps' }],
        ui: { group: 'Sampler', order: 3 },
      },
    ],
    outputs: [
      {
        name: 'video',
        mediaType: 'Video',
        node: { id: '9' },
        historyKeys: ['videos', 'images', 'gifs'],
        extensions: ['.mp4', '.webm', '.mov'],
        type: 'output',
        pick: 'last',
        primary: true,
      },
    ],
  };

  return {
    workflowJson: JSON.stringify(wf, null, 2),
    descriptorJson: JSON.stringify(desc, null, 2),
    notes: `Discovered from ComfyUI /object_info (${unet}, ${width}×${height}, ${frames}f, tiling=disabled)`,
  };
}
