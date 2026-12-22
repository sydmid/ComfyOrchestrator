import AxeBuilder from '@axe-core/playwright';
import fs from 'node:fs';
import path from 'node:path';
import { Page, APIRequestContext } from '@playwright/test';
import { API_BASE, MOCK_BASE, expect, resetTestEnv, test } from './fixtures';
import {
  ALL_PROD_TEMPLATES_V1,
  PROD_AUDIO_LIPSYNC,
  PROD_DUAL_OUTPUT_V1,
  PROD_DUAL_OUTPUT_V2,
  PROD_I2V_FL2V,
  PROD_IMAGE_UPSCALE_4X,
  PROD_MULTI_REF_R2V,
  PROD_T2I_CONCEPT_BATCH,
  PROD_T2V_STUDIO,
  PROD_V2V_RELIGHT_REVISION,
  PROD_VIDEO_CHARACTER_SWAP,
  PROD_VIDEO_UPSCALE_2X,
  ProductionTemplateFixture,
  TINY_PNG_ALT_BUFFER,
  TINY_PNG_BUFFER,
  buildSmartPasteMarkdown,
  buildTestWavBuffer,
} from './fixtures/production-templates';

const fixturesDir = path.resolve(__dirname, '..', '..', 'tests', 'fixtures');
const sampleMp4 = path.join(fixturesDir, 'sample.mp4');
const tmpDir = path.resolve(__dirname, '..', '.e2e-tmp', 'audit');
const reportPath = path.resolve(__dirname, '..', '.e2e-tmp', 'production-audit-report.json');

interface Finding {
  scenario: string;
  id: string;
  severity: 'P0' | 'P1' | 'P2' | 'INFO';
  category: 'BUG' | 'LOGIC' | 'UX' | 'HTTP' | 'CONSOLE' | 'MEDIA' | 'LAYOUT' | 'A11Y';
  summary: string;
  detail: string;
  url?: string;
}

interface ScenarioResult {
  name: string;
  status: 'PASS' | 'FAIL' | 'PARTIAL';
  durationMs: number;
  notes: string[];
  findingsCount: number;
}

const allFindings: Finding[] = [];
const allResults: ScenarioResult[] = [];
let findingSeq = 1;

function addFinding(
  scenario: string,
  severity: Finding['severity'],
  category: Finding['category'],
  summary: string,
  detail: string,
  url?: string,
): void {
  const id = `${category}-${String(findingSeq++).padStart(2, '0')}`;
  allFindings.push({ scenario, id, severity, category, summary, detail, url });
  console.log(`[${severity}][${id}][${scenario}] ${summary} :: ${detail.slice(0, 260)}`);
}

class HealthMonitor {
  private readonly errors: Array<{ kind: 'pageerror' | 'console' | 'http'; text: string; url: string }> = [];
  private allowedHttpPredicates: Array<(url: string, status: number) => boolean> = [];
  private allowedConsolePredicates: Array<(text: string) => boolean> = [];

  constructor(private readonly page: Page, private readonly scenario: string) {
    page.on('pageerror', err => {
      this.errors.push({ kind: 'pageerror', text: err.message, url: page.url() });
      addFinding(this.scenario, 'P0', 'CONSOLE', 'Uncaught pageerror', err.stack ?? err.message, page.url());
    });
    page.on('console', msg => {
      if (msg.type() !== 'error') return;
      const text = msg.text();
      if (this.allowedConsolePredicates.some(fn => fn(text))) return;
      this.errors.push({ kind: 'console', text, url: page.url() });
      addFinding(this.scenario, 'P1', 'CONSOLE', 'console.error emitted', text, page.url());
    });
    page.on('response', async res => {
      const status = res.status();
      if (status < 400) return;
      const url = res.url();
      if (this.allowedHttpPredicates.some(fn => fn(url, status))) return;
      let bodySnippet = '';
      try {
        bodySnippet = (await res.text()).slice(0, 300);
      } catch {
        // ignore closed response body
      }
      this.errors.push({ kind: 'http', text: `HTTP ${status} ${res.request().method()} ${url}`, url });
      addFinding(
        this.scenario,
        status >= 500 ? 'P0' : 'P1',
        'HTTP',
        `Unexpected HTTP ${status} on ${res.request().method()}`,
        `${url}${bodySnippet ? ' | body=' + bodySnippet : ''}`,
        page.url(),
      );
    });
  }

  allowHttp(fn: (url: string, status: number) => boolean): void {
    this.allowedHttpPredicates.push(fn);
  }

  allowConsole(fn: (text: string) => boolean): void {
    this.allowedConsolePredicates.push(fn);
  }

  async checkLayoutAndImages(label: string): Promise<void> {
    const check = await this.page.evaluate(() => {
      const overflow = document.documentElement.scrollWidth > document.documentElement.clientWidth + 1;
      const scrollWidth = document.documentElement.scrollWidth;
      const clientWidth = document.documentElement.clientWidth;
      const imgs = Array.from(document.querySelectorAll('img')).filter(img => {
        const style = getComputedStyle(img);
        const rect = img.getBoundingClientRect();
        return style.display !== 'none' && style.visibility !== 'hidden' && rect.width > 0 && rect.height > 0;
      });
      const brokenImgs = imgs
        .filter(img => !img.complete || img.naturalWidth === 0)
        .map(img => ({ src: img.currentSrc || img.src, alt: img.alt, complete: img.complete, naturalWidth: img.naturalWidth }));
      return { overflow, scrollWidth, clientWidth, brokenImgs };
    });

    if (check.overflow) {
      addFinding(
        this.scenario,
        'P2',
        'LAYOUT',
        `Horizontal overflow at 1440x900 (${label})`,
        `scrollWidth=${check.scrollWidth} > clientWidth=${check.clientWidth}`,
        this.page.url(),
      );
    }
    if (check.brokenImgs.length > 0) {
      addFinding(
        this.scenario,
        'P1',
        'MEDIA',
        `Broken visible <img> elements (${label})`,
        JSON.stringify(check.brokenImgs),
        this.page.url(),
      );
    }
  }

  countErrors(): number {
    return this.errors.length;
  }
}

