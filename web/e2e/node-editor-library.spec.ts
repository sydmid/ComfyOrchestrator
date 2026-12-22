import fs from 'node:fs';
import path from 'node:path';
import { API_BASE, expect, resetTestEnv, test } from './fixtures';

const fixturesDir = path.resolve(__dirname, '..', '..', 'tests', 'fixtures');
const workflowsDir = path.join(fixturesDir, 'workflows');
const i2vWf = fs.readFileSync(path.join(workflowsDir, 'mock_i2v.api.json'), 'utf8');
const i2vDesc = fs.readFileSync(path.join(workflowsDir, 'mock_i2v.descriptor.json'), 'utf8');
const sampleMp4 = path.join(fixturesDir, 'sample.mp4');

test.describe('Node Editor — Library Revision, Live Run & Cache Hit Flow', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('Open video from Library, run pipeline to completion with inline previews, verify provenance, and hit cache on second run', async ({
    page,
    request,
  }) => {
    // 1. Seed an active I2V template
    const tplRes = await request.post(`${API_BASE}/api/templates/import`, {
      data: { workflowJson: i2vWf, descriptorJson: i2vDesc, activate: true },
    });
    expect(tplRes.ok()).toBeTruthy();

    // 2. Upload sample.mp4 in /library
    await page.goto('/library');
    await expect(page.getByTestId('server-badge')).toContainText('Connected');

    await page.getByTestId('library-upload-input').setInputFiles(sampleMp4);
    await expect(page.getByTestId('asset-grid')).toContainText('sample.mp4');

    const assetsRes = await request.get(`${API_BASE}/api/assets`);
    expect(assetsRes.ok()).toBeTruthy();
    const assetsBody = await assetsRes.json();
    const videoAsset = assetsBody.items.find((a: { originalFileName: string }) => a.originalFileName === 'sample.mp4');
    expect(videoAsset).toBeTruthy();

    // 3. Click "Node Editor" directly on the uploaded video tile
    await page.getByTestId(`library-open-node-editor-${videoAsset.id}`).click();
    await expect(page).toHaveURL(new RegExp(`/node-editor\\?sourceAssetId=${videoAsset.id}`));
    await expect(page.getByTestId('node-editor-canvas')).toBeVisible();
    await expect(page.getByTestId('node-card-src_media')).toBeVisible();
    await expect(page.getByTestId('node-card-frame_grab')).toBeVisible();
    await expect(page.getByTestId('node-card-tpl_stage')).toBeVisible();
    await expect(page.getByTestId('node-card-sink_save')).toBeVisible();

    // 4. First run (auto-saves unsaved graph, syncs URL to /node-editor/:id, executes sequentially)
    await page.getByTestId('pipeline-run-all-btn').click();
    await expect(page).toHaveURL(/\/node-editor\/[0-9a-f-]+$/i, { timeout: 15_000 });
    await expect(page.getByTestId('pipeline-run-status')).toContainText('Completed', { timeout: 30_000 });

    await expect(page.getByTestId('node-status-src_media')).toContainText('Succeeded');
    await expect(page.getByTestId('node-status-frame_grab')).toContainText('Succeeded');
    await expect(page.getByTestId('node-status-tpl_stage')).toContainText('Succeeded');
    await expect(page.getByTestId('node-status-sink_save')).toContainText('Succeeded');

    // Inline static preview rendered inside node cards (zero <video> tags inside canvas)
    await expect(page.getByTestId('node-preview-img-tpl_stage')).toBeVisible();
    await expect(page.locator('[data-testid="node-editor-canvas"] video')).toHaveCount(0);

    // Verify provenance exists in /library (extracted frame with derivedFromAssetId)
    // and that sink_save persisted an outputAssetId (note: MockComfy outputs sample.mp4 bytes,
    // so SHA-256 deduplication reuses the matching asset blob cleanly).
    const assetsAfterRun1 = await (await request.get(`${API_BASE}/api/assets`)).json();
    expect(
      assetsAfterRun1.items.some((a: { derivedFromAssetId?: string }) => a.derivedFromAssetId === videoAsset.id),
    ).toBe(true);
    const graphId = page.url().split('/').pop()!;
    const runsAfter1 = await (await request.get(`${API_BASE}/api/pipelines/${graphId}/runs`)).json();
    const run1Detail = await (await request.get(`${API_BASE}/api/pipeline-runs/${runsAfter1[0].id}`)).json();
    const sinkNodeRun = run1Detail.nodeRuns.find((n: { nodeId: string }) => n.nodeId === 'sink_save');
    expect(sinkNodeRun.outputAssetId).toBeTruthy();
    expect(sinkNodeRun.outputClipId).toBeTruthy();

    // 5. Second identical run MUST hit deterministic cache
    await page.getByTestId('pipeline-run-all-btn').click();
    await expect(page.getByTestId('pipeline-run-status')).toContainText('Completed', { timeout: 20_000 });
    await expect(page.getByTestId('node-cache-badge-tpl_stage')).toBeVisible();
    await expect(page.getByTestId('node-status-tpl_stage')).toContainText('Cached');
  });
});
