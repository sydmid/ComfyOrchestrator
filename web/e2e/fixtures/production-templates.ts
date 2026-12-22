export interface ProductionTemplateFixture {
  key: string;
  version: number;
  label: string;
  workflow: Record<string, { class_type: string; inputs: Record<string, unknown> }>;
  descriptor: Record<string, unknown>;
  notes?: string;
}

export const TINY_PNG_BUFFER = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAIAAAAmkwkpAAAADklEQVR42mNk+M9QzwAEAAgAAQABe2V6AAAAAElFTkSuQmCC',
  'base64',
);

export const TINY_PNG_ALT_BUFFER = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAIAAAAmkwkpAAAAEElEQVR42mP8z8BQz0AEYBxVSF+FABJADveWkH6oAAAAAElFTkSuQmCC',
  'base64',
);

/** Builds a tiny valid 0.5s mono 8kHz 16-bit PCM WAV buffer for Audio upload & lip-sync tests. */
export function buildTestWavBuffer(durationSec = 0.5, sampleRate = 8000): Buffer {
  const numSamples = Math.floor(sampleRate * durationSec);
  const dataSize = numSamples * 2;
  const buf = Buffer.alloc(44 + dataSize);
  buf.write('RIFF', 0);
  buf.writeUInt32LE(36 + dataSize, 4);
  buf.write('WAVE', 8);
  buf.write('fmt ', 12);
  buf.writeUInt32LE(16, 16); // PCM chunk size
  buf.writeUInt16LE(1, 20); // PCM format
  buf.writeUInt16LE(1, 22); // mono
  buf.writeUInt32LE(sampleRate, 24);
  buf.writeUInt32LE(sampleRate * 2, 28);
  buf.writeUInt16LE(2, 32);
  buf.writeUInt16LE(16, 34);
  buf.write('data', 36);
  buf.writeUInt32LE(dataSize, 40);
  for (let i = 0; i < numSamples; i++) {
    const sample = Math.round(Math.sin((2 * Math.PI * 440 * i) / sampleRate) * 12000);
    buf.writeInt16LE(sample, 44 + i * 2);
  }
  return buf;
}

export const PROD_T2V_STUDIO: ProductionTemplateFixture = {
  key: 'prod-t2v-studio',
  version: 1,
  label: 'Prod T2V Studio',
  notes: 'Production T2V with computed size/frames and constants.',
  workflow: {
    '1': { class_type: 'MockTextEncode', inputs: { text: 'cinematic establishing shot' } },
    '2': { class_type: 'MockEmptyLatentVideo', inputs: { width: 960, height: 544, length: 73 } },
    '3': { class_type: 'MockSampler', inputs: { seed: 101, steps: 8, positive: ['1', 0], latent: ['2', 0] } },
    '5': { class_type: 'MockSaveVideo', inputs: { filename_prefix: 'prod_t2v', video: ['3', 0] } },
  },
  descriptor: {
    schemaVersion: 1,
    key: 'prod-t2v-studio',
    kind: 't2v',
    displayName: 'Prod T2V Studio',
    mediaRefFormat: 'name',
    constants: [{ ref: '5.filename_prefix', value: 'prod_t2v_const' }],
    bindings: [
      { name: 'prompt', label: 'Prompt', type: 'text', required: true, targets: [{ ref: '1.text' }], ui: { group: 'Prompt', order: 1, multiline: true } },
      { name: 'aspect_ratio', label: 'Aspect Ratio', type: 'enum', default: '16:9', constraints: { values: ['16:9', '9:16', '1:1'] }, targets: [], ui: { group: 'Frame', order: 2 } },
      { name: 'megapixels', label: 'Megapixels', type: 'float', default: 0.5, constraints: { min: 0.2, max: 2.0, step: 0.1 }, targets: [], ui: { group: 'Frame', order: 3, unit: 'MP' } },
      { name: 'duration', label: 'Duration', type: 'float', default: 3.0, constraints: { min: 1.0, max: 10.0, step: 0.5 }, targets: [], ui: { group: 'Frame', order: 4, unit: 's' } },
      { name: 'steps', label: 'Steps', type: 'int', default: 8, constraints: { min: 1, max: 50 }, targets: [{ ref: '3.steps' }], ui: { group: 'Sampler', order: 5 } },
      { name: 'seed', label: 'Seed', type: 'seed', required: true, default: 101, targets: [{ ref: '3.seed' }], ui: { group: 'Sampler', order: 6 } },
    ],
    computed: [
      { name: 'size', op: 'size', inputs: { aspect: 'aspect_ratio', megapixels: 'megapixels' }, args: { multipleOf: 16 }, targets: [{ ref: '2.width', from: 'width' }, { ref: '2.height', from: 'height' }] },
      { name: 'frames', op: 'frames', inputs: { duration: 'duration' }, args: { fps: 24, snapMultiple: 4, plus: 1 }, targets: [{ ref: '2.length', from: 'frames' }] },
    ],
    outputs: [{ name: 'video', mediaType: 'Video', node: { id: '5' }, historyKeys: ['videos'], extensions: ['.mp4'], type: 'output', pick: 'last', primary: true }],
  },
};