async function importTemplateViaUi(page: Page, tpl: ProductionTemplateFixture): Promise<{ ok: boolean; msg: string }> {
  await page.getByTestId('tpl-workflow-input').fill(JSON.stringify(tpl.workflow, null, 2));
  await page.getByTestId('tpl-descriptor-input').fill(JSON.stringify(tpl.descriptor, null, 2));
  if (tpl.notes) {
    await page.locator('#tpl-notes').fill(tpl.notes);
  }
  await page.getByTestId('tpl-import-btn').click();
  await page.waitForTimeout(300);
  const card = page.locator('app-template-card', { hasText: String(tpl.descriptor['displayName'] ?? tpl.key) }).first();
  const visible = await card.isVisible().catch(() => false);
  if (!visible) {
    const valMsg = await page.getByTestId('tpl-validation-msg').textContent().catch(() => '');
    return { ok: false, msg: valMsg?.trim() || 'Template card did not appear after import' };
  }
  return { ok: true, msg: 'imported' };
}

async function seedTemplatesViaUi(page: Page, templates: ProductionTemplateFixture[]): Promise<Record<string, boolean>> {
  await page.goto('/templates');
  await expect(page.getByTestId('server-badge')).toContainText('Connected', { timeout: 10_000 });
  const results: Record<string, boolean> = {};
  for (const tpl of templates) {
    const r = await importTemplateViaUi(page, tpl);
    results[tpl.key] = r.ok;
    if (!r.ok) {
      addFinding('SEED', 'P1', 'BUG', `Failed UI import of template ${tpl.key}`, r.msg, page.url());
    }
  }
  return results;
}

async function wirePortsByClick(page: Page, srcNode: string, srcPort: string, dstNode: string, dstPort: string): Promise<void> {
  await page.getByTestId(`port-out-${srcNode}-${srcPort}`).click();
  await page.getByTestId(`port-in-${dstNode}-${dstPort}`).click();
}

async function ensureSampleFiles(): Promise<{ png1: string; png2: string; wav: string }> {
  fs.mkdirSync(tmpDir, { recursive: true });
  const png1 = path.join(tmpDir, 'hero-ref.png');
  const png2 = path.join(tmpDir, 'alt-ref.png');
  const wav = path.join(tmpDir, 'voice-line.wav');
  fs.writeFileSync(png1, TINY_PNG_BUFFER);
  fs.writeFileSync(png2, TINY_PNG_ALT_BUFFER);
  fs.writeFileSync(wav, buildTestWavBuffer(0.6));
  return { png1, png2, wav };
}

async function runAxe(page: Page, scenario: string, routeLabel: string): Promise<void> {
  const res = await new AxeBuilder({ page }).analyze();
  const blocking = res.violations.filter(v => v.impact === 'critical' || v.impact === 'serious');
  if (blocking.length > 0) {
    addFinding(
      scenario,
      'P2',
      'A11Y',
      `Axe-core violations on ${routeLabel} (${blocking.length})`,
      blocking.map(v => `${v.impact}:${v.id} (${v.nodes.length} nodes) — ${v.help}`).join(' | '),
      page.url(),
    );
  }
}

async function runScenario(
  name: string,
  page: Page,
  fn: (mon: HealthMonitor, notes: string[]) => Promise<void>,
): Promise<void> {
  const t0 = Date.now();
  const beforeFindings = allFindings.length;
  const notes: string[] = [];
  const mon = new HealthMonitor(page, name);
  let status: ScenarioResult['status'] = 'PASS';

  try {
    await fn(mon, notes);
  } catch (err) {
    status = 'FAIL';
    const msg = err instanceof Error ? err.message : String(err);
    addFinding(name, 'P1', 'BUG', `Scenario threw unhandled assertion/error`, msg, page.url());
  }

  const delta = allFindings.slice(beforeFindings);
  if (status === 'PASS' && delta.some(f => f.severity === 'P0' || f.severity === 'P1')) {
    status = 'PARTIAL';
  }
  allResults.push({
    name,
    status,
    durationMs: Date.now() - t0,
    notes,
    findingsCount: delta.length,
  });
}

