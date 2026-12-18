import { API_BASE, expect, resetTestEnv, test } from './helpers/audit-fixture';
import { seedTemplate } from './helpers/audit-helpers';

test.describe('Phase E4: Fast Dailies Triage, Bulk Actions, 2-Up A/B Compare & Smart Cut-Sequence Drawer', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test.afterAll(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('triages version stacks via 2-up A/B compare, bulk approves via Shift+Click toolbar, and cuts ascending sequence via preview drawer', async ({
    page,
    request,
  }) => {
    const t2vTpl = await seedTemplate(request, 'mock_t2v');

    const sbRes = await request.post(`${API_BASE}/api/scene-boards`, {
      data: {
        sceneNumber: 'SC15',
        title: 'Dailies Triage & A/B Shootout',
        defaultOutputProfile: '9:16',
        targetFps: 24,
      },
    });
    expect(sbRes.ok()).toBeTruthy();
    const board = await sbRes.json();

    // Queue 2 takes for SC15_010 + 1 take for SC15_020 + 1 take for SC15_030
    const enqRes = await request.post(`${API_BASE}/api/scene-boards/${board.id}/enqueue-exploration`, {
      data: {
        workflowTemplateId: t2vTpl.id,
        aspectRatio: '9:16',
        beats: [
          { shotCode: 'SC15_010', prompt: 'hero rooftop rain silhouette', seedsPerBeat: 2 },
          { shotCode: 'SC15_020', prompt: 'neon puddle boot splash', seedsPerBeat: 1 },
          { shotCode: 'SC15_030', prompt: 'tracking shot into elevator', seedsPerBeat: 1 },
        ],
      },
    });
    expect(enqRes.ok()).toBeTruthy();

    await expect
      .poll(
        async () =>
          ((await (await request.get(`${API_BASE}/api/scene-boards/${board.id}`)).json()).clips ?? [])
            .length,
        { timeout: 30_000 }
      )
      .toBe(4);

    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto(`/scene-boards/${board.id}`);
    await expect(page.getByTestId('sb-shot-lane-SC15_010')).toBeVisible();

    // Verify By Shot renders multiple 9:16 shot cells on the same horizontal row (multi-column grid)
    const box010 = await page.getByTestId('sb-shot-lane-SC15_010').boundingBox();
    const box020 = await page.getByTestId('sb-shot-lane-SC15_020').boundingBox();
    const box030 = await page.getByTestId('sb-shot-lane-SC15_030').boundingBox();
    expect(box010 && box020 && box030).toBeTruthy();
    expect(Math.abs(box010!.y - box020!.y)).toBeLessThan(8);
    expect(Math.abs(box020!.y - box030!.y)).toBeLessThan(8);
    expect(box020!.x).toBeGreaterThan(box010!.x);

    // Verify SC15_010 (2 takes) renders collapsed as a Version Stack (1 hero card) and expands inline when clicking "2 takes ▾"
    await expect(page.getByTestId('sb-shot-lane-SC15_010').locator('[data-testid^="sb-clip-"]')).toHaveCount(1);
    await page.getByTestId('sb-stack-toggle-SC15_010').click();
    await expect(page.getByTestId('sb-shot-lane-SC15_010').locator('[data-testid^="sb-clip-"]')).toHaveCount(2);
    await page.getByTestId('sb-stack-toggle-SC15_010').click();
    await expect(page.getByTestId('sb-shot-lane-SC15_010').locator('[data-testid^="sb-clip-"]')).toHaveCount(1);

    // 1. Open Theatre on SC15_010 -> verify Version Stack Strip & Shuttle Bar -> launch 2-up A/B Compare
    await page
      .getByTestId('sb-shot-lane-SC15_010')
      .locator('.mood-media.clickable')
      .first()
      .click();
    await expect(page.getByTestId('theatre-modal')).toBeVisible();
    await expect(page.getByTestId('theatre-shuttle-bar')).toBeVisible();
    await page.getByTestId('theatre-rate-2').click();
    await expect(page.getByTestId('theatre-version-strip')).toContainText('Shot SC15_010 Takes (2)');

    await page.getByTestId('theatre-ab-compare-btn').click();
    await expect(page.getByTestId('ab-compare-modal')).toBeVisible();
    await page.getByTestId('ab-archive-loser-toggle').check();
    await page.getByTestId('ab-pick-b-btn').click();
    await expect(page.getByTestId('ab-compare-modal')).toBeHidden();

    // Close Theatre
    await page.getByTestId('theatre-close-btn').click();
    await expect(page.getByTestId('theatre-modal')).toBeHidden();

    // 2. Shift+Click range select SC15_020 -> SC15_030 and Bulk Approve via sticky Bulk Toolbar
    const clip020Check = page
      .getByTestId('sb-shot-lane-SC15_020')
      .locator('[data-testid^="sb-select-"]')
      .first();
    const clip030Check = page
      .getByTestId('sb-shot-lane-SC15_030')
      .locator('[data-testid^="sb-select-"]')
      .first();

    await clip020Check.click();
    await clip030Check.click({ modifiers: ['Shift'] });

    await expect(page.getByTestId('sb-bulk-toolbar')).toBeVisible();
    await expect(page.getByTestId('sb-bulk-count')).toContainText('2 selected');
    await page.getByTestId('sb-bulk-approve-btn').click();
    await expect(page.getByTestId('sb-bulk-toolbar')).toBeHidden();

    // Verify all 3 shots now have an Approved take (3 Approved, 1 Archived)
    await expect(page.getByTestId('sb-filter-approved')).toContainText('Approved (3)');

    // 3. Open Smart Cut-Sequence Drawer -> verify 3 ascending Approved shots & 9:16 profile -> Create Rough Cut
    await page.getByTestId('sb-cut-sequence-btn').click();
    await expect(page.getByTestId('cut-seq-drawer')).toBeVisible();
    await expect(page.getByTestId('cut-seq-profile-select')).toHaveValue('9:16');
    await expect(page.getByTestId('cut-seq-row-SC15_010')).toContainText('Approved');
    await expect(page.getByTestId('cut-seq-row-SC15_020')).toContainText('Approved');
    await expect(page.getByTestId('cut-seq-row-SC15_030')).toContainText('Approved');

    await page.getByTestId('cut-seq-confirm-btn').click();
    await expect(page).toHaveURL(/\/sequences\/.+/);
    await expect(page.getByTestId('seq-shot-0')).toBeVisible();
    await expect(page.getByTestId('seq-shot-1')).toBeVisible();
    await expect(page.getByTestId('seq-shot-2')).toBeVisible();
  });
});
