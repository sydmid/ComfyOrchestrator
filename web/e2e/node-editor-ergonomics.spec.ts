import AxeBuilder from '@axe-core/playwright';
import { API_BASE, expect, resetTestEnv, test } from './fixtures';

test.describe('Node Editor — Power-User Ergonomics, Import/Export & Accessibility', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('Auto-Layout, Undo/Redo, Duplicate, Bypass guard, Delete, Quick-Add, Minimap, Snap, Export/Import & a11y', async ({
    page,
    request,
  }) => {
    await page.goto('/node-editor');
    await expect(page.getByTestId('node-editor-canvas')).toBeVisible();

    // 1. Add nodes (src + trim + save) via palette and verify stacked auto-layout separates them L->R
    await page.getByTestId('palette-add-source.asset').click();
    await page.getByTestId('palette-add-media.trim').click();
    await page.getByTestId('palette-add-sink.save_asset').click();

    await page.getByTestId('pipeline-autolayout-btn').click();
    const firstBox = await page.getByTestId('node-card-source_asset_1').boundingBox();
    const secondBox = await page.getByTestId('node-card-media_trim_2').boundingBox();
    expect(firstBox).toBeTruthy();
    expect(secondBox).toBeTruthy();
    const separated =
      firstBox!.x + firstBox!.width <= secondBox!.x + 1 ||
      secondBox!.x + secondBox!.width <= firstBox!.x + 1 ||
      firstBox!.y + firstBox!.height <= secondBox!.y + 1 ||
      secondBox!.y + secondBox!.height <= firstBox!.y + 1;
    expect(separated).toBe(true);

    // 2. Minimap & Snap toggles
    await page.getByTestId('pipeline-minimap-toggle').click();
    await expect(page.getByTestId('pipeline-minimap')).toBeVisible();
    await page.getByTestId('pipeline-minimap-toggle').click();
    await expect(page.getByTestId('pipeline-minimap')).toHaveCount(0);

    await page.getByTestId('pipeline-snap-toggle').click();
    await page.getByTestId('pipeline-snap-toggle').click();

    // 3. Bypass guard (M): source node must NOT bypass; intermediate trim node MUST bypass
    await page.getByTestId('node-card-source_asset_1').click();
    await page.getByTestId('node-editor-canvas').focus();
    await page.keyboard.press('m');
    await expect(page.getByTestId('node-card-source_asset_1')).not.toHaveClass(/bypassed/);

    await page.getByTestId('node-card-media_trim_2').click();
    await page.getByTestId('node-editor-canvas').focus();
    await page.keyboard.press('m');
    await expect(page.getByTestId('node-card-media_trim_2')).toHaveClass(/bypassed/);

    // 4. Duplicate (Ctrl+D) & Delete (Delete) & Undo/Redo
    await page.getByTestId('node-card-media_trim_2').click();
    await page.getByTestId('node-editor-canvas').focus();
    await page.keyboard.press('Control+d');
    await expect(page.locator('[data-testid^="node-card-"]')).toHaveCount(4);

    await page.keyboard.press('Delete');
    await expect(page.locator('[data-testid^="node-card-"]')).toHaveCount(3);

    await page.getByTestId('pipeline-undo-btn').click();
    await expect(page.locator('[data-testid^="node-card-"]')).toHaveCount(4);
    await page.getByTestId('pipeline-redo-btn').click();
    await expect(page.locator('[data-testid^="node-card-"]')).toHaveCount(3);

    // 5. Quick-Add palette via Shift+A on canvas
    await page.getByTestId('node-editor-canvas').click({ position: { x: 40, y: 40 } });
    await page.keyboard.press('Shift+A');
    await expect(page.getByTestId('node-quick-add')).toBeVisible();
    await page.getByTestId('node-quick-add-search').fill('Prompt');
    await page.keyboard.press('Enter');
    await expect(page.getByTestId('node-quick-add')).toHaveCount(0);
    await expect(page.locator('[data-testid^="node-card-"]')).toHaveCount(4);

    // 6. Save & Export/Import round-trip via modal
    await page.getByTestId('pipeline-name-input').fill('Ergonomics Original');
    await page.getByTestId('pipeline-save-btn').click();
    await expect(page).toHaveURL(/\/node-editor\/[0-9a-f-]+$/i);
    const savedId = page.url().split('/').pop()!;
    const exported = await (await request.get(`${API_BASE}/api/pipelines/${savedId}/export.json`)).json();

    await page.getByTestId('pipeline-import-btn').click();
    await expect(page.getByTestId('pipeline-import-modal')).toBeVisible();
    await page.getByTestId('pipeline-import-name').fill('Ergonomics Imported');
    await page.getByTestId('pipeline-import-json').fill(JSON.stringify(exported));
    await page.getByTestId('pipeline-import-submit').click();

    await expect(page.getByTestId('pipeline-import-modal')).toHaveCount(0);
    await expect(page.getByTestId('pipeline-name-input')).toHaveValue('Ergonomics Imported');
    await expect(page.locator('[data-testid^="node-card-"]')).toHaveCount(4);

    // 7. Accessibility scan (@axe-core/playwright): 0 critical & 0 serious violations
    const axeResults = await new AxeBuilder({ page }).analyze();
    const blocking = axeResults.violations.filter(v => v.impact === 'critical' || v.impact === 'serious');
    expect(blocking, JSON.stringify(blocking, null, 2)).toEqual([]);
  });
});
