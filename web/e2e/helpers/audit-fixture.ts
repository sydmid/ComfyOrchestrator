import { test as base, expect, type Page } from '@playwright/test';
import { API_BASE, MOCK_BASE, resetTestEnv } from '../fixtures';

export { API_BASE, MOCK_BASE, resetTestEnv, expect };

export interface AuditMonitor {
  allowConsoleError(pattern: RegExp): void;
  allowApi5xx(pattern: RegExp): void;
  getPageErrors(): string[];
  getConsoleErrors(): string[];
  getServerErrors(): string[];
}

export const test = base.extend<{ auditMonitor: AuditMonitor }>({
  auditMonitor: [
    async ({ page }: { page: Page }, use) => {
      const pageErrors: string[] = [];
      const consoleErrors: string[] = [];
      const serverErrors: string[] = [];
      const allowedConsolePatterns: RegExp[] = [];
      const allowed5xxPatterns: RegExp[] = [];

      const onPageError = (err: Error) => {
        pageErrors.push(`${err.name}: ${err.message}`);
      };

      const onConsole = (msg: import('@playwright/test').ConsoleMessage) => {
        if (msg.type() === 'error') {
          const text = msg.text();
          if (!allowedConsolePatterns.some((re) => re.test(text))) {
            consoleErrors.push(text);
          }
        }
      };

      const onResponse = (res: import('@playwright/test').Response) => {
        const url = res.url();
        const status = res.status();
        const isApi = url.includes('/api/');
        const isHub = url.includes('/hubs/studio');
        if (isApi && status >= 500) {
          const entry = `${status} ${res.request().method()} ${url}`;
          if (!allowed5xxPatterns.some((re) => re.test(entry))) {
            serverErrors.push(entry);
          }
        } else if (isHub && status >= 400) {
          const entry = `Hub ${status} ${res.request().method()} ${url}`;
          if (!allowed5xxPatterns.some((re) => re.test(entry))) {
            serverErrors.push(entry);
          }
        }
      };

      const onRequestFailed = (req: import('@playwright/test').Request) => {
        const url = req.url();
        if (url.includes('/hubs/studio/negotiate')) {
          const failure = req.failure()?.errorText ?? 'unknown';
          const entry = `Hub negotiate failed: ${req.method()} ${url} (${failure})`;
          if (!allowed5xxPatterns.some((re) => re.test(entry))) {
            serverErrors.push(entry);
          }
        }
      };

      page.on('pageerror', onPageError);
      page.on('console', onConsole);
      page.on('response', onResponse);
      page.on('requestfailed', onRequestFailed);

      const monitor: AuditMonitor = {
        allowConsoleError(pattern: RegExp) {
          allowedConsolePatterns.push(pattern);
        },
        allowApi5xx(pattern: RegExp) {
          allowed5xxPatterns.push(pattern);
        },
        getPageErrors: () => [...pageErrors],
        getConsoleErrors: () => [...consoleErrors],
        getServerErrors: () => [...serverErrors],
      };

      await use(monitor);

      page.off('pageerror', onPageError);
      page.off('console', onConsole);
      page.off('response', onResponse);
      page.off('requestfailed', onRequestFailed);

      const failures: string[] = [];
      if (pageErrors.length > 0) {
        failures.push(`Uncaught pageerror(s):\n  - ${pageErrors.join('\n  - ')}`);
      }
      if (consoleErrors.length > 0) {
        failures.push(`Unexpected console.error(s):\n  - ${consoleErrors.join('\n  - ')}`);
      }
      if (serverErrors.length > 0) {
        failures.push(`Unexpected 5xx / SignalR hub error(s):\n  - ${serverErrors.join('\n  - ')}`);
      }
      expect(failures, failures.join('\n\n')).toEqual([]);
    },
    { auto: true },
  ],
});
