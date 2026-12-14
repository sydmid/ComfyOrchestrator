import fs from 'node:fs';
import path from 'node:path';
import { API_BASE, expect, resetTestEnv, test } from './fixtures';

const fixturesDir = path.resolve(__dirname, '..', '..', 'tests', 'fixtures', 'workflows');
const t2vWf = fs.readFileSync(path.join(fixturesDir, 'mock_t2v.api.json'), 'utf8');
const t2vDesc = fs.readFileSync(path.join(fixturesDir, 'mock_t2v.descriptor.json'), 'utf8');
const i2vWf = fs.readFileSync(path.join(fixturesDir, 'mock_i2v.api.json'), 'utf8');
const i2vDesc = fs.readFileSync(path.join(fixturesDir, 'mock_i2v.descriptor.json'), 'utf8');
const t2iWf = fs.readFileSync(path.join(fixturesDir, 'mock_t2i_image.api.json'), 'utf8');
const t2iDesc = fs.readFileSync(path.join(fixturesDir, 'mock_t2i_image.descriptor.json'), 'utf8');

const tinyPng = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=',
  'base64'
);

test.describe('Film Pre-Viz Studio End-to-End (Presets → T2I Gallery → SceneBoards → FilmSequences & NLE)', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test.afterAll(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('Full Film Pre-Viz workflow: Preset sweep T2I still, Gallery promote, SceneBoard lookbook, 2.39:1 animatic & OTIO/EDL export', async ({
    page,
    request,
  }) => {
    // 1. Seed T2I still, T2V, and I2V templates
    const t2iRes = await request.post(`${API_BASE}/api/templates/import`, {
      data: { workflowJson: t2iWf, descriptorJson: t2iDesc, activate: true },
    });
    expect(t2iRes.ok()).toBeTruthy();
    const t2iTpl = await t2iRes.json();

    const t2vRes = await request.post(`${API_BASE}/api/templates/import`, {
      data: { workflowJson: t2vWf, descriptorJson: t2vDesc, activate: true },
    });
    expect(t2vRes.ok()).toBeTruthy();
    const t2vTpl = await t2vRes.json();

    const i2vRes = await request.post(`${API_BASE}/api/templates/import`, {
      data: { workflowJson: i2vWf, descriptorJson: i2vDesc, activate: true },
    });
    expect(i2vRes.ok()).toBeTruthy();
    const i2vTpl = await i2vRes.json();

    // 2. Compose: use Cinematography Preset Bar with T2I still workflow
    await page.goto('/compose');
    await expect(page.getByTestId('server-badge')).toContainText('Connected');

    await page.locator('#tpl-select').selectOption(t2iTpl.id);
    await page.locator('#prompt-input').fill('rainy detective diner exterior');
    await page.getByTestId('preset-bar').locator('summary').click();
    await page.getByTestId('preset-chip-establishing-wide').click();
    await page.getByTestId('preset-chip-chiaroscuro').click();
    await page.getByTestId('apply-preset-sweep-btn').click();
    await expect(page.locator('#prompt-input')).toHaveValue(/wide establishing shot/);

    await page.getByRole('button', { name: 'Single Job' }).click();
    await page.getByTestId('enqueue-job-btn').click();
    await expect(page.getByTestId('compose-feedback')).toContainText('Queued 1 job');

    // Wait for T2I image clip to ingest
    await expect
      .poll(
        async () => {
          const clips = await (await request.get(`${API_BASE}/api/clips?mediaType=Image`)).json();
          return (clips.items ?? []).length;
        },
        { timeout: 25_000, intervals: [250] }
      )
      .toBe(1);

    // 3. Gallery: filter Image, toggle 16:9 aspect, inspect image in Theatre, promote to I2V asset & approve
    await page.goto('/gallery');
    await page.getByTestId('gallery-media-Image').click();
    await page.getByTestId('gallery-filters-btn').click();
    await page.getByTestId('gallery-aspect-select').selectOption('16:9');
    await page.getByTestId('gallery-filters-btn').click();
    const cards = page.locator('[data-testid^="clip-card-"]');
    await expect(cards).toHaveCount(1);
    await expect(cards.first().locator('img.clip-image')).toBeVisible();

    await cards.first().locator('.video-wrap').click();
    await expect(page.getByTestId('theatre-image')).toBeVisible();
    await page.getByTestId('promote-asset-btn').click();
    await expect(page.getByTestId('theatre-action-msg')).toContainText('Promoted to asset');
    await page.keyboard.press('a');
    await expect(page.getByTestId('theatre-status')).toContainText('Approved');
    await page.keyboard.press('Escape');

    // 4. Scene Boards: create board, add Character lookbook w/ ref image, queue exploration & wait for video take
    await page.goto('/scene-boards');
    await page.getByTestId('new-scene-btn').click();
    await page.getByTestId('sb-number-input').fill('SC04');
    await page.getByTestId('sb-aspect-select').selectOption('2.39:1');
    await page.getByTestId('sb-title-input').fill('Neon Diner Alley');
    await page.getByTestId('sb-synopsis-input').fill('Detective Mara checks wet asphalt reflection');
    await page.getByTestId('sb-create-btn').click();
    await expect(page).toHaveURL(/\/scene-boards\/.+/);

    await page.getByTestId('lb-kind-select').selectOption('Character');
    await page.getByTestId('lb-name-input').fill('Detective Mara');
    await page.getByTestId('lb-anchor-input').fill('woman in dark trenchcoat');
    await page.getByTestId('lb-ref-input').setInputFiles({
      name: 'mara-ref.png',
      mimeType: 'image/png',
      buffer: tinyPng,
    });
    await page.getByTestId('lb-add-btn').click();
    await expect(page.getByTestId('lookbook-grid')).toContainText('Detective Mara');

    await page.getByTestId('exp-tpl-select').selectOption(t2vTpl.id);
    await page.getByTestId('exp-i2v-select').selectOption(i2vTpl.id);
    await page.getByTestId('exp-shotcode-input').fill('SC04_010');
    await page.getByTestId('exp-prompts-input').fill('slow push in under neon sign');
    await page.getByTestId('exp-enqueue-btn').click();
    await expect(page.getByTestId('sb-msg')).toContainText('Queued 1 exploration job(s) [1 I2V, 0 base]');

    await expect(page.getByTestId('sb-mood-grid').locator('[data-testid^="sb-clip-"]')).toHaveCount(1, {
      timeout: 30_000,
    });
    await page.getByTestId('sb-mood-grid').getByRole('button', { name: '✓ Approve' }).first().click();

    // 5. Film Sequences: create sequence seeded from SC04, append T2I still, assemble 2.39:1 burn-in animatic & verify OTIO/EDL
    await page.goto('/sequences');
    await page.getByTestId('new-seq-btn').click();
    await page.getByTestId('seq-title-input').fill('SC04 Pre-Viz Cut');
    await page.getByTestId('seq-board-select').selectOption({ index: 1 });
    await page.getByTestId('seq-profile-select').selectOption('2.39:1');
    await page.getByTestId('seq-create-btn').click();
    await expect(page).toHaveURL(/\/sequences\/.+/);
    await expect(page.locator('[data-testid^="seq-shot-"]')).toHaveCount(1);

    // Append the T2I concept still as shot #2
    await page.getByTestId('seq-add-shot-btn').click();
    await expect(page.getByTestId('clip-picker-modal')).toBeVisible();
    await page.locator('[data-testid^="clip-picker-item-"]').filter({ hasText: 'Still' }).first().click();
    await expect(page.locator('[data-testid^="seq-shot-"]')).toHaveCount(2);

    await page.getByTestId('seq-settings-toggle').click();
    await expect(page.getByTestId('seq-slate-checkbox')).toBeChecked();
    await page.getByTestId('seq-assemble-btn').click();
    await expect(page.getByTestId('seq-status-badge')).toContainText('Ready', { timeout: 30_000 });

    const videoEl = page.getByTestId('seq-preview-video');
    await expect(videoEl).toBeVisible();
    await expect
      .poll(async () => videoEl.evaluate((v: HTMLVideoElement) => v.readyState), { timeout: 15_000 })
      .toBeGreaterThanOrEqual(2);
    const dur = await videoEl.evaluate((v: HTMLVideoElement) => v.duration);
    expect(dur).toBeGreaterThan(2.0);

    // Verify NLE exports (.otio & .edl)
    const otioHref = await page.getByTestId('seq-export-otio').getAttribute('href');
    const edlHref = await page.getByTestId('seq-export-edl').getAttribute('href');
    const otioBody = await (await request.get(`${API_BASE}${otioHref}`)).text();
    expect(otioBody).toContain('"OTIO_SCHEMA": "Timeline.1"');
    expect(otioBody).toContain('file:///');

    const edlBody = await (await request.get(`${API_BASE}${edlHref}`)).text();
    expect(edlBody).toContain('TITLE: SC04 Pre-Viz Cut');
    expect(edlBody).toContain('FCM: NON-DROP FRAME');
  });
});
