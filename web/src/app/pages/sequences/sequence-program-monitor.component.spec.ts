import { describe, expect, it } from 'vitest';
import { buildRoughCutSegments, formatSmpteTimecode } from './sequence-program-monitor.component';
import { FilmSequenceShotDto } from '../../core/models';

describe('SequenceProgramMonitor utilities (Phase E5 Mixed Still + Video Rough Cut)', () => {
  it('computes cumulative rough-cut segments across mixed Stills (holdDurationSec) and Video (trimStart..trimEnd)', () => {
    const shots: FilmSequenceShotDto[] = [
      {
        id: 's1',
        orderIndex: 0,
        outputClipId: 'c1',
        shotCode: 'SC01_010',
        trimStartSec: 0,
        trimEndSec: 0,
        holdDurationSec: 2.5,
        clip: {
          id: 'c1',
          mediaType: 'Image',
          prompt: 'still',
          durationMs: 0,
          width: 1080,
          height: 1920,
          status: 'Approved',
          videoUrl: '/c1.png',
          posterUrl: '/c1.jpg',
        },
      },
      {
        id: 's2',
        orderIndex: 1,
        outputClipId: 'c2',
        shotCode: 'SC01_020',
        trimStartSec: 0.4,
        trimEndSec: 2.2,
        holdDurationSec: 1.8,
        clip: {
          id: 'c2',
          mediaType: 'Video',
          prompt: 'video',
          durationMs: 3000,
          width: 1080,
          height: 1920,
          status: 'Approved',
          videoUrl: '/c2.mp4',
          posterUrl: '/c2.jpg',
        },
      },
    ];

    const segs = buildRoughCutSegments(shots);
    expect(segs.length).toBe(2);
    expect(segs[0].isStill).toBe(true);
    expect(segs[0].startSec).toBe(0);
    expect(segs[0].endSec).toBe(2.5);
    expect(segs[1].isStill).toBe(false);
    expect(segs[1].startSec).toBe(2.5);
    expect(segs[1].durationSec).toBeCloseTo(1.8, 3);
    expect(segs[1].endSec).toBeCloseTo(4.3, 3);
  });

  it('formats SMPTE non-drop frame timecode accurately for 24fps and 30fps', () => {
    expect(formatSmpteTimecode(0, 24)).toBe('00:00:00:00');
    expect(formatSmpteTimecode(1.5, 24)).toBe('00:00:01:12');
    expect(formatSmpteTimecode(2.5, 30)).toBe('00:00:02:15');
  });
});
