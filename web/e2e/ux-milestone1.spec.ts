import { API_BASE, expect, resetTestEnv, test } from './helpers/audit-fixture';
import { seedTemplate, TINY_PNG_BUFFER } from './helpers/audit-helpers';

test.describe('UX Milestone 1+ Verification (1440px & 1024px)', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('Title, Compose draft persistence, live batch metering, preset undo, I2V handoff, Gallery inline collection, Confirm & Undo toasts', async ({
    page,
    request,
  }) => {
    const t2v = await seedTemplate(request, 'mock_t2v');
    const i2v = await seedTemplate(request, 'mock_i2v');
    const assetRes = await request.post(`${API_BASE}/api/assets`, {
      multipart: {
        file: { name: 'ref_still.png', mimeType: 'image/png', buffer: TINY_PNG_BUFFER },
      },
    });
    expect(assetRes.ok()).toBeTruthy();
    const asset = (await assetRes.json()) as { id: string };

    for (const vp of [
      { width: 1440, height: 900 },
      { width: 1024, height: 768 },
    ]) {
      await page.setViewportSize(vp);
      await page.goto('/compose');
      await expect(page).toHaveTitle('ComfyOrchestrator');

      // Live batch metering & large batch warning
      await page.locator('#prompt-input').fill('shot one\nshot two\nshot three\nshot four\nshot five\nshot six\nshot seven');
      await expect(page.getByTestId('enqueue-batch-btn')).toContainText('21 jobs');
      await expect(page.getByTestId('batch-large-warn')).toBeVisible();

      // Reversible preset expansion
      await page.getByTestId('preset-bar').locator('summary').click();
      await page.locator('[data-testid^="preset-chip-"]').first().click();
      await page.getByTestId('apply-preset-sweep-btn').click();
      await expect(page.getByTestId('undo-preset-expand-btn')).toBeVisible();
      await page.getByTestId('undo-preset-expand-btn').click();
      await expect(page.locator('#prompt-input')).toHaveValue(
        'shot one\nshot two\nshot three\nshot four\nshot five\nshot six\nshot seven'
      );

      // Compose draft persistence across tab switch
      await page.getByRole('navigation', { name: 'Primary' }).getByRole('link', { name: 'Library' }).click();
      await expect(page.locator('select[aria-label="Filter by media type"]')).not.toContainText('Phase 2');
      await page.getByRole('navigation', { name: 'Primary' }).getByRole('link', { name: 'Compose' }).click();
      await expect(page.locator('#prompt-input')).toHaveValue(
        'shot one\nshot two\nshot three\nshot four\nshot five\nshot six\nshot seven'
      );

      // Context-aware I2V handoff
      await page.goto(`/compose?startAssetId=${asset.id}`);
      await expect(page.locator('#tpl-select')).toHaveValue(i2v.id);
      await expect(page.getByTestId('slot-start_image')).toContainText('ref_still.png');

      // Gallery inline collection popover (no window.prompt)
      await page.goto('/gallery');
      await page.getByTestId('gallery-filters-btn').click();
      await page.getByTestId('new-collection-btn').click();
      await expect(page.getByTestId('collection-popover')).toBeVisible();
      await page.getByTestId('new-collection-input').fill(`Col-${vp.width}`);
      await page.getByTestId('save-collection-btn').click();
      await expect(page.getByTestId('toast-stack')).toContainText(`Created collection "Col-${vp.width}"`);

      // Sequences confirm modal + shot remove undo toast
      const clipRes = await request.post(`${API_BASE}/api/jobs`, {
        data: { templateId: t2v.id, params: { prompt: 'ux test clip', seed: 7 } },
      });
      expect(clipRes.ok()).toBeTruthy();
      await expect
        .poll(async () => (await (await request.get(`${API_BASE}/api/clips`)).json()).items.length, { timeout: 15_000 })
        .toBeGreaterThan(0);

      await page.goto('/sequences');
      await page.getByTestId('new-seq-btn').click();
      await page.getByTestId('seq-title-input').fill(`Seq-${vp.width}`);
      await page.getByTestId('seq-create-btn').click();
      await expect(page.getByTestId('seq-add-clip-select')).toBeVisible();
      const firstVal = await page.getByTestId('seq-add-clip-select').locator('option').nth(1).getAttribute('value');
      await page.getByTestId('seq-add-clip-select').selectOption(firstVal!);
      await page.getByTestId('seq-add-shot-btn').click();
      await expect(page.locator('[data-testid^="seq-shot-"]')).toHaveCount(1);

      // Instant local shot removal + 5s Undo toast
      await page.getByTestId('seq-shot-0').getByRole('button', { name: 'Remove shot' }).click();
      await expect(page.locator('[data-testid^="seq-shot-"]')).toHaveCount(0);
      await page.getByTestId('toast-undo-btn').click();
      await expect(page.locator('[data-testid^="seq-shot-"]')).toHaveCount(1);

      // Permanent delete uses confirm dialog (Cancel keeps, Confirm deletes)
      await page.getByTestId('seq-delete-btn').click();
      await expect(page.getByTestId('confirm-dialog')).toBeVisible();
      await page.getByTestId('confirm-dialog-cancel').click();
      await expect(page.getByTestId('confirm-dialog')).toBeHidden();
      await page.getByTestId('seq-delete-btn').click();
      await page.getByTestId('confirm-dialog-confirm').click();
      await expect(page.getByTestId('toast-stack')).toContainText('Film sequence deleted');
    }
  });
});
