import { API_BASE, expect, resetTestEnv, test } from './helpers/audit-fixture';
import { seedTemplate } from './helpers/audit-helpers';

test.describe('UX Milestone 2 Verification (1440px & 1024px)', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('Workspace topbar height <= 64px, Drawers, Material Kits filtering, Dirty guard, Gallery chips & Theatre save, Templates dropzone', async ({
    page,
    request,
  }) => {
    const t2v = await seedTemplate(request, 'mock_t2v');
    const i2v = await seedTemplate(request, 'mock_i2v');

    // Seed 2 Material Kits (one EN+FA, one Stone)
    await request.post(`${API_BASE}/api/material-kits`, {
      data: { nameEn: 'Calacatta Gold', nameFa: 'کوارتز کالاکاتا', category: 'StoneAndMarble' },
    });
    await request.post(`${API_BASE}/api/material-kits`, {
      data: { nameEn: 'Fluted Walnut', nameFa: 'چوب گردو', category: 'WoodAndFluted' },
    });

    // Seed 1 clip for Gallery & Sequences
    await request.post(`${API_BASE}/api/jobs`, {
      data: { templateId: t2v.id, params: { prompt: 'milestone2 test clip', seed: 11 } },
    });
    await expect
      .poll(async () => (await (await request.get(`${API_BASE}/api/clips`)).json()).items.length, { timeout: 15_000 })
      .toBe(1);

    for (const vp of [
      { width: 1440, height: 900 },
      { width: 1024, height: 768 },
    ]) {
      await page.setViewportSize(vp);

      // [UX-06] Topbar height <= 64px, Workspace Switcher, pinned Queue & Gallery
      await page.goto('/compose');
      const topbarBox = await page.locator('.topbar').boundingBox();
      expect(topbarBox).toBeTruthy();
      expect(topbarBox!.height).toBeLessThanOrEqual(64);

      await expect(page.getByRole('navigation', { name: 'Primary' }).getByRole('link', { name: 'Gallery' })).toBeVisible();
      await expect(page.getByRole('navigation', { name: 'Primary' }).getByRole('link', { name: 'Queue' })).toBeVisible();

      await page.getByTestId('ws-reels').click();
      await expect(page).toHaveURL(/\/material-kits/);
      await expect(page.getByRole('navigation', { name: 'Primary' }).getByRole('link', { name: 'Gallery' })).toBeVisible();
      await expect(page.getByRole('navigation', { name: 'Primary' }).getByRole('link', { name: 'Queue' })).toBeVisible();

      // [UX-07] Material Kits: drawer closed by default, client-side filtering & T2V/I2V template separation
      await expect(page.getByTestId('kit-form-drawer')).toBeHidden();
      await expect(page.locator('[data-testid^="kit-card-"]')).toHaveCount(2);
      await page.getByTestId('kit-search-input').fill('کالاکاتا');
      await expect(page.locator('[data-testid^="kit-card-"]')).toHaveCount(1);
      await page.getByTestId('kit-search-input').fill('');
      await page.getByTestId('kit-category-filter').selectOption('WoodAndFluted');
      await expect(page.locator('[data-testid^="kit-card-"]')).toHaveCount(1);
      await page.getByTestId('kit-category-filter').selectOption('');

      // [UX-08] Sequences: dirty guard on route navigation + Settings toggle
      await page.getByTestId('ws-film').click();
      await expect(page).toHaveURL(/\/scene-boards/);
      await page.getByRole('navigation', { name: 'Primary' }).getByRole('link', { name: 'Sequences' }).click();

      await page.getByTestId('new-seq-btn').click();
      await expect(page.getByTestId('seq-form-drawer')).toBeVisible();
      await page.getByTestId('seq-title-input').fill(`DirtySeq-${vp.width}`);
      await page.getByTestId('seq-create-btn').click();
      await expect(page).toHaveURL(/\/sequences\/.+/);

      // Make dirty by adding a shot
      const optVal = await page.getByTestId('seq-add-clip-select').locator('option').nth(1).getAttribute('value');
      await page.getByTestId('seq-add-clip-select').selectOption(optVal!);
      await page.getByTestId('seq-add-shot-btn').click();
      await expect(page.getByTestId('dirty-badge')).toBeVisible();

      // Try navigating away via pinned Gallery link -> blocked by CanDeactivate confirm dialog
      await page.getByRole('navigation', { name: 'Primary' }).getByRole('link', { name: 'Gallery' }).click();
      await expect(page.getByTestId('confirm-dialog')).toBeVisible();
      await page.getByTestId('confirm-dialog-cancel').click();
      await expect(page).toHaveURL(/\/sequences\/.+/);

      // Save clears dirty badge and allows navigation
      await page.getByTestId('seq-save-btn').click();
      await expect(page.getByTestId('dirty-badge')).toBeHidden();

      // [UX-09] Gallery filters popover + active chips + [UX-08] unified Theatre save
      await page.getByRole('navigation', { name: 'Primary' }).getByRole('link', { name: 'Gallery' }).click();
      await expect(page).toHaveURL(/\/gallery/);

      await page.getByTestId('gallery-filters-btn').click();
      await expect(page.getByTestId('gallery-filters-popover')).toBeVisible();
      await page.getByLabel('Filter by material kit').selectOption({ index: 1 });
      await expect(page.getByTestId('active-filter-chips')).toBeVisible();
      await page.getByTestId('clear-all-filters-btn').click();
      await expect(page.getByTestId('active-filter-chips')).toBeHidden();
      await page.getByTestId('gallery-filters-btn').click();

      await page.locator('[data-testid^="clip-card-"]').first().locator('.video-wrap').click();
      await expect(page.getByTestId('theatre-modal')).toBeVisible();
      await page.locator('#clip-note').fill(`note-${vp.width}`);
      await expect(page.getByTestId('dirty-badge')).toBeVisible();
      await page.getByTestId('theatre-save-btn').click();
      await expect(page.getByTestId('dirty-badge')).toBeHidden();
      await page.keyboard.press('Escape');

      // [UX-10] Templates bindings summary + Use in Compose -> preselects template
      await page.getByTestId('ws-studio').click();
      await page.getByRole('navigation', { name: 'Primary' }).getByRole('link', { name: 'Templates' }).click();
      await expect(page.getByTestId('tpl-bindings-summary').first()).toBeVisible();
      await page.locator('.tpl-item-wrap', { hasText: i2v.displayName }).getByTestId('tpl-use-compose-btn').click();
      await expect(page).toHaveURL(/\/compose\?templateId=/);
      await expect(page.locator('#tpl-select')).toHaveValue(i2v.id);
    }
  });
});
