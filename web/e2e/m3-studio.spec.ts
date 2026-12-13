import AxeBuilder from '@axe-core/playwright';
import fs from 'node:fs';
import path from 'node:path';
import { API_BASE, MOCK_BASE, expect, resetTestEnv, test } from './fixtures';

const fixturesDir = path.resolve(__dirname, '..', '..', 'tests', 'fixtures', 'workflows');
const t2vWf = fs.readFileSync(path.join(fixturesDir, 'mock_t2v.api.json'), 'utf8');
const t2vDesc = fs.readFileSync(path.join(fixturesDir, 'mock_t2v.descriptor.json'), 'utf8');
const i2vWf = fs.readFileSync(path.join(fixturesDir, 'mock_i2v.api.json'), 'utf8');
const i2vDesc = fs.readFileSync(path.join(fixturesDir, 'mock_i2v.descriptor.json'), 'utf8');

const tinyPng1 = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=', 'base64');
const tinyPng2 = Buffer.concat([tinyPng1, Buffer.from([1])]);

test.describe('M3 Studio UI (Compose, Library, Templates, Live Queue)', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('E1 & E2: Upload 2 assets, import templates, dry-run diff, and a11y smoke', async ({ page }) => {
    // E1: Library upload
    await page.goto('/library');
    await expect(page.getByTestId('server-badge')).toContainText('Connected');

    const fileInput = page.getByTestId('library-upload-input');
    await fileInput.setInputFiles([
      { name: 'frame1.png', mimeType: 'image/png', buffer: tinyPng1 },
      { name: 'frame2.png', mimeType: 'image/png', buffer: tinyPng2 },
    ]);
    await expect(page.getByTestId('asset-grid')).toContainText('frame1.png');
    await expect(page.getByTestId('asset-grid')).toContainText('frame2.png');

    // E2: Templates import & dry-run
    await page.goto('/templates');
    await page.getByTestId('tpl-workflow-input').fill(t2vWf);
    await page.getByTestId('tpl-descriptor-input').fill(t2vDesc);
    await page.getByTestId('tpl-import-btn').click();
    await expect(page.getByTestId('tpl-validation-msg')).toContainText('Imported mock-t2v v1');

    await page.getByTestId('tpl-dryrun-btn').first().click();
    await expect(page.getByTestId('tpl-dryrun-result')).toContainText('1.text');

    // G3.3: Accessibility smoke on Compose & Queue
    await page.goto('/compose');
    const axeCompose = await new AxeBuilder({ page }).analyze();
    const critCompose = axeCompose.violations.filter(v => v.impact === 'critical');
    expect(critCompose).toEqual([]);

    await page.goto('/queue');
    const axeQueue = await new AxeBuilder({ page }).analyze();
    const critQueue = axeQueue.violations.filter(v => v.impact === 'critical');
    expect(critQueue).toEqual([]);
  });

  test('E3, E4, E5, E6: Compose 2x3x2 matrix, pause/resume, reorder, live SignalR progress', async ({ page, request }) => {
    // Seed i2v template + 2 assets via API
    await request.post(`${API_BASE}/api/templates/import`, {
      data: { workflowJson: i2vWf, descriptorJson: i2vDesc, activate: true },
    });
    await request.post(`${API_BASE}/api/assets`, {
      multipart: { file: { name: 'a1.png', mimeType: 'image/png', buffer: tinyPng1 } },
    });
    await request.post(`${API_BASE}/api/assets`, {
      multipart: { file: { name: 'a2.png', mimeType: 'image/png', buffer: tinyPng2 } },
    });

    // Pause queue so we can inspect & reorder cleanly
    await request.post(`${API_BASE}/api/queue/pause`);

    await page.goto('/compose');
    await page.locator('#prompt-input').fill('prompt alpha\nprompt beta');
    await page.getByRole('button', { name: '+ start_image' }).first().click();
    await expect(page.getByTestId('slot-start_image')).toContainText('1 selected');
    await page.getByRole('button', { name: '+ start_image' }).first().click();
    await expect(page.getByTestId('slot-start_image')).toContainText('2 selected');

    await page.getByRole('button', { name: 'Preview Matrix' }).click();
    await expect(page.getByTestId('batch-preview-count')).toContainText('12 jobs');

    await page.getByTestId('enqueue-batch-btn').click();
    await expect(page.getByTestId('compose-feedback')).toContainText('Queued 12 jobs');

    await page.goto('/queue');
    const pendingRows = page.locator('[data-testid^="pending-job-"]');
    await expect(pendingRows).toHaveCount(12);

    // E5: Drag reorder first pending job below second (using mouse steps so CDK DragDrop registers)
    const firstId = await pendingRows.nth(0).getAttribute('data-testid');
    const secondId = await pendingRows.nth(1).getAttribute('data-testid');
    const handleBox = (await pendingRows.nth(0).locator('.drag-handle').boundingBox())!;
    const targetBox = (await pendingRows.nth(1).boundingBox())!;
    await page.mouse.move(handleBox.x + handleBox.width / 2, handleBox.y + handleBox.height / 2);
    await page.mouse.down();
    await page.mouse.move(targetBox.x + targetBox.width / 2, targetBox.y + targetBox.height * 0.75, { steps: 12 });
    await page.mouse.up();
    await expect(pendingRows.nth(0)).toHaveAttribute('data-testid', secondId!);
    await expect(pendingRows.nth(1)).toHaveAttribute('data-testid', firstId!);

    // E6 & E4: Resume and watch progress + completion
    await page.getByTestId('resume-queue-btn').click();
    await expect(page.getByTestId('active-job-card')).toBeVisible({ timeout: 10_000 });
    await expect(page.getByTestId('history-list')).toContainText('Completed', { timeout: 25_000 });
  });

  test('E7, E8, E9, E10: OOM alert, cancel/retry, offline badge, reload mid-run', async ({ page, request }) => {
    const tplRes = await request.post(`${API_BASE}/api/templates/import`, {
      data: { workflowJson: t2vWf, descriptorJson: t2vDesc, activate: true },
    });
    const tpl = await tplRes.json();

    // E8: Inject [[mock:oom]] -> Alert toast
    await page.goto('/queue');
    await request.post(`${API_BASE}/api/jobs`, {
      data: { templateId: tpl.id, params: { prompt: '[[mock:oom]]', seed: 11, steps: 6 } },
    });
    await expect(page.locator('.alerts')).toContainText('OOM_RETRY', { timeout: 15_000 });
    await expect(page.getByTestId('history-list')).toContainText('Failed', { timeout: 15_000 });

    // E7: Retry failed job
    await page.getByRole('button', { name: 'Retry' }).first().click();

    // E10: Enqueue slow job & reload mid-run
    await request.post(`${API_BASE}/api/jobs`, {
      data: { templateId: tpl.id, params: { prompt: '[[mock:slow]] reload test', seed: 22, steps: 6 } },
    });
    await expect(page.getByTestId('active-job-card')).toBeVisible({ timeout: 10_000 });
    await page.reload();
    await expect(page.getByTestId('server-badge')).toContainText('Connected', { timeout: 10_000 });

    // E9: Offline flips server badge to Disconnected then recovers
    await request.post(`${MOCK_BASE}/__mock/offline?seconds=15`);
    await expect(page.getByTestId('server-badge')).toContainText('Disconnected', { timeout: 10_000 });
    await request.post(`${MOCK_BASE}/__mock/offline?seconds=0`);
    await expect(page.getByTestId('server-badge')).toContainText('Connected', { timeout: 10_000 });
  });
});