export const PROD_I2V_FL2V: ProductionTemplateFixture = {
  key: 'prod-i2v-fl2v',
  version: 1,
  label: 'Prod I2V FL2V',
  notes: 'First/Last frame I2V using descriptor defaultsSource.',
  workflow: {
    '1': { class_type: 'MockTextEncode', inputs: { text: 'workflow fallback prompt' } },
    '2': { class_type: 'MockEmptyLatentVideo', inputs: { width: 544, height: 960, length: 73 } },
    '4': { class_type: 'MockLoadImage', inputs: { image: 'start.png' } },
    '6': { class_type: 'MockLoadImage', inputs: { image: 'end.png' } },
    '3': { class_type: 'MockSampler', inputs: { seed: 202, steps: 8, positive: ['1', 0], latent: ['2', 0], start_image: ['4', 0], end_image: ['6', 0] } },
    '5': { class_type: 'MockSaveVideo', inputs: { filename_prefix: 'prod_fl2v', video: ['3', 0] } },
  },
  descriptor: {
    schemaVersion: 1,
    key: 'prod-i2v-fl2v',
    kind: 'i2v',
    displayName: 'Prod I2V FL2V',
    mediaRefFormat: 'name',
    defaultsSource: 'descriptor',
    bindings: [
      { name: 'start_image', label: 'Start Image', type: 'media', required: true, media: { accepts: ['Image'], cardinality: { min: 1, max: 1 } }, targets: [{ ref: '4.image' }], ui: { group: 'Frames', order: 1 } },
      { name: 'end_image', label: 'End Image', type: 'media', required: false, media: { accepts: ['Image'], cardinality: { min: 0, max: 1 } }, targets: [{ ref: '6.image' }], ui: { group: 'Frames', order: 2 } },
      { name: 'prompt', label: 'Prompt', type: 'text', required: true, default: 'smooth dolly push-in, subtle light flicker', targets: [{ ref: '1.text' }], ui: { group: 'Prompt', order: 3, multiline: true } },
      { name: 'steps', label: 'Steps', type: 'int', default: 10, constraints: { min: 1, max: 50 }, targets: [{ ref: '3.steps' }], ui: { group: 'Sampler', order: 4 } },
      { name: 'seed', label: 'Seed', type: 'seed', required: true, default: 202, targets: [{ ref: '3.seed' }], ui: { group: 'Sampler', order: 5 } },
    ],
    outputs: [{ name: 'video', mediaType: 'Video', node: { id: '5' }, historyKeys: ['videos'], extensions: ['.mp4'], type: 'output', pick: 'last', primary: true }],
  },
};

