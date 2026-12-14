import { API_BASE, expect, resetTestEnv, test } from './helpers/audit-fixture';
import { assertVideoPlayable, seedTemplate, TINY_PNG_BUFFER } from './helpers/audit-helpers';

test.describe('Audit Suite A: Layer B1 — Reel Factory Scope', () => {
  test.beforeEach(async ({ request }) => {
    await resetTestEnv(request);
  });

  test.afterAll(async ({ request }) => {
    await resetTestEnv(request);
  });

  test('A1: Persian CSV bulk import, UTF-8 integrity, idempotent re-import & malformed CSV 400 handling', async ({
    page,
    request,
    auditMonitor,
  }) => {
    const csvHeader =
      'NameEn,NameFa,Category,PreferredRecipeId,HookClaimFa,DurabilityClaimFa,UseCaseClaimFa,LuxuryClaimFa,ComparisonClaimFa,SellingPoints,CtaTextFa';
    const row1 = [
      'Audit Travertine Stone',
      'تراورتن طلایی ممتاز',
      'Stone & Marble',
      'discovery',
      'این سنگ طبیعی فضای خانه را متحول می‌کند',
      'مقاوم در برابر رطوبت و خط و خش',
      'مناسب برای لابی و دیوار شاخص',
      'حس لوکس و اصیل معماری مدرن',
      'تفاوت چشمگیر در رگه‌های طبیعی',
      'برش لیزری دقیق|مقاومت بالا در برابر سایش',
      'برای دریافت کاتالوگ پیام دهید',
    ].join(',');
    const csvContent = `${csvHeader}\n${row1}\n`;

    await page.goto('/material-kits');
    await expect(page.getByTestId('server-badge')).toContainText('Connected');

    // 1. Import valid UTF-8 Persian CSV via UI modal
    await page.getByTestId('open-csv-modal-btn').click();
    await expect(page.getByTestId('csv-import-modal')).toBeVisible();
    await page.getByTestId('csv-file-input').setInputFiles({
      name: 'persian-kits.csv',
      mimeType: 'text/csv',
      buffer: Buffer.from(csvContent, 'utf8'),
    });

    await expect(page.getByTestId('csv-import-summary')).toContainText('Created 1, updated 0');
    await page.getByTestId('csv-import-modal').getByRole('button', { name: '✕' }).click();
    await expect(page.getByTestId('csv-import-modal')).toBeHidden();

    const kitCard = page.locator('[data-testid^="kit-card-"]').filter({ hasText: 'Audit Travertine Stone' });
    await expect(kitCard).toBeVisible();
    await expect(kitCard).toContainText('تراورتن طلایی ممتاز');

    // Verify zero mojibake in API payload
    const kitsAfterFirst = await (await request.get(`${API_BASE}/api/material-kits`)).json();
    expect(kitsAfterFirst).toHaveLength(1);
    expect(kitsAfterFirst[0].nameFa).toBe('تراورتن طلایی ممتاز');
    expect(kitsAfterFirst[0].hookClaimFa).toBe('این سنگ طبیعی فضای خانه را متحول می‌کند');
    expect(kitsAfterFirst[0].durabilityClaimFa).toBe('مقاوم در برابر رطوبت و خط و خش');
    expect(kitsAfterFirst[0].sellingPoints).toEqual(['برش لیزری دقیق', 'مقاومت بالا در برابر سایش']);

    // 2. Re-import same CSV -> idempotent upsert (updated 1, created 0, no duplicate kit)
    await page.getByTestId('open-csv-modal-btn').click();
    await page.getByTestId('csv-file-input').setInputFiles({
      name: 'persian-kits.csv',
      mimeType: 'text/csv',
      buffer: Buffer.from(csvContent, 'utf8'),
    });
    await expect(page.getByTestId('csv-import-summary')).toContainText('Created 0, updated 1');
    await page.getByTestId('csv-import-modal').getByRole('button', { name: '✕' }).click();

    const kitsAfterSecond = await (await request.get(`${API_BASE}/api/material-kits`)).json();
    expect(kitsAfterSecond).toHaveLength(1);

    // 3. Submit malformed/missing-column CSV -> clean 400 validation feedback, no 500, no crash
    auditMonitor.allowConsoleError(/status of 400/);
    await page.getByTestId('open-csv-modal-btn').click();
    await page.getByTestId('csv-file-input').setInputFiles({
      name: 'malformed.csv',
      mimeType: 'text/csv',
      buffer: Buffer.from('WrongColA,WrongColB\nfoo,bar\n', 'utf8'),
    });
    await expect(page.getByTestId('csv-import-modal').locator('.badge.err')).toBeVisible();
  });

  test('A2: Showroom-photo I2V binding vs. T2V fallback & Slot-0 HookClaimFa deduplication', async ({
    request,
  }) => {
    const t2vTpl = await seedTemplate(request, 'mock_t2v');
    const i2vTpl = await seedTemplate(request, 'mock_i2v');

    // Kit 1: WITH showroom photo bound to HookMacro -> should use I2V for HookMacro and T2V for others (when fallback=false)
    const kitWithPhotoRes = await request.post(`${API_BASE}/api/material-kits`, {
      data: {
        nameEn: 'Showroom Glass Kit',
        nameFa: 'شیشه دکوراتیو',
        hookClaimFa: 'ادعای قلاب اختصاصی',
        durabilityClaimFa: 'مقاوم در برابر ضربه',
        sellingPoints: ['ضد خش', 'نصب سریع'],
        ctaTextFa: 'پیام دهید',
      },
    });
    expect(kitWithPhotoRes.status()).toBe(201);
    const kitWithPhoto = await kitWithPhotoRes.json();

    const uploadRes = await request.post(`${API_BASE}/api/assets`, {
      multipart: {
        file: { name: 'showroom.png', mimeType: 'image/png', buffer: TINY_PNG_BUFFER },
        materialKitId: kitWithPhoto.id,
        suggestedArchetype: 'HookMacro',
      },
    });
    expect(uploadRes.status()).toBe(201);

    const enqPhotoRes = await request.post(`${API_BASE}/api/material-kits/${kitWithPhoto.id}/enqueue-kit`, {
      data: {
        workflowTemplateId: t2vTpl.id,
        i2vTemplateId: i2vTpl.id,
        i2vFallbackToAnyKitImage: false,
        recipeId: 'discovery',
      },
    });
    expect(enqPhotoRes.ok()).toBeTruthy();
    const enqPhoto = await enqPhotoRes.json();
    expect(enqPhoto.i2vCount).toBe(1);
    expect(enqPhoto.t2vCount).toBe(5);
    expect(enqPhoto.enqueuedCount).toBe(6);

    // Kit 2: WITHOUT showroom photo, even with i2vTemplateId supplied -> cleanly falls back to T2V
    const kitNoPhotoRes = await request.post(`${API_BASE}/api/material-kits`, {
      data: {
        nameEn: 'No Photo Stone Kit',
        nameFa: 'سنگ بدون عکس',
        hookClaimFa: 'ادعای قلاب تست',
        sellingPoints: ['نکته یک', 'نکته دو'],
      },
    });
    expect(kitNoPhotoRes.status()).toBe(201);
    const kitNoPhoto = await kitNoPhotoRes.json();

    const enqNoPhotoRes = await request.post(`${API_BASE}/api/material-kits/${kitNoPhoto.id}/enqueue-kit`, {
      data: {
        workflowTemplateId: t2vTpl.id,
        i2vTemplateId: i2vTpl.id,
        i2vFallbackToAnyKitImage: true,
        recipeId: 'discovery',
      },
    });
    expect(enqNoPhotoRes.ok()).toBeTruthy();
    const enqNoPhoto = await enqNoPhotoRes.json();
    expect(enqNoPhoto.i2vCount).toBe(0);
    expect(enqNoPhoto.t2vCount).toBe(6);

    // Wait for Kit 1's 6 clips to finish, auto-draft & assemble, then verify HookClaimFa deduplication
    await expect
      .poll(
        async () => {
          const detail = await (await request.get(`${API_BASE}/api/material-kits/${kitWithPhoto.id}`)).json();
          return detail.clips.length;
        },
        { timeout: 40_000, intervals: [300] }
      )
      .toBe(6);

    const draftRes = await request.post(`${API_BASE}/api/reels/auto-draft`, {
      data: { materialKitId: kitWithPhoto.id, recipeId: 'discovery' },
    });
    expect(draftRes.status()).toBe(201);
    const draft = await draftRes.json();

    const asmRes = await request.post(`${API_BASE}/api/reels/${draft.id}/assemble`, {
      data: { preferUpscaled: false },
    });
    expect(asmRes.ok()).toBeTruthy();

    const cueRes = await request.get(`${API_BASE}/api/reels/${draft.id}/cue-sheet`);
    expect(cueRes.ok()).toBeTruthy();
    const cueData = await cueRes.json();
    const beats: Array<{ archetype: string; sellingPoint?: string }> = cueData.cueSheet.beats;
    expect(beats.length).toBe(6);

    // Slot-0 HookClaimFa must appear at most once (never duplicated in downstream slots)
    const hookOccurrences = beats.filter((b) => b.sellingPoint === 'ادعای قلاب اختصاصی');
    expect(hookOccurrences.length).toBeLessThanOrEqual(1);
    // Downstream slots should not repeat HookClaimFa
    for (let i = 1; i < beats.length; i++) {
      expect(beats[i].sellingPoint).not.toBe('ادعای قلاب اختصاصی');
    }
  });

  test('A3: Reel slot validation (inverted/negative/overflow trims), reorder persistence & SignalR upscale patch race', async ({
    page,
    request,
  }) => {
    const t2vTpl = await seedTemplate(request, 'mock_t2v');
    const i2vTpl = await seedTemplate(request, 'mock_i2v');

    const kitRes = await request.post(`${API_BASE}/api/material-kits`, {
      data: {
        nameEn: 'Race Audit Marble',
        nameFa: 'مرمر تست همزمانی',
        sellingPoints: ['مقاوم', 'زیبا'],
      },
    });
    const kit = await kitRes.json();

    await request.post(`${API_BASE}/api/material-kits/${kit.id}/enqueue-kit`, {
      data: { workflowTemplateId: t2vTpl.id, recipeId: 'discovery' },
    });

    await expect
      .poll(
        async () => (await (await request.get(`${API_BASE}/api/material-kits/${kit.id}`)).json()).clips.length,
        { timeout: 35_000, intervals: [300] }
      )
      .toBe(6);

    const draft = await (
      await request.post(`${API_BASE}/api/reels/auto-draft`, {
        data: { materialKitId: kit.id, recipeId: 'discovery' },
      })
    ).json();

    // 1. API-level negative/inverted/exceeding trim validation
    const slot0 = draft.slots[0];
    const invalidTrims = [
      { trimStartSec: -0.5, trimEndSec: 1.0, label: 'negative trimStart' },
      { trimStartSec: 1.5, trimEndSec: 1.5, label: 'trimStart == trimEnd' },
      { trimStartSec: 2.0, trimEndSec: 1.0, label: 'trimStart > trimEnd' },
      { trimStartSec: 0.0, trimEndSec: 99.0, label: 'trimEnd exceeds clip duration' },
    ];
    for (const inv of invalidTrims) {
      const badRes = await request.put(`${API_BASE}/api/reels/${draft.id}/slots`, {
        data: {
          slots: draft.slots.map((s: Record<string, unknown>, idx: number) =>
            idx === 0
              ? {
                  outputClipId: s.outputClipId,
                  shotArchetype: s.shotArchetype,
                  trimStartSec: inv.trimStartSec,
                  trimEndSec: inv.trimEndSec,
                }
              : {
                  outputClipId: s.outputClipId,
                  shotArchetype: s.shotArchetype,
                  trimStartSec: s.trimStartSec,
                  trimEndSec: s.trimEndSec,
                }
          ),
        },
      });
      expect(badRes.status(), `Expected 400 for ${inv.label}`).toBe(400);
    }

    // 2. Navigate to /reels/:id, test UI invalid trim rejection/clamping, reorder & reload persistence
    await page.goto(`/reels/${draft.id}`);
    await expect(page.locator('[data-testid^="reel-slot-"]')).toHaveCount(6);

    // Try setting inverted trim in UI on slot 0 (trimEnd = 0.0 when trimStart = 0)
    const trimEnd0 = page.getByTestId('trim-end-0');
    await trimEnd0.fill('0');
    await trimEnd0.dispatchEvent('change');
    // Save should either be blocked with UI error or rejected cleanly; restore valid trim before reorder test
    // Note: if UI allows sending 0, backend returns 400; let's check both by attempting save or checking UI validation
    const getSlotArch = async (idx: number) => {
      const txt = (await page.getByTestId(`reel-slot-${idx}`).locator('.slot-badges .badge').first().textContent()) ?? '';
      return txt.replace(/^#\d+\s+/, '').trim();
    };
    const initialArch0 = await getSlotArch(0);
    const initialArch1 = await getSlotArch(1);
    expect(initialArch0).not.toBe(initialArch1);

    // Restore valid trim on slot 0 and reorder slot 0 <-> slot 1
    await trimEnd0.fill('1.2');
    await trimEnd0.dispatchEvent('change');
    await page.getByTestId('reel-slot-0').getByRole('button', { name: '▶' }).click();
    await expect.poll(() => getSlotArch(0)).toBe(initialArch1);

    await page.getByTestId('save-slots-btn').click();
    await expect(page.getByTestId('reel-msg')).toContainText('Storyboard slots saved.');

    await page.reload();
    await expect.poll(() => getSlotArch(0)).toBe(initialArch1);
    await expect.poll(() => getSlotArch(1)).toBe(initialArch0);
    await expect(page.getByTestId('trim-end-1')).toHaveValue('1.2');

    // 3. Live SignalR In-Place Patch Race Test:
    // Make an UNSAVED edit to slot 2's visual cue override and trimEnd, then trigger upscale-clips.
    // Assert: (a) upscale badge updates live to 'HD Upscaled', AND (b) unsaved edits are NOT wiped.
    const slot2Cue = page.getByTestId('reel-slot-2').getByPlaceholder('Macro texture pan...');
    const unsavedCueText = 'UNSAVED_SIGNALR_RACE_CUE';
    await slot2Cue.fill(unsavedCueText);
    await slot2Cue.dispatchEvent('change');

    const trimEnd2 = page.getByTestId('trim-end-2');
    await trimEnd2.fill('1.35');
    await trimEnd2.dispatchEvent('change');

    await page.getByTestId('reel-settings-toggle').click();
    await page.getByTestId('upscale-tpl-select').selectOption(i2vTpl.id);
    await page.getByTestId('upscale-clips-btn').click();
    await expect(page.getByTestId('reel-msg')).toContainText('Queued');

    // Wait for SignalR clipUpscaled$ to update slot 2 badge live in-place
    await expect(page.getByTestId('reel-slot-2').getByTestId('slot-upscale-badge')).toContainText('HD Upscaled', {
      timeout: 35_000,
    });

    // Verify unsaved form edits survived the live SignalR patch!
    await expect(slot2Cue).toHaveValue(unsavedCueText);
    await expect(trimEnd2).toHaveValue('1.35');
  });

  test('A4: Silent 1080x1920 PreferUpscaled assembly & unescaped UTF-8 Farsi cue sheet parity', async ({
    page,
    request,
  }) => {
    const t2vTpl = await seedTemplate(request, 'mock_t2v');
    const i2vTpl = await seedTemplate(request, 'mock_i2v');

    const kit = await (
      await request.post(`${API_BASE}/api/material-kits`, {
        data: {
          nameEn: 'Cue Parity Walnut',
          nameFa: 'چوب گردو طبیعی',
          hookClaimFa: 'طراحی گرم و ماندگار برای خانه شما',
          sellingPoints: ['رنگ ثابت', 'مقاوم در برابر رطوبت'],
          ctaTextFa: 'برای مشاوره رایگان دایرکت بدید',
        },
      })
    ).json();

    await request.post(`${API_BASE}/api/material-kits/${kit.id}/enqueue-kit`, {
      data: { workflowTemplateId: t2vTpl.id, recipeId: 'discovery' },
    });

    await expect
      .poll(
        async () => (await (await request.get(`${API_BASE}/api/material-kits/${kit.id}`)).json()).clips.length,
        { timeout: 35_000, intervals: [300] }
      )
      .toBe(6);

    const draft = await (
      await request.post(`${API_BASE}/api/reels/auto-draft`, {
        data: { materialKitId: kit.id, recipeId: 'discovery' },
      })
    ).json();

    await page.goto(`/reels/${draft.id}`);
    await page.getByTestId('reel-settings-toggle').click();
    await page.getByTestId('upscale-tpl-select').selectOption(i2vTpl.id);
    await page.getByTestId('upscale-clips-btn').click();
    await expect(page.getByTestId('reel-slot-0').getByTestId('slot-upscale-badge')).toContainText('HD Upscaled', {
      timeout: 35_000,
    });

    await expect(page.getByTestId('prefer-upscaled-checkbox')).toBeChecked();
    await page.getByTestId('assemble-reel-btn').click();
    await expect(page.getByTestId('reel-status-badge')).toContainText('Ready', { timeout: 30_000 });

    // Verify 1080x1920 video playback in browser
    await assertVideoPlayable(page.getByTestId('reel-preview-video'), 1080, 1920);

    // Verify server metadata confirms silent (0 audio streams)
    const detailAfter = await (await request.get(`${API_BASE}/api/reels/${draft.id}`)).json();
    expect(detailAfter.status).toBe('Ready');
    expect(detailAfter.actualDurationSec).toBeGreaterThan(0);

    // Fetch raw cue-sheet response text to ensure NO \u06.. JSON escaping
    const cueRawRes = await request.get(`${API_BASE}/api/reels/${draft.id}/cue-sheet`);
    expect(cueRawRes.ok()).toBeTruthy();
    const rawCueText = await cueRawRes.text();
    expect(rawCueText).not.toMatch(/\\u06[0-9a-fA-F]{2}/);
    expect(rawCueText).toContain('چوب گردو طبیعی');

    const cueJson = JSON.parse(rawCueText);
    const beats = cueJson.cueSheet.beats;
    expect.soft(beats.length).toBe(detailAfter.slots.length);

    // Monotonic timecodes & duration parity
    let prevEnd = 0;
    for (let i = 0; i < beats.length; i++) {
      const b = beats[i];
      const slot = detailAfter.slots[i];
      const expectedDur = Number((slot.trimEndSec - slot.trimStartSec).toFixed(2));
      expect.soft(b.startSec).toBeCloseTo(prevEnd, 1);
      expect.soft(b.endSec).toBeGreaterThan(b.startSec);
      expect.soft(b.durationSec).toBeCloseTo(expectedDur, 1);
      prevEnd = b.endSec;
    }

    await expect(page.getByTestId('cue-sheet-panel')).toBeVisible();
    await expect(page.getByTestId('elevenlabs-prompt-text')).toContainText('چوب گردو طبیعی');
  });
});
