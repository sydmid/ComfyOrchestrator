import fs from 'node:fs';
import path from 'node:path';

export default async function globalSetup() {
  const mediaRoot = path.resolve(__dirname, '..', '.e2e-tmp', 'media');
  fs.mkdirSync(mediaRoot, { recursive: true });
}
