import fs from 'node:fs';
import path from 'node:path';
import { API_BASE, expect, resetTestEnv, test } from './fixtures';

const fixturesDir = path.resolve(__dirname, '..', '..', 'tests', 'fixtures');
const workflowsDir = path.join(fixturesDir, 'workflows');
const i2vWf = fs.readFileSync(path.join(workflowsDir, 'mock_i2v.api.json'), 'utf8');
const i2vDesc = fs.readFileSync(path.join(workflowsDir, 'mock_i2v.descriptor.json'), 'utf8');
const sampleMp4 = path.join(fixturesDir, 'sample.mp4');

test.describe('Library Source Monitor, Frame Capture & Template Binding', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('Preview video, step frame, capture still to Library, and bind to active template in Compose', async ({
    page,
    request,
  }) => {
    // 1. Seed an active I2V template accepting Image input
    const tplRes = await request.post(`${API_BASE}/api/templates/import`, {
      data: { workflowJson: i2vWf, descriptorJson: i2vDesc, activate: true },
    });
    expect(tplRes.ok()).toBeTruthy();

    // 2. Upload sample.mp4 on /library
    await page.goto('/library');
    await expect(page.getByTestId('server-badge')).toContainText('Connected');

    const fileInput = page.getByTestId('library-upload-input');
    await fileInput.setInputFiles(sampleMp4);
    await expect(page.getByTestId('asset-grid')).toContainText('sample.mp4');

    // 3. Click card to open Source Monitor modal
    await page.locator('.asset-tile', { hasText: 'sample.mp4' }).click();
    await expect(page.getByTestId('library-preview-modal')).toBeVisible();
    await expect(page.getByTestId('preview-video-controller')).toBeVisible();

    // 4. Step +1f and capture active frame to Library
    await page.getByTestId('preview-frame-fwd').click();
    await expect(page.getByTestId('preview-timecode')).not.toHaveText(/^00:00\.000/);

    const capBtn = page.getByTestId('preview-capture-frame-btn');
    await expect(capBtn).toBeEnabled();
    await capBtn.click();

    // 5. Verify post-capture banner inside modal & grid refresh, then click View Image
    await expect(page.getByTestId('modal-capture-banner')).toBeVisible();
    await expect(page.getByTestId('modal-capture-banner')).toContainText('sample_frame_');
    await expect(page.getByTestId('asset-grid')).toContainText('sample_frame_');

    await page.getByTestId('modal-capture-view-btn').click();
    await expect(page.getByTestId('preview-image')).toBeVisible();

    // 6. Use captured PNG in Template -> mock_i2v has 2 Image slots (Start Image + End Image)
    await page.getByTestId('preview-use-template-btn').click();
    await expect(page.getByTestId('use-in-template-modal')).toBeVisible();
    await expect(page.getByTestId('tpl-bind-slot-btn').filter({ hasText: 'End Image' })).toBeVisible();
    await page.getByTestId('tpl-bind-slot-btn').filter({ hasText: 'Start Image' }).click();

    await expect(page).toHaveURL(/\/compose\?templateId=.*&bindSlot=start_image&assetId=/);
    await expect(page.getByTestId('slot-start_image')).toContainText('1 selected');
    await expect(page.getByTestId('slot-start_image')).toContainText('sample_frame_');
  });
});
