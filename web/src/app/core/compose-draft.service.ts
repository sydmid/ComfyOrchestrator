import { Injectable, signal } from '@angular/core';

@Injectable({ providedIn: 'root' })
export class ComposeDraftService {
  readonly mode = signal<'batch' | 'single'>('batch');
  readonly selectedTemplateId = signal('');
  readonly promptText = signal('cinematic neon street at night');
  readonly previousPromptBeforeExpand = signal<string | null>(null);
  readonly seedMode = signal<'random' | 'fixed'>('random');
  readonly randomSeedCount = signal(3);
  readonly fixedSeedsText = signal('42, 101');
  readonly paramValues = signal<Record<string, unknown>>({});
  readonly selectedAssets = signal<Record<string, string[]>>({});
  readonly selectedPresetKeys = signal<string[]>([]);
  readonly sceneBoardId = signal<string>('');
  readonly shotCode = signal<string>('');
  readonly lookbookSubjectId = signal<string>('');
}
