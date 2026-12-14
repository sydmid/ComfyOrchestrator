import { API_BASE, expect, resetTestEnv, test } from './helpers/audit-fixture';
import { seedTemplate } from './helpers/audit-helpers';

test.describe('UX Milestone 3 Verification (1440px & 1024px)', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('Visual ClipPicker, inline Set In/Out, pacing bar, SceneBoard Theatre + Shift+Arrow + Send to Sequence + preset expansion, Queue batch & Retry All Failed', async ({
    page,
    request,
  }) => {
    const t2v = await seedTemplate(request, 'mock_t2v');

    // Seed SceneBoard + Sequence
    const sbRes = await request.post(`${API_BASE}/api/scene-boards`, {
      data: { title: 'M3 Theatre Scene', sceneNumber: 'SC09', defaultOutputProfile: '16:9' },
    });
    expect(sbRes.ok()).toBeTruthy();
    const board = (await sbRes.json()) as { id: string };

    const seqRes = await request.post(`${API_BASE}/api/film-sequences`, {
      data: { title: 'M3 Target Sequence', outputProfile: '16:9' },
    });
    expect(seqRes.ok()).toBeTruthy();
    const seq = (await seqRes.json()) as { id: string };

    // Seed 14 custom presets so total > 12 to test Show all (N)
    for (let i = 1; i <= 14; i++) {
      await request.post(`${API_BASE}/api/presets`, {
        data: { category: 'Custom', label: `CustomPreset${i}`, promptFragment: `frag ${i}` },
      });
    }

    // Seed 1 SceneBoard video clip
    await request.post(`${API_BASE}/api/jobs`, {
      data: { templateId: t2v.id, params: { prompt: 'm3 theatre video', seed: 99 }, sceneBoardId: board.id },
    });
    await expect
      .poll(async () => (await (await request.get(`${API_BASE}/api/clips`)).json()).items.length, { timeout: 15_000 })
      .toBe(1);

    for (const vp of [
      { width: 1440, height: 900 },
      { width: 1024, height: 768 },
    ]) {
      await page.setViewportSize(vp);

      // [UX-12] SceneBoards: preset expansion + Theatre launch + Shift+ArrowRight + Send to Sequence
      await page.goto(`/scene-boards/${board.id}`);
      await expect(page.getByTestId('sb-toggle-presets-btn')).toBeVisible();
      await page.getByTestId('sb-toggle-presets-btn').click();
      await expect(page.getByRole('button', { name: 'CustomPreset14' })).toBeVisible();

      await page.getByTestId('sb-mood-grid').locator('.mood-media').first().click();
      await expect(page.getByTestId('theatre-modal')).toBeVisible();
      const video = page.getByTestId('theatre-video');
      await expect(video).toBeVisible();

      await page.keyboard.press('Shift+ArrowRight');
      await page.getByTestId('theatre-send-seq-select').selectOption(seq.id);
      await page.getByTestId('theatre-send-seq-btn').click();
      await expect(page.getByTestId('theatre-action-msg')).toContainText('Sent to "M3 Target Sequence"');
      await page.keyboard.press('Escape');

      // [UX-11] Sequences: pacing bar, visual clip picker search, inline Set In/Out + dirty badge
      await page.goto(`/sequences/${seq.id}`);
      await expect(page.getByTestId('seq-pacing-bar')).toBeVisible();
      await page.getByTestId('seq-preview-btn-0').click();
      await expect(page.getByTestId('seq-shot-video-0')).toBeVisible();
      await page.getByTestId('seq-set-out-0').click();
      await expect(page.getByTestId('dirty-badge')).toBeVisible();
      await page.getByTestId('seq-save-btn').click();
      await expect(page.getByTestId('dirty-badge')).toBeHidden();

      await page.getByTestId('seq-add-shot-btn').click();
      await expect(page.getByTestId('clip-picker-modal')).toBeVisible();
      await page.getByTestId('clip-picker-search').fill('m3 theatre');
      await expect(page.locator('[data-testid^="clip-picker-item-"]')).toHaveCount(1);
      await page.keyboard.press('Escape');
    }

    // [UX-13] Queue: batch grouping in Pending + Failed only filter + Retry All Failed
    await request.post(`${API_BASE}/api/jobs`, {
      data: { templateId: t2v.id, params: { prompt: '[[mock:oom]] fail one', seed: 1 } },
    });
    await request.post(`${API_BASE}/api/jobs`, {
      data: { templateId: t2v.id, params: { prompt: '[[mock:oom]] fail two', seed: 2 } },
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

    await request.post(`${API_BASE}/api/queue/pause`, { data: {} });
    await request.post(`${API_BASE}/api/batches`, {
      data: {
        templateId: t2v.id,
        mode: 'cartesian',
        base: {},
        axes: { prompt: ['batch A', 'batch B'], seed: { fixed: [11] }, assets: {} },
      },
    });

    await page.goto('/queue');
    await expect(page.locator('[data-testid^="batch-header-"]').first()).toBeVisible();
    await page.getByTestId('queue-failed-filter-btn').click();
    await expect(page.getByTestId('retry-all-failed-btn')).toBeVisible();
    await page.getByTestId('retry-all-failed-btn').click();
    await page.getByTestId('confirm-dialog-confirm').click();
    await expect(page.getByTestId('toast-stack')).toContainText('Retried 2/2 failed jobs');
    await request.post(`${API_BASE}/api/queue/resume`, { data: {} });
  });
});
