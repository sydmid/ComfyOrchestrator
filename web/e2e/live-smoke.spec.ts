import path from 'node:path';
import { expect, test } from '@playwright/test';

const API_BASE = 'http://127.0.0.1:5080';
const ARTIFACT_DIR = 'C:\\Users\\omid\\.gemini\\antigravity\\brain\\f4e866c5-8fc5-422a-a7ac-1713caf0d051';

const realMiniMaxT2vWorkflow = JSON.stringify(
  {
    '1': {
      class_type: 'UNETLoader',
      inputs: {
        unet_name: 'minimax_h3_fl2va_pruned_int8_convrot.safetensors',
        weight_dtype: 'default',
      },
    },
    '2': {
      class_type: 'LoraLoaderModelOnly',
      inputs: {
        model: ['1', 0],
        lora_name: 'minimax_h3_fl2v_turbo_8step_v1.0_comfyui_bf16.safetensors',
        strength_model: 1.0,
      },
    },
    '3': {
      class_type: 'MiniMaxLowVRAMAttention',
      inputs: {
        model: ['2', 0],
        head_chunks: 4,
      },
    },
    '4': {
      class_type: 'MiniMaxH3SigmaShift',
      inputs: {
        model: ['3', 0],
        shift_video: 12.0,
        shift_audio: 3.0,
      },
    },
    '5': {
      class_type: 'CLIPLoader',
      inputs: {
        clip_name: 'qwen3vl_32b_minimax_h3_nvfp4_awq.safetensors',
        type: 'minimax',
      },
    },
    '6': {
      class_type: 'CLIPTextEncode',
      inputs: {
        clip: ['5', 0],
        text: 'a golden retriever running on a sunny beach, cinematic',
      },
    },
    '7': {
      class_type: 'CLIPTextEncode',
      inputs: {
        clip: ['5', 0],
        text: '',
      },
    },
    '8': {
      class_type: 'EmptyMiniMaxH3LatentAV',
      inputs: {
        width: 512,
        height: 320,
        length: 22,
      },
    },
    '9': {
      class_type: 'KSampler',
      inputs: {
        model: ['4', 0],
        positive: ['6', 0],
        negative: ['7', 0],
        latent_image: ['8', 0],
        seed: 42,
        steps: 8,
        cfg: 1.0,
        sampler_name: 'euler',
        scheduler: 'simple',
        denoise: 1.0,
      },
    },
    '10': {
      class_type: 'LTXVSeparateAVLatent',
      inputs: {
        av_latent: ['9', 0],
      },
    },
    '11': {
      class_type: 'VAELoader',
      inputs: {
        vae_name: 'minimax_h3_video_vae_int8_convrot.safetensors',
      },
    },
    '12': {
      class_type: 'VAEDecode',
      inputs: {
        samples: ['10', 0],
        vae: ['11', 0],
      },
    },
    '13': {
      class_type: 'VHS_VideoCombine',
      inputs: {
        images: ['12', 0],
        frame_rate: 24,
        loop_count: 0,
        filename_prefix: 'minimax-real',
        format: 'video/h264-mp4',
        pix_fmt: 'yuv420p',
        crf: 19,
        save_metadata: true,
        pingpong: false,
        save_output: true,
      },
    },
  },
  null,
  2
);

const realMiniMaxT2vDescriptor = JSON.stringify(
  {
    schemaVersion: 1,
    key: 'minimax-h3-t2v',
    kind: 't2v',
    displayName: 'MiniMax H3 T2V (8-step Turbo)',
    mediaRefFormat: 'name',
    bindings: [
      {
        name: 'prompt',
        label: 'Prompt',
        type: 'text',
        required: true,
        default: 'a golden retriever running on a sunny beach, cinematic',
        targets: [{ ref: '6.text' }],
      },
      {
        name: 'seed',
        label: 'Seed',
        type: 'seed',
        required: false,
        default: 42,
        targets: [{ ref: '9.seed' }],
      },
      {
        name: 'steps',
        label: 'Steps',
        type: 'int',
        required: false,
        default: 8,
        constraints: { min: 1, max: 30, step: 1 },
        targets: [{ ref: '9.steps' }],
      },
    ],
    outputs: [
      {
        name: 'video',
        mediaType: 'Video',
        node: { id: '13' },
        historyKeys: ['gifs', 'videos', 'images'],
        extensions: ['.mp4', '.webm', '.mov'],
        type: 'output',
        pick: 'last',
        primary: true,
      },
    ],
  },
  null,
  2
);

test('Live Real MiniMax H3: Queue 1 single real video and capture artifacts', async ({ page, request }) => {
  test.setTimeout(300_000);

  await page.goto('/templates');
  await expect(page.getByTestId('server-badge')).toContainText('Connected', { timeout: 10_000 });

  const existingTemplates = await (await request.get(`${API_BASE}/api/templates`)).json();
  if (!existingTemplates.some((t: { key: string; isActive: boolean }) => t.key === 'minimax-h3-t2v' && t.isActive)) {
    await page.getByTestId('tpl-workflow-input').fill(realMiniMaxT2vWorkflow);
    await page.getByTestId('tpl-descriptor-input').fill(realMiniMaxT2vDescriptor);
    await page.getByTestId('tpl-import-btn').click();
    await expect(page.getByTestId('tpl-validation-msg')).toContainText('Imported minimax-h3-t2v');
  }

  const beforeClips = await (await request.get(`${API_BASE}/api/clips`)).json();
  const initialCount = (beforeClips.items ?? []).length;

  await page.goto('/compose');
  await page.locator('#tpl-select').selectOption({ label: 'MiniMax H3 T2V (8-step Turbo) (v1 · t2v)' });
  await page.getByRole('button', { name: 'Single Job' }).click();
  await page.locator('#prompt-input').fill('a glowing neon jellyfish swimming in deep dark ocean, cinematic');
  await page.getByTestId('enqueue-job-btn').click();
  await expect(page.getByTestId('compose-feedback')).toContainText('Queued');

  await page.goto('/queue');
  await expect
    .poll(
      async () => {
        const res = await (await request.get(`${API_BASE}/api/clips`)).json();
        return (res.items ?? []).length;
      },
      { timeout: 240_000, intervals: [1500] }
    )
    .toBeGreaterThanOrEqual(initialCount + 1);

  await page.screenshot({ path: path.join(ARTIFACT_DIR, 'real-queue.png'), fullPage: true });

  await page.goto('/gallery');
  const cards = page.locator('[data-testid^="clip-card-"]');
  await expect(cards).toHaveCount(initialCount + 1, { timeout: 15_000 });
  await page.screenshot({ path: path.join(ARTIFACT_DIR, 'real-gallery.png'), fullPage: true });

  await cards.first().locator('.video-wrap').click();
  await expect(page.getByTestId('theatre-modal')).toBeVisible();
  const modalVideo = page.getByTestId('theatre-modal').locator('video');
  await expect
    .poll(async () => modalVideo.evaluate((v: HTMLVideoElement) => v.readyState), { timeout: 10_000 })
    .toBeGreaterThanOrEqual(1);
  await page.screenshot({ path: path.join(ARTIFACT_DIR, 'real-theatre.png'), fullPage: true });
});
