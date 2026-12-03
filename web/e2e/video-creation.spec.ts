import fs from 'node:fs';
import path from 'node:path';
import { API_BASE, expect, resetTestEnv, test } from './fixtures';

const fixturesDir = path.resolve(__dirname, '..', '..', 'tests', 'fixtures', 'workflows');
const t2vWf = fs.readFileSync(path.join(fixturesDir, 'mock_t2v.api.json'), 'utf8');
const t2vDesc = fs.readFileSync(path.join(fixturesDir, 'mock_t2v.descriptor.json'), 'utf8');

test.describe('End-to-End Video Creation & Delivery', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('Create 1 video via Studio UI, wait for completion, and receive playable MP4', async ({ page, request }) => {
    // 1. Import & activate T2V template in UI
    await page.goto('/templates');
    await expect(page.getByTestId('server-badge')).toContainText('Connected');

    await page.getByTestId('tpl-workflow-input').fill(t2vWf);
    await page.getByTestId('tpl-descriptor-input').fill(t2vDesc);
    await page.getByTestId('tpl-import-btn').click();
    await expect(page.getByTestId('tpl-validation-msg')).toContainText('Imported mock-t2v v1');

    // 2. Compose 1 video job in Single Job mode
    const promptText = 'cinematic sunset over calm ocean waves';
    await page.goto('/compose');
    await page.getByRole('button', { name: 'Single Job' }).click();
    await page.locator('#prompt-input').fill(promptText);
    await page.getByTestId('enqueue-job-btn').click();
    await expect(page.getByTestId('compose-feedback')).toContainText('Queued');

    // 3. Monitor Queue until job completes
    await page.goto('/queue');
    await expect(page.getByTestId('history-list')).toContainText('Completed', { timeout: 25_000 });

    // 4. Verify video is received in Gallery and streamable
    await page.goto('/gallery');
    const cards = page.locator('[data-testid^="clip-card-"]');
    await expect(cards).toHaveCount(1);

    const cardVideo = cards.first().locator('video');
    const videoSrc = await cardVideo.getAttribute('src');
    expect(videoSrc).toMatch(/\/api\/clips\/.+\/video/);

    // Verify HTTP Range streaming & valid MP4 bytes from API
    const fullUrl = videoSrc!.startsWith('http') ? videoSrc! : `${API_BASE}${videoSrc}`;
    const resp = await request.get(fullUrl, { headers: { Range: 'bytes=0-1023' } });
    expect([200, 206]).toContain(resp.status());
    expect(resp.headers()['content-type']).toContain('video/mp4');
    const bytes = await resp.body();
    expect(bytes.byteLength).toBeGreaterThan(0);

    // 5. Open Theatre modal and verify browser loads video metadata + provenance
    await cards.first().locator('.video-wrap').click();
    await expect(page.getByTestId('theatre-modal')).toBeVisible();
    await expect(page.getByTestId('provenance-panel')).toContainText(promptText);

    const modalVideo = page.getByTestId('theatre-modal').locator('video');
    await expect(modalVideo).toHaveAttribute('src', /\/api\/clips\/.+\/video/);
    await expect
      .poll(async () => modalVideo.evaluate((v: HTMLVideoElement) => v.readyState), { timeout: 10_000 })
      .toBeGreaterThanOrEqual(1);
    const duration = await modalVideo.evaluate((v: HTMLVideoElement) => v.duration);
    expect(duration).toBeGreaterThan(0);
  });
});
