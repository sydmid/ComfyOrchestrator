import { test as base, expect } from '@playwright/test';

export const API_BASE = 'http://127.0.0.1:5081';
export const MOCK_BASE = 'http://127.0.0.1:8191';

export const test = base.extend({});
export { expect };

export async function resetTestEnv(request: import('@playwright/test').APIRequestContext) {
  await request.post(`${API_BASE}/api/__test/reset`);
  await request.post(`${MOCK_BASE}/__mock/reset`);
  // Wait for API heartbeat to reconnect to Mock
  for (let i = 0; i < 30; i++) {
    const r = await request.get(`${API_BASE}/api/server/status`);
    if (r.ok()) {
      const json = await r.json();
      if (json.state === 'Connected') return;
    }
    await new Promise(res => setTimeout(res, 150));
  }
}