export const PROD_VIDEO_UPSCALE_2X: ProductionTemplateFixture = {
  key: 'prod-video-upscale-2x',
  version: 1,
  label: 'Prod Video Upscale 2x',
  notes: '2x video upscaler with denoise clamp transform.',
  workflow: {
    '1': { class_type: 'MockLoadVideo', inputs: { video: 'input.mp4' } },
    '2': { class_type: 'MockTextEncode', inputs: { text: 'upscale 2x crisp detail' } },
    '3': { class_type: 'MockSampler', inputs: { seed: 303, steps: 6, denoise: 0.25, upscale_model: 'RealESRGAN_x2', source: ['1', 0], positive: ['2', 0] } },
    '5': { class_type: 'MockSaveVideo', inputs: { filename_prefix: 'prod_up2x', video: ['3', 0] } },
  },
  descriptor: {
    schemaVersion: 1,
    key: 'prod-video-upscale-2x',
    kind: 'other',
    displayName: 'Prod Video Upscale 2x',
    mediaRefFormat: 'name',
    constants: [{ ref: '5.filename_prefix', value: 'prod_upscale_2x' }],
    bindings: [
      { name: 'source_video', label: 'Source Video', type: 'media', required: true, media: { accepts: ['Video'], cardinality: { min: 1, max: 1 } }, targets: [{ ref: '1.video' }], ui: { group: 'Media', order: 1 } },
      { name: 'upscale_model', label: 'Upscale Model', type: 'enum', default: 'RealESRGAN_x2', constraints: { values: ['RealESRGAN_x2', 'SeedVR2_7B', 'Topaz_Proteus'] }, targets: [{ ref: '3.upscale_model' }], ui: { group: 'Upscale', order: 2 } },
      { name: 'denoise', label: 'Denoise', type: 'float', default: 0.25, constraints: { min: 0.0, max: 1.0, step: 0.05 }, targets: [{ ref: '3.denoise', transforms: [{ op: 'clamp', args: { min: 0.05, max: 0.6 } }] }], ui: { group: 'Upscale', order: 3 } },
      { name: 'seed', label: 'Seed', type: 'seed', required: true, default: 303, targets: [{ ref: '3.seed' }], ui: { group: 'Sampler', order: 4 } },
    ],
    outputs: [{ name: 'video', mediaType: 'Video', node: { id: '5' }, historyKeys: ['videos'], extensions: ['.mp4'], type: 'output', pick: 'last', primary: true }],
  },
};

export const PROD_T2I_CONCEPT_BATCH: ProductionTemplateFixture = {
  key: 'prod-t2i-concept-batch',
  version: 1,
  label: 'Prod T2I Concept Batch',
  notes: 'Concept still batch generator with pick=all and computed size.',
  workflow: {
    '1': { class_type: 'MockTextEncode', inputs: { text: 'moody concept art still' } },
    '2': { class_type: 'MockEmptyLatentVideo', inputs: { width: 576, height: 1024, length: 1, batch_size: 2 } },
    '3': { class_type: 'MockSampler', inputs: { seed: 404, steps: 8, positive: ['1', 0], latent: ['2', 0] } },
    '5': { class_type: 'MockSaveImage', inputs: { filename_prefix: 'prod_t2i', images: ['3', 0] } },
  },
  descriptor: {
    schemaVersion: 1,
    key: 'prod-t2i-concept-batch',
    kind: 'other',
    displayName: 'Prod T2I Concept Batch',
    mediaRefFormat: 'name',
    bindings: [
      { name: 'prompt', label: 'Prompt', type: 'text', required: true, targets: [{ ref: '1.text' }], ui: { group: 'Prompt', order: 1, multiline: true } },
      { name: 'aspect_ratio', label: 'Aspect Ratio', type: 'enum', default: '9:16', constraints: { values: ['9:16', '16:9', '2.39:1', '1:1'] }, targets: [], ui: { group: 'Frame', order: 2 } },
      { name: 'megapixels', label: 'Megapixels', type: 'float', default: 0.6, constraints: { min: 0.2, max: 4.0, step: 0.1 }, targets: [], ui: { group: 'Frame', order: 3, unit: 'MP' } },
      { name: 'batch_size', label: 'Batch Size', type: 'int', default: 2, constraints: { min: 1, max: 4 }, targets: [{ ref: '2.batch_size' }], ui: { group: 'Sampler', order: 4 } },
      { name: 'seed', label: 'Seed', type: 'seed', required: true, default: 404, targets: [{ ref: '3.seed' }], ui: { group: 'Sampler', order: 5 } },
    ],
    computed: [
      { name: 'size', op: 'size', inputs: { aspect: 'aspect_ratio', megapixels: 'megapixels' }, args: { multipleOf: 16 }, targets: [{ ref: '2.width', from: 'width' }, { ref: '2.height', from: 'height' }] },
    ],
    outputs: [{ name: 'images', mediaType: 'Image', node: { id: '5' }, historyKeys: ['images'], extensions: ['.png', '.jpg', '.webp'], type: 'output', pick: 'all', primary: true }],
  },
};

