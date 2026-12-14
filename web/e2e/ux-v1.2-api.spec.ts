import { API_BASE, expect, resetTestEnv, test } from './helpers/audit-fixture';
import { seedTemplate } from './helpers/audit-helpers';

test.describe('UX v1.2 API Integration (Templates Toggle, Paged ClipPicker, Batch Retry)', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('Template activate/deactivate syncs with Compose, ClipPicker Load more appends without duplicates, Queue Retry All Failed uses /api/jobs/retry-failed', async ({
    page,
    request,
  }) => {
    const t2v = await seedTemplate(request, 'mock_t2v');

    // 1. Deactivate template on /templates -> hidden on /compose -> reactivate -> visible on /compose
    await page.goto('/templates');
    await expect(page.getByTestId('tpl-toggle-active-btn')).toContainText('Deactivate');
    await page.getByTestId('tpl-toggle-active-btn').click();
    await expect(page.getByTestId('tpl-inactive-badge')).toBeVisible();
    await expect(page.getByTestId('tpl-use-compose-btn')).toBeHidden();

    await page.goto('/compose');
    await expect(page.getByTestId('compose-empty-templates-cta')).toBeVisible();

    await page.goto('/templates');
    await page.getByTestId('tpl-toggle-active-btn').click();
    await expect(page.getByTestId('tpl-inactive-badge')).toBeHidden();
    await expect(page.getByTestId('tpl-use-compose-btn')).toBeVisible();

    // 2. Seed 4 clips + create sequence -> intercept /api/clips/paged with limit=2 to test Load more
    for (let i = 1; i <= 4; i++) {
      await request.post(`${API_BASE}/api/jobs`, {
        data: { templateId: t2v.id, params: { prompt: `paged clip ${i}`, seed: i } },
      });
    }
    await expect
      .poll(async () => (await (await request.get(`${API_BASE}/api/clips`)).json()).items.length, { timeout: 20_000 })
      .toBe(4);

    const seqRes = await request.post(`${API_BASE}/api/film-sequences`, {
      data: { title: 'Paged Picker Sequence', outputProfile: '16:9' },
    });
    const seq = (await seqRes.json()) as { id: string };

    await page.route('**/api/clips/paged*', async route => {
      const url = new URL(route.request().url());
      url.searchParams.set('limit', '2');
      await route.continue({ url: url.toString() });
    });

    await page.goto(`/sequences/${seq.id}`);
    await page.getByTestId('seq-add-shot-btn').click();
    await expect(page.getByTestId('clip-picker-modal')).toBeVisible();
    await expect(page.locator('[data-testid^="clip-picker-item-"]')).toHaveCount(2);
    await expect(page.getByTestId('clip-picker-load-more')).toBeVisible();

    await page.getByTestId('clip-picker-load-more').click();
    await expect(page.locator('[data-testid^="clip-picker-item-"]')).toHaveCount(4);
    await expect(page.getByTestId('clip-picker-load-more')).toBeHidden();
    await page.unroute('**/api/clips/paged*');
    await page.keyboard.press('Escape');

    // 3. Queue Retry All Failed -> single POST /api/jobs/retry-failed request
    await request.post(`${API_BASE}/api/jobs`, {
      data: { templateId: t2v.id, params: { prompt: '[[mock:oom]] fail A', seed: 11 } },
    });
    await request.post(`${API_BASE}/api/jobs`, {
      data: { templateId: t2v.id, params: { prompt: '[[mock:oom]] fail B', seed: 12 } },
    });
    await expect
      .poll(
        async () => {
          const q = await (await request.get(`${API_BASE}/api/queue`)).json();
          return q.items.filter((j: { state: string }) => j.state === 'Failed').length;
        },
        { timeout: 15_000 }
      )
      .toBe(2);

    let batchRetryCalls = 0;
    page.on('request', req => {
      if (req.method() === 'POST' && req.url().includes('/api/jobs/retry-failed')) {
        batchRetryCalls++;
      }
    });

    await page.goto('/queue');
    await page.getByTestId('retry-all-failed-btn').click();
    await page.getByTestId('confirm-dialog-confirm').click();
    await expect(page.getByTestId('toast-stack')).toContainText('Retried 2 failed job(s)');
    expect(batchRetryCalls).toBe(1);
  });
});
