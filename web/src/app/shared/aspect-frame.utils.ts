export type AspectProfile = '16:9' | '2.39:1' | '1.85:1' | '9:16' | '1:1';

export function normalizeAspectProfile(raw?: string | null): AspectProfile {
  const trimmed = (raw ?? '').trim();
  switch (trimmed) {
    case '9:16':
    case '2.39:1':
    case '1.85:1':
    case '1:1':
    case '16:9':
      return trimmed;
    default:
      return '16:9';
  }
}

export function aspectCssRatio(profile?: string | null): string {
  switch (normalizeAspectProfile(profile)) {
    case '9:16':
      return '9 / 16';
    case '2.39:1':
      return '239 / 100';
    case '1.85:1':
      return '185 / 100';
    case '1:1':
      return '1 / 1';
    case '16:9':
    default:
      return '16 / 9';
  }
}

export function aspectNumericRatio(profile?: string | null): number {
  switch (normalizeAspectProfile(profile)) {
    case '9:16':
      return 9 / 16;
    case '2.39:1':
      return 2.39;
    case '1.85:1':
      return 1.85;
    case '1:1':
      return 1.0;
    case '16:9':
    default:
      return 16 / 9;
  }
}

export function inferClipAspectProfile(width?: number | null, height?: number | null): AspectProfile {
  if (!width || !height || width <= 0 || height <= 0) return '16:9';
  const ratio = width / height;
  if (ratio < 0.75) return '9:16';
  if (ratio < 1.2) return '1:1';
  if (ratio > 2.15) return '2.39:1';
  if (ratio > 1.81 && ratio <= 1.92) return '1.85:1';
  return '16:9';
}

/**
 * Returns true when rendering a clip with `object-fit: cover` inside `targetProfile`
 * would crop more than 12% of the frame (e.g., 9:16 vertical clip inside 16:9 or vice-versa),
 * signaling the container to switch to safe letterbox/pillarbox (`object-fit: contain`).
 */
export function shouldContainInFrame(
  clipWidth?: number | null,
  clipHeight?: number | null,
  targetProfile?: string | null
): boolean {
  if (!clipWidth || !clipHeight || clipWidth <= 0 || clipHeight <= 0) return false;
  const clipRatio = clipWidth / clipHeight;
  const frameRatio = aspectNumericRatio(targetProfile);
  const relDiff = Math.abs(clipRatio - frameRatio) / frameRatio;
  return relDiff > 0.12;
}

export function gridMinColumnPx(profile?: string | null): number {
  const norm = normalizeAspectProfile(profile);
  if (norm === '9:16') return 175;
  if (norm === '1:1') return 205;
  return 245;
}