export const PROD_MULTI_REF_R2V: ProductionTemplateFixture = {
  key: 'prod-multi-ref-r2v',
  version: 1,
  label: 'Prod Multi-Ref R2V',
  notes: 'Multi-reference R2V supporting 1-3 character reference images via targets[].index.',
  workflow: {
    '1': { class_type: 'MockTextEncode', inputs: { text: 'characters walking across rainlit plaza' } },
    '4': { class_type: 'MockLoadImage', inputs: { image: 'ref0.png' } },
    '6': { class_type: 'MockLoadImage', inputs: { image: 'ref1.png' } },
    '7': { class_type: 'MockLoadImage', inputs: { image: 'ref2.png' } },
    '3': { class_type: 'MockSampler', inputs: { seed: 505, steps: 8, positive: ['1', 0], ref0: ['4', 0], ref1: ['6', 0], ref2: ['7', 0] } },
    '5': { class_type: 'MockSaveVideo', inputs: { filename_prefix: 'prod_r2v', video: ['3', 0] } },
  },
  descriptor: {
    schemaVersion: 1,
    key: 'prod-multi-ref-r2v',
    kind: 'r2v',
    displayName: 'Prod Multi-Ref R2V',
    mediaRefFormat: 'name',
    bindings: [
      {
        name: 'char_refs',
        label: 'Character Refs',
        type: 'media',
        required: true,
        media: { accepts: ['Image'], cardinality: { min: 1, max: 3 } },
        targets: [
          { ref: '4.image', index: 0 },
          { ref: '6.image', index: 1 },
          { ref: '7.image', index: 2 },
        ],
        ui: { group: 'References', order: 1 },
      },
      { name: 'prompt', label: 'Prompt', type: 'text', required: true, targets: [{ ref: '1.text' }], ui: { group: 'Prompt', order: 2, multiline: true } },
      { name: 'seed', label: 'Seed', type: 'seed', required: true, default: 505, targets: [{ ref: '3.seed' }], ui: { group: 'Sampler', order: 3 } },
    ],
    outputs: [{ name: 'video', mediaType: 'Video', node: { id: '5' }, historyKeys: ['videos'], extensions: ['.mp4'], type: 'output', pick: 'last', primary: true }],
  },
};

