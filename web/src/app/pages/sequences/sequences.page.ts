import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, ElementRef, HostListener, OnDestroy, OnInit, ViewChild, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { Subscription } from 'rxjs';
import { HasDirtyState } from '../../core/dirty-guard';
import { ClipPickerModalComponent } from '../../shared/clip-picker-modal.component';
import {
  FilmSequenceDetail,
  FilmSequenceShotDto,
  FilmSequenceSummary,
  OutputClip,
  SceneBoard,
  WorkflowTemplate,
} from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';
import { StudioRealtimeService } from '../../core/studio-realtime.service';

@Component({
  selector: 'app-sequences-page',
  standalone: true,
  imports: [FormsModule, DecimalPipe, ClipPickerModalComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="seq-layout">
      <!-- Left: Sequence List -->
      <aside class="seq-sidebar">
        <section class="card list-panel">
          <div class="head-row">
            <h3>Sequences ({{ sequences().length }})</h3>
            <button type="button" class="btn sm primary" data-testid="new-seq-btn" (click)="openDrawer()">+ New Sequence</button>
          </div>
          @if (sequences().length === 0) {
            <p class="muted">No film sequences yet.</p>
          } @else {
            <div class="seq-list">
              @for (s of sequences(); track s.id) {
                <button
                  type="button"
                  class="seq-item"
                  [class.active]="activeSeq()?.id === s.id"
                  [attr.data-testid]="'seq-nav-' + s.id"
                  (click)="openSequence(s.id)">
                  <div class="b-top">
                    <strong>{{ s.title }}</strong>
                    <span class="badge" [class.ok]="s.status === 'Ready'" [class.err]="s.status === 'Failed'">{{ s.status }}</span>
                  </div>
                  <div class="b-sub">
                    <span>{{ s.outputProfile }} · {{ s.shotCount }} shots</span>
                    <span>{{ (s.actualDurationSec ?? s.plannedDurationSec) | number:'1.1-1' }}s</span>
                  </div>
                </button>
              }
            </div>
          }
        </section>
      </aside>

      <!-- Main: Timeline Editor & NLE Export -->
      <main class="seq-main">
        @if (msg()) { <div class="badge ok" data-testid="seq-msg">{{ msg() }}</div> }
        @if (err()) { <div class="badge err" data-testid="seq-err">{{ err() }}</div> }

        @if (!activeSeq()) {
          <div class="card empty">Create or select a Film Sequence to cut animatics and export to Resolve / Premiere (.otio / .edl).</div>
        } @else {
          @let seq = activeSeq()!;
          <section class="card seq-header">
            <div class="title-block">
              <h2>{{ seq.title }}</h2>
              <div class="meta-row">
                <span class="badge accent">{{ editProfile() }} · {{ editScaleMode() }}</span>
                <span class="badge" data-testid="seq-status-badge" [class.ok]="seq.status === 'Ready'" [class.warn]="seq.status === 'Assembling'" [class.err]="seq.status === 'Failed'">{{ seq.status }}</span>
                <span class="badge">{{ totalDuration() | number:'1.1-1' }}s total ({{ editableShots().length }} shots)</span>
              </div>
            </div>

            <div class="header-actions">
              @if (isDirty()) {
                <span class="badge warn" data-testid="dirty-badge">Unsaved changes</span>
              }
              <button type="button" class="btn sm" data-testid="seq-settings-toggle" (click)="showSettings.set(!showSettings())">
                {{ showSettings() ? 'Hide Settings' : 'Settings' }}
              </button>
              <button type="button" class="btn" data-testid="seq-save-btn" [disabled]="busy()" (click)="saveTimeline()">Save Timeline</button>
              <button type="button" class="btn primary" data-testid="seq-assemble-btn" [disabled]="busy() || editableShots().length === 0" (click)="assemble()">
                {{ busy() ? 'Assembling…' : 'Assemble Animatic MP4' }}
              </button>
              <button type="button" class="btn danger sm" data-testid="seq-delete-btn" (click)="deleteActive()">Delete</button>
            </div>

            @if (showSettings()) {
              <div class="settings-bar" data-testid="seq-settings-panel">
                <select class="input sm-sel" aria-label="Output profile" data-testid="seq-edit-profile" [ngModel]="editProfile()" (ngModelChange)="editProfile.set($event); markDirty()">
                  <option value="16:9">16:9 (1920×1080)</option>
                  <option value="2.39:1">2.39:1 (1920×804)</option>
                  <option value="1.85:1">1.85:1 (1920×1038)</option>
                  <option value="9:16">9:16 (1080×1920)</option>
                </select>
                <select class="input sm-sel" aria-label="Scale mode" data-testid="seq-edit-scale" [ngModel]="editScaleMode()" (ngModelChange)="editScaleMode.set($event); markDirty()">
                  <option value="FitLetterbox">Fit / Letterbox</option>
                  <option value="FillCrop">Fill / Crop</option>
                </select>
                <label class="inline-check">
                  <input type="checkbox" data-testid="seq-slate-checkbox" [ngModel]="editBurnInSlate()" (ngModelChange)="editBurnInSlate.set($event); markDirty()" />
                  Burn-In Slate
                </label>
                <label class="inline-check">
                  <input type="checkbox" data-testid="seq-prefer-upscaled" [ngModel]="editPreferUpscaled()" (ngModelChange)="editPreferUpscaled.set($event); markDirty()" />
                  Prefer Upscaled
                </label>
                <select class="input sm-sel" aria-label="Upscale template" data-testid="seq-upscale-tpl-select" [ngModel]="selectedUpscaleTplId()" (ngModelChange)="selectedUpscaleTplId.set($event)">
                  <option value="">Upscale tpl…</option>
                  @for (t of templates(); track t.id) {
                    <option [value]="t.id">{{ t.displayName }}</option>
                  }
                </select>
                <button type="button" class="btn sm" data-testid="seq-upscale-btn" [disabled]="busy() || !selectedUpscaleTplId() || editableShots().length === 0" (click)="upscaleShots()">Upscale Video Shots</button>
              </div>
            }
          </section>

          <!-- Add Shot Bar -->
          <section class="card add-shot-bar">
            <span class="muted">Append clips or concept stills from your library:</span>
            <button type="button" class="btn sm primary" data-testid="seq-add-shot-btn" (click)="openAddPicker()">+ Add Shot</button>
          </section>

          <!-- Timeline Strip -->
          <section class="card">
            <h3>Timeline Shots ({{ editableShots().length }})</h3>
            @if (editableShots().length === 0) {
              <p class="muted">No shots in timeline yet. Click <strong>+ Add Shot</strong> above.</p>
            } @else {
              @if (totalDuration() > 0) {
                <div class="pacing-bar" data-testid="seq-pacing-bar" aria-label="Shot pacing timeline">
                  @for (shot of editableShots(); track shot.id; let idx = $index) {
                    <div
                      class="pacing-seg"
                      [class.still]="shot.clip?.mediaType === 'Image'"
                      [style.flex-grow]="shotDuration(shot)"
                      [title]="(shot.shotCode || '#' + (idx + 1)) + ' · ' + shotDuration(shot).toFixed(1) + 's'">
                      <span>#{{ idx + 1 }} · {{ shotDuration(shot) | number:'1.1-1' }}s</span>
                    </div>
                  }
                </div>
              }
              <div class="timeline-strip" data-testid="seq-timeline-strip">
                @for (shot of editableShots(); track shot.id; let idx = $index) {
                  <div class="shot-card" [attr.data-testid]="'seq-shot-' + idx">
                    <div class="b-top">
                      <div class="shot-badges">
                        <span class="badge">#{{ idx + 1 }}</span>
                        <span class="badge" [class.ok]="shot.clip?.upscaleStatus === 'Ready'" [class.accent]="shot.clip?.mediaType === 'Image'">
                          {{ shotBadge(shot) }}
                        </span>
                      </div>
                      <div class="move-btns">
                        <button type="button" class="btn sm" (click)="openSwapPicker(idx)" [attr.data-testid]="'seq-swap-shot-' + idx" title="Swap clip">Swap</button>
                        <button type="button" class="btn sm" [disabled]="idx === 0" (click)="moveShot(idx, -1)" aria-label="Move shot left ◀" title="Move left">◀</button>
                        <button type="button" class="btn sm" [disabled]="idx === editableShots().length - 1" (click)="moveShot(idx, 1)" aria-label="Move shot right ▶" title="Move right">▶</button>
                        <button type="button" class="btn sm danger" (click)="removeShot(idx)" aria-label="Remove shot" title="Remove shot">×</button>
                      </div>
                    </div>

                    @if (previewShotIndex() === idx && shot.clip?.mediaType !== 'Image' && shot.clip?.videoUrl) {
                      <video
                        #shotPreviewVideo
                        class="shot-poster"
                        [attr.data-testid]="'seq-shot-video-' + idx"
                        [src]="shot.clip!.videoUrl"
                        [poster]="shot.clip!.posterUrl"
                        controls
                        playsinline
                        preload="metadata">
                      </video>
                      <div class="scrub-btns">
                        <button type="button" class="btn sm" [attr.data-testid]="'seq-set-in-' + idx" (click)="captureInOut(idx, 'start')">Set In</button>
                        <button type="button" class="btn sm" [attr.data-testid]="'seq-set-out-' + idx" (click)="captureInOut(idx, 'end')">Set Out</button>
                        <button type="button" class="btn sm" (click)="previewShotIndex.set(null)">Poster</button>
                      </div>
                    } @else if (shot.clip?.posterUrl) {
                      <div class="poster-wrap" (click)="shot.clip?.mediaType !== 'Image' && toggleShotPreview(idx)">
                        <img class="shot-poster" [src]="shot.clip!.posterUrl" [alt]="shot.shotCode || 'shot'" />
                        @if (shot.clip?.mediaType !== 'Image') {
                          <button type="button" class="btn sm preview-overlay-btn" [attr.data-testid]="'seq-preview-btn-' + idx">Preview</button>
                        }
                      </div>
                    }

                    <div class="field">
                      <label>Shot Code</label>
                      <input type="text" class="input" [ngModel]="shot.shotCode ?? ''" (ngModelChange)="updateShotField(idx, 'shotCode', $event)" placeholder="SC01_010" />
                    </div>

                    @if (shot.clip?.mediaType === 'Image') {
                      <div class="field">
                        <label>Still Hold (s)</label>
                        <input type="number" step="0.2" min="0.2" class="input" [ngModel]="shot.holdDurationSec" (ngModelChange)="updateShotNumber(idx, 'hold', +$event)" />
                      </div>
                    } @else {
                      <div class="two-col">
                        <div class="field">
                          <label>Trim In (s)</label>
                          <input type="number" step="0.1" min="0" class="input" [ngModel]="shot.trimStartSec" (ngModelChange)="updateShotNumber(idx, 'start', +$event)" />
                        </div>
                        <div class="field">
                          <label>Trim Out (s)</label>
                          <input type="number" step="0.1" min="0.1" class="input" [ngModel]="shot.trimEndSec" (ngModelChange)="updateShotNumber(idx, 'end', +$event)" />
                        </div>
                      </div>
                    }

                    <div class="field">
                      <label>Director Note</label>
                      <input type="text" class="input" [ngModel]="shot.directorNote ?? ''" (ngModelChange)="updateShotField(idx, 'directorNote', $event)" placeholder="Push in to key light..." />
                    </div>
                  </div>
                }
              </div>
            }
          </section>

          <!-- Output Player & NLE Exports -->
          <section class="card output-panel">
            <div class="head-row">
              <h3>Animatic Output & NLE Handoff</h3>
              <div class="export-btns">
                <a class="btn sm" [href]="seq.otioUrl" [download]="seq.id + '.otio'" data-testid="seq-export-otio">Export .OTIO (Resolve/Premiere)</a>
                <a class="btn sm" [href]="seq.edlUrl" [download]="seq.id + '.edl'" data-testid="seq-export-edl">Export .EDL (CMX 3600)</a>
                <a class="btn sm" [href]="seq.shotListUrl" [download]="seq.id + '_shotlist.json'" data-testid="seq-export-json">Shot-List JSON</a>
                @if (seq.status === 'Ready' && seq.videoUrl) {
                  <a class="btn sm primary" [href]="seq.videoUrl" [download]="seq.id + '_animatic.mp4'" data-testid="seq-download-mp4">Download Animatic MP4</a>
                }
              </div>
            </div>

            @if (seq.status === 'Ready' && seq.videoUrl) {
              <div class="animatic-wrap">
                <video
                  data-testid="seq-preview-video"
                  [src]="seq.videoUrl + '?v=' + (seq.updatedAt || seq.actualDurationSec || '')"
                  controls
                  playsinline
                  preload="auto">
                </video>
              </div>
            } @else {
              <p class="muted">Assemble the timeline to preview the rendered animatic MP4. You can export .otio, .edl, and shot-list JSON at any time.</p>
            }
          </section>
        }
      </main>
    </div>

    @if (drawerOpen()) {
      <div class="drawer-backdrop" (click)="closeDrawer()">
        <aside class="card drawer-panel" role="dialog" aria-modal="true" aria-labelledby="seq-drawer-title" data-testid="seq-form-drawer" (click)="$event.stopPropagation()">
          <div class="head-row">
            <h2 id="seq-drawer-title">New Film Sequence</h2>
            <button type="button" class="btn sm" aria-label="Close drawer" (click)="closeDrawer()">✕</button>
          </div>
          <div class="field">
            <label for="seq-title">Sequence Title</label>
            <input id="seq-title" class="input" data-testid="seq-title-input" [ngModel]="newTitle()" (ngModelChange)="newTitle.set($event)" placeholder="Act 1 Opening Animatic" />
          </div>
          <div class="field">
            <label for="seq-board">Seed from Scene Board (optional)</label>
            <select id="seq-board" class="input" data-testid="seq-board-select" [ngModel]="newSceneBoardId()" (ngModelChange)="newSceneBoardId.set($event)">
              <option value="">(Empty sequence)</option>
              @for (sb of sceneBoards(); track sb.id) {
                <option [value]="sb.id">{{ sb.sceneNumber }} · {{ sb.title }} ({{ sb.totalClips }} clips)</option>
              }
            </select>
          </div>
          <div class="field">
            <label for="seq-profile">Output Profile</label>
            <select id="seq-profile" class="input" data-testid="seq-profile-select" [ngModel]="newProfile()" (ngModelChange)="newProfile.set($event)">
              <option value="16:9">16:9 HD (1920×1080 · 24fps)</option>
              <option value="2.39:1">2.39:1 CinemaScope (1920×804 · 24fps)</option>
              <option value="1.85:1">1.85:1 Theatrical Flat (1920×1038 · 24fps)</option>
              <option value="9:16">9:16 Vertical (1080×1920 · 30fps)</option>
            </select>
          </div>
          <div class="drawer-actions">
            <button type="button" class="btn primary" data-testid="seq-create-btn" (click)="createSequence()">Create Sequence</button>
            <button type="button" class="btn" (click)="closeDrawer()">Cancel</button>
          </div>
        </aside>
      </div>
    }

    <app-clip-picker-modal
      [open]="pickerMode() !== null"
      [title]="pickerMode() === 'add' ? 'Add Shot to Sequence' : 'Swap Shot Clip'"
      (selected)="onPickerSelected($event)"
      (closed)="closePicker()" />
  `,
  styles: [`
    .seq-layout { display: grid; grid-template-columns: 300px 1fr; gap: 16px; align-items: start; }
    @media (max-width: 980px) { .seq-layout { grid-template-columns: 1fr; } }
    .seq-sidebar, .seq-main { display: flex; flex-direction: column; gap: 12px; min-width: 0; }
    h2, h3 { margin: 0; font-size: 16px; }
    .field { display: flex; flex-direction: column; gap: 4px; margin-bottom: 8px; label { font-size: 11px; color: var(--muted); font-weight: 600; } }
    .two-col { display: grid; grid-template-columns: 1fr 1fr; gap: 6px; }
    .head-row { display: flex; justify-content: space-between; align-items: center; gap: 10px; flex-wrap: wrap; margin-bottom: 8px; }
    .seq-list { display: flex; flex-direction: column; gap: 6px; }
    .seq-item {
      text-align: left; padding: 10px; border-radius: 8px; border: 1px solid var(--border);
      background: var(--bg); color: var(--text); cursor: pointer; display: flex; flex-direction: column; gap: 4px;
      &.active { border-color: var(--accent); background: rgba(99, 102, 241, 0.14); }
    }
    .b-top { display: flex; justify-content: space-between; align-items: center; gap: 6px; }
    .b-sub { display: flex; justify-content: space-between; font-size: 11px; color: var(--muted); }
    .seq-header { display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap; }
    .meta-row { display: flex; gap: 6px; flex-wrap: wrap; margin-top: 6px; }
    .header-actions { display: flex; gap: 8px; flex-wrap: wrap; align-items: center; }
    .settings-bar {
      width: 100%; display: flex; gap: 8px; flex-wrap: wrap; align-items: center;
      padding-top: 10px; border-top: 1px solid var(--border);
    }
    .drawer-backdrop {
      position: fixed; inset: 0; background: rgba(0, 0, 0, 0.65); z-index: 85;
      display: flex; justify-content: flex-end;
    }
    .drawer-panel {
      width: min(400px, 100vw); height: 100%; border-radius: 0; border-right: 0;
      overflow-y: auto; display: flex; flex-direction: column; gap: 10px; padding: 18px;
    }
    .drawer-actions { display: flex; gap: 8px; }
    .sm-sel { width: auto; min-width: 150px; }
    .inline-check { display: inline-flex; align-items: center; gap: 5px; font-size: 12px; cursor: pointer; }
    .add-shot-bar { display: flex; gap: 8px; align-items: center; justify-content: space-between; flex-wrap: wrap; }
    .pacing-bar {
      display: flex; gap: 3px; width: 100%; overflow-x: auto; padding: 6px; margin-top: 8px;
      background: var(--bg); border: 1px solid var(--border); border-radius: 8px;
    }
    .pacing-seg {
      min-width: 54px; padding: 4px 6px; border-radius: 5px; font-size: 11px; font-weight: 600;
      background: rgba(124, 92, 255, 0.22); border: 1px solid rgba(124, 92, 255, 0.55);
      white-space: nowrap; overflow: hidden; text-overflow: ellipsis; text-align: center;
      &.still { background: rgba(34, 211, 238, 0.16); border-color: rgba(34, 211, 238, 0.5); }
    }
    .poster-wrap { position: relative; cursor: pointer; }
    .preview-overlay-btn { position: absolute; bottom: 6px; right: 6px; background: rgba(0, 0, 0, 0.72); }
    .scrub-btns { display: flex; gap: 4px; flex-wrap: wrap; }
    .timeline-strip { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 10px; margin-top: 10px; }
    .shot-card { border: 1px solid var(--border); border-radius: 8px; padding: 10px; background: var(--bg); display: flex; flex-direction: column; gap: 6px; }
    .shot-badges { display: flex; gap: 4px; align-items: center; }
    .move-btns { display: flex; gap: 4px; }
    .shot-poster { width: 100%; aspect-ratio: 16 / 9; max-height: 125px; object-fit: cover; border-radius: 6px; background: #000; display: block; }
    .export-btns { display: flex; gap: 6px; flex-wrap: wrap; }
    .animatic-wrap { background: #000; border-radius: 8px; overflow: hidden; max-height: 500px; video { width: 100%; max-height: 500px; display: block; object-fit: contain; } }
    .muted { color: var(--muted); font-size: 12px; }
    .empty { text-align: center; padding: 36px; color: var(--muted); }
  `],
})
export class SequencesPage implements OnInit, OnDestroy, HasDirtyState {
  private readonly api = inject(StudioApiService);
  private readonly rt = inject(StudioRealtimeService);
  private readonly fb = inject(StudioFeedbackService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly subs: Subscription[] = [];

  readonly sequences = signal<FilmSequenceSummary[]>([]);
  readonly sceneBoards = signal<SceneBoard[]>([]);
  readonly templates = signal<WorkflowTemplate[]>([]);
  readonly availableClips = signal<OutputClip[]>([]);
  readonly activeSeq = signal<FilmSequenceDetail | null>(null);
  readonly editableShots = signal<FilmSequenceShotDto[]>([]);

  // Create form
  readonly newTitle = signal('');
  readonly newSceneBoardId = signal('');
  readonly newProfile = signal('16:9');

  // Edit controls
  readonly editProfile = signal('16:9');
  readonly editScaleMode = signal<'FitLetterbox' | 'FillCrop'>('FitLetterbox');
  readonly editBurnInSlate = signal(true);
  readonly editPreferUpscaled = signal(true);
  readonly selectedUpscaleTplId = signal('');
  readonly clipToAddId = signal('');

  @ViewChild('shotPreviewVideo') shotPreviewVideoEl?: ElementRef<HTMLVideoElement>;

  readonly drawerOpen = signal(false);
  readonly showSettings = signal(false);
  readonly isDirty = signal(false);
  readonly previewShotIndex = signal<number | null>(null);
  readonly pickerMode = signal<'add' | 'swap' | null>(null);
  readonly swapTargetIndex = signal<number | null>(null);
  readonly busy = signal(false);
  readonly msg = signal('');
  readonly err = signal('');

  openDrawer(): void {
    this.drawerOpen.set(true);
  }

  closeDrawer(): void {
    this.drawerOpen.set(false);
  }

  markDirty(): void {
    this.isDirty.set(true);
  }

  @HostListener('window:keydown.escape')
  onEscape(): void {
    if (this.drawerOpen()) this.closeDrawer();
  }

  readonly totalDuration = computed(() =>
    this.editableShots().reduce((acc, s) => {
      if (s.clip?.mediaType === 'Image') return acc + Math.max(0.2, s.holdDurationSec);
      return acc + Math.max(0.1, s.trimEndSec - s.trimStartSec);
    }, 0)
  );

  ngOnInit(): void {
    this.loadSequences();
    this.api.getSceneBoards().subscribe(b => this.sceneBoards.set(b));
    this.api.getTemplates(true).subscribe(t => this.templates.set(t));
    this.api.getClips({ limit: 200 }).subscribe(res => this.availableClips.set(res.items));

    this.subs.push(
      this.route.paramMap.subscribe(pm => {
        const id = pm.get('id');
        if (id) this.loadSequenceDetail(id);
      }),
      this.rt.clipReady$.subscribe(() => {
        this.api.getClips({ limit: 200 }).subscribe(res => this.availableClips.set(res.items));
      }),
      this.rt.clipUpscaled$.subscribe(ev => {
        if (this.editableShots().some(s => s.outputClipId === ev.clipId)) {
          const status = ev.upscaleStatus as NonNullable<FilmSequenceShotDto['clip']>['upscaleStatus'];
          this.editableShots.update(shots =>
            shots.map(s =>
              s.outputClipId === ev.clipId && s.clip
                ? { ...s, clip: { ...s.clip, upscaleStatus: status, upscaledWidth: ev.upscaledWidth ?? s.clip.upscaledWidth, upscaledHeight: ev.upscaledHeight ?? s.clip.upscaledHeight } }
                : s
            )
          );
        }
      }),
      this.rt.sequenceAssembled$.subscribe(ev => {
        if (this.activeSeq()?.id === ev.sequenceId) {
          this.busy.set(false);
          this.loadSequenceDetail(ev.sequenceId);
          this.loadSequences();
        }
      }),
      this.rt.sequenceFailed$.subscribe(ev => {
        if (this.activeSeq()?.id === ev.sequenceId) {
          this.busy.set(false);
          this.err.set(ev.error);
          this.loadSequenceDetail(ev.sequenceId);
        }
      })
    );
  }

  ngOnDestroy(): void {
    for (const s of this.subs) s.unsubscribe();
  }

  loadSequences(): void {
    this.api.getFilmSequences().subscribe(list => {
      this.sequences.set(list);
      if (!this.activeSeq() && !this.route.snapshot.paramMap.get('id') && list.length > 0) {
        this.openSequence(list[0].id);
      }
    });
  }

  async openSequence(id: string): Promise<void> {
    if (this.isDirty() && id !== this.activeSeq()?.id) {
      const ok = await this.fb.confirm({
        title: 'Unsaved Changes',
        message: 'Discard unsaved timeline changes and switch sequence?',
        confirmLabel: 'Discard & Switch',
        danger: true,
      });
      if (!ok) return;
      this.isDirty.set(false);
    }
    this.router.navigate(['/sequences', id]);
  }

  loadSequenceDetail(id: string): void {
    this.api.getFilmSequence(id).subscribe(detail => {
      this.activeSeq.set(detail);
      this.editableShots.set(detail.shots.map(s => ({ ...s })));
      this.editProfile.set(detail.outputProfile);
      this.editScaleMode.set(detail.scaleMode);
      this.editBurnInSlate.set(detail.burnInSlate);
      this.editPreferUpscaled.set(detail.preferUpscaled);
      this.isDirty.set(false);
    });
  }

  createSequence(): void {
    const title = this.newTitle().trim();
    if (!title) return;
    this.err.set('');
    this.msg.set('');
    this.api.createFilmSequence({
      title,
      sceneBoardId: this.newSceneBoardId() || undefined,
      outputProfile: this.newProfile(),
      scaleMode: 'FitLetterbox',
      burnInSlate: true,
    }).subscribe({
      next: created => {
        this.newTitle.set('');
        this.drawerOpen.set(false);
        this.msg.set(`Created sequence "${created.title}"`);
        this.loadSequences();
        this.openSequence(created.id);
      },
      error: e => this.err.set(e?.error?.error ?? 'Failed to create sequence'),
    });
  }

  shotDuration(shot: FilmSequenceShotDto): number {
    if (shot.clip?.mediaType === 'Image') return Math.max(0.2, shot.holdDurationSec);
    return Math.max(0.1, shot.trimEndSec - shot.trimStartSec);
  }

  toggleShotPreview(idx: number): void {
    this.previewShotIndex.update(cur => (cur === idx ? null : idx));
  }

  captureInOut(idx: number, which: 'start' | 'end'): void {
    const vid = this.shotPreviewVideoEl?.nativeElement;
    if (!vid) return;
    const t = Math.round(vid.currentTime * 10) / 10;
    this.updateShotNumber(idx, which, t);
  }

  openAddPicker(): void {
    this.swapTargetIndex.set(null);
    this.pickerMode.set('add');
  }

  openSwapPicker(idx: number): void {
    this.swapTargetIndex.set(idx);
    this.pickerMode.set('swap');
  }

  closePicker(): void {
    this.pickerMode.set(null);
    this.swapTargetIndex.set(null);
  }

  onPickerSelected(clip: OutputClip): void {
    const mode = this.pickerMode();
    const swapIdx = this.swapTargetIndex();
    this.closePicker();
    if (mode === 'add') {
      this.appendClip(clip);
    } else if (mode === 'swap' && swapIdx !== null) {
      this.replaceShotClip(swapIdx, clip);
    }
  }

  private appendClip(clip: OutputClip): void {
    const isStill = clip.mediaType === 'Image';
    const dur = isStill ? 2.0 : Math.max(0.5, Math.round((clip.durationMs / 1000) * 1000) / 1000);
    const nextIdx = this.editableShots().length;
    this.editableShots.update(arr => [
      ...arr,
      {
        id: `tmp-${Date.now()}-${nextIdx}`,
        orderIndex: nextIdx,
        outputClipId: clip.id,
        shotCode: clip.shotCode ?? `Shot_${String(nextIdx + 1).padStart(3, '0')}`,
        directorNote: clip.visualCueSummary ?? '',
        trimStartSec: 0,
        trimEndSec: isStill ? 0 : dur,
        holdDurationSec: isStill ? 2.0 : dur,
        clip: {
          id: clip.id,
          mediaType: clip.mediaType,
          prompt: clip.prompt,
          seed: clip.seed,
          durationMs: clip.durationMs,
          width: clip.width,
          height: clip.height,
          status: clip.status,
          upscaleStatus: clip.upscaleStatus,
          upscaledWidth: clip.upscaledWidth,
          upscaledHeight: clip.upscaledHeight,
          videoUrl: clip.videoUrl,
          mediaUrl: clip.mediaUrl,
          posterUrl: clip.posterUrl,
        },
      },
    ]);
    this.isDirty.set(true);
  }

  private replaceShotClip(idx: number, clip: OutputClip): void {
    const isStill = clip.mediaType === 'Image';
    const dur = isStill ? 2.0 : Math.max(0.5, Math.round((clip.durationMs / 1000) * 1000) / 1000);
    this.editableShots.update(arr =>
      arr.map((s, i) =>
        i !== idx
          ? s
          : {
              ...s,
              outputClipId: clip.id,
              trimStartSec: 0,
              trimEndSec: isStill ? 0 : dur,
              holdDurationSec: isStill ? 2.0 : s.holdDurationSec,
              clip: {
                id: clip.id,
                mediaType: clip.mediaType,
                prompt: clip.prompt,
                seed: clip.seed,
                durationMs: clip.durationMs,
                width: clip.width,
                height: clip.height,
                status: clip.status,
                upscaleStatus: clip.upscaleStatus,
                upscaledWidth: clip.upscaledWidth,
                upscaledHeight: clip.upscaledHeight,
                videoUrl: clip.videoUrl,
                mediaUrl: clip.mediaUrl,
                posterUrl: clip.posterUrl,
              },
            }
      )
    );
    this.isDirty.set(true);
  }

  addSelectedClip(): void {
    const cid = this.clipToAddId();
    const clip = this.availableClips().find(c => c.id === cid);
    if (!clip) return;
    const isStill = clip.mediaType === 'Image';
    const dur = isStill ? 2.0 : Math.max(0.5, Math.round((clip.durationMs / 1000) * 1000) / 1000);
    const nextIdx = this.editableShots().length;
    this.editableShots.update(arr => [
      ...arr,
      {
        id: `tmp-${Date.now()}-${nextIdx}`,
        orderIndex: nextIdx,
        outputClipId: clip.id,
        shotCode: clip.shotCode ?? `Shot_${String(nextIdx + 1).padStart(3, '0')}`,
        directorNote: clip.visualCueSummary ?? '',
        trimStartSec: 0,
        trimEndSec: isStill ? 0 : dur,
        holdDurationSec: isStill ? 2.0 : dur,
        clip: {
          id: clip.id,
          mediaType: clip.mediaType,
          prompt: clip.prompt,
          seed: clip.seed,
          durationMs: clip.durationMs,
          width: clip.width,
          height: clip.height,
          status: clip.status,
          upscaleStatus: clip.upscaleStatus,
          upscaledWidth: clip.upscaledWidth,
          upscaledHeight: clip.upscaledHeight,
          videoUrl: clip.videoUrl,
          mediaUrl: clip.mediaUrl,
          posterUrl: clip.posterUrl,
        },
      },
    ]);
    this.clipToAddId.set('');
    this.isDirty.set(true);
  }

  moveShot(idx: number, delta: -1 | 1): void {
    const next = idx + delta;
    const arr = [...this.editableShots()];
    if (next < 0 || next >= arr.length) return;
    [arr[idx], arr[next]] = [arr[next], arr[idx]];
    this.editableShots.set(arr);
    this.isDirty.set(true);
  }

  removeShot(idx: number): void {
    const current = this.editableShots();
    const removed = current[idx];
    if (!removed) return;
    this.editableShots.update(arr => arr.filter((_, i) => i !== idx));
    this.isDirty.set(true);
    this.fb.showToast(`Removed shot ${removed.shotCode || '#' + (idx + 1)}`, 'info', {
      durationMs: 5000,
      undoLabel: 'Undo',
      onUndo: () => {
        this.editableShots.update(arr => {
          const copy = [...arr];
          copy.splice(Math.min(idx, copy.length), 0, removed);
          return copy;
        });
      },
    });
  }

  updateShotField(idx: number, field: 'shotCode' | 'directorNote', val: string): void {
    this.editableShots.update(arr =>
      arr.map((s, i) => (i !== idx ? s : { ...s, [field]: val }))
    );
    this.isDirty.set(true);
  }

  updateShotNumber(idx: number, field: 'start' | 'end' | 'hold', val: number): void {
    if (!Number.isFinite(val)) return;
    this.isDirty.set(true);
    this.editableShots.update(arr =>
      arr.map((s, i) => {
        if (i !== idx) return s;
        if (field === 'hold') {
          const clampedHold = Math.min(60, Math.max(0.2, Math.round(val * 100) / 100));
          return { ...s, holdDurationSec: clampedHold };
        }
        const maxSec = s.clip?.durationMs ? s.clip.durationMs / 1000 : 60;
        if (field === 'start') {
          const clampedStart = Math.max(0, Math.min(val, Math.max(0, s.trimEndSec - 0.1)));
          return { ...s, trimStartSec: Math.round(clampedStart * 100) / 100 };
        }
        const clampedEnd = Math.min(maxSec, Math.max(s.trimStartSec + 0.1, val));
        return { ...s, trimEndSec: Math.round(clampedEnd * 100) / 100 };
      })
    );
  }

  shotBadge(shot: FilmSequenceShotDto): string {
    if (shot.clip?.mediaType === 'Image') return 'Still';
    const up = shot.clip?.upscaleStatus ?? 'None';
    if (up === 'Ready') return 'HD Upscaled';
    if (up === 'Queued' || up === 'Running') return 'Upscaling…';
    return 'Raw';
  }

  saveTimeline(after?: () => void): void {
    const seq = this.activeSeq();
    if (!seq) return;
    this.err.set('');
    this.msg.set('');
    this.api.updateFilmSequence(seq.id, {
      outputProfile: this.editProfile(),
      scaleMode: this.editScaleMode(),
      burnInSlate: this.editBurnInSlate(),
      preferUpscaled: this.editPreferUpscaled(),
      shots: this.editableShots().map(s => ({
        outputClipId: s.outputClipId,
        shotCode: s.shotCode ?? null,
        directorNote: s.directorNote ?? null,
        trimStartSec: s.trimStartSec,
        trimEndSec: s.trimEndSec,
        holdDurationSec: s.holdDurationSec,
      })),
    }).subscribe({
      next: updated => {
        this.activeSeq.set(updated);
        this.editableShots.set(updated.shots.map(s => ({ ...s })));
        this.isDirty.set(false);
        if (after) after();
        else this.msg.set('Timeline saved.');
      },
      error: e => {
        this.busy.set(false);
        this.err.set(e?.error?.error ?? 'Failed to save timeline');
      },
    });
  }

  upscaleShots(): void {
    const seq = this.activeSeq();
    const tplId = this.selectedUpscaleTplId();
    if (!seq || !tplId) return;
    this.err.set('');
    this.msg.set('');
    this.api.upscaleFilmSequenceShots(seq.id, tplId).subscribe({
      next: res => {
        this.msg.set(`Queued ${res.queuedCount} upscale job(s) (${res.skippedCount} skipped).`);
        if (res.queuedCount > 0) {
          this.editableShots.update(shots =>
            shots.map(s =>
              s.clip && s.clip.mediaType === 'Video' && s.clip.upscaleStatus !== 'Ready' && s.clip.upscaleStatus !== 'Running'
                ? { ...s, clip: { ...s.clip, upscaleStatus: 'Queued' } }
                : s
            )
          );
        }
      },
      error: e => this.err.set(e?.error?.error ?? 'Failed to queue upscales'),
    });
  }

  assemble(): void {
    const seq = this.activeSeq();
    if (!seq) return;
    this.busy.set(true);
    this.err.set('');
    this.msg.set('');

    this.saveTimeline(() => {
      this.api.assembleFilmSequence(seq.id, {
        preferUpscaled: this.editPreferUpscaled(),
        burnInSlate: this.editBurnInSlate(),
      }).subscribe({
        next: assembled => {
          this.busy.set(false);
          this.activeSeq.set(assembled);
          this.msg.set(`Animatic assembled (${assembled.outputProfile} · ${assembled.actualDurationSec?.toFixed(1)}s).`);
          this.loadSequences();
        },
        error: e => {
          this.busy.set(false);
          this.err.set(e?.error?.detail ?? e?.error?.error ?? 'Animatic assembly failed');
        },
      });
    });
  }

  async deleteActive(): Promise<void> {
    const seq = this.activeSeq();
    if (!seq) return;
    const ok = await this.fb.confirm({
      title: 'Delete Film Sequence?',
      message: `Permanently delete "${seq.title}"? This cannot be undone.`,
      confirmLabel: 'Delete',
      danger: true,
    });
    if (!ok) return;
    this.api.deleteFilmSequence(seq.id).subscribe({
      next: () => {
        this.fb.ok('Film sequence deleted');
        this.isDirty.set(false);
        this.activeSeq.set(null);
        this.editableShots.set([]);
        this.loadSequences();
        this.router.navigate(['/sequences']);
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to delete sequence')),
    });
  }
}
