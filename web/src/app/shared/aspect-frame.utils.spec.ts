import { describe, expect, it } from 'vitest';
import {
  aspectCssRatio,
  aspectNumericRatio,
  gridMinColumnPx,
  inferClipAspectProfile,
  normalizeAspectProfile,
  shouldContainInFrame,
} from './aspect-frame.utils';

describe('aspect-frame.utils', () => {
  it('normalizes known aspect profiles and falls back to 16:9', () => {
    expect(normalizeAspectProfile('9:16')).toBe('9:16');
    expect(normalizeAspectProfile('2.39:1')).toBe('2.39:1');
    expect(normalizeAspectProfile('1.85:1')).toBe('1.85:1');
    expect(normalizeAspectProfile('unknown')).toBe('16:9');
    expect(aspectCssRatio('2.39:1')).toBe('239 / 100');
  });

  it('infers vertical 9:16, scope 2.39:1, and widescreen 16:9 from pixel dimensions', () => {
    expect(inferClipAspectProfile(384, 672)).toBe('9:16');
    expect(inferClipAspectProfile(1080, 1920)).toBe('9:16');
    expect(inferClipAspectProfile(1920, 804)).toBe('2.39:1');
    expect(inferClipAspectProfile(1920, 1080)).toBe('16:9');
    expect(inferClipAspectProfile(1024, 1024)).toBe('1:1');
  });

  it('triggers pillarbox/letterbox contain when clip and container ratios diverge > 12%', () => {
    // 9:16 clip (384x672) inside 9:16 container -> exact match, no contain needed
    expect(shouldContainInFrame(384, 672, '9:16')).toBe(false);
    // 9:16 clip inside 16:9 container -> must contain to prevent cropping top/bottom
    expect(shouldContainInFrame(384, 672, '16:9')).toBe(true);
    // 2.39:1 clip (1280x536) inside 16:9 container -> differs by ~34%, must letterbox
    expect(shouldContainInFrame(1280, 536, '16:9')).toBe(true);
    // 2.39:1 clip inside 2.39:1 container -> exact match
    expect(shouldContainInFrame(1920, 804, '2.39:1')).toBe(false);
  });

  it('provides compact portrait column widths for 9:16 boards', () => {
    expect(gridMinColumnPx('9:16')).toBe(175);
    expect(gridMinColumnPx('2.39:1')).toBe(245);
    expect(aspectNumericRatio('9:16')).toBeCloseTo(0.5625, 4);
  });
});
