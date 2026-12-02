import fs from 'node:fs';
import path from 'node:path';

export default async function globalTeardown() {
  const tmpDir = path.resolve(__dirname, '..', '.e2e-tmp');
  for (let i = 0; i < 5; i++) {
    try {
      fs.rmSync(tmpDir, { recursive: true, force: true });
      break;
    } catch {
      await new Promise(r => setTimeout(r, 300));
    }
  }
}
