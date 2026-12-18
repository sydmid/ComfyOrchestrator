import { API_BASE, expect, resetTestEnv, test } from './helpers/audit-fixture';

test.describe('Phase E2: Template Discovery Wizard, Deep Validator & Live Smoke Test', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test.afterAll(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('discovers server catalog, imports & runs 4-step smoke test with inline preview and clean Inbox', async ({
    page,
    request,
  }) => {
    await page.goto('/templates');

    // 1. Open Server Discovery Wizard from empty state
    await page.getByTestId('tpl-discover-btn').first().click();
    const wiz = page.getByTestId('template-discovery-wizard');
    await expect(wiz).toBeVisible();
    await expect(wiz).toContainText('MockComfy Emulator');

    // Customize key & name, then click Import + 4-Step Smoke Test
    await page.getByTestId('wiz-key-input').fill('e2-discovered-9x16');
    await page.getByTestId('wiz-name-input').fill('E2 Discovered 9:16 T2V');
    await page.getByTestId('wiz-import-smoke-btn').click();
    await expect(wiz).toBeHidden();

    // 2. Verify Template Card renders, Check Server passes, and inline Smoke Preview appears
    await expect(page.locator('app-template-card')).toContainText('E2 Discovered 9:16 T2V');
    await page.getByTestId('tpl-check-server-btn').first().click();
    await expect(page.getByTestId('tpl-server-check-banner')).toContainText('Compatible with connected ComfyUI server');

    await expect(page.getByTestId('tpl-smoke-preview')).toBeVisible({ timeout: 25_000 });
    await expect(page.getByTestId('tpl-smoke-panel')).toContainText('smoke-test');

    // 3. Confirm Gallery Inbox was NOT polluted by the smoke test clip
    const inboxRes = await (await request.get(`${API_BASE}/api/clips?status=Inbox`)).json();
    expect(inboxRes.items.length).toBe(0);
    const archRes = await (await request.get(`${API_BASE}/api/clips?status=Archived`)).json();
    expect(archRes.items.length).toBe(1);
    expect(archRes.items[0].tags).toContain('smoke-test');
  });
});
