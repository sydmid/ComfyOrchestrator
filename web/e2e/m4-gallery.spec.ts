import fs from 'node:fs';
import path from 'node:path';
import { API_BASE, expect, resetTestEnv, test } from './fixtures';

const fixturesDir = path.resolve(__dirname, '..', '..', 'tests', 'fixtures', 'workflows');
const t2vWf = fs.readFileSync(path.join(fixturesDir, 'mock_t2v.api.json'), 'utf8');
const t2vDesc = fs.readFileSync(path.join(fixturesDir, 'mock_t2v.descriptor.json'), 'utf8');

async function seedClips(request: import('@playwright/test').APIRequestContext, count: number) {
  const tplRes = await request.post(`${API_BASE}/api/templates/import`, {
    data: { workflowJson: t2vWf, descriptorJson: t2vDesc, activate: true },
  });
  const tpl = await tplRes.json();

  const prompts = Array.from({ length: count }, (_, i) => `gallery clip ${i + 1}`);
  const batchRes = await request.post(`${API_BASE}/api/batches`, {
    data: {
      templateId: tpl.id,
      mode: 'cartesian',
      base: { steps: 3 },
      axes: { prompt: prompts, seed: { fixed: [100 + count] } },
    },
  });
  const batch = await batchRes.json();

  for (let i = 0; i < 60; i++) {
    const b = await (await request.get(`${API_BASE}/api/batches/${batch.id}`)).json();
    if ((b.counts?.Completed ?? 0) === count) return;
    await new Promise(r => setTimeout(r, 150));
  }
  throw new Error('Seeded batch did not complete in time');
}

test.describe('M4 Gallery, Triage, Provenance & Loops', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('E11, E12, E13, E14, E15, E16: Gallery, keyboard triage, rerun, extract frame, tags & provenance', async ({ page, request }) => {
    await seedClips(request, 3);

    await page.goto('/gallery');
    const cards = page.locator('[data-testid^="clip-card-"]');
    await expect(cards).toHaveCount(3);

    // E11: Visible video element exists & has src/poster
    const firstVideo = cards.first().locator('video');
    await expect(firstVideo).toHaveAttribute('src', /\/api\/clips\/.+\/video/);

    // E12: Open theatre & keyboard triage (s = Star, z = Undo, a = Approve)
    await cards.first().locator('.video-wrap').click();
    await expect(page.getByTestId('theatre-modal')).toBeVisible();
    await expect(page.getByTestId('theatre-status')).toContainText('Inbox');

    await page.keyboard.press('s');
    await expect(page.getByTestId('theatre-status')).toContainText('Starred');

    await page.keyboard.press('z');
    await expect(page.getByTestId('theatre-status')).toContainText('Inbox');

    await page.keyboard.press('a');
    await expect(page.getByTestId('theatre-status')).toContainText('Approved');

    // E16: Provenance panel shows template & prompt
    await expect(page.getByTestId('provenance-panel')).toContainText('mock-t2v');

    // E13: Re-run with new seed
    await page.getByTestId('rerun-btn').click();
    await expect(page.getByTestId('theatre-action-msg')).toContainText('Re-run queued');

    // E14: Extract frame -> asset appears in Library
    await page.getByTestId('extract-frame-btn').click();
    await expect(page.getByTestId('theatre-action-msg')).toContainText('Extracted frame');

    // Save tag for E15
    await page.locator('#clip-tags').fill('hero-shot');
    await page.getByRole('button', { name: 'Save', exact: true }).click();
    await expect(page.getByTestId('theatre-action-msg')).toContainText('Tags saved');

    await page.keyboard.press('Escape');

    // Verify status & tag persist after reload
    await page.reload();
    await page.getByTestId('tab-Approved').click();
    await expect(cards).toHaveCount(1);
    await expect(cards.first()).toContainText('hero-shot');

    // Verify extracted frame is in Library
    await page.goto('/library');
    await expect(page.getByTestId('asset-grid')).toContainText('frame_');
  });
});
