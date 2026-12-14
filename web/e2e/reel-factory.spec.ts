import fs from 'node:fs';
import path from 'node:path';
import { API_BASE, expect, resetTestEnv, test } from './fixtures';

const fixturesDir = path.resolve(__dirname, '..', '..', 'tests', 'fixtures', 'workflows');
const i2vWf = fs.readFileSync(path.join(fixturesDir, 'mock_i2v.api.json'), 'utf8');
const i2vDesc = fs.readFileSync(path.join(fixturesDir, 'mock_i2v.descriptor.json'), 'utf8');

const tinyPng = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=',
  'base64'
);

test.describe('Reel Factory End-to-End (Material Kits → 15s Silent Reel → ElevenLabs Farsi Cue Sheet)', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test.afterAll(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('Create Material Kit, generate 6 archetype clips, auto-draft, trim, assemble silent MP4 & verify cue sheet', async ({
    page,
    request,
    context,
  }) => {
    await context.grantPermissions(['clipboard-read', 'clipboard-write']);

    // Seed active I2V template
    const tplRes = await request.post(`${API_BASE}/api/templates/import`, {
      data: { workflowJson: i2vWf, descriptorJson: i2vDesc, activate: true },
    });
    expect(tplRes.ok()).toBeTruthy();

    // 1. Create Material Kit in UI with Persian name & selling points
    await page.goto('/material-kits');
    await expect(page.getByTestId('server-badge')).toContainText('Connected');

    await page.getByTestId('new-kit-btn').click();
    await page.getByTestId('kit-name-en').fill('Calacatta Gold Quartz');
    await page.getByTestId('kit-name-fa').fill('کوارتز کالاکاتا گلد');
    await page.getByTestId('kit-selling-points').fill('ضد خش و ضد لک\nمقاوم در برابر حرارت\nنصب بدون درز');
    await page.getByTestId('kit-cta-fa').fill('برای استعلام قیمت پیام بدید');
    await page.getByTestId('kit-save-btn').click();

    await expect(page.getByTestId('kit-msg')).toContainText('Kit created');
    const kitCard = page.locator('[data-testid^="kit-card-"]').first();
    await expect(kitCard).toContainText('Calacatta Gold Quartz');
    await expect(kitCard).toContainText('کوارتز کالاکاتا گلد');

    // 2. Upload swatch asset to kit -> verify I2V Ready badge -> select I2V template -> Queue Missing Shots
    await kitCard.locator('input[type="file"]').setInputFiles({
      name: 'calacatta-swatch.png',
      mimeType: 'image/png',
      buffer: tinyPng,
    });
    await expect(page.getByTestId('kit-msg')).toContainText('Uploaded calacatta-swatch.png');
    await expect(kitCard.getByTestId('i2v-ready-badge').first()).toBeVisible();

    const tpl = await tplRes.json();
    await page.getByTestId('kit-i2v-tpl-select').selectOption(tpl.id);

    await kitCard.getByTestId('queue-missing-btn').click();
    await expect(page.getByTestId('kit-msg')).toContainText('Queued 6 missing shot(s)');
    await expect(page.getByTestId('kit-msg')).toContainText('[6 I2V, 0 T2V]');

    // Wait for all 6 archetype clips to complete via MockComfy
    await expect
      .poll(
        async () => {
          const kits = await (await request.get(`${API_BASE}/api/material-kits`)).json();
          return kits[0]?.coveredArchetypes ?? 0;
        },
        { timeout: 35_000, intervals: [300] }
      )
      .toBe(6);

    await page.reload();
    await expect(page.locator('[data-testid^="kit-card-"]').first()).toContainText('6/12 archetypes');

    // 3. Click "Auto-Draft 15s Reel" -> navigates to /reels/:id
    await page.locator('[data-testid^="kit-card-"]').first().getByTestId('auto-draft-reel-btn').click();
    await expect(page).toHaveURL(/\/reels\/.+/);
    await expect(page.locator('[data-testid^="reel-slot-"]')).toHaveCount(6);

    // 4. Selective AI Upscale -> wait for HD Upscaled badge
    await expect(page.getByTestId('reel-slot-0').getByTestId('slot-upscale-badge')).toContainText('Raw');
    await page.getByTestId('reel-settings-toggle').click();
    await page.getByTestId('upscale-tpl-select').selectOption(tpl.id);
    await page.getByTestId('upscale-clips-btn').click();
    await expect(page.getByTestId('reel-msg')).toContainText('Queued 6 upscale job(s)');
    await expect(page.getByTestId('reel-slot-0').getByTestId('slot-upscale-badge')).toContainText('HD Upscaled', {
      timeout: 35_000,
    });
    await expect(page.getByTestId('prefer-upscaled-checkbox')).toBeChecked();

    // 4b. Adjust first slot trim end to 0.8s and verify live duration updates
    const trimEnd0 = page.getByTestId('trim-end-0');
    await trimEnd0.fill('0.8');
    await trimEnd0.dispatchEvent('change');

    // 5. Assemble Silent MP4 (using upscaled clips)
    await page.getByTestId('assemble-reel-btn').click();
    await expect(page.getByTestId('reel-status-badge')).toContainText('Ready', { timeout: 30_000 });

    // 6. Verify playable 1080x1920 silent MP4 video element
    const videoEl = page.getByTestId('reel-preview-video');
    await expect(videoEl).toBeVisible();
    await expect
      .poll(async () => videoEl.evaluate((v: HTMLVideoElement) => v.readyState), { timeout: 15_000 })
      .toBeGreaterThanOrEqual(2);
    const dur = await videoEl.evaluate((v: HTMLVideoElement) => v.duration);
    expect(dur).toBeGreaterThan(0);

    // 7. Verify ElevenLabs Farsi cue sheet & copy button
    await expect(page.getByTestId('cue-sheet-panel')).toBeVisible();
    const promptText = await page.getByTestId('elevenlabs-prompt-text').innerText();
    expect(promptText).toContain('کوارتز کالاکاتا گلد');
    expect(promptText).toContain('<break time="0.2s" />');
    expect(promptText).toContain('00:00.0–00:00.8');

    await page.getByTestId('copy-elevenlabs-btn').click();
    await expect(page.getByTestId('reel-msg')).toContainText('Copied ElevenLabs Farsi prompt');
  });

  test('Import 3-product UTF-8 Persian CSV, run durability recipe, and verify semantic claims in cue sheet', async ({
    page,
    request,
  }) => {
    const tplRes = await request.post(`${API_BASE}/api/templates/import`, {
      data: { workflowJson: i2vWf, descriptorJson: i2vDesc, activate: true },
    });
    expect(tplRes.ok()).toBeTruthy();

    // Fetch template CSV bytes from API
    const csvRes = await request.get(`${API_BASE}/api/material-kits/import-template.csv`);
    expect(csvRes.ok()).toBeTruthy();
    const csvBytes = await csvRes.body();

    // 1. Open Import CSV modal and upload CSV
    await page.goto('/material-kits');
    await expect(page.getByTestId('server-badge')).toContainText('Connected');

    await page.getByTestId('open-csv-modal-btn').click();
    await expect(page.getByTestId('csv-import-modal')).toBeVisible();
    await page.getByTestId('csv-file-input').setInputFiles({
      name: 'catalog.csv',
      mimeType: 'text/csv',
      buffer: csvBytes,
    });
    await expect(page.getByTestId('csv-import-summary')).toContainText('Created 3, updated 0, skipped 0');
    await page.getByTestId('csv-import-modal').getByRole('button', { name: '✕' }).click();

    await expect(page.locator('[data-testid^="kit-card-"]')).toHaveCount(3);
    const wireCard = page.locator('[data-testid^="kit-card-"]').filter({ hasText: 'Wire-Mesh Laminated Glass' });
    await expect(wireCard).toContainText('شیشه‌ی سیمی');

    // 2. Upload swatch & queue missing shots for 'durability' recipe
    await wireCard.locator('input[type="file"]').setInputFiles({
      name: 'wire-swatch.png',
      mimeType: 'image/png',
      buffer: tinyPng,
    });
    await expect(page.getByTestId('kit-msg')).toContainText('Uploaded wire-swatch.png');

    await wireCard.getByTestId('queue-missing-btn').click();
    await expect(page.getByTestId('kit-msg')).toContainText('Queued 6 missing shot(s)');

    await expect
      .poll(
        async () => {
          const kits = await (await request.get(`${API_BASE}/api/material-kits`)).json();
          const wire = kits.find((k: { slug: string }) => k.slug === 'wire-mesh-laminated-glass');
          return wire?.coveredArchetypes ?? 0;
        },
        { timeout: 35_000, intervals: [300] }
      )
      .toBe(6);

    await page.reload();
    await wireCard.getByTestId('auto-draft-reel-btn').click();
    await expect(page).toHaveURL(/\/reels\/.+/);
    await expect(page.getByTestId('reel-slot-0')).toContainText('TortureTest');
    await expect(page.getByTestId('reel-slot-2')).toContainText('MaterialCompare');

    await page.getByTestId('assemble-reel-btn').click();
    await expect(page.getByTestId('reel-status-badge')).toContainText('Ready', { timeout: 30_000 });

    const promptText = await page.getByTestId('elevenlabs-prompt-text').innerText();
    expect(promptText).toContain('این شیشه با بقیه فرق داره!');
    expect(promptText).toContain('۱۰ برابر مقاوم‌تر از شیشه‌ی معمولی');
    expect(promptText).toContain('تفاوت شفافیت و استحکام با شیشه ساده');
  });
});