export const PROD_VIDEO_CHARACTER_SWAP: ProductionTemplateFixture = {
  key: 'prod-video-character-swap',
  version: 1,
  label: 'Prod Video Character Swap',
  notes: 'V2V character replacement with computed size/frames.',
  workflow: {
    '1': { class_type: 'MockLoadVideo', inputs: { video: 'src.mp4' } },
    '2': { class_type: 'MockLoadImage', inputs: { image: 'replacement.png' } },
    '4': { class_type: 'MockTextEncode', inputs: { text: 'replace main subject smoothly', subject: 'hero' } },
    '6': { class_type: 'MockEmptyLatentVideo', inputs: { width: 544, height: 960, length: 73 } },
    '3': { class_type: 'MockSampler', inputs: { seed: 606, steps: 8, video: ['1', 0], ref: ['2', 0], positive: ['4', 0], latent: ['6', 0] } },
    '5': { class_type: 'MockSaveVideo', inputs: { filename_prefix: 'prod_swap', video: ['3', 0] } },
  },
  descriptor: {
    schemaVersion: 1,
    key: 'prod-video-character-swap',
    kind: 'r2v',
    displayName: 'Prod Video Character Swap',
    mediaRefFormat: 'name',
    bindings: [
      { name: 'source_video', label: 'Source Video', type: 'media', required: true, media: { accepts: ['Video'], cardinality: { min: 1, max: 1 } }, targets: [{ ref: '1.video' }], ui: { group: 'Media', order: 1 } },
      { name: 'replacement_image', label: 'Replacement Image', type: 'media', required: true, media: { accepts: ['Image'], cardinality: { min: 1, max: 1 } }, targets: [{ ref: '2.image' }], ui: { group: 'Media', order: 2 } },
      { name: 'target_subject', label: 'Target Subject', type: 'string', required: true, default: 'main speaker', targets: [{ ref: '4.subject' }], ui: { group: 'Prompt', order: 3 } },
      { name: 'prompt', label: 'Prompt', type: 'text', required: true, default: 'natural lighting match, preserve motion', targets: [{ ref: '4.text' }], ui: { group: 'Prompt', order: 4, multiline: true } },
      { name: 'aspect_ratio', label: 'Aspect Ratio', type: 'enum', default: '9:16', constraints: { values: ['9:16', '16:9', '1:1'] }, targets: [], ui: { group: 'Frame', order: 5 } },
      { name: 'megapixels', label: 'Megapixels', type: 'float', default: 0.5, constraints: { min: 0.2, max: 2.0, step: 0.1 }, targets: [], ui: { group: 'Frame', order: 6, unit: 'MP' } },
      { name: 'duration', label: 'Duration', type: 'float', default: 3.0, constraints: { min: 1.0, max: 10.0, step: 0.5 }, targets: [], ui: { group: 'Frame', order: 7, unit: 's' } },
      { name: 'seed', label: 'Seed', type: 'seed', required: true, default: 606, targets: [{ ref: '3.seed' }], ui: { group: 'Sampler', order: 8 } },
    ],
    computed: [
      { name: 'size', op: 'size', inputs: { aspect: 'aspect_ratio', megapixels: 'megapixels' }, args: { multipleOf: 16 }, targets: [{ ref: '6.width', from: 'width' }, { ref: '6.height', from: 'height' }] },
      { name: 'frames', op: 'frames', inputs: { duration: 'duration' }, args: { fps: 24, snapMultiple: 4, plus: 1 }, targets: [{ ref: '6.length', from: 'frames' }] },
    ],
    outputs: [{ name: 'video', mediaType: 'Video', node: { id: '5' }, historyKeys: ['videos'], extensions: ['.mp4'], type: 'output', pick: 'last', primary: true }],
  },
};

