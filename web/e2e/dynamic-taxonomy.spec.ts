import fs from 'node:fs';
import path from 'node:path';
import { API_BASE, expect, resetTestEnv, test } from './fixtures';

const fixturesDir = path.resolve(__dirname, '..', '..', 'tests', 'fixtures', 'workflows');
const t2vWf = fs.readFileSync(path.join(fixturesDir, 'mock_t2v.api.json'), 'utf8');
const t2vDesc = fs.readFileSync(path.join(fixturesDir, 'mock_t2v.descriptor.json'), 'utf8');

test.describe('Dynamic Taxonomy End-to-End (Zero-C# Custom Archetype -> Material Kit -> Gallery)', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test.afterAll(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('Create custom ShotArchetype in /taxonomies, use in Material Kit & MockComfy job, then deactivate', async ({
    page,
    request,
  }) => {
    // Seed active T2V template
    const tplRes = await request.post(`${API_BASE}/api/templates/import`, {
      data: { workflowJson: t2vWf, descriptorJson: t2vDesc, activate: true },
    });
    expect(tplRes.ok()).toBeTruthy();

    // 1. Navigate to /taxonomies (Studio workspace) and create custom ShotArchetype "NightGlow"
    await page.goto('/taxonomies');
    await expect(page.getByTestId('tax-row-HookMacro')).toBeVisible();

    await page.getByTestId('tax-add-btn').click();
    await page.getByTestId('tax-form-code').fill('NightGlow');
    await page.getByTestId('tax-form-name-en').fill('13. Night Glow');
    await page.getByTestId('tax-form-name-fa').fill('نورپردازی شب');
    await page.getByTestId('tax-form-short').fill('Night');
    await page.getByTestId('tax-form-sort').fill('130');
    await page.getByTestId('tax-form-prompt-tpl').fill('Night architectural glow on {name}, {cue}');
    await page.getByTestId('tax-form-cue-tpl').fill('Night glow showcase of {name}');
    await page.getByTestId('tax-form-claim-slot').selectOption('Luxury');
    await page.getByTestId('tax-form-save').click();

    await expect(page.getByTestId('tax-row-NightGlow')).toBeVisible();

    // 2. Navigate to /material-kits via Workspace Switcher (no page reload) & verify "Night" pill appears
    await page.getByTestId('ws-reels').click();
    await expect(page).toHaveURL(/\/material-kits/);

    await page.getByTestId('new-kit-btn').click();
    await page.getByTestId('kit-name-en').fill('Onyx Backlit');
    await page.getByTestId('kit-name-fa').fill('اونیکس نورگذر');
    await page.getByTestId('kit-save-btn').click();

    await expect(page.getByTestId('archetype-bar')).toContainText('Night');

    // Enqueue only "NightGlow" via API using the newly created kit & wait for MockComfy clip
    const kitsRes = await request.get(`${API_BASE}/api/material-kits`);
    const kits = (await kitsRes.json()) as { id: string; nameEn: string }[];
    const kit = kits.find(k => k.nameEn === 'Onyx Backlit')!;
    const tplJson = (await tplRes.json()) as { id: string };

    const enqRes = await request.post(`${API_BASE}/api/material-kits/${kit.id}/enqueue-kit`, {
      data: {
        workflowTemplateId: tplJson.id,
        archetypes: ['NightGlow'],
        seedsPerArchetype: 1,
      },
    });
    expect(enqRes.ok()).toBeTruthy();

    await expect(async () => {
      const detailRes = await request.get(`${API_BASE}/api/material-kits/${kit.id}`);
      const detail = (await detailRes.json()) as { kit: { coverage: Record<string, number> } };
      expect(detail.kit.coverage['NightGlow']).toBe(1);
    }).toPass({ timeout: 25_000 });

    // 3. Deactivate "NightGlow" in /taxonomies -> hidden from active Material Kit bar, but clip remains in Gallery
    await page.getByTestId('ws-studio').click();
    await page.goto('/taxonomies');
    await page.getByTestId('tax-toggle-NightGlow').click();

    await page.goto('/material-kits');
    await expect(page.getByTestId('archetype-bar')).not.toContainText('Night');

    await page.goto('/gallery');
    await expect(page.locator('.clip-card').first()).toBeVisible();
  });
});
