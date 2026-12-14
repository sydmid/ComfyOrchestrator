import { API_BASE, expect, resetTestEnv, test } from './helpers/audit-fixture';
import { seedTemplate } from './helpers/audit-helpers';

test.describe('Audit Suite C: Cross-Domain Isolation & Fault Resilience', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test.afterAll(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('C1: Strict Layer B1 <-> B2 data isolation in Gallery & rapid multi-scope nav switching', async ({
    page,
    request,
  }) => {
    const t2vTpl = await seedTemplate(request, 'mock_t2v');

    // Create MaterialKit (Layer B1) and enqueue 1 archetype
    const kit = await (
      await request.post(`${API_BASE}/api/material-kits`, {
        data: { nameEn: 'Isolation Quartz', nameFa: 'کوارتز ایزوله' },
      })
    ).json();

    await request.post(`${API_BASE}/api/material-kits/${kit.id}/enqueue-kit`, {
      data: { workflowTemplateId: t2vTpl.id, archetypes: ['HookMacro'] },
    });

    // Create SceneBoard (Layer B2) and enqueue 1 exploration
    const board = await (
      await request.post(`${API_BASE}/api/scene-boards`, {
        data: { title: 'Isolation Noir Alley', sceneNumber: 'SC99' },
      })
    ).json();

    await request.post(`${API_BASE}/api/scene-boards/${board.id}/enqueue-exploration`, {
      data: { workflowTemplateId: t2vTpl.id, shotCode: 'SC99_010', prompts: ['rainy alley wide'] },
    });

    await expect
      .poll(async () => (await (await request.get(`${API_BASE}/api/clips`)).json()).items.length, {
        timeout: 35_000,
        intervals: [300],
      })
      .toBe(2);

    // Gallery isolation: SceneBoard filter must NOT surface MaterialKit clip, and vice versa
    await page.goto('/gallery');
    await expect(page.locator('[data-testid^="clip-card-"]')).toHaveCount(2);

    await page.getByTestId('gallery-filters-btn').click();
    await page.getByTestId('gallery-scene-filter').selectOption(board.id);
    await expect(page.locator('[data-testid^="clip-card-"]')).toHaveCount(1);
    const sceneClips = await (await request.get(`${API_BASE}/api/clips?sceneBoardId=${board.id}`)).json();
    expect(sceneClips.items).toHaveLength(1);
    expect(sceneClips.items[0].materialKitId).toBeNull();

    await page.getByTestId('gallery-scene-filter').selectOption('');
    await page.getByLabel('Filter by material kit').selectOption(kit.id);
    await expect(page.locator('[data-testid^="clip-card-"]')).toHaveCount(1);
    const kitClips = await (await request.get(`${API_BASE}/api/clips?materialKitId=${kit.id}`)).json();
    expect(kitClips.items).toHaveLength(1);
    expect(kitClips.items[0].sceneBoardId).toBeNull();

    // Rapid tab switching across Studio | Reel Factory | Film Studio + pinned Gallery/Queue
    const steps: { ws?: string; link: string }[] = [
      { ws: 'ws-studio', link: 'Compose' },
      { link: 'Queue' },
      { link: 'Gallery' },
      { link: 'Library' },
      { link: 'Templates' },
      { ws: 'ws-reels', link: 'Material Kits' },
      { link: 'Reels' },
      { ws: 'ws-film', link: 'Scene Boards' },
      { link: 'Sequences' },
      { link: 'Gallery' },
    ];
    for (const s of steps) {
      if (s.ws) await page.getByTestId(s.ws).click();
      await page.getByRole('navigation', { name: 'Primary' }).getByRole('link', { name: s.link }).click();
      await expect(page.getByTestId('server-badge')).toContainText('Connected');
    }
  });

  test('C2: Queue OOM fault injection ([[mock:oom]]) -> Failed state + automatic GpuWorker recovery', async ({
    page,
    request,
  }) => {
    const t2iTpl = await seedTemplate(request, 'mock_t2i_image');

    const board = await (
      await request.post(`${API_BASE}/api/scene-boards`, {
        data: { title: 'OOM Recovery Board', sceneNumber: 'SC50' },
      })
    ).json();

    // 1. Enqueue OOM failing job
    const oomRes = await request.post(`${API_BASE}/api/jobs`, {
      data: {
        templateId: t2iTpl.id,
        params: { prompt: '[[mock:oom]] out of memory test', seed: 111 },
      },
    });
    expect(oomRes.status()).toBe(201);
    const oomJob = await oomRes.json();

    // 2. Immediately enqueue valid Film Studio job behind it
    const okRes = await request.post(`${API_BASE}/api/jobs`, {
      data: {
        templateId: t2iTpl.id,
        params: { prompt: 'valid recovery frame', seed: 222 },
        sceneBoardId: board.id,
        shotCode: 'SC50_010',
      },
    });
    expect(okRes.status()).toBe(201);

    await page.goto('/queue');
    await expect(page.getByTestId('server-badge')).toContainText('Connected');

    // Wait for OOM job to transition to Failed and subsequent job to complete & ingest
    await expect
      .poll(
        async () => {
          const q = await (await request.get(`${API_BASE}/api/queue`)).json();
          const allJobs = q.items ?? [];
          const failed = allJobs.find((j: { id: string; state: string }) => j.id === oomJob.id);
          const clips = await (await request.get(`${API_BASE}/api/clips?sceneBoardId=${board.id}`)).json();
          return { failedState: failed?.state ?? null, clipCount: clips.items.length };
        },
        { timeout: 35_000, intervals: [300] }
      )
      .toEqual({ failedState: 'Failed', clipCount: 1 });

    // Verify /queue shows Failed badge/error and /gallery has the recovered clip
    await expect(page.locator('body')).toContainText('Failed');
    await page.goto('/gallery');
    await expect(page.locator('[data-testid^="clip-card-"]')).toHaveCount(1);
  });

  test('C3: Deep-link & hard reload durability across SceneBoards, Sequences, Reels, MaterialKits & Gallery', async ({
    page,
    request,
  }) => {
    const t2iTpl = await seedTemplate(request, 'mock_t2i_image');
    const t2vTpl = await seedTemplate(request, 'mock_t2v');

    // Seed entities in both scopes
    const kit = await (
      await request.post(`${API_BASE}/api/material-kits`, {
        data: { nameEn: 'DeepLink Granite', nameFa: 'گرانیت دیپ‌لینک' },
      })
    ).json();
    await request.post(`${API_BASE}/api/material-kits/${kit.id}/enqueue-kit`, {
      data: { workflowTemplateId: t2vTpl.id, archetypes: ['HookMacro'] },
    });

    const board = await (
      await request.post(`${API_BASE}/api/scene-boards`, {
        data: { title: 'DeepLink Studio', sceneNumber: 'SC77' },
      })
    ).json();
    await request.post(`${API_BASE}/api/jobs`, {
      data: {
        templateId: t2iTpl.id,
        params: { prompt: 'deeplink still', seed: 77 },
        sceneBoardId: board.id,
        shotCode: 'SC77_010',
      },
    });

    await expect
      .poll(async () => (await (await request.get(`${API_BASE}/api/clips`)).json()).items.length, {
        timeout: 35_000,
        intervals: [300],
      })
      .toBe(2);

    const reel = await (
      await request.post(`${API_BASE}/api/reels/auto-draft`, {
        data: { materialKitId: kit.id },
      })
    ).json();

    const sceneClipId = (await (await request.get(`${API_BASE}/api/clips?sceneBoardId=${board.id}`)).json()).items[0]
      .id;
    const seq = await (
      await request.post(`${API_BASE}/api/film-sequences`, {
        data: { title: 'DeepLink Sequence', sceneBoardId: board.id, clipIds: [sceneClipId] },
      })
    ).json();

    // Hard-reload each deep link and verify clean hydration
    await page.goto(`/scene-boards/${board.id}`);
    await page.reload();
    await expect(page.getByTestId('server-badge')).toContainText('Connected');
    await expect(page.locator('body')).toContainText('DeepLink Studio');

    await page.goto(`/sequences/${seq.id}`);
    await page.reload();
    await expect(page.locator('[data-testid^="seq-shot-"]')).toHaveCount(1);

    await page.goto(`/reels/${reel.id}`);
    await page.reload();
    await expect(page.locator('[data-testid^="reel-slot-"]')).toHaveCount(1);

    await page.goto('/material-kits');
    await page.reload();
    await expect(page.locator(`[data-testid="kit-card-${kit.id}"]`)).toBeVisible();

    await page.goto('/gallery');
    await page.reload();
    await expect(page.locator('[data-testid^="clip-card-"]')).toHaveCount(2);
  });
});
