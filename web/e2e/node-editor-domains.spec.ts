import fs from 'node:fs';
import path from 'node:path';
import { API_BASE, expect, resetTestEnv, test } from './fixtures';

const fixturesDir = path.resolve(__dirname, '..', '..', 'tests', 'fixtures');
const workflowsDir = path.join(fixturesDir, 'workflows');
const t2vWf = fs.readFileSync(path.join(workflowsDir, 'mock_t2v.api.json'), 'utf8');
const t2vDesc = fs.readFileSync(path.join(workflowsDir, 'mock_t2v.descriptor.json'), 'utf8');
const i2vWf = fs.readFileSync(path.join(workflowsDir, 'mock_i2v.api.json'), 'utf8');
const i2vDesc = fs.readFileSync(path.join(workflowsDir, 'mock_i2v.descriptor.json'), 'utf8');
const tinyPng = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=',
  'base64',
);

test.describe('Node Editor — Domain Adapters, Isolation & Reload Persistence', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('Film Studio flow: scoped isolation, live run writes Scene Take, and reload preserves scope=film', async ({
    page,
    request,
  }) => {
    const tplRes = await request.post(`${API_BASE}/api/templates/import`, {
      data: { workflowJson: t2vWf, descriptorJson: t2vDesc, activate: true },
    });
    expect(tplRes.ok()).toBeTruthy();

    const sbRes = await request.post(`${API_BASE}/api/scene-boards`, {
      data: {
        title: 'Harbor Fog',
        sceneNumber: 'SC04',
        synopsis: 'Misty pier at dawn',
        defaultOutputProfile: '16:9',
        targetFps: 24,
      },
    });
    expect(sbRes.ok()).toBeTruthy();
    const board = await sbRes.json();

    await page.goto(`/scene-boards/${board.id}`);
    await page.getByTestId('sb-open-pipeline-btn').click();

    await expect(page).toHaveURL(new RegExp(`/node-editor\\?scope=film&sceneBoardId=${board.id}`));
    await expect(page.getByTestId('ws-film')).toHaveClass(/active/);

    // Strict domain isolation: Film nodes visible, ZERO Reel nodes in DOM
    await expect(page.getByTestId('palette-add-context.lookbook')).toBeVisible();
    await expect(page.getByTestId('palette-add-sink.scene_take')).toBeVisible();
    await expect(page.getByTestId('palette-add-context.material_kit')).toHaveCount(0);
    await expect(page.getByTestId('palette-add-sink.reel_slot')).toHaveCount(0);

    // Run pipeline -> auto-saves with ?scope=film preserved
    await page.getByTestId('pipeline-run-all-btn').click();
    await expect(page).toHaveURL(/\/node-editor\/[0-9a-f-]+\?scope=film/i, { timeout: 15_000 });
    await expect(page.getByTestId('pipeline-run-status')).toContainText('Completed', { timeout: 30_000 });

    // Verify Scene Take appeared on SceneBoard
    const detail = await (await request.get(`${API_BASE}/api/scene-boards/${board.id}`)).json();
    expect(detail.clips.length).toBeGreaterThan(0);

    // Reload page -> verify ?scope=film persisted and Film workspace stays active
    await page.reload();
    await expect(page.getByTestId('ws-film')).toHaveClass(/active/);
    await expect(page.getByTestId('palette-add-context.material_kit')).toHaveCount(0);
    await expect(page.getByTestId('pipeline-run-status')).toContainText('Completed');
  });

  test('Reel Factory flow: scoped isolation, showroom image -> I2V -> Material Kit pipeline, zero Film leakage', async ({
    page,
    request,
  }) => {
    const tplRes = await request.post(`${API_BASE}/api/templates/import`, {
      data: { workflowJson: i2vWf, descriptorJson: i2vDesc, activate: true },
    });
    expect(tplRes.ok()).toBeTruthy();

    const kitRes = await request.post(`${API_BASE}/api/material-kits`, {
      data: {
        nameEn: 'Calacatta Quartz',
        nameFa: 'کوارتز کالاکاتا',
        category: 'StoneAndMarble',
        hookClaimFa: 'زیبایی ماندگار سنگ طبیعی',
        defaultAspectRatio: '9:16',
      },
    });
    expect(kitRes.ok()).toBeTruthy();
    const kit = await kitRes.json();

    const uploadRes = await request.post(`${API_BASE}/api/assets`, {
      multipart: {
        file: { name: 'showroom.png', mimeType: 'image/png', buffer: tinyPng },
        materialKitId: kit.id,
      },
    });
    expect(uploadRes.ok()).toBeTruthy();

    await page.goto('/material-kits');
    await expect(page.getByTestId('mk-open-pipeline-btn').first()).toBeVisible();
    await page.getByTestId('mk-open-pipeline-btn').first().click();

    await expect(page).toHaveURL(new RegExp(`/node-editor\\?scope=reels&materialKitId=${kit.id}`));
    await expect(page.getByTestId('ws-reels')).toHaveClass(/active/);

    // Strict domain isolation: Reel nodes visible, ZERO Film nodes in DOM
    await expect(page.getByTestId('palette-add-context.material_kit')).toBeVisible();
    await expect(page.getByTestId('palette-add-sink.reel_slot')).toBeVisible();
    await expect(page.getByTestId('palette-add-context.lookbook')).toHaveCount(0);
    await expect(page.getByTestId('palette-add-context.scene_board')).toHaveCount(0);
    await expect(page.getByTestId('palette-add-sink.scene_take')).toHaveCount(0);
    await expect(page.getByTestId('palette-add-sink.sequence_clip')).toHaveCount(0);

    // Run pipeline -> auto-saves with ?scope=reels preserved
    await page.getByTestId('pipeline-run-all-btn').click();
    await expect(page).toHaveURL(/\/node-editor\/[0-9a-f-]+\?scope=reels/i, { timeout: 15_000 });
    await expect(page.getByTestId('pipeline-run-status')).toContainText('Completed', { timeout: 30_000 });

    // Reload -> verify ?scope=reels persisted and Reels workspace stays active
    await page.reload();
    await expect(page.getByTestId('ws-reels')).toHaveClass(/active/);
    await expect(page.getByTestId('palette-add-context.lookbook')).toHaveCount(0);
    await expect(page.getByTestId('pipeline-run-status')).toContainText('Completed');
  });
});