export const PROD_AUDIO_LIPSYNC: ProductionTemplateFixture = {
  key: 'prod-audio-lipsync',
  version: 1,
  label: 'Prod Audio Lip-Sync',
  notes: 'Portrait I2V driven by WAV/MP3 audio track.',
  workflow: {
    '1': { class_type: 'MockLoadImage', inputs: { image: 'portrait.png' } },
    '2': { class_type: 'MockLoadAudio', inputs: { audio: 'voice.wav' } },
    '4': { class_type: 'MockTextEncode', inputs: { text: 'natural lip-sync speaking to camera' } },
    '3': { class_type: 'MockSampler', inputs: { seed: 707, steps: 8, image: ['1', 0], audio: ['2', 0], positive: ['4', 0] } },
    '5': { class_type: 'MockSaveVideo', inputs: { filename_prefix: 'prod_lipsync', video: ['3', 0] } },
  },
  descriptor: {
    schemaVersion: 1,
    key: 'prod-audio-lipsync',
    kind: 'i2v',
    displayName: 'Prod Audio Lip-Sync',
    mediaRefFormat: 'name',
    bindings: [
      { name: 'start_image', label: 'Portrait Image', type: 'media', required: true, media: { accepts: ['Image'], cardinality: { min: 1, max: 1 } }, targets: [{ ref: '1.image' }], ui: { group: 'Media', order: 1 } },
      { name: 'voice_audio', label: 'Voice Audio', type: 'media', required: true, media: { accepts: ['Audio'], cardinality: { min: 1, max: 1 } }, targets: [{ ref: '2.audio' }], ui: { group: 'Media', order: 2 } },
      { name: 'prompt', label: 'Prompt', type: 'text', required: true, default: 'natural expressive talking head', targets: [{ ref: '4.text' }], ui: { group: 'Prompt', order: 3, multiline: true } },
      { name: 'seed', label: 'Seed', type: 'seed', required: true, default: 707, targets: [{ ref: '3.seed' }], ui: { group: 'Sampler', order: 4 } },
    ],
    outputs: [{ name: 'video', mediaType: 'Video', node: { id: '5' }, historyKeys: ['videos'], extensions: ['.mp4'], type: 'output', pick: 'last', primary: true }],
  },
};

export const PROD_V2V_RELIGHT_REVISION: ProductionTemplateFixture = {
  key: 'prod-v2v-relight-revision',
  version: 1,
  label: 'Prod V2V Relight Revision',
  notes: 'V2V relighting pass with scale+snap transform and progress.primaryNodes.',
  workflow: {
    '1': { class_type: 'MockLoadVideo', inputs: { video: 'src.mp4' } },
    '2': { class_type: 'MockTextEncode', inputs: { text: 'warm golden hour rim lighting' } },
    '3': { class_type: 'MockSampler', inputs: { seed: 808, steps: 8, strength_steps: 40, source: ['1', 0], positive: ['2', 0] } },
    '5': { class_type: 'MockSaveVideo', inputs: { filename_prefix: 'prod_relight', video: ['3', 0] } },
  },
  descriptor: {
    schemaVersion: 1,
    key: 'prod-v2v-relight-revision',
    kind: 'other',
    displayName: 'Prod V2V Relight Revision',
    mediaRefFormat: 'name',
    bindings: [
      { name: 'source_video', label: 'Source Video', type: 'media', required: true, media: { accepts: ['Video'], cardinality: { min: 1, max: 1 } }, targets: [{ ref: '1.video' }], ui: { group: 'Media', order: 1 } },
      { name: 'prompt', label: 'Prompt', type: 'text', required: true, default: 'warm tungsten architectural lighting', targets: [{ ref: '2.text' }], ui: { group: 'Prompt', order: 2, multiline: true } },
      {
        name: 'strength',
        label: 'Relight Strength',
        type: 'float',
        default: 0.45,
        constraints: { min: 0.1, max: 1.0, step: 0.05 },
        targets: [
          {
            ref: '3.strength_steps',
            transforms: [
              { op: 'scale', args: { by: 100 } },
              { op: 'snap', args: { multipleOf: 5, mode: 'round' } },
            ],
          },
        ],
        ui: { group: 'Sampler', order: 3 },
      },
      { name: 'seed', label: 'Seed', type: 'seed', required: true, default: 808, targets: [{ ref: '3.seed' }], ui: { group: 'Sampler', order: 4 } },
    ],
    progress: { primaryNodes: ['3'] },
    outputs: [{ name: 'video', mediaType: 'Video', node: { id: '5' }, historyKeys: ['videos'], extensions: ['.mp4'], type: 'output', pick: 'last', primary: true }],
  },
};

