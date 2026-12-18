import { API_BASE, expect, resetTestEnv, test } from './helpers/audit-fixture';
import { seedTemplate } from './helpers/audit-helpers';

test.describe('Phase E1: Queue Auto-Pause Recovery Banner & Aspect-Aware Framing', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test.afterAll(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('renders 9:16 vertical vs 2.39:1 scope scene boards with safe guides and recovers from queue auto-pause banner', async ({
    page,
    request,
  }) => {
    const t2vTpl = await seedTemplate(request, 'mock_t2v');

    // 1. Create a 9:16 vertical Scene Board and queue 1 vertical take
    const sb916Res = await request.post(`${API_BASE}/api/scene-boards`, {
      data: {
        sceneNumber: 'SC09',
        title: 'Vertical Rain Short',
        defaultOutputProfile: '9:16',
        targetFps: 24,
      },
    });
    expect(sb916Res.ok()).toBeTruthy();
    const sb916 = await sb916Res.json();

    await request.post(`${API_BASE}/api/jobs`, {
      data: {
        templateId: t2vTpl.id,
        params: { prompt: 'vertical neon alley', seed: 77, steps: 4, aspect_ratio: '9:16' },
        sceneBoardId: sb916.id,
        shotCode: 'SC09_010',
      },
    });

    await expect
      .poll(async () => ((await (await request.get(`${API_BASE}/api/scene-boards/${sb916.id}`)).json()).clips ?? []).length, {
        timeout: 25_000,
      })
      .toBe(1);

    await page.goto(`/scene-boards/${sb916.id}`);
    await expect(page.getByTestId('sb-mood-grid')).toHaveAttribute('data-aspect', '9:16');

    // Toggle Safe Guides overlay and verify 2.39:1 aspect override
    await page.getByTestId('sb-safe-guides-btn').click();
    await expect(page.getByTestId('safe-guides-overlay').first()).toBeVisible();
    await page.getByTestId('sb-aspect-override').selectOption('2.39:1');
    await expect(page.getByTestId('sb-mood-grid')).toHaveAttribute('data-aspect', '2.39:1');

    // 2. Trigger 3 consecutive node_error jobs -> verify Global Queue Health Banner appears with root cause
    for (let i = 1; i <= 3; i++) {
      await request.post(`${API_BASE}/api/jobs`, {
        data: {
          templateId: t2vTpl.id,
          params: { prompt: `[[mock:node_error]] fault ${i}`, seed: i, steps: 4 },
          sceneBoardId: sb916.id,
          shotCode: `SC09_ERR${i}`,
        },
      });
    }

    const banner = page.getByTestId('queue-health-banner');
    await expect(banner).toBeVisible({ timeout: 20_000 });
    await expect(banner).toContainText('Auto-paused');
    await expect(banner).toContainText('mock-t2v');

    // 3. Click Resume Only on global banner -> banner clears and GET /api/queue remains 200 OK
    await page.getByTestId('banner-resume-only-btn').click();
    await expect(banner).toBeHidden({ timeout: 10_000 });

    const queueRes = await request.get(`${API_BASE}/api/queue`);
    expect(queueRes.status()).toBe(200);
  });
});
