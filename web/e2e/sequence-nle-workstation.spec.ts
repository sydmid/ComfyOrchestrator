import { API_BASE, expect, resetTestEnv, test } from './helpers/audit-fixture';
import { assertVideoPlayable, seedTemplate } from './helpers/audit-helpers';

test.describe('Phase E5: /sequences Resolve-Style Rough-Cut Workstation (9:16 & 2.39:1)', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test.afterAll(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('plays mixed Still + Video instant rough cut before render, switches sibling takes in Inspector, toggles Storyboard Grid, and assembles 9:16 & 2.39:1 MP4s', async ({
    page,
    request,
  }) => {
    const t2iTpl = await seedTemplate(request, 'mock_t2i_image');
    const t2vTpl = await seedTemplate(request, 'mock_t2v');

    const sbRes = await request.post(`${API_BASE}/api/scene-boards`, {
      data: {
        sceneNumber: 'SC20',
        title: 'Vertical Noir Finale',
        defaultOutputProfile: '9:16',
        targetFps: 30,
      },
    });
    expect(sbRes.ok()).toBeTruthy();
    const board = await sbRes.json();

    // Seed 1 Still for SC20_010 + 2 Video takes for SC20_020
    await request.post(`${API_BASE}/api/jobs`, {
      data: {
        templateId: t2iTpl.id,
        params: { prompt: 'title card neon rain', seed: 101 },
        sceneBoardId: board.id,
        shotCode: 'SC20_010',
      },
    });
    await request.post(`${API_BASE}/api/jobs`, {
      data: {
        templateId: t2vTpl.id,
        params: { prompt: 'detective walking take 1', seed: 201, steps: 4, aspect_ratio: '9:16' },
        sceneBoardId: board.id,
        shotCode: 'SC20_020',
      },
    });
    await request.post(`${API_BASE}/api/jobs`, {
      data: {
        templateId: t2vTpl.id,
        params: { prompt: 'detective walking take 2', seed: 202, steps: 4, aspect_ratio: '9:16' },
        sceneBoardId: board.id,
        shotCode: 'SC20_020',
      },
    });

    await expect
      .poll(
        async () =>
          ((await (await request.get(`${API_BASE}/api/scene-boards/${board.id}`)).json()).clips ?? [])
            .length,
        { timeout: 35_000 }
      )
      .toBe(3);

    const detail = await (await request.get(`${API_BASE}/api/scene-boards/${board.id}`)).json();
    const clips = detail.clips as { id: string; shotCode: string; mediaType: string }[];
    const still010 = clips.find(c => c.shotCode === 'SC20_010')!;
    const videoTakes020 = clips.filter(c => c.shotCode === 'SC20_020');
    expect(videoTakes020.length).toBe(2);

    const seqRes = await request.post(`${API_BASE}/api/film-sequences`, {
      data: {
        title: 'SC20 9:16 Rough Cut',
        sceneBoardId: board.id,
        outputProfile: '9:16',
        scaleMode: 'FitLetterbox',
        targetFps: 30,
        burnInSlate: false,
        clipIds: [still010.id, videoTakes020[0].id],
      },
    });
    expect(seqRes.status()).toBe(201);
    const seq = await seqRes.json();

    await page.goto(`/sequences/${seq.id}`);
    await expect(page.getByTestId('seq-program-monitor')).toBeVisible();
    await expect(page.getByTestId('mon-stage')).toHaveAttribute('data-aspect', '9:16');
    await expect(page.getByTestId('seq-magnetic-timeline')).toBeVisible();

    // 1. Shorten Still Hold to 0.5s in Inspector and play Instant Rough Cut across Still -> Video!
    await expect(page.getByTestId('mon-rough-still')).toBeVisible();
    await page.getByTestId('inspector-hold-input').fill('0.5');
    await page.getByTestId('inspector-hold-input').dispatchEvent('change');

    await page.getByTestId('mon-play-btn').click();
    // After ~0.5s hold timer, Program Monitor automatically transitions from Still #1 to Video #2!
    await expect(page.getByTestId('mon-rough-video')).toBeVisible({ timeout: 6_000 });
    await page.getByTestId('mon-play-btn').click(); // Pause

    // 2. Inspector shows Alternate Takes dropdown for SC20_020 (2 takes) -> switch to sibling take 2
    await page.getByTestId('seq-shot-1').click();
    const switcher = page.getByTestId('inspector-take-switcher');
    await expect(switcher).toBeVisible();
    await switcher.selectOption(videoTakes020[1].id);
    await page.getByTestId('inspector-note-input').fill('Alternate take 2 selected');

    // 3. Toggle Storyboard Grid View -> verify aspect-aware 9:16 cards -> switch back to Magnetic Timeline
    await page.getByTestId('seq-view-storyboard').click();
    await expect(page.getByTestId('seq-storyboard-grid')).toHaveAttribute('data-aspect', '9:16');
    await expect(page.locator('[data-testid^="seq-shot-"]')).toHaveCount(2);
    await page.getByTestId('seq-view-timeline').click();
    await expect(page.getByTestId('seq-magnetic-timeline')).toBeVisible();

    // 4. Save with Ctrl+S shortcut
    await page.keyboard.press('Control+s');
    await expect(page.getByTestId('seq-msg')).toContainText('Timeline saved.');

    // 5. Assemble 9:16 vertical MP4 (1080x1920) -> Program Monitor auto-switches to Assembled Animatic MP4
    await page.getByTestId('seq-assemble-btn').click();
    await expect(page.getByTestId('seq-status-badge')).toContainText('Ready', { timeout: 30_000 });
    await assertVideoPlayable(page.getByTestId('seq-preview-video'), 1080, 1920);

    // Can still toggle back to Instant Rough Cut mode on demand
    await page.getByTestId('mon-mode-rough').click();
    await expect(page.getByTestId('mon-transport')).toBeVisible();

    // 6. Switch sequence output profile to 2.39:1 Scope -> monitor adapts to 2.39:1 immediately
    await page.getByTestId('seq-settings-toggle').click();
    await page.getByTestId('seq-edit-profile').selectOption('2.39:1');
    await expect(page.getByTestId('mon-stage')).toHaveAttribute('data-aspect', '2.39:1');
    await page.getByTestId('seq-save-btn').click();
    await expect(page.getByTestId('seq-msg')).toContainText('Timeline saved.');
  });
});