export const PROD_IMAGE_UPSCALE_4X: ProductionTemplateFixture = {
  key: 'prod-image-upscale-4x',
  version: 1,
  label: 'Prod Image Upscale 4x',
  notes: '4x still image upscaler with round transform.',
  workflow: {
    '1': { class_type: 'MockLoadImage', inputs: { image: 'src.png' } },
    '3': { class_type: 'MockSampler', inputs: { seed: 909, steps: 4, sharpness: 2, image: ['1', 0] } },
    '5': { class_type: 'MockSaveImage', inputs: { filename_prefix: 'prod_img4x', images: ['3', 0] } },
  },
  descriptor: {
    schemaVersion: 1,
    key: 'prod-image-upscale-4x',
    kind: 'other',
    displayName: 'Prod Image Upscale 4x',
    mediaRefFormat: 'name',
    bindings: [
      { name: 'source_image', label: 'Source Image', type: 'media', required: true, media: { accepts: ['Image'], cardinality: { min: 1, max: 1 } }, targets: [{ ref: '1.image' }], ui: { group: 'Media', order: 1 } },
      { name: 'sharpness', label: 'Sharpness', type: 'float', default: 1.8, constraints: { min: 0.0, max: 5.0, step: 0.1 }, targets: [{ ref: '3.sharpness', transforms: [{ op: 'round' }] }], ui: { group: 'Enhance', order: 2 } },
      { name: 'seed', label: 'Seed', type: 'seed', required: true, default: 909, targets: [{ ref: '3.seed' }], ui: { group: 'Sampler', order: 3 } },
    ],
    outputs: [{ name: 'image', mediaType: 'Image', node: { id: '5' }, historyKeys: ['images'], extensions: ['.png', '.jpg', '.webp'], type: 'output', pick: 'last', primary: true }],
  },
};

export const PROD_DUAL_OUTPUT_V1: ProductionTemplateFixture = {
  key: 'prod-dual-output-video-poster',
  version: 1,
  label: 'Prod Dual Output Video+Poster v1',
  notes: 'Dual outputs (Video primary + Image poster) and regex-constrained tag.',
  workflow: {
    '1': { class_type: 'MockTextEncode', inputs: { text: 'dramatic silhouette teaser', tag: 'scene_01' } },
    '3': { class_type: 'MockSampler', inputs: { seed: 1010, steps: 6, positive: ['1', 0] } },
    '5': { class_type: 'MockSaveVideo', inputs: { filename_prefix: 'prod_dual_vid', video: ['3', 0] } },
    '6': { class_type: 'MockSaveImage', inputs: { filename_prefix: 'prod_dual_poster', images: ['3', 0] } },
  },
  descriptor: {
    schemaVersion: 1,
    key: 'prod-dual-output-video-poster',
    kind: 't2v',
    displayName: 'Prod Dual Output Video+Poster',
    mediaRefFormat: 'name',
    bindings: [
      { name: 'prompt', label: 'Prompt', type: 'text', required: true, default: 'dramatic neon rain silhouette', targets: [{ ref: '1.text' }], ui: { group: 'Prompt', order: 1, multiline: true } },
      { name: 'tag', label: 'Shot Tag', type: 'string', required: true, default: 'shot_01', constraints: { pattern: '^[a-z0-9_]+$', maxLength: 32 }, targets: [{ ref: '1.tag' }], ui: { group: 'Meta', order: 2 } },
      { name: 'seed', label: 'Seed', type: 'seed', required: true, default: 1010, targets: [{ ref: '3.seed' }], ui: { group: 'Sampler', order: 3 } },
    ],
    outputs: [
      { name: 'video', mediaType: 'Video', node: { id: '5' }, historyKeys: ['videos'], extensions: ['.mp4'], type: 'output', pick: 'last', primary: true },
      { name: 'poster', mediaType: 'Image', node: { id: '6' }, historyKeys: ['images'], extensions: ['.png', '.jpg'], type: 'output', pick: 'last', primary: false },
    ],
  },
};

