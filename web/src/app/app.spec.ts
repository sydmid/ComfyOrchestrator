import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { signal } from '@angular/core';
import { Subject } from 'rxjs';
import { App } from './app';
import { StudioRealtimeService } from './core/studio-realtime.service';
import { JobProgressEvent, ServerStatus, StudioAlertEvent } from './core/models';

describe('App', () => {
  const mockRealtime = {
    serverStatus: signal<ServerStatus>({ state: 'Connected', mode: 'Mock', queuePaused: false }),
    progressByJob: signal<Record<string, JobProgressEvent>>({}),
    alerts: signal<StudioAlertEvent[]>([]),
    hubConnected: signal(true),
    queueDirty$: new Subject<void>(),
    clipReady$: new Subject<{ clipId: string; jobId: string }>(),
    reelAssembled$: new Subject<{ reelId: string; status: string }>(),
    reelFailed$: new Subject<{ reelId: string; error: string }>(),
    clipUpscaled$: new Subject<{ clipId: string; upscaleStatus: string }>(),
    sequenceAssembled$: new Subject<{ sequenceId: string; status: string }>(),
    sequenceFailed$: new Subject<{ sequenceId: string; error: string }>(),
    start: () => {},
    dismissAlert: () => {},
    refreshStatus: () => {},
  };

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [
        provideRouter([]),
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: StudioRealtimeService, useValue: mockRealtime },
      ],
    }).compileComponents();
  });

  it('should create the app', () => {
    const fixture = TestBed.createComponent(App);
    const app = fixture.componentInstance;
    expect(app).toBeTruthy();
  });

  it('should render brand and primary navigation shell', async () => {
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const compiled = fixture.nativeElement as HTMLElement;
    expect(compiled.querySelector('.brand')?.textContent?.trim()).toBe('◆ComfyOrchestrator');
    expect(compiled.querySelector('nav[aria-label="Primary"]')).toBeTruthy();
    expect(compiled.querySelector('.pinned-nav')?.textContent).toContain('Gallery');
    expect(compiled.querySelector('.pinned-nav')?.textContent).toContain('Queue');
    expect(compiled.querySelector('.workspace-stack .sub-nav')).toBeTruthy();
    expect(compiled.querySelector('.conn-btn')?.textContent?.trim()).toBe('');
    expect(compiled.querySelector('.conn-popover')?.textContent).toContain('Free VRAM');
  });
});
