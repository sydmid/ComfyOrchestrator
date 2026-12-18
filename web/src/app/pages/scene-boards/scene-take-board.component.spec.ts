import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { describe, expect, it } from 'vitest';
import { SceneTakeBoardComponent } from './scene-take-board.component';
import { OutputClip, QueueJob } from '../../core/models';

function makeClip(id: string, shotCode: string | null, prompt = 'test'): OutputClip {
  return {
    id,
    jobId: `job-${id}`,
    jobRunId: `run-${id}`,
    projectId: 'proj-1',
    status: 'Inbox',
    mediaType: 'Video',
    statusChangedAt: new Date().toISOString(),
    sizeBytes: 1024,
    durationMs: 2500,
    width: 720,
    height: 1280,
    fps: 24,
    videoCodec: 'h264',
    hasAudio: false,
    prompt,
    templateKey: 'mock-t2v',
    templateVersion: 1,
    shotCode,
    ingestedAt: new Date().toISOString(),
    videoUrl: `/media/${id}.mp4`,
    posterUrl: `/media/${id}.jpg`,
    tags: [],
  };
}

describe('SceneTakeBoardComponent (Phase E3 Story Order & Live Rendering Lanes)', () => {
  it('sorts shot lanes in ascending natural story order with Unassigned Shot last and merges active rendering jobs', () => {
    TestBed.configureTestingModule({
      imports: [SceneTakeBoardComponent],
      providers: [provideHttpClient()],
    });
    const fixture = TestBed.createComponent(SceneTakeBoardComponent);
    fixture.componentRef.setInput('aspectProfile', '9:16');
    fixture.componentRef.setInput('clips', [
      makeClip('c100', 'SC04_100'),
      makeClip('cUn', null),
      makeClip('c020', 'SC04_020'),
      makeClip('c005', 'SC04_005'),
    ]);
    const activeJob: QueueJob = {
      id: 'job-030',
      projectId: 'proj-1',
      templateId: 'tpl-1',
      state: 'Running',
      queueOrder: 1024,
      attemptCount: 1,
      maxAttempts: 3,
      cancelRequested: false,
      createdAt: new Date().toISOString(),
      assets: [],
      shotCode: 'SC04_030',
      prompt: 'neon reflection beat',
    };
    fixture.componentRef.setInput('activeJobs', [activeJob]);
    fixture.detectChanges();

    const codes = fixture.componentInstance.groupedClips().map(g => g.shotCode);
    expect(codes).toEqual(['SC04_005', 'SC04_020', 'SC04_030', 'SC04_100', 'Unassigned Shot']);

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('[data-testid="sb-rendering-card-job-030"]')).toBeTruthy();
  });
});
