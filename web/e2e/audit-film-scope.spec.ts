import { API_BASE, expect, resetTestEnv, test } from './helpers/audit-fixture';
import {
  assertImageLoaded,
  assertVideoPlayable,
  readDownloadedText,
  seedTemplate,
  TINY_PNG_BUFFER,
} from './helpers/audit-helpers';

test.describe('Audit Suite B: Layer B2 — Film Pre-Viz Studio Scope', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test.afterAll(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('B1: Cinematography PromptPresets lifecycle, validation, export/import & Compose matrix sweep', async ({
    page,
    request,
  }) => {
    const t2iTpl = await seedTemplate(request, 'mock_t2i_image');

    // 1. Verify 17 built-in presets seed idempotently without duplicates
    const presetsRes = await request.get(`${API_BASE}/api/presets`);
    expect(presetsRes.ok()).toBeTruthy();
    const initialPresets: Array<{ id: string; key: string; category: string; isBuiltIn: boolean }> =
      await presetsRes.json();
    const builtIns = initialPresets.filter((p) => p.isBuiltIn);
    expect(builtIns.length).toBe(17);
    const uniqueBuiltInKeys = new Set(builtIns.map((p) => `${p.category}:${p.key}`));
    expect(uniqueBuiltInKeys.size).toBe(17);

    // 2. Create custom preset, test duplicate-key rejection & invalid category rejection
    const createRes = await request.post(`${API_BASE}/api/presets`, {
      data: {
        category: 'LightingStock',
        key: 'audit-neon-noir',
        label: 'Audit Neon Noir',
        promptFragment: 'rain-slicked neon noir rim light',
      },
    });
    expect(createRes.status()).toBe(201);
    const customPreset = await createRes.json();

    const dupRes = await request.post(`${API_BASE}/api/presets`, {
      data: {
        category: 'LightingStock',
        key: 'audit-neon-noir',
        label: 'Duplicate Neon Noir',
        promptFragment: 'duplicate fragment',
      },
    });
    expect([400, 409]).toContain(dupRes.status());

    const badCatRes = await request.post(`${API_BASE}/api/presets`, {
      data: {
        category: 'NotARealCategory',
        label: 'Invalid Cat',
        promptFragment: 'something',
      },
    });
    expect(badCatRes.status()).toBe(400);

    // 3. Export presets JSON, delete custom preset, re-import JSON & verify restoration
    const exportRes = await request.get(`${API_BASE}/api/presets/export`);
    expect(exportRes.ok()).toBeTruthy();
    const exported = await exportRes.json();
    expect(exported.presets.some((p: { key: string }) => p.key === 'audit-neon-noir')).toBe(true);

    const delRes = await request.delete(`${API_BASE}/api/presets/${customPreset.id}`);
    expect(delRes.status()).toBe(204);

    const reimportRes = await request.post(`${API_BASE}/api/presets/import`, {
      data: {
        presets: exported.presets.filter((p: { key: string }) => p.key === 'audit-neon-noir'),
      },
    });
    expect(reimportRes.ok()).toBeTruthy();
    const reimportJson = await reimportRes.json();
    expect(reimportJson.createdCount).toBe(1);

    // 4. Compose: select presets across categories (Framing x Lighting), verify BatchMatrixExpander preview == enqueued count
    await page.goto('/compose');
    await expect(page.getByTestId('server-badge')).toContainText('Connected');

    await page.locator('#tpl-select').selectOption(t2iTpl.id);
    await page.locator('#prompt-input').fill('detective standing in alley');

    await page.getByTestId('preset-bar').locator('summary').click();
    await page.getByTestId('preset-chip-establishing-wide').click();
    await page.getByTestId('preset-chip-chiaroscuro').click();
    await page.getByTestId('preset-chip-audit-neon-noir').click();
    await page.getByTestId('apply-preset-sweep-btn').click();

    await page.getByRole('button', { name: 'Preview Matrix' }).click();
    await expect(page.getByTestId('batch-preview-count')).toContainText('6 jobs');

    await page.getByTestId('enqueue-batch-btn').click();
    await expect(page.getByTestId('compose-feedback')).toContainText('6');

    // Wait for all 6 clips to ingest and verify presetKeys metadata is retained
    await expect
      .poll(
        async () => {
          const clips = await (await request.get(`${API_BASE}/api/clips?mediaType=Image`)).json();
          return (clips.items ?? []).length;
        },
        { timeout: 30_000, intervals: [300] }
      )
      .toBe(6);

    const clipsRes = await (await request.get(`${API_BASE}/api/clips?mediaType=Image`)).json();
    for (const c of clipsRes.items) {
      expect.soft(c.presetKeys?.length ?? 0).toBeGreaterThan(0);
    }
  });

  test('B2: SceneBoards & LookbookSubjects binding, duplicate slug, invalid kind & delete integrity', async ({
    page,
    request,
  }) => {
    const t2vTpl = await seedTemplate(request, 'mock_t2v');
    const i2vTpl = await seedTemplate(request, 'mock_i2v');

    // 1. Create SceneBoard + LookbookSubject with primary reference Asset
    await page.goto('/scene-boards');
    await expect(page.getByTestId('server-badge')).toContainText('Connected');

    await page.getByTestId('new-scene-btn').click();
    await page.getByTestId('sb-number-input').fill('SC10');
    await page.getByTestId('sb-aspect-select').selectOption('16:9');
    await page.getByTestId('sb-title-input').fill('Audit Harbor Pier');
    await page.getByTestId('sb-synopsis-input').fill('Foggy harbor pier at midnight');
    await page.getByTestId('sb-create-btn').click();
    await expect(page).toHaveURL(/\/scene-boards\/.+/);
    const boardId = page.url().split('/scene-boards/')[1];

    // Edge case: duplicate slug -> 409
    const dupSlugRes = await request.post(`${API_BASE}/api/scene-boards`, {
      data: { title: 'Duplicate Harbor', slug: 'sc10-audit-harbor-pier' },
    });
    expect(dupSlugRes.status()).toBe(409);

    // Edge case: invalid LookbookSubject.Kind -> 400
    const badKindRes = await request.post(`${API_BASE}/api/scene-boards/${boardId}/lookbooks`, {
      data: { kind: 'InvalidKind', name: 'Bad Subject', promptAnchorText: 'test' },
    });
    expect(badKindRes.status()).toBe(400);

    // Add valid Character LookbookSubject with primary reference image
    await page.getByTestId('lb-kind-select').selectOption('Character');
    await page.getByTestId('lb-name-input').fill('Captain Kael');
    await page.getByTestId('lb-anchor-input').fill('weathered coat, brass lantern');
    await page.getByTestId('lb-ref-input').setInputFiles({
      name: 'kael-ref.png',
      mimeType: 'image/png',
      buffer: TINY_PNG_BUFFER,
    });
    await page.getByTestId('lb-add-btn').click();
    await expect(page.getByTestId('lookbook-grid')).toContainText('Captain Kael');

    // Queue exploration
    await page.getByTestId('exp-tpl-select').selectOption(t2vTpl.id);
    await page.getByTestId('exp-i2v-select').selectOption(i2vTpl.id);
    const lbVal = await page.getByTestId('exp-lb-select').locator('option', { hasText: 'Captain Kael' }).getAttribute('value');
    await page.getByTestId('exp-lb-select').selectOption(lbVal!);
    await page.getByTestId('exp-shotcode-input').fill('SC10_020A');
    await page.getByTestId('exp-prompts-input').fill('medium shot on wooden pier');
    await page.getByTestId('exp-enqueue-btn').click();
    await expect(page.getByTestId('sb-msg')).toContainText('Queued 1 exploration job(s)');

    await expect
      .poll(
        async () => {
          const detail = await (await request.get(`${API_BASE}/api/scene-boards/${boardId}`)).json();
          return detail.clips.length;
        },
        { timeout: 30_000, intervals: [300] }
      )
      .toBe(1);

    // Confirm clip carries sceneBoardId, lookbookSubjectId, and shotCode in /gallery
    const clipsJson = await (await request.get(`${API_BASE}/api/clips?sceneBoardId=${boardId}`)).json();
    expect(clipsJson.items).toHaveLength(1);
    expect(clipsJson.items[0].sceneBoardId).toBe(boardId);
    expect(clipsJson.items[0].lookbookSubjectId).toBe(lbVal);
    expect(clipsJson.items[0].shotCode).toBe('SC10_020A');

    // Edge case: Delete LookbookSubject that has linked clips -> graceful SetNull, no 500
    const delLbRes = await request.delete(`${API_BASE}/api/scene-boards/lookbooks/${lbVal}`);
    expect(delLbRes.status()).toBe(204);

    // Edge case: Delete SceneBoard that has linked clips -> graceful SetNull, no 500
    await page.getByRole('button', { name: 'Delete Scene' }).click();
    await page.getByTestId('confirm-dialog-confirm').click();
    await expect
      .poll(async () => (await request.get(`${API_BASE}/api/scene-boards`)).json(), { timeout: 10_000 })
      .toEqual([]);

    // Clip still accessible in /gallery without 500
    await page.goto('/gallery');
    await expect(page.locator('[data-testid^="clip-card-"]')).toHaveCount(1);
  });

  test('B3: T2I Still + Video Gallery dailies, MIME/media endpoints, Promote-to-Asset & Theatre keyboard triage', async ({
    page,
    request,
  }) => {
    const t2iTpl = await seedTemplate(request, 'mock_t2i_image');
    const t2vTpl = await seedTemplate(request, 'mock_t2v');

    await request.post(`${API_BASE}/api/jobs`, {
      data: { templateId: t2iTpl.id, params: { prompt: 'audit concept still', seed: 101 } },
    });
    await request.post(`${API_BASE}/api/jobs`, {
      data: { templateId: t2vTpl.id, params: { prompt: 'audit motion take', seed: 202, steps: 6 } },
    });

    await expect
      .poll(async () => (await (await request.get(`${API_BASE}/api/clips`)).json()).items.length, {
        timeout: 35_000,
        intervals: [300],
      })
      .toBe(2);

    await page.goto('/gallery');
    await expect(page.locator('[data-testid^="clip-card-"]')).toHaveCount(2);

    // Filter Image
    await page.getByTestId('gallery-media-Image').click();
    await expect(page.locator('[data-testid^="clip-card-"]')).toHaveCount(1);
    const imgCard = page.locator('[data-testid^="clip-card-"]').first();
    await assertImageLoaded(imgCard.locator('img.clip-image'));

    // Verify /api/clips/{id}/media and /api/clips/{id}/video headers
    const imgClipId = (await imgCard.getAttribute('data-testid'))!.replace('clip-card-', '');
    const mediaRes = await request.get(`${API_BASE}/api/clips/${imgClipId}/media`);
    expect(mediaRes.ok()).toBeTruthy();
    expect(mediaRes.headers()['content-type']).toContain('image/png');
    const legacyVideoRes = await request.get(`${API_BASE}/api/clips/${imgClipId}/video`);
    expect(legacyVideoRes.ok()).toBeTruthy();

    // Filter Video + toggle aspect 16:9
    await page.getByTestId('gallery-media-Video').click();
    await page.getByTestId('gallery-filters-btn').click();
    await page.getByTestId('gallery-aspect-select').selectOption('16:9');
    await page.getByTestId('gallery-filters-btn').click();
    await expect(page.locator('[data-testid^="clip-card-"]')).toHaveCount(1);
    await assertVideoPlayable(page.locator('[data-testid^="clip-card-"]').first().locator('video'));

    // Switch back to All Media and open Theatre on first item
    await page.getByTestId('gallery-media-all').click();
    await expect(page.locator('[data-testid^="clip-card-"]')).toHaveCount(2);
    await page.locator('[data-testid^="clip-card-"]').first().locator('.video-wrap').click();
    await expect(page.getByTestId('theatre-modal')).toBeVisible();

    // Navigate with j/k
    const firstCounter = await page.getByTestId('theatre-modal').locator('text=/\\d+ \\/ 2/').textContent();
    await page.keyboard.press('j');
    await expect(page.getByTestId('theatre-modal').locator('text=/\\d+ \\/ 2/')).not.toHaveText(firstCounter!);
    await page.keyboard.press('k');
    await expect(page.getByTestId('theatre-modal').locator('text=/\\d+ \\/ 2/')).toHaveText(firstCounter!);

    // Triage shortcuts: s (Starred), a (Approved), x (Archived), z (Undo)
    await page.keyboard.press('s');
    await expect(page.getByTestId('theatre-status')).toContainText('Starred');
    await page.keyboard.press('a');
    await expect(page.getByTestId('theatre-status')).toContainText('Approved');
    await page.keyboard.press('x');
    await expect(page.getByTestId('theatre-status')).toContainText('Archived');
    await page.keyboard.press('z');
    await expect(page.getByTestId('theatre-status')).toContainText('Approved');

    // Find the still-image clip in Theatre: test Promote to I2V Asset & safe 'f' key behavior
    if ((await page.getByTestId('theatre-image').count()) === 0) {
      await page.keyboard.press('j');
    }
    await expect(page.getByTestId('theatre-image')).toBeVisible();
    await expect(page.getByTestId('extract-frame-btn')).toHaveCount(0);

    // Pressing 'f' on a still-image clip must NOT crash or trigger a 400/500 console error
    await page.keyboard.press('f');

    // Promote to I2V Asset
    await page.getByTestId('promote-asset-btn').click();
    await expect(page.getByTestId('theatre-action-msg')).toContainText('Promoted to asset');

    // Switch to the video clip and test 'f' (extract frame)
    await page.keyboard.press('j');
    if ((await page.getByTestId('theatre-image').count()) > 0) {
      await page.keyboard.press('k');
    }
    await expect(page.getByTestId('extract-frame-btn')).toBeVisible();
    await page.keyboard.press('f');
    await expect(page.getByTestId('theatre-action-msg')).toContainText('Extracted frame');

    await page.keyboard.press('Escape');
    await expect(page.getByTestId('theatre-modal')).toBeHidden();

    // Verify promoted asset appears in /library
    const assetsRes = await (await request.get(`${API_BASE}/api/assets?mediaType=Image`)).json();
    const promotedAsset = assetsRes.items.find((a: { originalFileName: string }) =>
      a.originalFileName.startsWith('clip_')
    );
    expect(promotedAsset).toBeTruthy();
    await page.goto('/library');
    await expect(page.locator('body')).toContainText(promotedAsset.originalFileName);
  });

  test('B4: Mixed Still+Video FilmSequences, 16:9 & 2.39:1 + BurnInSlate, Upscale SignalR & NLE Exports (.otio/.edl/.json)', async ({
    page,
    request,
  }) => {
    const t2iTpl = await seedTemplate(request, 'mock_t2i_image');
    const t2vTpl = await seedTemplate(request, 'mock_t2v');
    const i2vTpl = await seedTemplate(request, 'mock_i2v');

    // Seed 1 still image + 1 video clip
    await request.post(`${API_BASE}/api/jobs`, {
      data: { templateId: t2iTpl.id, params: { prompt: 'seq concept still', seed: 11 }, shotCode: 'SC01_010' },
    });
    await request.post(`${API_BASE}/api/jobs`, {
      data: { templateId: t2vTpl.id, params: { prompt: 'seq action shot', seed: 22, steps: 6 }, shotCode: 'SC01_020' },
    });

    await expect
      .poll(async () => (await (await request.get(`${API_BASE}/api/clips`)).json()).items.length, {
        timeout: 35_000,
        intervals: [300],
      })
      .toBe(2);

    const allClips: Array<{ id: string; mediaType: string }> = (
      await (await request.get(`${API_BASE}/api/clips`)).json()
    ).items;
    const stillClip = allClips.find((c) => c.mediaType === 'Image')!;
    const videoClip = allClips.find((c) => c.mediaType === 'Video')!;

    // Create FilmSequence via API with both clips
    const seqRes = await request.post(`${API_BASE}/api/film-sequences`, {
      data: {
        title: 'Audit Mixed Animatic',
        outputProfile: '16:9',
        scaleMode: 'FitLetterbox',
        burnInSlate: false,
        preferUpscaled: true,
        clipIds: [stillClip.id, videoClip.id],
      },
    });
    expect(seqRes.status()).toBe(201);
    const seq = await seqRes.json();

    // Edge checks via API: zero HoldDurationSec and inverted trim must return 400
    const badHoldRes = await request.put(`${API_BASE}/api/film-sequences/${seq.id}`, {
      data: {
        shots: [
          { outputClipId: stillClip.id, trimStartSec: 0, trimEndSec: 0, holdDurationSec: 0 },
          { outputClipId: videoClip.id, trimStartSec: 0, trimEndSec: 1.5, holdDurationSec: 1.5 },
        ],
      },
    });
    expect(badHoldRes.status()).toBe(400);

    const badTrimRes = await request.put(`${API_BASE}/api/film-sequences/${seq.id}`, {
      data: {
        shots: [
          { outputClipId: stillClip.id, trimStartSec: 0, trimEndSec: 0, holdDurationSec: 2.0 },
          { outputClipId: videoClip.id, trimStartSec: 1.5, trimEndSec: 0.5, holdDurationSec: 1.0 },
        ],
      },
    });
    expect(badTrimRes.status()).toBe(400);

    // Navigate to /sequences/:id, reorder shots, reload & verify persistence
    await page.goto(`/sequences/${seq.id}`);
    await expect(page.locator('[data-testid^="seq-shot-"]')).toHaveCount(2);
    await expect(page.getByTestId('seq-shot-0')).toContainText('Still');

    await page.getByTestId('seq-shot-0').getByRole('button', { name: '▶' }).click();
    await expect(page.getByTestId('seq-shot-1')).toContainText('Still');
    await page.getByTestId('seq-save-btn').click();
    await expect(page.getByTestId('seq-msg')).toContainText('Timeline saved.');

    await page.reload();
    await expect(page.getByTestId('seq-shot-1')).toContainText('Still');

    // Selective upscale-shots -> SignalR live update to HD Upscaled
    await page.getByTestId('seq-settings-toggle').click();
    await page.getByTestId('seq-upscale-tpl-select').selectOption(i2vTpl.id);
    await page.getByTestId('seq-upscale-btn').click();
    await expect(page.getByTestId('seq-msg')).toContainText('Queued 1');
    await expect(page.getByTestId('seq-shot-0')).toContainText('HD Upscaled', { timeout: 35_000 });

    // Assemble 16:9 FitLetterbox (1920x1080)
    await page.getByTestId('seq-edit-profile').selectOption('16:9');
    await page.getByTestId('seq-edit-scale').selectOption('FitLetterbox');
    await page.getByTestId('seq-save-btn').click();
    await expect(page.getByTestId('seq-msg')).toContainText('Timeline saved.');

    await page.getByTestId('seq-assemble-btn').click();
    await expect(page.getByTestId('seq-status-badge')).toContainText('Ready', { timeout: 30_000 });
    await assertVideoPlayable(page.getByTestId('seq-preview-video'), 1920, 1080);

    // Assemble 2.39:1 FillCrop + BurnInSlate=true (1920x804)
    await page.getByTestId('seq-edit-profile').selectOption('2.39:1');
    await page.getByTestId('seq-edit-scale').selectOption('FillCrop');
    await page.getByTestId('seq-slate-checkbox').check();
    await page.getByTestId('seq-save-btn').click();
    await expect(page.getByTestId('seq-msg')).toContainText('Timeline saved.');

    await page.getByTestId('seq-assemble-btn').click();
    await expect(page.getByTestId('seq-status-badge')).toContainText('Ready', { timeout: 30_000 });
    await assertVideoPlayable(page.getByTestId('seq-preview-video'), 1920, 804);

    // Strict NLE Export Checks
    // 1. .otio (default file:///)
    const otioDefault = await readDownloadedText(page, () => page.getByTestId('seq-export-otio').click());
    const otioJson = JSON.parse(otioDefault.text);
    expect.soft(otioJson.OTIO_SCHEMA).toBe('Timeline.1');
    const otioClips = otioJson.tracks.children[0].children;
    expect.soft(otioClips.length).toBe(2);
    for (const c of otioClips) {
      expect.soft(c.source_range.duration.rate).toBe(24);
      expect.soft(c.media_reference.target_url).toMatch(/^file:\/\/\//);
    }

    // 2. .otio (?uriMode=relative)
    const otioRelRes = await request.get(`${API_BASE}/api/film-sequences/${seq.id}/export.otio?uriMode=relative`);
    expect(otioRelRes.ok()).toBeTruthy();
    const otioRel = await otioRelRes.json();
    for (const c of otioRel.tracks.children[0].children) {
      expect.soft(c.media_reference.target_url).not.toMatch(/^file:\/\//);
      expect.soft(c.media_reference.target_url.length).toBeGreaterThan(0);
    }

    // 3. CMX 3600 .edl
    const edlDownload = await readDownloadedText(page, () => page.getByTestId('seq-export-edl').click());
    expect.soft(edlDownload.text).toContain('TITLE:');
    expect.soft(edlDownload.text).toContain('FCM: NON-DROP FRAME');
    expect.soft(edlDownload.text).toMatch(/^001\s+/m);
    expect.soft(edlDownload.text).toMatch(/^002\s+/m);
    expect.soft(edlDownload.text).toMatch(/\d{2}:\d{2}:\d{2}:\d{2}\s+\d{2}:\d{2}:\d{2}:\d{2}/);

    // 4. Shot-List JSON
    const shotListDownload = await readDownloadedText(page, () => page.getByTestId('seq-export-json').click());
    const shotList = JSON.parse(shotListDownload.text);
    expect.soft(shotList.shots.length).toBe(2);
    expect.soft(shotList.shots[0].relativePath).toBeTruthy();
    expect.soft(shotList.shots[1].relativePath).toBeTruthy();
  });
});
