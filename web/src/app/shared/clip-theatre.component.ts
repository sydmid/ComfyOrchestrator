import { JsonPipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  HostListener,
  QueryList,
  ViewChildren,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import {
  FilmSequenceSummary,
  MaterialKit,
  OutputClip,
  SceneBoard,
} from '../core/models';
import { StudioApiService } from '../core/studio-api.service';
import { StudioFeedbackService } from '../core/studio-feedback.service';
import { TaxonomyStoreService } from '../core/taxonomy-store.service';
import { ClipAbCompareComponent } from './clip-ab-compare.component';

@Component({
  selector: 'app-clip-theatre',
  standalone: true,
  imports: [FormsModule, JsonPipe, ClipAbCompareComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (activeClip(); as clip) {
      <div class="theatre-backdrop" data-testid="theatre-modal" (click)="closeTheatre()">
        <div class="theatre-dialog" (click)="$event.stopPropagation()">
          <div class="theatre-media">
            @if (clip.mediaType === 'Image') {
              <img
                class="theatre-img"
                data-testid="theatre-image"
                [src]="clip.mediaUrl || clip.videoUrl"
                [alt]="clip.prompt || 'Generated concept image'" />
            } @else {
              <video
                #theatreVideo
                data-testid="theatre-video"
                [src]="clip.videoUrl"
                [poster]="clip.posterUrl"
                controls
                autoplay
                loop
                playsinline>
              </video>
            }
            <div class="theatre-nav">
              <button type="button" class="btn sm" (click)="stepTheatre(-1)" [disabled]="activeIndex() <= 0">← Prev (k)</button>
              @if (clip.mediaType !== 'Image') {
                <div class="shuttle-bar" data-testid="theatre-shuttle-bar">
                  <button type="button" class="btn sm" title="Step -1 frame (Shift+←)" data-testid="theatre-frame-back" (click)="stepFrame(-1)">-1f</button>
                  @for (rate of [0.5, 1, 2]; track rate) {
                    <button
                      type="button"
                      class="btn sm"
                      [class.primary]="playbackRate() === rate"
                      [attr.data-testid]="'theatre-rate-' + rate"
                      (click)="setPlaybackRate(rate)">
                      {{ rate }}×
                    </button>
                  }
                  <button type="button" class="btn sm" title="Step +1 frame (Shift+→)" data-testid="theatre-frame-fwd" (click)="stepFrame(1)">+1f</button>
                </div>
              }
              <span class="muted">{{ activeIndex() + 1 }} / {{ clips().length }}</span>
              <button type="button" class="btn sm" (click)="stepTheatre(1)" [disabled]="activeIndex() >= clips().length - 1">Next (j) →</button>
            </div>

            @if (siblingTakes().length > 1) {
              <div class="version-strip" data-testid="theatre-version-strip">
                <span class="ver-lbl">Shot {{ clip.shotCode }} Takes ({{ siblingTakes().length }}):</span>
                <div class="ver-pills">
                  @for (sib of siblingTakes(); track sib.id; let idx = $index) {
                    <button
                      type="button"
                      class="ver-pill"
                      [class.active]="sib.id === clip.id"
                      [class.ok]="sib.status === 'Approved'"
                      [attr.data-testid]="'theatre-ver-' + idx"
                      (click)="clipIdChange.emit(sib.id)">
                      v{{ idx + 1 }} · {{ sib.status }}
                    </button>
                  }
                </div>
                <button
                  type="button"
                  class="btn sm primary"
                  data-testid="theatre-ab-compare-btn"
                  (click)="abCompareOpen.set(true)">
                  ⊞ Compare A/B (c)
                </button>
              </div>
            }
          </div>

          <div class="theatre-side">
            <div class="side-head">
              <span class="badge accent" data-testid="theatre-status">{{ clip.status }}</span>
              <div class="head-actions">
                <button type="button" class="btn sm" aria-label="Keyboard shortcuts" (click)="showHelp.set(!showHelp())" title="Keyboard shortcuts">?</button>
                <button type="button" class="btn sm" data-testid="theatre-close-btn" (click)="closeTheatre()">Close (Esc)</button>
              </div>
            </div>

            @if (showHelp()) {
              <div class="help-box">
                <div><kbd>j</kbd>/<kbd>k</kbd> or <kbd>←</kbd>/<kbd>→</kbd> Navigate · <kbd>l</kbd> Shuttle Speed · <kbd>c</kbd> A/B Compare</div>
                <div><kbd>Shift</kbd>+<kbd>←</kbd>/<kbd>→</kbd> Step ±1 frame · <kbd>Space</kbd> Play/Pause</div>
                <div><kbd>s</kbd> Star · <kbd>a</kbd> Approve · <kbd>p</kbd> Publish · <kbd>x</kbd> Archive · <kbd>i</kbd> Inbox</div>
                <div><kbd>z</kbd> Undo · <kbd>r</kbd> Re-run · <kbd>f</kbd> Extract frame · <kbd>Ctrl+S</kbd> Save</div>
              </div>
            }

            <div class="triage-btns">
              <button type="button" class="btn sm" (click)="setClipStatus(clip, 'Starred')">★ Star (s)</button>
              <button type="button" class="btn sm primary" (click)="setClipStatus(clip, 'Approved')">✓ Approve (a)</button>
              <button type="button" class="btn sm" (click)="setClipStatus(clip, 'Published')">↗ Publish (p)</button>
              <button type="button" class="btn sm danger" (click)="setClipStatus(clip, 'Archived')">Archive (x)</button>
              @if (undoStack().length > 0) {
                <button type="button" class="btn sm" (click)="undoStatus()">Undo (z)</button>
              }
            </div>

            <div class="loop-btns">
              <button type="button" class="btn sm" data-testid="rerun-btn" (click)="rerun(clip)">↻ Re-run New Seed (r)</button>
              @if (clip.mediaType !== 'Image') {
                <button type="button" class="btn sm" data-testid="extract-frame-btn" (click)="extractFrame(clip)">⊞ Extract Frame (f)</button>
              }
              @if (clip.mediaType === 'Image') {
                <button type="button" class="btn sm primary" data-testid="promote-asset-btn" (click)="promoteToAsset(clip)">↗ Promote to I2V Asset</button>
              }
              @if (promotedAssetId(); as aid) {
                <button type="button" class="btn sm" (click)="useFrameInCompose(aid, clip)">Use in Compose →</button>
              }
              <button type="button" class="btn sm" data-testid="theatre-open-node-editor-btn" (click)="openInNodeEditor(clip)">
                ◆ Open in Node Editor
              </button>
            </div>

            @if (sequences().length > 0) {
              <div class="send-seq-row">
                <select class="input" aria-label="Target sequence" data-testid="theatre-send-seq-select" [ngModel]="targetSequenceId()" (ngModelChange)="targetSequenceId.set($event)">
                  <option value="">Send to Sequence…</option>
                  @for (seq of sequences(); track seq.id) {
                    <option [value]="seq.id">{{ seq.title }} ({{ seq.shotCount }} shots)</option>
                  }
                </select>
                <button type="button" class="btn sm" data-testid="theatre-send-seq-btn" [disabled]="!targetSequenceId() || sendingToSeq()" (click)="sendToSequence(clip)">
                  {{ sendingToSeq() ? 'Sending…' : 'Send' }}
                </button>
              </div>
            }

            @if (actionMsg()) {
              <div class="badge ok" data-testid="theatre-action-msg">{{ actionMsg() }}</div>
            }

            <div class="field">
              <label for="clip-tags">Tags (comma separated)</label>
              <input id="clip-tags" class="input" [ngModel]="tagsDraft()" (ngModelChange)="tagsDraft.set($event)" />
            </div>

            <div class="field">
              <label for="clip-note">Note / Published URL</label>
              <input id="clip-note" class="input" [ngModel]="noteDraft()" (ngModelChange)="noteDraft.set($event)" placeholder="Social caption or notes..." />
            </div>

            @if (isFilmContext()) {
              <div class="field">
                <label>Film Scene Board & Shot Code</label>
                <select class="input" aria-label="Clip Scene Board" [ngModel]="sceneBoardDraft()" (ngModelChange)="sceneBoardDraft.set($event)">
                  <option value="">(None)</option>
                  @for (sb of sceneBoards(); track sb.id) {
                    <option [value]="sb.id">{{ sb.sceneNumber }} · {{ sb.title }}</option>
                  }
                </select>
                <input class="input" [ngModel]="shotCodeDraft()" (ngModelChange)="shotCodeDraft.set($event)" placeholder="Shot code (e.g. SC01_010)" />
              </div>

              <details class="reel-collapse">
                <summary>Reel Factory Tagging (Material Kit & Archetype)</summary>
                <div class="field" style="margin-top: 6px;">
                  <select class="input" aria-label="Clip Material Kit" [ngModel]="kitDraft()" (ngModelChange)="kitDraft.set($event)">
                    <option value="">(None)</option>
                    @for (k of materialKits(); track k.id) {
                      <option [value]="k.id">{{ k.nameEn }}</option>
                    }
                  </select>
                  <select class="input" aria-label="Clip Shot Archetype" [ngModel]="archetypeDraft()" (ngModelChange)="archetypeDraft.set($event)">
                    <option value="">(None)</option>
                    @for (a of archetypes(); track a.value) {
                      <option [value]="a.value">{{ a.label }}</option>
                    }
                  </select>
                  <input class="input" dir="auto" [ngModel]="cueDraft()" (ngModelChange)="cueDraft.set($event)" placeholder="Visual cue summary for ElevenLabs..." />
                </div>
              </details>
            } @else {
              <div class="field">
                <label>Reel Factory Tagging (Material Kit & Archetype)</label>
                <select class="input" aria-label="Clip Material Kit" [ngModel]="kitDraft()" (ngModelChange)="kitDraft.set($event)">
                  <option value="">(None)</option>
                  @for (k of materialKits(); track k.id) {
                    <option [value]="k.id">{{ k.nameEn }}</option>
                  }
                </select>
                <select class="input" aria-label="Clip Shot Archetype" [ngModel]="archetypeDraft()" (ngModelChange)="archetypeDraft.set($event)">
                  <option value="">(None)</option>
                  @for (a of archetypes(); track a.value) {
                    <option [value]="a.value">{{ a.label }}</option>
                  }
                </select>
                <input class="input" dir="auto" [ngModel]="cueDraft()" (ngModelChange)="cueDraft.set($event)" placeholder="Visual cue summary for ElevenLabs..." />
              </div>

              <div class="field">
                <label>Film Scene Board & Shot Code</label>
                <select class="input" aria-label="Clip Scene Board" [ngModel]="sceneBoardDraft()" (ngModelChange)="sceneBoardDraft.set($event)">
                  <option value="">(None)</option>
                  @for (sb of sceneBoards(); track sb.id) {
                    <option [value]="sb.id">{{ sb.sceneNumber }} · {{ sb.title }}</option>
                  }
                </select>
                <input class="input" [ngModel]="shotCodeDraft()" (ngModelChange)="shotCodeDraft.set($event)" placeholder="Shot code (e.g. SC01_010)" />
              </div>
            }

            <div class="sticky-save-bar">
              @if (isDirty()) {
                <span class="badge warn" data-testid="dirty-badge">Unsaved changes</span>
              }
              <button type="button" class="btn sm primary" data-testid="theatre-save-btn" (click)="saveAllMetadata(clip)">
                Save Metadata (Ctrl+S)
              </button>
            </div>

            @if (provenance(); as prov) {
              <div class="prov-box" data-testid="provenance-panel">
                <h4>Provenance</h4>
                <div class="prov-row"><strong>Template:</strong> {{ prov['templateKey'] }} v{{ prov['templateVersion'] }}</div>
                <div class="prov-row"><strong>Seed:</strong> {{ prov['seed'] }}</div>
                <div class="prov-row"><strong>Prompt:</strong> {{ prov['prompt'] }}</div>
                @if (prov['parentClipId']) {
                  <div class="prov-row"><strong>Parent Clip:</strong> {{ prov['parentClipId'] }}</div>
                }
                <details>
                  <summary>Frozen Workflow JSON</summary>
                  <pre>{{ prov['resolvedWorkflow'] | json }}</pre>
                </details>
              </div>
            }
          </div>
        </div>
      </div>

      @if (abCompareOpen() && abCandidates().length >= 2) {
        <app-clip-ab-compare
          [candidates]="abCandidates()"
          [initialAId]="clip.id"
          [aspectProfile]="activeSceneAspect()"
          (clipsUpdated)="onAbClipsUpdated($event)"
          (closed)="abCompareOpen.set(false)" />
      }
    }
  `,
  styles: [`
    .theatre-backdrop {
      position: fixed; inset: 0; background: rgba(0, 0, 0, 0.82); z-index: 100;
      display: grid; place-items: center; padding: 20px;
    }
    .theatre-dialog {
      background: var(--surface); border: 1px solid var(--border); border-radius: 12px;
      width: min(1180px, 100%); max-height: 92vh; display: grid; grid-template-columns: 1fr 380px; overflow: hidden;
    }
    @media (max-width: 900px) { .theatre-dialog { grid-template-columns: 1fr; overflow-y: auto; } }
    .theatre-media { background: #000; display: flex; flex-direction: column; justify-content: space-between; padding: 12px; gap: 8px; }
    .theatre-media video, .theatre-media img.theatre-img { max-height: 70vh; width: 100%; object-fit: contain; }
    .theatre-nav { display: flex; justify-content: space-between; align-items: center; padding-top: 4px; gap: 8px; flex-wrap: wrap; }
    .shuttle-bar { display: flex; gap: 4px; align-items: center; }
    .version-strip {
      display: flex; align-items: center; justify-content: space-between; gap: 8px; flex-wrap: wrap;
      padding: 6px 8px; border-radius: 8px; background: rgba(255, 255, 255, 0.05); border: 1px solid var(--border);
    }
    .ver-lbl { font-size: 11px; color: var(--muted); font-weight: 600; }
    .ver-pills { display: flex; gap: 4px; flex-wrap: wrap; flex: 1; }
    .ver-pill {
      font-size: 11px; padding: 2px 8px; border-radius: 999px; border: 1px solid var(--border);
      background: rgba(255, 255, 255, 0.04); color: var(--text); cursor: pointer;
      &.active { border-color: var(--accent); background: rgba(99, 102, 241, 0.25); font-weight: 600; }
      &.ok { border-color: #10b981; }
    }
    .theatre-side { padding: 16px; display: flex; flex-direction: column; gap: 12px; overflow-y: auto; border-left: 1px solid var(--border); }
    .side-head { display: flex; justify-content: space-between; align-items: center; }
    .head-actions { display: flex; gap: 6px; }
    .triage-btns, .loop-btns { display: flex; flex-wrap: wrap; gap: 6px; }
    .send-seq-row { display: flex; gap: 6px; align-items: center; select { flex: 1; } }
    .field { display: flex; flex-direction: column; gap: 4px; label { font-size: 11px; color: var(--muted); font-weight: 600; } }
    .reel-collapse { border: 1px solid var(--border); border-radius: 8px; padding: 6px 8px; summary { cursor: pointer; font-size: 11px; font-weight: 600; color: var(--muted); } }
    .help-box { background: var(--bg); padding: 8px 10px; border-radius: 8px; font-size: 12px; border: 1px solid var(--border); }
    kbd { background: var(--surface-2); border: 1px solid var(--border); border-radius: 4px; padding: 1px 5px; font-size: 11px; }
    .sticky-save-bar {
      position: sticky; bottom: 0; background: var(--surface); padding: 8px 0;
      border-top: 1px solid var(--border); display: flex; justify-content: space-between; align-items: center; gap: 8px;
    }
    .prov-box { background: var(--bg); padding: 10px; border-radius: 8px; border: 1px solid var(--border); font-size: 12px; }
    .prov-box h4 { margin: 0 0 6px; }
    .prov-row { margin-bottom: 4px; word-break: break-word; }
    .prov-box pre { max-height: 200px; overflow: auto; font-size: 11px; }
    .muted { color: var(--muted); font-size: 12px; }
  `],
})
export class ClipTheatreComponent {
  private readonly api = inject(StudioApiService);
  private readonly fb = inject(StudioFeedbackService);
  private readonly taxonomies = inject(TaxonomyStoreService);
  private readonly router = inject(Router);

  @ViewChildren('theatreVideo') theatreVideoEls!: QueryList<ElementRef<HTMLVideoElement>>;

  readonly clips = input<OutputClip[]>([]);
  readonly activeClipId = input<string | null>(null);
  readonly materialKits = input<MaterialKit[]>([]);
  readonly sceneBoards = input<SceneBoard[]>([]);
  readonly sequences = input<FilmSequenceSummary[]>([]);
  readonly domainContext = input<'auto' | 'film' | 'reels'>('auto');

  readonly isFilmContext = computed(() => {
    const ctx = this.domainContext();
    if (ctx === 'film') return true;
    if (ctx === 'reels') return false;
    const clip = this.activeClip();
    return !!(clip?.sceneBoardId && !clip?.materialKitId);
  });

  readonly closed = output<void>();
  readonly clipIdChange = output<string>();
  readonly clipUpdated = output<OutputClip>();
  readonly statusChanged = output<OutputClip>();
  readonly metadataSaved = output<OutputClip>();
  readonly dirtyChange = output<boolean>();

  readonly archetypes = this.taxonomies.shotArchetypes;
  readonly provenance = signal<Record<string, unknown> | null>(null);
  readonly tagsDraft = signal('');
  readonly noteDraft = signal('');
  readonly kitDraft = signal('');
  readonly archetypeDraft = signal('');
  readonly cueDraft = signal('');
  readonly sceneBoardDraft = signal('');
  readonly shotCodeDraft = signal('');
  readonly actionMsg = signal('');
  readonly promotedAssetId = signal<string | null>(null);
  readonly showHelp = signal(false);
  readonly targetSequenceId = signal('');
  readonly sendingToSeq = signal(false);
  readonly undoStack = signal<{ clipId: string; prevStatus: OutputClip['status'] }[]>([]);
  readonly playbackRate = signal<number>(1);
  readonly abCompareOpen = signal(false);

  readonly siblingTakes = computed(() => {
    const cur = this.activeClip();
    if (!cur?.shotCode?.trim()) return [];
    const code = cur.shotCode.trim();
    return this.clips().filter(c => c.shotCode?.trim() === code);
  });

  readonly abCandidates = computed(() => {
    const sibs = this.siblingTakes();
    return sibs.length >= 2 ? sibs : this.clips();
  });

  readonly activeSceneAspect = computed(() => {
    const cur = this.activeClip();
    if (!cur?.sceneBoardId) return '16:9';
    return this.sceneBoards().find(b => b.id === cur.sceneBoardId)?.defaultOutputProfile ?? '16:9';
  });

  readonly activeIndex = computed(() => {
    const id = this.activeClipId();
    return id ? this.clips().findIndex(c => c.id === id) : -1;
  });

  readonly activeClip = computed(() => {
    const id = this.activeClipId();
    return id ? (this.clips().find(c => c.id === id) ?? null) : null;
  });

  readonly isDirty = computed(() => {
    const clip = this.activeClip();
    if (!clip) return false;
    return (
      this.tagsDraft().trim() !== clip.tags.join(', ').trim() ||
      this.noteDraft() !== (clip.note ?? '') ||
      this.kitDraft() !== (clip.materialKitId ?? '') ||
      this.archetypeDraft() !== (clip.shotArchetype ?? '') ||
      this.cueDraft() !== (clip.visualCueSummary ?? '') ||
      this.sceneBoardDraft() !== (clip.sceneBoardId ?? '') ||
      this.shotCodeDraft() !== (clip.shotCode ?? '')
    );
  });

  private lastLoadedId: string | null = null;

  constructor() {
    effect(() => {
      const id = this.activeClipId();
      const clip = this.activeClip();
      if (!id || !clip) {
        this.lastLoadedId = null;
        this.provenance.set(null);
        return;
      }
      if (id !== this.lastLoadedId) {
        this.lastLoadedId = id;
        this.actionMsg.set('');
        this.promotedAssetId.set(null);
        this.playbackRate.set(1);
        this.syncDrafts(clip);
        this.api.getClipProvenance(clip.id).subscribe({
          next: p => this.provenance.set(p),
          error: () => this.provenance.set(null),
        });
      }
    });

    effect(() => {
      this.dirtyChange.emit(this.isDirty());
    });
  }

  private syncDrafts(clip: OutputClip): void {
    this.tagsDraft.set(clip.tags.join(', '));
    this.noteDraft.set(clip.note ?? '');
    this.kitDraft.set(clip.materialKitId ?? '');
    this.archetypeDraft.set(clip.shotArchetype ?? '');
    this.cueDraft.set(clip.visualCueSummary ?? '');
    this.sceneBoardDraft.set(clip.sceneBoardId ?? '');
    this.shotCodeDraft.set(clip.shotCode ?? '');
  }

  async closeTheatre(): Promise<void> {
    if (this.isDirty()) {
      const ok = await this.fb.confirm({
        title: 'Unsaved Metadata',
        message: 'Discard unsaved metadata changes on this clip?',
        confirmLabel: 'Discard',
        danger: true,
      });
      if (!ok) return;
    }
    this.closed.emit();
  }

  async stepTheatre(delta: number): Promise<void> {
    const cur = this.activeIndex();
    if (cur < 0) return;
    const next = cur + delta;
    if (next < 0 || next >= this.clips().length) return;
    if (this.isDirty()) {
      const ok = await this.fb.confirm({
        title: 'Unsaved Metadata',
        message: 'Discard unsaved metadata changes before switching clips?',
        confirmLabel: 'Discard',
        danger: true,
      });
      if (!ok) return;
    }
    this.clipIdChange.emit(this.clips()[next].id);
  }

  setClipStatus(clip: OutputClip, status: OutputClip['status']): void {
    const prevStatus = clip.status;
    this.undoStack.update(s => [...s, { clipId: clip.id, prevStatus }]);
    this.api.patchClip(clip.id, { status }).subscribe({
      next: updated => {
        this.clipUpdated.emit(updated);
        this.statusChanged.emit(updated);
      },
      error: e => {
        this.undoStack.update(s => s.slice(0, -1));
        this.fb.error(this.fb.extractError(e, 'Failed to update clip status'));
      },
    });
  }

  undoStatus(): void {
    const stack = this.undoStack();
    if (stack.length === 0) return;
    const last = stack[stack.length - 1];
    this.undoStack.set(stack.slice(0, -1));
    this.api.patchClip(last.clipId, { status: last.prevStatus }).subscribe({
      next: updated => {
        this.clipUpdated.emit(updated);
        this.statusChanged.emit(updated);
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to undo status')),
    });
  }

  saveAllMetadata(clip: OutputClip): void {
    const tags = this.tagsDraft().split(',').map(s => s.trim()).filter(Boolean);
    this.api.patchClip(clip.id, {
      tags,
      note: this.noteDraft(),
      materialKitId: this.kitDraft() || undefined,
      clearMaterialKit: !this.kitDraft(),
      shotArchetype: this.archetypeDraft() || undefined,
      clearShotArchetype: !this.archetypeDraft(),
      visualCueSummary: this.cueDraft(),
      sceneBoardId: this.sceneBoardDraft() || undefined,
      clearSceneBoard: !this.sceneBoardDraft(),
      shotCode: this.shotCodeDraft(),
    }).subscribe({
      next: updated => {
        this.syncDrafts(updated);
        this.clipUpdated.emit(updated);
        this.metadataSaved.emit(updated);
        this.actionMsg.set('Metadata saved');
        this.fb.ok('Clip metadata saved');
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to save metadata')),
    });
  }

  rerun(clip: OutputClip): void {
    this.api.rerunClip(clip.id, 'new').subscribe({
      next: () => this.actionMsg.set('Re-run queued with new seed'),
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to queue re-run')),
    });
  }

  extractFrame(clip: OutputClip): void {
    if (clip.mediaType === 'Image') return;
    const vid = this.theatreVideoEls?.first?.nativeElement;
    const atMs = vid ? Math.round(vid.currentTime * 1000) : 0;
    this.api.extractFrame(clip.id, atMs).subscribe({
      next: asset => {
        this.promotedAssetId.set(asset.id);
        this.actionMsg.set(`Extracted frame ${asset.originalFileName}`);
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to extract frame')),
    });
  }

  promoteToAsset(clip: OutputClip): void {
    this.api.promoteClipToAsset(clip.id).subscribe({
      next: asset => {
        this.promotedAssetId.set(asset.id);
        this.actionMsg.set(`Promoted to asset ${asset.originalFileName}`);
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to promote clip to asset')),
    });
  }

  useFrameInCompose(assetId: string, clip: OutputClip): void {
    this.router.navigate(['/compose'], {
      queryParams: {
        startAssetId: assetId,
        sceneBoardId: clip.sceneBoardId || undefined,
        shotCode: clip.shotCode || undefined,
        lookbookSubjectId: clip.lookbookSubjectId || undefined,
      },
    });
  }

  openInNodeEditor(clip: OutputClip): void {
    this.closeTheatre();
    this.router.navigate(['/node-editor'], {
      queryParams: { sourceClipId: clip.id },
    });
  }

  sendToSequence(clip: OutputClip): void {
    const seqId = this.targetSequenceId();
    if (!seqId) return;
    this.sendingToSeq.set(true);
    this.api.getFilmSequence(seqId).subscribe({
      next: seq => {
        const isStill = clip.mediaType === 'Image';
        const dur = isStill ? 2.0 : Math.max(0.5, Math.round((clip.durationMs / 1000) * 1000) / 1000);
        const existingShots = seq.shots.map(s => ({
          outputClipId: s.outputClipId,
          shotCode: s.shotCode ?? null,
          directorNote: s.directorNote ?? null,
          trimStartSec: s.trimStartSec,
          trimEndSec: s.trimEndSec,
          holdDurationSec: s.holdDurationSec,
        }));
        const appended = {
          outputClipId: clip.id,
          shotCode: clip.shotCode ?? `Shot_${String(existingShots.length + 1).padStart(3, '0')}`,
          directorNote: clip.visualCueSummary ?? null,
          trimStartSec: 0,
          trimEndSec: isStill ? 0 : dur,
          holdDurationSec: isStill ? 2.0 : dur,
        };
        this.api.updateFilmSequence(seq.id, {
          outputProfile: seq.outputProfile,
          scaleMode: seq.scaleMode,
          burnInSlate: seq.burnInSlate,
          preferUpscaled: seq.preferUpscaled,
          shots: [...existingShots, appended],
        }).subscribe({
          next: () => {
            this.sendingToSeq.set(false);
            this.fb.ok(`Sent clip to "${seq.title}"`);
            this.actionMsg.set(`Sent to "${seq.title}"`);
          },
          error: e => {
            this.sendingToSeq.set(false);
            this.fb.error(this.fb.extractError(e, 'Failed to update sequence'));
          },
        });
      },
      error: e => {
        this.sendingToSeq.set(false);
        this.fb.error(this.fb.extractError(e, 'Failed to load sequence'));
      },
    });
  }

  onAbClipsUpdated(updatedList: OutputClip[]): void {
    for (const u of updatedList) {
      this.clipUpdated.emit(u);
      this.statusChanged.emit(u);
    }
  }

  setPlaybackRate(rate: number): void {
    this.playbackRate.set(rate);
    const vid = this.theatreVideoEls?.first?.nativeElement;
    if (vid) vid.playbackRate = rate;
  }

  cycleShuttleSpeed(): void {
    const order = [1, 1.5, 2, 0.5];
    const idx = order.indexOf(this.playbackRate());
    const next = order[(idx + 1) % order.length];
    this.setPlaybackRate(next);
    const vid = this.theatreVideoEls?.first?.nativeElement;
    if (vid && vid.paused) vid.play().catch(() => {});
  }

  stepFrame(frames: number): void {
    const clip = this.activeClip();
    const vid = this.theatreVideoEls?.first?.nativeElement;
    if (!vid) return;
    vid.pause();
    const fps = clip?.fps && clip.fps > 0 ? clip.fps : 24;
    const delta = frames / fps;
    const maxDur = Number.isFinite(vid.duration) ? vid.duration : 600;
    vid.currentTime = Math.max(0, Math.min(maxDur, Math.round((vid.currentTime + delta) * 1000) / 1000));
  }

  @HostListener('window:keydown', ['$event'])
  onKeyDown(ev: KeyboardEvent): void {
    if (this.abCompareOpen()) return;
    const clip = this.activeClip();
    if (!clip) return;
    if ((ev.ctrlKey || ev.metaKey) && ev.key.toLowerCase() === 's') {
      ev.preventDefault();
      this.saveAllMetadata(clip);
      return;
    }
    const tag = (ev.target as HTMLElement)?.tagName;
    if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT') return;

    if (ev.shiftKey && (ev.key === 'ArrowRight' || ev.key === 'ArrowLeft')) {
      ev.preventDefault();
      this.stepFrame(ev.key === 'ArrowRight' ? 1 : -1);
      return;
    }

    const key = ev.key.length === 1 ? ev.key.toLowerCase() : ev.key;
    switch (key) {
      case 'Escape': this.closeTheatre(); break;
      case 'ArrowRight':
      case 'j': this.stepTheatre(1); break;
      case 'ArrowLeft':
      case 'k': this.stepTheatre(-1); break;
      case 'l': this.cycleShuttleSpeed(); break;
      case 'c':
        if (this.abCandidates().length >= 2) this.abCompareOpen.set(true);
        break;
      case ' ': {
        ev.preventDefault();
        if (document.activeElement instanceof HTMLButtonElement) {
          document.activeElement.blur();
        }
        const vid = this.theatreVideoEls?.first?.nativeElement;
        if (vid) vid.paused ? vid.play().catch(() => {}) : vid.pause();
        break;
      }
      case 's': this.setClipStatus(clip, 'Starred'); break;
      case 'a': this.setClipStatus(clip, 'Approved'); break;
      case 'p': this.setClipStatus(clip, 'Published'); break;
      case 'x': this.setClipStatus(clip, 'Archived'); break;
      case 'i': this.setClipStatus(clip, 'Inbox'); break;
      case 'z': this.undoStatus(); break;
      case 'r': this.rerun(clip); break;
      case 'f': this.extractFrame(clip); break;
      case '?': this.showHelp.update(v => !v); break;
    }
  }
}
