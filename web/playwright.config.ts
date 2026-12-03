import { defineConfig } from '@playwright/test';
import fs from 'node:fs';
import path from 'node:path';

const repoRoot = path.resolve(__dirname, '..');
const e2eMediaRoot = path.resolve(__dirname, '.e2e-tmp', 'media');
const localFfmpeg = path.join(repoRoot, 'tools', 'ffmpeg', 'ffmpeg.exe');
const localFfprobe = path.join(repoRoot, 'tools', 'ffmpeg', 'ffprobe.exe');
const ffmpegPath = fs.existsSync(localFfmpeg) ? localFfmpeg : 'ffmpeg';
const ffprobePath = fs.existsSync(localFfprobe) ? localFfprobe : 'ffprobe';

export default defineConfig({
  testDir: './e2e',
  testIgnore: 'live-smoke.spec.ts',
  fullyParallel: false,
  workers: 1,
  retries: 0,
  timeout: 45_000,
  reporter: [['list']],
  globalSetup: './e2e/global-setup.ts',
  globalTeardown: './e2e/global-teardown.ts',
  use: {
    baseURL: 'http://127.0.0.1:4201',
    channel: 'chrome',
    headless: true,
    trace: 'retain-on-failure',
  },
  webServer: [
    {
      command: `dotnet run --no-build --project "${path.join(repoRoot, 'src', 'ComfyOrchestrator.MockComfy')}" -- --urls=http://127.0.0.1:8191 --Mock:StepDelayMs=25 --Mock:TotalSteps=6`,
      url: 'http://127.0.0.1:8191/system_stats',
      reuseExistingServer: false,
      timeout: 30_000,
    },
    {
      command: `dotnet run --no-build --project "${path.join(repoRoot, 'src', 'ComfyOrchestrator.Api')}" -- --urls=http://127.0.0.1:5081`,
      url: 'http://127.0.0.1:5081/api/healthz',
      reuseExistingServer: false,
      timeout: 30_000,
      env: {
        ASPNETCORE_ENVIRONMENT: 'Testing',
        Storage__MediaRoot: e2eMediaRoot,
        ComfyUi__BaseUrl: 'http://127.0.0.1:8191',
        ComfyUi__HeartbeatSeconds: '1',
        ComfyUi__WsBackoffMinMs: '100',
        Queue__IdleWakeMs: '100',
        Queue__PollIntervalMs: '100',
        Media__FfmpegPath: ffmpegPath,
        Media__FfprobePath: ffprobePath,
      },
    },
    {
      command: 'npx ng serve --port 4201 --host 127.0.0.1 --proxy-config proxy.e2e.conf.json',
      url: 'http://127.0.0.1:4201',
      reuseExistingServer: false,
      timeout: 60_000,
    },
  ],
});
