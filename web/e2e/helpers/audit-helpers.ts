import fs from 'node:fs';
import path from 'node:path';
import type { APIRequestContext, Locator, Page } from '@playwright/test';
import { API_BASE, expect } from './audit-fixture';

const fixturesDir = path.resolve(__dirname, '..', '..', '..', 'tests', 'fixtures', 'workflows');

export const TINY_PNG_BUFFER = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=',
  'base64'
);

export type MockTemplateKind = 'mock_t2v' | 'mock_t2i_image' | 'mock_i2v';

export async function seedTemplate(
  request: APIRequestContext,
  kind: MockTemplateKind,
  activate = true
): Promise<{ id: string; key: string; name: string }> {
  const workflowJson = fs.readFileSync(path.join(fixturesDir, `${kind}.api.json`), 'utf8');
  const descriptorJson = fs.readFileSync(path.join(fixturesDir, `${kind}.descriptor.json`), 'utf8');
  const res = await request.post(`${API_BASE}/api/templates/import`, {
    data: { workflowJson, descriptorJson, activate },
  });
  expect(res.ok(), `Failed to seed template ${kind}: ${res.status()}`).toBeTruthy();
  return res.json();
}

export async function assertImageLoaded(locator: Locator): Promise<void> {
  await expect(locator).toBeVisible();
  await expect
    .poll(
      async () =>
        locator.evaluate((el) => {
          const img = el as HTMLImageElement;
          return { complete: img.complete, naturalWidth: img.naturalWidth };
        }),
      { timeout: 10_000, intervals: [150] }
    )
    .toEqual({ complete: true, naturalWidth: expect.any(Number) });

  const dims = await locator.evaluate((el) => {
    const img = el as HTMLImageElement;
    return { complete: img.complete, naturalWidth: img.naturalWidth };
  });
  expect(dims.complete).toBe(true);
  expect(dims.naturalWidth).toBeGreaterThan(0);
}

export async function assertVideoPlayable(
  locator: Locator,
  expectedWidth?: number,
  expectedHeight?: number
): Promise<void> {
  await expect(locator).toBeVisible();
  await expect
    .poll(
      async () =>
        locator.evaluate((el) => {
          const v = el as HTMLVideoElement;
          return {
            readyState: v.readyState,
            videoWidth: v.videoWidth,
            videoHeight: v.videoHeight,
          };
        }),
      { timeout: 15_000, intervals: [200] }
    )
    .toMatchObject({
      readyState: expect.any(Number),
      videoWidth: expect.any(Number),
      videoHeight: expect.any(Number),
    });

  await expect
    .poll(
      async () =>
        locator.evaluate((el) => {
          const v = el as HTMLVideoElement;
          return v.readyState >= 1 && v.videoWidth > 0;
        }),
      { timeout: 15_000, intervals: [200] }
    )
    .toBe(true);

  if (expectedWidth !== undefined || expectedHeight !== undefined) {
    const dims = await locator.evaluate((el) => {
      const v = el as HTMLVideoElement;
      return { videoWidth: v.videoWidth, videoHeight: v.videoHeight };
    });
    if (expectedWidth !== undefined) {
      expect(dims.videoWidth).toBe(expectedWidth);
    }
    if (expectedHeight !== undefined) {
      expect(dims.videoHeight).toBe(expectedHeight);
    }
  }
}

export async function readDownloadedText(
  page: Page,
  triggerFn: () => Promise<void>
): Promise<{ filename: string; text: string }> {
  const [download] = await Promise.all([page.waitForEvent('download'), triggerFn()]);
  const filename = download.suggestedFilename();
  const stream = await download.createReadStream();
  const chunks: Buffer[] = [];
  for await (const chunk of stream) {
    chunks.push(Buffer.isBuffer(chunk) ? chunk : Buffer.from(chunk));
  }
  await download.delete();
  return { filename, text: Buffer.concat(chunks).toString('utf8') };
}
