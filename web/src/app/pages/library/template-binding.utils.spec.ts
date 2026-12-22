import { describe, expect, it } from 'vitest';
import { Asset, WorkflowTemplate } from '../../core/models';
import { matchTemplatesForAsset } from './template-binding.utils';

function makeAsset(mediaType: Asset['mediaType']): Asset {
  return {
    id: 'asset-1',
    mediaType,
    originalFileName: `test.${mediaType.toLowerCase()}`,
    sha256: 'abc',
    sizeBytes: 100,
    mimeType: 'application/octet-stream',
    origin: 'Upload',
    createdAt: '2026-01-01T00:00:00Z',
    contentUrl: '/api/assets/asset-1/content',
    tags: [],
  };
}

function makeTemplate(
  id: string,
  isActive: boolean,
  mediaSlots: { name: string; accepts: ('Image' | 'Video' | 'Audio')[]; max?: number }[]
): WorkflowTemplate {
  return {
    id,
    key: id,
    version: 1,
    kind: 'i2v',
    displayName: id,
    isActive,
    createdAt: '2026-01-01T00:00:00Z',
    descriptor: {
      schemaVersion: 1,
      key: id,
      kind: 'i2v',
      bindings: [
        { name: 'prompt', type: 'text' },
        ...mediaSlots.map(s => ({
          name: s.name,
          type: 'media' as const,
          media: {
            accepts: s.accepts,
            cardinality: { min: 0, max: s.max ?? 1 },
          },
        })),
      ],
    },
  };
}

describe('matchTemplatesForAsset', () => {
  it('returns empty array when no active templates accept the asset mediaType', () => {
    const inactiveImg = makeTemplate('inactive-i2v', false, [{ name: 'start_image', accepts: ['Image'] }]);
    const activeImg = makeTemplate('active-i2v', true, [{ name: 'start_image', accepts: ['Image'] }]);
    expect(matchTemplatesForAsset(makeAsset('Video'), [inactiveImg, activeImg])).toEqual([]);
  });

  it('matches 1-slot Image template and ignores inactive templates', () => {
    const inactive = makeTemplate('inactive-i2v', false, [{ name: 'start_image', accepts: ['Image'] }]);
    const active = makeTemplate('active-i2v', true, [{ name: 'start_image', accepts: ['Image'] }]);
    const res = matchTemplatesForAsset(makeAsset('Image'), [inactive, active]);
    expect(res).toHaveLength(1);
    expect(res[0].template.id).toBe('active-i2v');
    expect(res[0].matchingSlots.map(s => s.name)).toEqual(['start_image']);
  });

  it('matches multi-slot Image template (start_image + end_image) without guessing', () => {
    const fl2v = makeTemplate('fl2v', true, [
      { name: 'start_image', accepts: ['Image'] },
      { name: 'end_image', accepts: ['Image'] },
      { name: 'motion_ref', accepts: ['Video'] },
    ]);
    const res = matchTemplatesForAsset(makeAsset('Image'), [fl2v]);
    expect(res).toHaveLength(1);
    expect(res[0].matchingSlots.map(s => s.name)).toEqual(['start_image', 'end_image']);
  });

  it('matches Video, Audio, and wildcard (empty accepts) slots', () => {
    const v2v = makeTemplate('v2v', true, [{ name: 'source_video', accepts: ['Video'] }]);
    const audioTpl = makeTemplate('a2v', true, [{ name: 'audio_track', accepts: ['Audio'] }]);
    const wildTpl = makeTemplate('wild', true, [{ name: 'any_ref', accepts: [] }]);

    expect(matchTemplatesForAsset(makeAsset('Video'), [v2v, audioTpl, wildTpl]).map(m => m.template.id)).toEqual([
      'v2v',
      'wild',
    ]);
    expect(matchTemplatesForAsset(makeAsset('Audio'), [v2v, audioTpl, wildTpl]).map(m => m.template.id)).toEqual([
      'a2v',
      'wild',
    ]);
  });
});
