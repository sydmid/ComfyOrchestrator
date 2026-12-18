import { API_BASE, expect, resetTestEnv, test } from './helpers/audit-fixture';
import { seedTemplate } from './helpers/audit-helpers';

// Minimal valid 1x1 PNG bytes for browser upload testing
const TINY_PNG_BUFFER = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==',
  'base64'
);

test.describe('Phase E3: Shot-First Beat Sheet, Multi-Lookbook, Story Lanes & External Take Import', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test.afterAll(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('splits script lines into auto-numbered multi-lookbook beats, sorts ascending story lanes, imports external take, and hides __external-import template', async ({
    page,
    request,
  }) => {
    await seedTemplate(request, 'mock_t2v');

    // 1. Create a 9:16 vertical Scene Board + 2 Lookbook subjects
    const sbRes = await request.post(`${API_BASE}/api/scene-boards`, {
      data: {
        sceneNumber: 'SC07',
        title: 'Vertical Cyberpunk Alley',
        defaultOutputProfile: '9:16',
        targetFps: 24,
      },
    });
    expect(sbRes.ok()).toBeTruthy();
    const board = await sbRes.json();

    const lb1Res = await request.post(`${API_BASE}/api/scene-boards/${board.id}/lookbooks`, {
      data: {
        kind: 'Character',
        name: 'Detective Kaveh',
        promptAnchorText: 'weathered detective in dark trenchcoat',
      },
    });
    expect(lb1Res.ok()).toBeTruthy();
    const lb1 = await lb1Res.json();

    const lb2Res = await request.post(`${API_BASE}/api/scene-boards/${board.id}/lookbooks`, {
      data: {
        kind: 'Location',
        name: 'Sodium Alley',
        promptAnchorText: 'wet obsidian alley with amber sodium reflections',
      },
    });
    expect(lb2Res.ok()).toBeTruthy();
    const lb2 = await lb2Res.json();

    // 2. Navigate to board -> Beat Bar is auto-expanded when takes === 0
    await page.goto(`/scene-boards/${board.id}`);
    await expect(page.getByTestId('exp-prompts-input')).toBeVisible();

    // 3. Expand Full Beat Sheet & split 3 script beats
    await page.getByTestId('sb-expand-beats-btn').click();
    await page
      .getByTestId('sb-script-paste-input')
      .fill('establishing neon alley | footsteps splashing puddle | visor rain close-up');
    await page.getByTestId('sb-split-script-btn').click();

    await expect(page.getByTestId('sb-beat-shotcode-0')).toHaveValue('SC07_010');
    await expect(page.getByTestId('sb-beat-shotcode-1')).toHaveValue('SC07_020');
    await expect(page.getByTestId('sb-beat-shotcode-2')).toHaveValue('SC07_030');

    // Bind BOTH Lookbooks on beat 0 (SC07_010)
    await page.getByTestId(`sb-beat-lb-0-${lb1.id}`).click();
    await page.getByTestId(`sb-beat-lb-0-${lb2.id}`).click();

    // Queue all 3 beats
    await page.getByTestId('sb-enqueue-beats-btn').click();
    await expect(page.getByTestId('sb-msg')).toContainText('Queued 3 exploration job(s)');

    // Wait for all 3 clips to finish ingesting
    await expect
      .poll(
        async () =>
          ((await (await request.get(`${API_BASE}/api/scene-boards/${board.id}`)).json()).clips ?? [])
            .length,
        { timeout: 30_000 }
      )
      .toBe(3);

    // 4. Import External Still Take as SC07_005 (should sort BEFORE SC07_010!)
    await page.getByTestId('sb-import-take-btn').click();
    await expect(page.getByTestId('import-take-modal')).toBeVisible();
    await page.getByTestId('import-take-file-input').setInputFiles({
      name: 'prologue-plate.png',
      mimeType: 'image/png',
      buffer: TINY_PNG_BUFFER,
    });
    await page.getByTestId('import-take-shotcode').fill('SC07_005');
    await page.getByTestId('import-take-prompt').fill('External live-action prologue plate');
    await page.getByTestId('import-take-submit-btn').click();

    await expect(page.getByTestId('import-take-modal')).toBeHidden({ timeout: 15_000 });
    await expect(page.getByTestId('sb-shot-lane-SC07_005')).toBeVisible({ timeout: 15_000 });

    // Verify ascending natural story order: SC07_005 -> SC07_010 -> SC07_020 -> SC07_030
    const laneCodes = await page.getByTestId('sb-shot-lane-code').allInnerTexts();
    expect(laneCodes).toEqual(['SC07_005', 'SC07_010', 'SC07_020', 'SC07_030']);

    // Verify multi-lookbook anchors concatenated onto SC07_010 clip prompt
    const detail = await (await request.get(`${API_BASE}/api/scene-boards/${board.id}`)).json();
    const clip010 = (detail.clips as { shotCode: string; prompt: string; lookbookSubjectIds: string[] }[]).find(
      c => c.shotCode === 'SC07_010'
    );
    expect(clip010).toBeTruthy();
    expect(clip010!.prompt).toContain('weathered detective in dark trenchcoat');
    expect(clip010!.prompt).toContain('wet obsidian alley with amber sodium reflections');
    expect(clip010!.lookbookSubjectIds).toContain(lb1.id);
    expect(clip010!.lookbookSubjectIds).toContain(lb2.id);

    // 5. Reload board -> Beat Composer auto-collapses when dailies already exist
    await page.reload();
    await expect(page.getByTestId('sb-shot-lane-SC07_005')).toBeVisible();
    await expect(page.getByTestId('exp-prompts-input')).toBeHidden();

    // 6. Guard: __external-import system template is completely hidden from /api/templates and /templates UI
    const tpls = (await (await request.get(`${API_BASE}/api/templates?activeOnly=false`)).json()) as {
      key: string;
    }[];
    expect(tpls.some(t => t.key === '__external-import')).toBe(false);
  });
});