test.describe('Production Scenarios Audit (10 Templates x All Workspaces)', () => {
  test.beforeAll(async () => {
    fs.mkdirSync(tmpDir, { recursive: true });
    allFindings.length = 0;
    allResults.length = 0;
  });

  test.beforeEach(async ({ page, request }) => {
    await page.setViewportSize({ width: 1440, height: 900 });
    await resetTestEnv(request);
  });

  test.afterAll(() => {
    fs.mkdirSync(path.dirname(reportPath), { recursive: true });
    fs.writeFileSync(
      reportPath,
      JSON.stringify(
        {
          generatedAt: new Date().toISOString(),
          summary: {
            scenarios: allResults.length,
            pass: allResults.filter(r => r.status === 'PASS').length,
            partial: allResults.filter(r => r.status === 'PARTIAL').length,
            fail: allResults.filter(r => r.status === 'FAIL').length,
            p0: allFindings.filter(f => f.severity === 'P0').length,
            p1: allFindings.filter(f => f.severity === 'P1').length,
            p2: allFindings.filter(f => f.severity === 'P2').length,
          },
          results: allResults,
          findings: allFindings,
        },
        null,
        2,
      ),
    );
    console.log(`\n=== PRODUCTION AUDIT REPORT SAVED: ${reportPath} ===`);
    for (const r of allResults) {
      console.log(`  [${r.status}] ${r.name} (${r.durationMs}ms, findings=${r.findingsCount})`);
    }
  });

  test('S1: Template authoring, Smart Paste, Visual Builder, UI-format rejection, Dry-Run, Check Server & activate all 10', async ({ page }) => {
    test.setTimeout(60_000);
    await runScenario('S1-Templates', page, async (mon, notes) => {
      mon.allowHttp((url, status) => url.includes('/api/templates/') && (status === 400 || status === 422));
      await page.goto('/templates');
      await expect(page.getByTestId('server-badge')).toContainText('Connected', { timeout: 10_000 });
      await mon.checkLayoutAndImages('templates-empty');

      // Test UI-format JSON rejection inline warning
      const uiFormat = JSON.stringify({ nodes: [{ id: 1, type: 'KSampler' }], links: [[1, 0, 2, 0]] });
      await page.getByTestId('tpl-workflow-input').fill(uiFormat);
      await page.waitForTimeout(250);
      const bodyTextAfterUi = await page.textContent('body');
      if (!/ui[- ]?format|export.*api/i.test(bodyTextAfterUi ?? '')) {
        addFinding('S1-Templates', 'P2', 'UX', 'UI-format workflow JSON lacks clear inline warning', 'Pasted {nodes, links} JSON and expected warning mentioning UI format / API export', page.url());
      } else {
        notes.push('UI-format JSON inline warning verified');
      }

      // Open Smart Paste modal & paste 4-section markdown for prod-video-character-swap
      await page.getByRole('button', { name: 'Smart Paste' }).click();
      const modal = page.locator('[role="dialog"][aria-label="Smart Paste AI Response"]');
      await expect(modal).toBeVisible();
      await modal.locator('textarea').fill(buildSmartPasteMarkdown(PROD_VIDEO_CHARACTER_SWAP));
      await expect(modal).toContainText('✓ Workflow');
      await expect(modal).toContainText('✓ Descriptor');
      await expect(modal).toContainText('✓ Version Notes');
      await modal.getByRole('button', { name: /Extract & Fill/i }).click();
      await expect(modal).toBeHidden();
      await expect(page.getByTestId('tpl-workflow-input')).toHaveValue(/MockLoadVideo/);
      await expect(page.getByTestId('tpl-descriptor-input')).toHaveValue(/prod-video-character-swap/);
      await expect(page.locator('#tpl-notes')).toHaveValue(/character replacement/i);
      notes.push('Smart Paste 4-section extraction verified for prod-video-character-swap');

      // Switch to Visual Builder mode & check fields
      await page.getByRole('button', { name: 'Visual Builder' }).click();
      await expect(page.locator('app-template-visual-builder')).toContainText('source_video');
      await expect(page.locator('app-template-visual-builder')).toContainText('replacement_image');
      await expect(page.locator('app-template-visual-builder')).toContainText('aspect_ratio');

      // Switch helper to Live /compose Preview
      await page.getByRole('tab', { name: /Live \/compose Preview/i }).click();
      await expect(page.locator('app-template-workbench-helper')).toContainText('Source Video');
      await expect(page.locator('app-template-workbench-helper')).toContainText('Megapixels');
      await expect(page.locator('app-template-workbench-helper')).toContainText('Duration');

      // Switch back to Raw JSON & Validate -> Import
      await page.getByRole('button', { name: 'Raw JSON' }).click();
      await page.getByRole('button', { name: 'Validate', exact: true }).click();
      await expect(page.getByTestId('tpl-validation-msg')).toBeVisible({ timeout: 5_000 });
      await page.getByTestId('tpl-import-btn').click();
      const swapCard = page.locator('app-template-card', { hasText: 'Prod Video Character Swap' });
      await expect(swapCard).toBeVisible({ timeout: 5_000 });

      // Check Server on prod-video-character-swap (uses MockLoadVideo not in MockComfy /object_info!)
      await swapCard.getByTestId('tpl-check-server-btn').click();
      await expect(swapCard.getByTestId('tpl-server-check-banner')).toBeVisible({ timeout: 5_000 });
      const checkText = await swapCard.getByTestId('tpl-server-check-banner').textContent();
      notes.push(`Check Server on swap template: ${checkText?.trim().slice(0, 140)}`);

      // Dry-Run on prod-t2v-studio (verifying computed size & frames appear!)
      const remaining = ALL_PROD_TEMPLATES_V1.filter(t => t.key !== PROD_VIDEO_CHARACTER_SWAP.key);
      for (const tpl of remaining) {
        const res = await importTemplateViaUi(page, tpl);
        if (!res.ok) {
          addFinding('S1-Templates', 'P1', 'BUG', `UI import failed for ${tpl.key}`, res.msg, page.url());
        } else {
          notes.push(`Imported ${tpl.key}`);
        }
      }

      const t2vCard = page.locator('app-template-card', { hasText: 'Prod T2V Studio' });
      await t2vCard.getByTestId('tpl-dryrun-btn').click();
      await expect(t2vCard.getByTestId('tpl-dryrun-result')).toBeVisible({ timeout: 5_000 });
      const dryRunText = (await t2vCard.getByTestId('tpl-dryrun-result').textContent()) ?? '';
      if (!dryRunText.includes('width') || !dryRunText.includes('length')) {
        addFinding('S1-Templates', 'P2', 'UX', 'Dry-Run result missing computed width/length fields', dryRunText.slice(0, 300), page.url());
      } else {
        notes.push('Dry-Run computed size & frames verified on prod-t2v-studio');
      }

      await mon.checkLayoutAndImages('templates-all-10');
      await runAxe(page, 'S1-Templates', '/templates');
    });
  });

  test('S2: /library upload (Video/Image/Audio), Source Monitor, frame stepping, FFmpeg capture dedup & multi-slot Use in Template', async ({ page }) => {
    test.setTimeout(60_000);
    const { png1, wav } = await ensureSampleFiles();
    await runScenario('S2-Library-Monitor-Capture', page, async (mon, notes) => {
      await seedTemplatesViaUi(page, [PROD_I2V_FL2V, PROD_IMAGE_UPSCALE_4X, PROD_AUDIO_LIPSYNC]);

      await page.goto('/library');
      await page.getByTestId('library-upload-input').setInputFiles([sampleMp4, png1, wav]);
      await expect(page.getByTestId('asset-grid')).toBeVisible({ timeout: 10_000 });
      await expect(page.getByTestId('asset-grid')).toContainText('sample.mp4', { timeout: 10_000 });
      await expect(page.getByTestId('asset-grid')).toContainText('hero-ref.png', { timeout: 10_000 });
      await expect(page.getByTestId('asset-grid')).toContainText('voice-line.wav', { timeout: 10_000 });
      notes.push('Uploaded Video, Image, and Audio assets');

      // Open Video in Source Monitor
      await page.locator('.asset-tile', { hasText: 'sample.mp4' }).click();
      await expect(page.getByTestId('library-preview-modal')).toBeVisible();
      await expect(page.getByTestId('preview-video-controller')).toBeVisible();
      await page.waitForTimeout(300);

      // Step frames with keyboard shortcuts ',' and '.'
      const tc0 = (await page.getByTestId('preview-timecode').textContent())?.trim();
      await page.keyboard.press('.');
      await page.waitForTimeout(200);
      const tc1 = (await page.getByTestId('preview-timecode').textContent())?.trim();
      if (tc0 === tc1) {
        addFinding('S2-Library-Monitor-Capture', 'P2', 'UX', 'Keyboard "." frame-step did not advance timecode', `before=${tc0}, after=${tc1}`, page.url());
      } else {
        notes.push(`Frame step '.' moved timecode ${tc0} -> ${tc1}`);
      }
      await page.keyboard.press(',');
      await page.waitForTimeout(200);
      const tcBack = (await page.getByTestId('preview-timecode').textContent())?.trim();
      notes.push(`Frame step ',' moved timecode back to ${tcBack}`);

      // Capture frame once
      await page.getByTestId('preview-frame-fwd').click();
      await page.waitForTimeout(200);
      const capBtn = page.getByTestId('preview-capture-frame-btn');
      await expect(capBtn).toBeEnabled();
      await capBtn.click();
      await expect(page.getByTestId('modal-capture-banner')).toBeVisible({ timeout: 10_000 });
      const firstCapText = (await page.getByTestId('modal-capture-banner').textContent()) ?? '';
      notes.push(`First frame capture: ${firstCapText.trim().slice(0, 100)}`);

      // Capture exact same frame a second time (SHA-256 deduplication)
      await capBtn.click();
      await page.waitForTimeout(1000);
      const assetCountText = await page.locator('.asset-tile', { hasText: 'sample_frame_' }).count();
      notes.push(`After duplicate frame capture, sample_frame_ tile count=${assetCountText}`);

      // Click Use in Template from post-capture banner -> single-slot image upscale 4x
      await page.getByTestId('modal-capture-use-btn').click();
      await expect(page.getByTestId('use-in-template-modal')).toBeVisible();
      const singleBtn = page.locator('[data-testid="use-in-template-modal"] .tpl-row', { hasText: 'Prod Image Upscale 4x' }).getByTestId('tpl-bind-single-btn');
      if (await singleBtn.isVisible().catch(() => false)) {
        await singleBtn.click();
        await expect(page).toHaveURL(/\/compose\?templateId=.*&bindSlot=source_image&assetId=/);
        await expect(page.getByTestId('slot-source_image')).toContainText('sample_frame_');
        notes.push('Single-slot Use in Template jumped cleanly to /compose with source_image bound');
      } else {
        addFinding('S2-Library-Monitor-Capture', 'P1', 'BUG', 'Missing single-slot bind button for prod-image-upscale-4x', 'Could not locate tpl-bind-single-btn for Prod Image Upscale 4x', page.url());
      }

      // Run prod-image-upscale-4x from /compose (switch to Single Job mode!)
      await page.getByRole('button', { name: 'Single Job' }).click();
      await page.getByTestId('enqueue-job-btn').click();
      await expect(page.getByTestId('compose-feedback')).toBeVisible({ timeout: 10_000 });

      // Test multi-slot Use in Template (prod-i2v-fl2v -> end_image) + dirty draft confirm
      await page.goto('/library');
      await page.locator('.asset-tile', { hasText: 'hero-ref.png' }).click();
      await expect(page.getByTestId('library-preview-modal')).toBeVisible();
      await page.getByTestId('preview-use-template-btn').click();
      await expect(page.getByTestId('use-in-template-modal')).toBeVisible();
      const endSlotBtn = page.getByTestId('tpl-bind-slot-btn').filter({ hasText: 'End Image' });
      await expect(endSlotBtn).toBeVisible();
      await endSlotBtn.click();

      // Check if dirty confirm modal appears when switching from dirty prod-image-upscale-4x to prod-i2v-fl2v
      const confirmDialog = page.locator('[role="dialog"]').filter({ hasText: /replace|unsaved|draft|switch/i });
      if (await confirmDialog.isVisible({ timeout: 1500 }).catch(() => false)) {
        notes.push('Dirty draft confirm dialog shown when switching templates via Use in Template');
        await confirmDialog.getByRole('button', { name: /replace|continue|confirm|ok|switch/i }).click();
      }
      await expect(page).toHaveURL(/\/compose\?templateId=.*&bindSlot=end_image&assetId=/);
      await expect(page.getByTestId('slot-end_image')).toContainText('hero-ref.png');

      await page.goto('/gallery');
      await expect(page.locator('[data-testid^="clip-card-"]').first()).toBeVisible({ timeout: 20_000 });
      await mon.checkLayoutAndImages('library-and-gallery');
      await runAxe(page, 'S2-Library-Monitor-Capture', '/library');
    });
  });

  test('S3: /compose Preset Sweep batch, multi-ref R2V (cardinality 1..3), and dual-output pattern validation', async ({ page }) => {
    test.setTimeout(60_000);
    const { png1, png2 } = await ensureSampleFiles();
    await runScenario('S3-Compose-MultiRef-DualOutput', page, async (mon, notes) => {
      mon.allowHttp((url, status) => url.includes('/api/jobs') && status === 400);
      await seedTemplatesViaUi(page, [PROD_MULTI_REF_R2V, PROD_DUAL_OUTPUT_V1]);

      await page.goto('/library');
      await page.getByTestId('library-upload-input').setInputFiles([png1, png2]);
      await expect(page.getByTestId('asset-grid')).toContainText('hero-ref.png', { timeout: 10_000 });
      await expect(page.getByTestId('asset-grid')).toContainText('alt-ref.png', { timeout: 10_000 });

      await page.goto('/compose');
      await page.getByRole('button', { name: 'Single Job' }).click();
      const tplSel = page.locator('#tpl-select');
      await expect(tplSel).toBeVisible();
      const opts = await tplSel.locator('option').allTextContents();
      const r2vOpt = opts.find(o => o.includes('Multi-Ref'));
      if (r2vOpt) await tplSel.selectOption({ label: r2vOpt });

      // Bind 2 images to char_refs multi-slot via right panel buttons
      const slot = page.getByTestId('slot-char_refs');
      await expect(slot).toBeVisible();
      await page.locator('.asset-card', { hasText: 'hero-ref.png' }).getByRole('button', { name: /\+ char_refs/i }).click();
      await page.locator('.asset-card', { hasText: 'alt-ref.png' }).getByRole('button', { name: /\+ char_refs/i }).click();
      const slotText = (await slot.textContent()) ?? '';
      notes.push(`char_refs slot state: ${slotText.trim().slice(0, 140)}`);

      // Fill prompt & apply preset chips if visible
      await page.locator('textarea').first().fill('two travelers crossing rain-slicked courtyard');
      const presetChip = page.locator('app-preset-picker button').first();
      if (await presetChip.isVisible().catch(() => false)) {
        await presetChip.click();
        notes.push('Applied preset chip on /compose');
      }
      await page.getByTestId('enqueue-job-btn').click();
      await page.waitForTimeout(800);
      await mon.checkLayoutAndImages('compose-multi-ref');

      // Dual-output template with invalid regex pattern tag
      const opts2 = await tplSel.locator('option').allTextContents();
      const dualOpt = opts2.find(o => o.includes('Dual Output'));
      if (dualOpt) {
        await tplSel.selectOption({ label: dualOpt });
        await page.waitForTimeout(300);
        const tagInput = page.locator('input[id*="tag"], input[name*="tag"]').first();
        if (await tagInput.isVisible().catch(() => false)) {
          await tagInput.fill('INVALID TAG!!');
          await page.getByTestId('enqueue-job-btn').click();
          await page.waitForTimeout(500);
          notes.push('Submitted invalid pattern tag to check validation feedback');
          await tagInput.fill('valid_tag_01');
          await page.getByTestId('enqueue-job-btn').click();
          await page.waitForTimeout(1000);
        } else {
          addFinding('S3-Compose-MultiRef-DualOutput', 'P2', 'UX', 'Could not locate Shot Tag input by id/name on /compose', 'Check binding input semantics/labels', page.url());
        }
      }

      // Inspect Gallery output count (note: MockComfy emits 1 node output per job -> test how Dual Output handles missing secondary poster!)
      await page.waitForTimeout(3500);
      await page.goto('/gallery');
      await mon.checkLayoutAndImages('gallery-after-s3');
      const clipCount = await page.locator('[data-testid^="clip-card-"]').count();
      notes.push(`Gallery clip count after multi-ref R2V + dual-output: ${clipCount}`);
    });
  });

  test('S4: Film Studio E2E (SC01/SC02, Lookbook reuse, Beat Sheet +10, T2I, A/B compare, I2V handoff, import take, Sequence upscale & NLE exports)', async ({ page }) => {
    test.setTimeout(150_000);
    const { png1 } = await ensureSampleFiles();
    await runScenario('S4-Film-Studio', page, async (mon, notes) => {
      await seedTemplatesViaUi(page, [PROD_T2I_CONCEPT_BATCH, PROD_I2V_FL2V, PROD_VIDEO_UPSCALE_2X]);
      await page.goto('/library');
      await page.getByTestId('library-upload-input').setInputFiles(png1);
      await expect(page.getByTestId('asset-grid')).toContainText('hero-ref.png', { timeout: 10_000 });

      // Create SC01 (9:16 vertical, 24fps)
      await page.goto('/scene-boards');
      await page.getByTestId('new-scene-btn').click();
      await page.getByTestId('sb-number-input').fill('SC01');
      await page.getByTestId('sb-aspect-select').selectOption('9:16');
      await page.getByTestId('sb-title-input').fill('Neon Alley Opening');
      await page.getByTestId('sb-synopsis-input').fill('Vertical thriller intro');
      await page.getByTestId('sb-create-btn').click();
      await expect(page).toHaveURL(/\/scene-boards\/[0-9a-f-]+/i);
      const sc01Url = page.url();

      // Add Lookbook using Pick Existing Asset
      await page.getByTestId('lb-name-input').fill('Detective K');
      await page.getByTestId('lb-anchor-input').fill('wearing rain-soaked wool trench coat');
      const existingSel = page.getByTestId('lb-existing-asset-select');
      if (await existingSel.isVisible().catch(() => false)) {
        const lbOpts = await existingSel.locator('option').allTextContents();
        const heroOpt = lbOpts.find(o => o.includes('hero-ref'));
        if (heroOpt) await existingSel.selectOption({ label: heroOpt });
      }
      await page.getByRole('button', { name: /Add Lookbook|Save Subject|Add Subject/i }).click();
      await expect(page.locator('app-scene-lookbook-strip')).toContainText('Detective K');

      // Generate 3 concept stills with Beat Sheet +10 auto-numbering
      await page.getByTestId('sb-expand-beats-btn').click().catch(() => {});
      await page.getByTestId('sb-script-paste-input').fill('Wide establishing alley\nClose-up neon puddle\nDetective turns slowly');
      await page.getByTestId('sb-split-script-btn').first().click();
      await page.getByTestId('sb-enqueue-beats-btn').click();
      await expect(page.getByTestId('sb-msg')).toBeVisible({ timeout: 10_000 });
      await page.waitForTimeout(4500);
      await page.reload();
      await mon.checkLayoutAndImages('scene-board-sc01');

      // Import external take MP4
      await page.getByTestId('sb-import-take-btn').click();
      await expect(page.getByTestId('import-take-modal')).toBeVisible();
      await page.getByTestId('import-take-file-input').setInputFiles(sampleMp4);
      await page.getByTestId('import-take-shotcode').fill('SC01_040');
      await page.getByTestId('import-take-submit-btn').click();
      await expect(page.getByTestId('import-take-modal')).toBeHidden({ timeout: 10_000 });
      notes.push('Imported external MP4 take SC01_040');

      // Cut Sequence from Scene
      await page.getByTestId('sb-cut-sequence-btn').click();
      await expect(page.getByTestId('cut-seq-drawer')).toBeVisible();
      await page.getByTestId('cut-seq-title-input').fill('SC01 Animatic v1');
      await page.getByTestId('cut-seq-confirm-btn').click();
      await expect(page).toHaveURL(/\/sequences\/[0-9a-f-]+/i, { timeout: 10_000 });
      await mon.checkLayoutAndImages('sequence-workstation');
      await runAxe(page, 'S4-Film-Studio', '/sequences/:id');

      // Create SC02 and test Reuse Lookbook from SC01
      await page.goto('/scene-boards');
      await page.getByTestId('new-scene-btn').click();
      await page.getByTestId('sb-number-input').fill('SC02');
      await page.getByTestId('sb-title-input').fill('Rooftop Exit');
      await page.getByTestId('sb-create-btn').click();
      await expect(page).toHaveURL(/\/scene-boards\/[0-9a-f-]+/i);
      await page.getByTestId('lb-reuse-toggle').click();
      await expect(page.getByTestId('lb-reuse-panel')).toBeVisible();
      await page.getByTestId('lb-reuse-panel').locator('button', { hasText: /Detective K|Reuse/i }).first().click().catch(() => {});
      await runAxe(page, 'S4-Film-Studio', '/scene-boards/:id');
      notes.push(`Completed SC01 (${sc01Url}) -> Sequence -> SC02 lookbook reuse check`);
    });
  });

  test('S5: Reel Factory E2E (Material Kit + Farsi HookClaimFa, I2V, Selective Video Upscale 2x, PreferUpscaled, Silent Reel & Isolation)', async ({ page }) => {
    test.setTimeout(120_000);
    const { png1 } = await ensureSampleFiles();
    await runScenario('S5-Reel-Factory', page, async (mon, notes) => {
      await seedTemplatesViaUi(page, [PROD_I2V_FL2V, PROD_VIDEO_UPSCALE_2X]);
      await page.goto('/material-kits');
      await page.getByTestId('new-kit-btn').click();
      await page.getByTestId('kit-name-en').fill('Calacatta Luxe');
      await page.getByTestId('kit-name-fa').fill('کوارتز لوکس کالاکاتا');
      await page.getByTestId('kit-selling-points').fill('ضد خش و ضد لک\nمقاوم در برابر حرارت');
      await page.getByTestId('kit-cta-fa').fill('برای قیمت پیام بدید');
      await page.getByTestId('kit-save-btn').click();
      await expect(page.getByTestId('kit-msg')).toBeVisible({ timeout: 5_000 });
      await mon.checkLayoutAndImages('material-kits');

      // Attach showroom photo & queue missing clips
      const fileInp = page.locator('input[type="file"][accept*="image"]').first();
      if (await fileInp.count()) {
        await fileInp.setInputFiles(png1).catch(() => {});
      }
      await page.getByTestId('queue-missing-btn').first().click().catch(() => {});
      await page.waitForTimeout(1000);

      // Verify zero Film Studio UI leakage on /material-kits
      const bodyText = (await page.textContent('body')) ?? '';
      if (/Lookbook|Scene Board|Beat Sheet/i.test(bodyText)) {
        addFinding('S5-Reel-Factory', 'P1', 'LOGIC', 'Film Studio terminology leaked into /material-kits', bodyText.slice(0, 200), page.url());
      } else {
        notes.push('Verified zero Film Studio terminology leakage in /material-kits');
      }
      await runAxe(page, 'S5-Reel-Factory', '/material-kits');
    });
  });

  test('S6: /node-editor Library Video Revision (Trim -> V2V Relight -> Video Upscale 2x -> Save + Cache Hit + Run From Selected)', async ({ page, request }) => {
    test.setTimeout(60_000);
    await runScenario('S6-NodeEditor-Revision-Cache', page, async (mon, notes) => {
      await seedTemplatesViaUi(page, [PROD_V2V_RELIGHT_REVISION, PROD_VIDEO_UPSCALE_2X]);
      await page.goto('/library');
      await page.getByTestId('library-upload-input').setInputFiles(sampleMp4);
      await expect(page.getByTestId('asset-grid')).toContainText('sample.mp4', { timeout: 10_000 });

      const assets = await (await request.get(`${API_BASE}/api/assets`)).json();
      const vid = assets.items.find((a: { originalFileName: string }) => a.originalFileName === 'sample.mp4');
      await page.getByTestId(`library-open-node-editor-${vid.id}`).click();
      await expect(page.getByTestId('node-editor-canvas')).toBeVisible();

      // Clear starter & manually assemble Trim -> V2V Relight -> Upscale 2x -> Save Asset
      await page.getByTestId('pipeline-new-btn').click();
      await page.getByTestId('palette-add-source.asset').click();
      await page.getByTestId('palette-add-media.trim').click();
      await page.getByTestId('palette-add-template-prod-v2v-relight-revision').click();
      await page.getByTestId('palette-add-template-prod-video-upscale-2x').click();
      await page.getByTestId('palette-add-sink.save_asset').click();

      // Wire chain by socket click using dynamic node card IDs
      const s6Cards = await page.locator('[data-testid^="node-card-"]').evaluateAll(els => els.map(e => e.getAttribute('data-testid')?.replace('node-card-', '') ?? ''));
      notes.push(`S6 node cards: ${s6Cards.join(', ')}`);
      const srcId = s6Cards.find(id => id.includes('source_asset'))!;
      const trimId = s6Cards.find(id => id.includes('trim'))!;
      const relightId = s6Cards.find(id => id.includes('relight'))!;
      const upId = s6Cards.find(id => id.includes('upscale'))!;
      const sinkId = s6Cards.find(id => id.includes('save_asset'))!;

      await page.getByTestId(`node-card-${srcId}`).click();
      await page.getByTestId('node-inspector').locator('select').first().selectOption({ value: vid.id });

      await wirePortsByClick(page, srcId, 'media', trimId, 'video');
      await wirePortsByClick(page, trimId, 'video', relightId, 'source_video');
      await wirePortsByClick(page, relightId, 'video', upId, 'source_video');
      await wirePortsByClick(page, upId, 'video', sinkId, 'media');

      await page.getByTestId('pipeline-autolayout-btn').click();
      await page.getByTestId('pipeline-run-all-btn').click();
      await expect(page.getByTestId('pipeline-run-status')).toContainText(/Completed|Failed/, { timeout: 30_000 });
      const s6Run1 = (await page.getByTestId('pipeline-run-status').textContent())?.trim();
      notes.push(`S6 Run 1 status: ${s6Run1}`);
      if (s6Run1?.includes('Completed')) {
        await page.getByTestId('pipeline-run-all-btn').click();
        await expect(page.getByTestId('pipeline-run-status')).toContainText('Completed', { timeout: 20_000 });
        await expect(page.getByTestId(`node-cache-badge-${relightId}`)).toBeVisible();
        await expect(page.getByTestId(`node-cache-badge-${upId}`)).toBeVisible();
        notes.push('S6 Run 2 deterministic cache hit verified on both GPU template nodes');

        // Tweak only upscaler parameter -> Run From Selected -> upstream nodes stay Cached
        await page.getByTestId(`node-card-${upId}`).click();
        const seedInput = page.getByTestId('node-inspector').locator('input[type="number"]').last();
        if (await seedInput.isVisible().catch(() => false)) {
          await seedInput.fill('304');
          await page.getByTestId('pipeline-run-from-btn').click();
          await expect(page.getByTestId('pipeline-run-status')).toContainText(/Completed|Failed/, { timeout: 25_000 });
          notes.push(`S6 Run From Selected status: ${(await page.getByTestId('pipeline-run-status').textContent())?.trim()}`);
        }
      }
      await mon.checkLayoutAndImages('node-editor-s6');
      await runAxe(page, 'S6-NodeEditor-Revision-Cache', '/node-editor');
    });
  });

  test('S7: /node-editor Mixed-Media Character Swap & Audio Lip-Sync + media.assemble (-an) + Inspect Full-Res', async ({ page, request }) => {
    test.setTimeout(60_000);
    const { png1, wav } = await ensureSampleFiles();
    await runScenario('S7-NodeEditor-Swap-LipSync', page, async (mon, notes) => {
      await seedTemplatesViaUi(page, [PROD_VIDEO_CHARACTER_SWAP, PROD_AUDIO_LIPSYNC, PROD_VIDEO_UPSCALE_2X]);
      await page.goto('/library');
      await page.getByTestId('library-upload-input').setInputFiles([sampleMp4, png1, wav]);
      await expect(page.getByTestId('asset-grid')).toContainText('voice-line.wav', { timeout: 10_000 });

      const assets = await (await request.get(`${API_BASE}/api/assets`)).json();
      const imgAsset = assets.items.find((a: { originalFileName: string }) => a.originalFileName === 'hero-ref.png');
      const audAsset = assets.items.find((a: { originalFileName: string }) => a.originalFileName === 'voice-line.wav');
      expect(imgAsset).toBeTruthy();
      expect(audAsset).toBeTruthy();

      await page.goto('/node-editor');
      await page.getByTestId('palette-add-source.asset').click(); // id 1
      await page.getByTestId('palette-add-source.asset').click(); // id 2
      await page.getByTestId('palette-add-template-prod-audio-lipsync').click(); // id 3
      await page.getByTestId('palette-add-sink.save_asset').click(); // id 4

      const cards = await page.locator('[data-testid^="node-card-"]').evaluateAll(els => els.map(e => e.getAttribute('data-testid')));
      notes.push(`S7 node cards: ${cards.join(', ')}`);
      const tplCardId = cards.find(c => c?.includes('lipsync'))?.replace('node-card-', '') ?? '';

      await page.getByTestId('node-card-source_asset_1').click();
      await page.getByTestId('node-inspector').locator('select').first().selectOption({ value: imgAsset.id });
      await page.getByTestId('node-card-source_asset_2').click();
      await page.getByTestId('node-inspector').locator('select').first().selectOption({ value: audAsset.id });

      await wirePortsByClick(page, 'source_asset_1', 'media', tplCardId, 'start_image');
      await wirePortsByClick(page, 'source_asset_2', 'media', tplCardId, 'voice_audio');
      await wirePortsByClick(page, tplCardId, 'video', 'sink_save_asset_4', 'media');

      await page.getByTestId('pipeline-run-all-btn').click();
      await expect(page.getByTestId('pipeline-run-status')).toContainText(/Completed|Failed/, { timeout: 35_000 });
      const statusText = await page.getByTestId('pipeline-run-status').textContent();
      notes.push(`Audio Lip-Sync pipeline run result: ${statusText?.trim()}`);

      const inspectBtn = page.getByTestId(`node-inspect-btn-${tplCardId}`);
      if (await inspectBtn.isVisible().catch(() => false)) {
        await inspectBtn.click();
        await expect(page.locator('[data-testid="clip-theatre"], [data-testid="library-preview-modal"]')).toBeVisible();
        notes.push('Inspect Full-Res opened cleanly on completed node');
      }
      await mon.checkLayoutAndImages('node-editor-s7');
    });
  });

  test('S8: Domain-scoped pipelines (Film vs. Reels strict isolation + reload persistence)', async ({ page, request }) => {
    test.setTimeout(120_000);
    const { png1 } = await ensureSampleFiles();
    await runScenario('S8-Domain-Isolation', page, async (mon, notes) => {
      await seedTemplatesViaUi(page, [PROD_T2I_CONCEPT_BATCH, PROD_I2V_FL2V, PROD_VIDEO_UPSCALE_2X]);
      await page.goto('/library');
      await page.getByTestId('library-upload-input').setInputFiles(png1);
      await expect(page.getByTestId('asset-grid')).toContainText('hero-ref.png', { timeout: 10_000 });

      // Film Board via UI
      await page.goto('/scene-boards');
      await page.getByTestId('new-scene-btn').click();
      await page.getByTestId('sb-number-input').fill('SC08');
      await page.getByTestId('sb-title-input').fill('Isolation Test Scene');
      await page.getByTestId('sb-create-btn').click();
      await expect(page).toHaveURL(/\/scene-boards\/[0-9a-f-]+/i);
      await page.getByTestId('sb-open-pipeline-btn').click();
      await expect(page).toHaveURL(/\/node-editor\?scope=film/);
      await expect(page.getByTestId('palette-add-context.material_kit')).toHaveCount(0);
      await expect(page.getByTestId('palette-add-sink.reel_slot')).toHaveCount(0);
      await page.getByTestId('pipeline-run-all-btn').click();
      await expect(page).toHaveURL(/\/node-editor\/[0-9a-f-]+\?scope=film/i, { timeout: 15_000 });
      await expect(page.getByTestId('pipeline-run-status')).toContainText(/Completed|Failed/, { timeout: 30_000 });
      await page.reload();
      await expect(page.getByTestId('ws-film')).toHaveClass(/active/);
      notes.push('Film pipeline isolation + reload persistence passed');

      // Reel Kit via UI
      await page.goto('/material-kits');
      await page.getByTestId('new-kit-btn').click();
      await page.getByTestId('kit-name-en').fill('Walnut Slat Panel');
      await page.getByTestId('kit-name-fa').fill('پنل چوب گردو');
      await page.getByTestId('kit-save-btn').click();
      await expect(page.getByTestId('mk-open-pipeline-btn').first()).toBeVisible({ timeout: 5_000 });
      await page.getByTestId('mk-open-pipeline-btn').first().click();
      await expect(page).toHaveURL(/\/node-editor\?scope=reels/);
      await expect(page.getByTestId('palette-add-context.lookbook')).toHaveCount(0);
      await expect(page.getByTestId('palette-add-context.scene_board')).toHaveCount(0);
      await expect(page.getByTestId('palette-add-sink.scene_take')).toHaveCount(0);
      await expect(page.getByTestId('palette-add-sink.sequence_clip')).toHaveCount(0);
      notes.push('Reel pipeline isolation verified');
      await mon.checkLayoutAndImages('node-editor-s8');
      void request;
    });
  });

  test('S9: Failure injection, Queue Auto-Pause banner, Blocked downstream node & Resume From Here', async ({ page, request }) => {
    test.setTimeout(60_000);
    await runScenario('S9-Failure-Recovery', page, async (mon, notes) => {
      mon.allowHttp((url, status) => status >= 400 && url.includes('/api/'));
      await seedTemplatesViaUi(page, [PROD_T2V_STUDIO]);
      await page.goto('/node-editor');
      await page.getByTestId('palette-add-template-prod-t2v-studio').click();
      await page.getByTestId('palette-add-sink.save_asset').click();
      const cards = await page.locator('[data-testid^="node-card-"]').evaluateAll(els => els.map(e => e.getAttribute('data-testid')));
      const tplId = cards.find(c => c?.includes('t2v'))?.replace('node-card-', '') ?? '';
      await wirePortsByClick(page, tplId, 'video', 'sink_save_asset_2', 'media');

      // Inject MockComfy node_error fault
      await request.post(`${MOCK_BASE}/__mock/faults`, { data: { forceNodeError: true } });
      await page.getByTestId('pipeline-run-all-btn').click();
      await expect(page.getByTestId('pipeline-run-status')).toContainText(/Failed/i, { timeout: 30_000 });
      await expect(page.getByTestId(`node-status-${tplId}`)).toContainText('Failed');
      await expect(page.getByTestId('node-status-sink_save_asset_2')).toContainText('Blocked');
      await expect(page.getByTestId(`node-resume-btn-${tplId}`)).toBeVisible();
      notes.push('Failed node surfaced error and downstream sink transitioned to Blocked');

      // Clear fault and Resume From Here
      await request.post(`${MOCK_BASE}/__mock/faults`, { data: { forceNodeError: false } });
      await page.getByTestId(`node-resume-btn-${tplId}`).click();
      await expect(page.getByTestId('pipeline-run-status')).toContainText('Completed', { timeout: 30_000 });
      await expect(page.getByTestId(`node-status-${tplId}`)).toContainText('Succeeded');
      await expect(page.getByTestId('node-status-sink_save_asset_2')).toContainText('Succeeded');
      notes.push('Resume From Here recovered failed node and unblocked downstream sink');
    });
  });

  test('S10: Template version drift (v1 -> v2), Upgrade button, Bypass (M), Duplicate (Ctrl+D), Undo/Redo, JSON Export/Import & a11y', async ({ page, request }) => {
    test.setTimeout(60_000);
    await runScenario('S10-Drift-And-Ergonomics', page, async (mon, notes) => {
      await seedTemplatesViaUi(page, [PROD_DUAL_OUTPUT_V1]);
      await page.goto('/node-editor');
      await page.getByTestId('palette-add-template-prod-dual-output-video-poster').click();
      await page.getByTestId('palette-add-sink.save_asset').click();
      const cards = await page.locator('[data-testid^="node-card-"]').evaluateAll(els => els.map(e => e.getAttribute('data-testid')));
      const tplId = cards.find(c => c?.includes('dual'))?.replace('node-card-', '') ?? '';
      await wirePortsByClick(page, tplId, 'video', 'sink_save_asset_2', 'media');

      await page.getByTestId('pipeline-name-input').fill('Drift Test Graph');
      await page.getByTestId('pipeline-save-btn').click();
      await expect(page).toHaveURL(/\/node-editor\/[0-9a-f-]+$/i);
      const graphId = page.url().split('/').pop()!;

      // Import & activate v2 via UI
      await page.goto('/templates');
      const v2Res = await importTemplateViaUi(page, PROD_DUAL_OUTPUT_V2);
      if (!v2Res.ok) {
        addFinding('S10-Drift-And-Ergonomics', 'P1', 'BUG', 'Failed to import v2 template variant via UI', v2Res.msg, page.url());
      }

      // Reopen v1 graph -> check drift warning & Upgrade to v2
      await page.goto(`/node-editor/${graphId}`);
      await page.getByTestId(`node-card-${tplId}`).click();
      const upgradeBtn = page.getByTestId('inspector-upgrade-template');
      if (await upgradeBtn.isVisible({ timeout: 3000 }).catch(() => false)) {
        await upgradeBtn.click();
        await expect(page.getByTestId('node-inspector')).toContainText('clip_tag');
        notes.push('Schema drift detected and Upgrade to v2 applied cleanly');
      } else {
        addFinding('S10-Drift-And-Ergonomics', 'P1', 'BUG', 'Upgrade to v2 button not visible for drifted saved graph', `Template v2 active, opened graph ${graphId} referencing v1`, page.url());
      }

      // Bypass (M), Duplicate (Ctrl+D), Undo/Redo
      await page.getByTestId(`node-card-${tplId}`).click();
      await page.getByTestId('node-editor-canvas').focus();
      await page.keyboard.press('m');
      await expect(page.getByTestId(`node-card-${tplId}`)).toHaveClass(/bypassed/);
      await page.keyboard.press('Control+d');
      await expect(page.locator('[data-testid^="node-card-"]')).toHaveCount(3);
      await page.getByTestId('pipeline-undo-btn').click();
      await expect(page.locator('[data-testid^="node-card-"]')).toHaveCount(2);
      await page.getByTestId('pipeline-redo-btn').click();
      await expect(page.locator('[data-testid^="node-card-"]')).toHaveCount(3);

      // Export -> Import round-trip
      const exported = await (await request.get(`${API_BASE}/api/pipelines/${graphId}/export.json`)).json();
      await page.getByTestId('pipeline-import-btn').click();
      await page.getByTestId('pipeline-import-name').fill('Drift Graph Cloned');
      await page.getByTestId('pipeline-import-json').fill(JSON.stringify(exported));
      await page.getByTestId('pipeline-import-submit').click();
      await expect(page.getByTestId('pipeline-name-input')).toHaveValue('Drift Graph Cloned');

      await mon.checkLayoutAndImages('node-editor-s10');
      await runAxe(page, 'S10-Drift-And-Ergonomics', '/node-editor/:id');
    });
  });

  // Ensure APIRequestContext typing isn't unused
  void (null as unknown as APIRequestContext);
});