/** v2 variant renaming `tag` -> `clip_tag` and adding `mood` to test Node Editor schema drift & Upgrade to v2. */
export const PROD_DUAL_OUTPUT_V2: ProductionTemplateFixture = {
  key: 'prod-dual-output-video-poster',
  version: 2,
  label: 'Prod Dual Output Video+Poster v2',
  notes: 'Renamed tag -> clip_tag and added mood selector.',
  workflow: {
    '1': { class_type: 'MockTextEncode', inputs: { text: 'dramatic silhouette teaser', tag: 'scene_01', mood: 'noir' } },
    '3': { class_type: 'MockSampler', inputs: { seed: 1010, steps: 6, positive: ['1', 0] } },
    '5': { class_type: 'MockSaveVideo', inputs: { filename_prefix: 'prod_dual_vid_v2', video: ['3', 0] } },
    '6': { class_type: 'MockSaveImage', inputs: { filename_prefix: 'prod_dual_poster_v2', images: ['3', 0] } },
  },
  descriptor: {
    schemaVersion: 1,
    key: 'prod-dual-output-video-poster',
    kind: 't2v',
    displayName: 'Prod Dual Output Video+Poster v2',
    mediaRefFormat: 'name',
    bindings: [
      { name: 'prompt', label: 'Prompt', type: 'text', required: true, default: 'dramatic neon rain silhouette', targets: [{ ref: '1.text' }], ui: { group: 'Prompt', order: 1, multiline: true } },
      { name: 'clip_tag', label: 'Clip Tag', type: 'string', required: true, default: 'shot_01', constraints: { pattern: '^[a-z0-9_]+$', maxLength: 32 }, targets: [{ ref: '1.tag' }], ui: { group: 'Meta', order: 2 } },
      { name: 'mood', label: 'Mood', type: 'enum', default: 'noir', constraints: { values: ['noir', 'warm', 'daylight'] }, targets: [{ ref: '1.mood' }], ui: { group: 'Meta', order: 3 } },
      { name: 'seed', label: 'Seed', type: 'seed', required: true, default: 1010, targets: [{ ref: '3.seed' }], ui: { group: 'Sampler', order: 4 } },
    ],
    outputs: [
      { name: 'video', mediaType: 'Video', node: { id: '5' }, historyKeys: ['videos'], extensions: ['.mp4'], type: 'output', pick: 'last', primary: true },
      { name: 'poster', mediaType: 'Image', node: { id: '6' }, historyKeys: ['images'], extensions: ['.png', '.jpg'], type: 'output', pick: 'last', primary: false },
    ],
  },
};

export const ALL_PROD_TEMPLATES_V1: ProductionTemplateFixture[] = [
  PROD_T2V_STUDIO,
  PROD_I2V_FL2V,
  PROD_VIDEO_UPSCALE_2X,
  PROD_T2I_CONCEPT_BATCH,
  PROD_MULTI_REF_R2V,
  PROD_VIDEO_CHARACTER_SWAP,
  PROD_AUDIO_LIPSYNC,
  PROD_V2V_RELIGHT_REVISION,
  PROD_IMAGE_UPSCALE_4X,
  PROD_DUAL_OUTPUT_V1,
];

/** Builds a realistic 4-section Markdown AI response for the /templates Smart Paste modal. */
export function buildSmartPasteMarkdown(tpl: ProductionTemplateFixture): string {
  return [
    '### 1. Workflow API JSON',
    '```json',
    JSON.stringify(tpl.workflow, null, 2),
    '```',
    '',
    '### 2. Descriptor JSON',
    '```json',
    JSON.stringify(tpl.descriptor, null, 2),
    '```',
    '',
    `### 3. Version Notes`,
    tpl.notes ?? `Production fixture for ${tpl.key}`,
    '',
    '### 4. Binding Check Table',
    '| Binding | Type | Required | Target |',
    '|---|---|---|---|',
    ...((tpl.descriptor['bindings'] as Array<{ name: string; type: string; required?: boolean; targets?: Array<{ ref?: string }> }>) ?? []).map(
      b => `| \`${b.name}\` | \`${b.type}\` | ${b.required ? 'yes' : 'no'} | \`${b.targets?.[0]?.ref ?? '(computed)'}\` |`,
    ),
  ].join('\n');
}
