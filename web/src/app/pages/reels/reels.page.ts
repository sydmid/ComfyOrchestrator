import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, ElementRef, OnDestroy, OnInit, ViewChild, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { HasDirtyState } from '../../core/dirty-guard';
import { ClipPickerModalComponent } from '../../shared/clip-picker-modal.component';
import {
  OutputClip,
  ReelCueSheetResponse,
  ReelDraftDetail,
  ReelDraftSummary,
  ReelRecipe,
  ReelSlotDto,
  WorkflowTemplate,
} from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';
import { StudioRealtimeService } from '../../core/studio-realtime.service';
import { TaxonomyStoreService } from '../../core/taxonomy-store.service';

@Component({
  selector: 'app-reels-page',
  standalone: true,
  imports: [FormsModule, DecimalPipe, RouterLink, ClipPickerModalComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="reels-layout">
      <!-- Sidebar: Reel Drafts -->
      <aside class="card drafts-sidebar">
        <div class="sidebar-head">
          <h2>Reel Drafts</h2>
          <span class="badge">{{ reels().length }}</span>
        </div>

        @if (reels().length === 0) {
          <p class="muted">
            No reels yet.
            <a class="btn sm primary" routerLink="/material-kits" data-testid="reels-empty-kits-cta">Open Material Kits →</a>
          </p>
        } @else {
          <div class="draft-list">
            @for (r of reels(); track r.id) {
              <button
                type="button"
                class="draft-item"
                [class.active]="activeReel()?.id === r.id"
                [attr.data-testid]="'reel-nav-' + r.id"
                (click)="openReel(r.id)">
                <div class="draft-title">{{ r.title }}</div>
                <div class="draft-sub">
                  <span class="badge" [class.ok]="r.status === 'Ready'" [class.err]="r.status === 'Failed'">{{ r.status }}</span>
                  <span>{{ r.slotCount }} slots · {{ (r.actualDurationSec ?? r.plannedDurationSec) | number:'1.1-1' }}s</span>
                </div>
              </button>
            }
          </div>
        }
      </aside>

      <!-- Main: Storyboard & Preview -->
      <section class="reel-main">
        @if (!activeReel()) {
          <div class="card empty">Select a Reel Draft or create one from Material Kits.</div>
        } @else {
          @let reel = activeReel()!;
          <div class="card reel-header">
            <div class="title-block">
              <h2>{{ reel.title }}</h2>
              <div class="meta-row">
                @if (reel.materialKit) {
                  <span class="badge">{{ reel.materialKit.nameEn }}</span>
                  @if (reel.materialKit.nameFa) {
                    <span class="badge" dir="rtl">{{ reel.materialKit.nameFa }}</span>
                  }
                }
                <span
                  class="badge"
                  data-testid="reel-status-badge"
                  [class.ok]="reel.status === 'Ready'"
                  [class.warn]="reel.status === 'Assembling'"
                  [class.err]="reel.status === 'Failed'">
                  {{ reel.status }}
                </span>
                <span class="badge accent" data-testid="reel-duration-badge">
                  {{ totalPlannedDuration() | number:'1.1-1' }}s / {{ reel.targetDurationSec | number:'1.1-1' }}s
                </span>
              </div>
            </div>

            <div class="header-actions">
              @if (isDirty()) {
                <span class="badge warn" data-testid="dirty-badge">Unsaved changes</span>
              }
              <a
                class="btn sm"
                data-testid="reel-open-pipeline-btn"
                [routerLink]="['/node-editor']"
                [queryParams]="{ scope: 'reels', materialKitId: reel.materialKitId, reelId: reel.id }">
                ◆ Open Pipeline
              </a>
              <button type="button" class="btn sm" data-testid="reel-settings-toggle" (click)="showSettings.set(!showSettings())">
                {{ showSettings() ? 'Hide Settings' : 'Settings' }}
              </button>
              <button type="button" class="btn" data-testid="save-slots-btn" [disabled]="busy()" (click)="saveSlots()">
                Save Slots
              </button>
              <button type="button" class="btn primary" data-testid="assemble-reel-btn" [disabled]="busy() || editableSlots().length === 0" (click)="assemble()">
                {{ busy() ? 'Assembling…' : 'Assemble Silent MP4' }}
              </button>
              <button type="button" class="btn danger sm" (click)="deleteActiveReel()">Delete</button>
            </div>

            @if (showSettings()) {
              <div class="settings-bar" data-testid="reel-settings-panel">
                <select class="input recipe-pick" aria-label="Re-draft recipe" [ngModel]="selectedRecipeId()" (ngModelChange)="selectedRecipeId.set($event)">
                  @for (r of recipes(); track r.id) {
                    <option [value]="r.id">{{ r.name }}</option>
                  }
                </select>
                <button type="button" class="btn sm" (click)="redraftWithRecipe()">New Draft w/ Recipe</button>
                <select class="input recipe-pick" aria-label="Upscale template" data-testid="upscale-tpl-select" [ngModel]="selectedUpscaleTemplateId()" (ngModelChange)="selectedUpscaleTemplateId.set($event)">
                  <option value="">Upscale template…</option>
                  @for (t of templates(); track t.id) {
                    <option [value]="t.id">{{ t.displayName }} (v{{ t.version }})</option>
                  }
                </select>
                <button type="button" class="btn sm" data-testid="upscale-clips-btn" [disabled]="busy() || !selectedUpscaleTemplateId() || editableSlots().length === 0" (click)="upscaleClips()">
                  Upscale Shortlisted Clips
                </button>
                <label class="prefer-check">
                  <input type="checkbox" data-testid="prefer-upscaled-checkbox" [ngModel]="preferUpscaled()" (ngModelChange)="preferUpscaled.set($event); isDirty.set(true)" />
                  Prefer Upscaled
                </label>
              </div>
            }
          </div>

          @if (msg()) {
            <div class="badge ok" data-testid="reel-msg">{{ msg() }}</div>
          }
          @if (err() || reel.errorMessage) {
            <div class="badge err" data-testid="reel-err">{{ err() || reel.errorMessage }}</div>
          }

          <!-- Horizontal 6-Slot Storyboard Strip -->
          <div class="card">
            <h3>Storyboard Slots ({{ editableSlots().length }})</h3>
            <div class="storyboard-strip" data-testid="storyboard-strip">
              @for (slot of editableSlots(); track slot.id; let idx = $index) {
                <div class="slot-card" [attr.data-testid]="'reel-slot-' + idx">
                  <div class="slot-top">
                    <div class="slot-badges">
                      <span class="badge">#{{ idx + 1 }} {{ slot.shotArchetype }}</span>
                      <span
                        class="badge sm"
                        [class.ok]="slot.clip?.upscaleStatus === 'Ready'"
                        [class.accent]="slot.clip?.upscaleStatus === 'Queued' || slot.clip?.upscaleStatus === 'Running'"
                        [class.err]="slot.clip?.upscaleStatus === 'Failed'"
                        data-testid="slot-upscale-badge">
                        {{ upscaleLabel(slot) }}
                      </span>
                    </div>
                    <div class="move-btns">
                      <button type="button" class="btn sm" [disabled]="idx === 0" (click)="moveSlot(idx, -1)" aria-label="Move slot left ◀" title="Move left">◀</button>
                      <button type="button" class="btn sm" [disabled]="idx === editableSlots().length - 1" (click)="moveSlot(idx, 1)" aria-label="Move slot right ▶" title="Move right">▶</button>
                    </div>
                  </div>

                  @if (previewSlotIndex() === idx && slot.clip?.videoUrl) {
                    <video
                      #slotPreviewVideo
                      class="slot-poster"
                      [attr.data-testid]="'reel-slot-video-' + idx"
                      [src]="slot.clip!.videoUrl"
                      [poster]="slot.clip!.posterUrl"
                      controls
                      playsinline
                      preload="metadata">
                    </video>
                    <div class="scrub-btns">
                      <button type="button" class="btn sm" [attr.data-testid]="'reel-set-in-' + idx" (click)="captureInOut(idx, 'start')">Set In</button>
                      <button type="button" class="btn sm" [attr.data-testid]="'reel-set-out-' + idx" (click)="captureInOut(idx, 'end')">Set Out</button>
                      <button type="button" class="btn sm" (click)="previewSlotIndex.set(null)">Poster</button>
                    </div>
                  } @else if (slot.clip?.posterUrl) {
                    <div class="poster-wrap" (click)="toggleSlotPreview(idx)">
                      <img class="slot-poster" [src]="slot.clip!.posterUrl" [alt]="slot.shotArchetype" />
                      <button type="button" class="btn sm preview-overlay-btn" [attr.data-testid]="'reel-preview-btn-' + idx">Preview</button>
                    </div>
                  }

                  <div class="field">
                    <label>Clip</label>
                    <div class="clip-swap-row">
                      <span class="clip-label" [title]="slot.clip?.prompt || ''">{{ slot.clip?.prompt || slot.outputClipId.slice(0, 8) }}</span>
                      <button type="button" class="btn sm" [attr.data-testid]="'reel-swap-clip-' + idx" (click)="openClipPicker(idx)">Swap</button>
                    </div>
                  </div>

                  <div class="trim-row">
                    <div class="field">
                      <label [for]="'trim-start-' + idx">Start (s)</label>
                      <input
                        [id]="'trim-start-' + idx"
                        type="number"
                        step="0.1"
                        min="0"
                        class="input"
                        [attr.data-testid]="'trim-start-' + idx"
                        [ngModel]="slot.trimStartSec"
                        (ngModelChange)="updateTrim(idx, 'start', +$event)" />
                    </div>
                    <div class="field">
                      <label [for]="'trim-end-' + idx">End (s)</label>
                      <input
                        [id]="'trim-end-' + idx"
                        type="number"
                        step="0.1"
                        min="0.1"
                        class="input"
                        [attr.data-testid]="'trim-end-' + idx"
                        [ngModel]="slot.trimEndSec"
                        (ngModelChange)="updateTrim(idx, 'end', +$event)" />
                    </div>
                  </div>

                  <div class="field">
                    <label>Visual Cue Override</label>
                    <input
                      type="text"
                      dir="auto"
                      class="input"
                      aria-label="Visual cue override"
                      [ngModel]="slot.visualCueOverride ?? ''"
                      (ngModelChange)="updateCue(idx, $event)"
                      placeholder="Macro texture pan..." />
                  </div>
                </div>
              }
            </div>
          </div>

          <!-- Ready Output: Video Preview + ElevenLabs Cue Sheet -->
          @if (reel.status === 'Ready' && reel.videoUrl) {
            <div class="output-grid">
              <div class="card video-card">
                <div class="output-head">
                  <h3>Silent Reel (1080×1920 · No Audio)</h3>
                  <a class="btn sm primary" [href]="reel.videoUrl" [download]="reel.id + '_silent_reel.mp4'" data-testid="download-reel-btn">
                    Download Silent MP4
                  </a>
                </div>
                <div class="reel-preview-wrap">
                  <video
                    data-testid="reel-preview-video"
                    [src]="reel.videoUrl + '?v=' + (reel.updatedAt || reel.actualDurationSec || '')"
                    muted
                    loop
                    autoplay
                    controls
                    playsinline
                    preload="auto">
                  </video>
                </div>
              </div>

              <div class="card cue-card" data-testid="cue-sheet-panel">
                <div class="output-head">
                  <h3>ElevenLabs Farsi Cue Sheet</h3>
                  <button type="button" class="btn sm primary" data-testid="copy-elevenlabs-btn" (click)="copyElevenLabsPrompt()">
                    Copy ElevenLabs Prompt
                  </button>
                </div>

                @if (cueSheet(); as cs) {
                  <div class="meta-row">
                    <span class="badge">{{ cs.cueSheet.totalDurationSec | number:'1.1-1' }}s</span>
                    <span class="badge">~{{ cs.cueSheet.totalMaxFarsiWords }} Farsi words</span>
                  </div>

                  <table class="cue-table">
                    <thead>
                      <tr>
                        <th>Timecode</th>
                        <th>Archetype</th>
                        <th>Budget</th>
                        <th>Visual Clue</th>
                      </tr>
                    </thead>
                    <tbody>
                      @for (b of cs.cueSheet.beats; track b.slotId) {
                        <tr>
                          <td><code>{{ b.timecodeRange }}</code></td>
                          <td>{{ b.archetype }}</td>
                          <td>Max {{ b.maxFarsiWords }}w</td>
                          <td dir="auto">{{ b.visualCue }}</td>
                        </tr>
                      }
                    </tbody>
                  </table>

                  <details open>
                    <summary>LLM → ElevenLabs Farsi Prompt (Markdown)</summary>
                    <pre class="prompt-pre" dir="auto" data-testid="elevenlabs-prompt-text">{{ cs.elevenLabsPromptMarkdown }}</pre>
                  </details>
                }
              </div>
            </div>
          }
        }
      </section>
    </div>

    <app-clip-picker-modal
      [open]="pickerSlotIndex() !== null"
      [title]="'Swap Slot Clip'"
      [materialKitId]="activeReel()?.materialKitId"
      [shotArchetype]="pickerArchetype()"
      (selected)="onPickerClipSelected($event)"
      (closed)="pickerSlotIndex.set(null)" />
  `,
  styles: [`
    .reels-layout { display: grid; grid-template-columns: 280px 1fr; gap: 16px; align-items: start; }
    @media (max-width: 980px) { .reels-layout { grid-template-columns: 1fr; } }
    .drafts-sidebar { display: flex; flex-direction: column; gap: 10px; }
    .sidebar-head { display: flex; justify-content: space-between; align-items: center; }
    h2, h3 { margin: 0; font-size: 16px; }
    .draft-list { display: flex; flex-direction: column; gap: 8px; }
    .draft-item {
      text-align: left; padding: 10px; border-radius: 8px; border: 1px solid var(--border);
      background: var(--bg); color: var(--text); cursor: pointer; display: flex; flex-direction: column; gap: 6px;
      &.active { border-color: var(--accent); background: rgba(99, 102, 241, 0.14); }
    }
    .draft-title { font-weight: 600; font-size: 13px; }
    .draft-sub { display: flex; justify-content: space-between; align-items: center; font-size: 11px; color: var(--muted); }
    .reel-main { display: flex; flex-direction: column; gap: 12px; min-width: 0; }
    .reel-header { display: flex; justify-content: space-between; align-items: center; gap: 12px; flex-wrap: wrap; }
    .meta-row { display: flex; gap: 6px; flex-wrap: wrap; margin-top: 6px; }
    .header-actions { display: flex; gap: 8px; flex-wrap: wrap; align-items: center; }
    .settings-bar {
      width: 100%; display: flex; gap: 8px; flex-wrap: wrap; align-items: center;
      padding-top: 10px; border-top: 1px solid var(--border);
    }
    .prefer-check { display: inline-flex; align-items: center; gap: 5px; font-size: 12px; color: var(--text); cursor: pointer; }
    .slot-badges { display: flex; align-items: center; gap: 4px; flex-wrap: wrap; }
    .badge.sm { font-size: 10px; padding: 1px 6px; }
    .storyboard-strip {
      display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 10px; margin-top: 10px;
    }
    .slot-card {
      border: 1px solid var(--border); border-radius: 8px; padding: 10px; background: var(--bg);
      display: flex; flex-direction: column; gap: 8px;
    }
    .slot-top { display: flex; justify-content: space-between; align-items: center; }
    .move-btns { display: flex; gap: 4px; }
    .poster-wrap { position: relative; cursor: pointer; }
    .preview-overlay-btn { position: absolute; bottom: 6px; right: 6px; background: rgba(0, 0, 0, 0.72); }
    .scrub-btns { display: flex; gap: 4px; flex-wrap: wrap; }
    .clip-swap-row { display: flex; justify-content: space-between; align-items: center; gap: 6px; }
    .clip-label { font-size: 12px; color: var(--muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; flex: 1; min-width: 0; }
    .slot-poster { width: 100%; aspect-ratio: 9 / 16; max-height: 150px; object-fit: cover; border-radius: 6px; background: #000; display: block; }
    .trim-row { display: grid; grid-template-columns: 1fr 1fr; gap: 6px; }
    .field { display: flex; flex-direction: column; gap: 3px; }
    label { font-size: 11px; color: var(--muted); font-weight: 600; }
    .output-grid { display: grid; grid-template-columns: 340px 1fr; gap: 12px; align-items: start; }
    @media (max-width: 980px) { .output-grid { grid-template-columns: 1fr; } }
    .output-head { display: flex; justify-content: space-between; align-items: center; gap: 8px; margin-bottom: 10px; }
    .reel-preview-wrap { background: #000; border-radius: 8px; overflow: hidden; aspect-ratio: 9 / 16; max-height: 520px; margin: 0 auto; }
    .reel-preview-wrap video { width: 100%; height: 100%; object-fit: contain; display: block; }
    .cue-card { display: flex; flex-direction: column; gap: 10px; }
    .cue-table { width: 100%; border-collapse: collapse; font-size: 12px; }
    .cue-table th, .cue-table td { text-align: left; padding: 6px 8px; border-bottom: 1px solid var(--border); }
    .prompt-pre {
      background: var(--bg); border: 1px solid var(--border); border-radius: 8px; padding: 10px;
      font-size: 12px; white-space: pre-wrap; max-height: 320px; overflow: auto;
    }
    .muted { color: var(--muted); font-size: 12px; }
    .empty { text-align: center; padding: 36px; color: var(--muted); }
  `],
})
export class ReelsPage implements OnInit, OnDestroy, HasDirtyState {
  private readonly api = inject(StudioApiService);
  private readonly rt = inject(StudioRealtimeService);
  private readonly fb = inject(StudioFeedbackService);
  private readonly taxonomies = inject(TaxonomyStoreService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly subs: Subscription[] = [];

  readonly archetypes = this.taxonomies.activeShotArchetypes;
  readonly recipes = signal<ReelRecipe[]>([]);
  readonly templates = signal<WorkflowTemplate[]>([]);
  readonly selectedRecipeId = signal('discovery');
  readonly selectedUpscaleTemplateId = signal('');
  readonly preferUpscaled = signal(true);
  readonly reels = signal<ReelDraftSummary[]>([]);
  readonly activeReel = signal<ReelDraftDetail | null>(null);
  readonly editableSlots = signal<ReelSlotDto[]>([]);
  readonly kitClips = signal<OutputClip[]>([]);
  readonly cueSheet = signal<ReelCueSheetResponse | null>(null);

  @ViewChild('slotPreviewVideo') slotPreviewVideoEl?: ElementRef<HTMLVideoElement>;

  readonly showSettings = signal(false);
  readonly isDirty = signal(false);
  readonly previewSlotIndex = signal<number | null>(null);
  readonly pickerSlotIndex = signal<number | null>(null);
  readonly busy = signal(false);
  readonly msg = signal('');
  readonly err = signal('');

  readonly pickerArchetype = computed(() => {
    const idx = this.pickerSlotIndex();
    if (idx === null) return undefined;
    return this.editableSlots()[idx]?.shotArchetype;
  });

  readonly totalPlannedDuration = computed(() =>
    this.editableSlots().reduce((acc, s) => acc + Math.max(0, s.trimEndSec - s.trimStartSec), 0)
  );

  ngOnInit(): void {
    this.loadReels();
    this.api.getReelRecipes().subscribe(list => this.recipes.set(list));
    this.api.getTemplates(true).subscribe(list => this.templates.set(list));
    this.subs.push(
      this.route.paramMap.subscribe(pm => {
        const id = pm.get('id');
        if (id) this.loadReelDetail(id);
      }),
      this.rt.clipUpscaled$.subscribe(ev => {
        const active = this.activeReel();
        if (active && this.editableSlots().some(s => s.outputClipId === ev.clipId)) {
          const status = ev.upscaleStatus as NonNullable<ReelSlotDto['clip']>['upscaleStatus'];
          this.editableSlots.update(slots =>
            slots.map(s =>
              s.outputClipId === ev.clipId && s.clip
                ? {
                    ...s,
                    clip: {
                      ...s.clip,
                      upscaleStatus: status,
                      upscaledWidth: ev.upscaledWidth ?? s.clip.upscaledWidth,
                      upscaledHeight: ev.upscaledHeight ?? s.clip.upscaledHeight,
                    },
                  }
                : s
            )
          );
        }
      }),
      this.rt.reelAssembled$.subscribe(ev => {
        if (this.activeReel()?.id === ev.reelId) {
          this.busy.set(false);
          this.loadReelDetail(ev.reelId);
          this.loadReels();
        }
      }),
      this.rt.reelFailed$.subscribe(ev => {
        if (this.activeReel()?.id === ev.reelId) {
          this.busy.set(false);
          this.err.set(ev.error);
          this.loadReelDetail(ev.reelId);
        }
      })
    );
  }

  ngOnDestroy(): void {
    for (const s of this.subs) s.unsubscribe();
  }

  loadReels(): void {
    this.api.getReels().subscribe(list => {
      this.reels.set(list);
      if (!this.activeReel() && !this.route.snapshot.paramMap.get('id') && list.length > 0) {
        this.openReel(list[0].id);
      }
    });
  }

  async openReel(id: string): Promise<void> {
    if (this.isDirty() && id !== this.activeReel()?.id) {
      const ok = await this.fb.confirm({
        title: 'Unsaved Changes',
        message: 'Discard unsaved storyboard changes and switch reel?',
        confirmLabel: 'Discard & Switch',
        danger: true,
      });
      if (!ok) return;
      this.isDirty.set(false);
    }
    this.router.navigate(['/reels', id]);
  }

  redraftWithRecipe(): void {
    const reel = this.activeReel();
    if (!reel) return;
    this.api.autoDraftReel({
      materialKitId: reel.materialKitId,
      recipeId: this.selectedRecipeId(),
      targetDurationSec: reel.targetDurationSec,
    }).subscribe(next => {
      this.loadReels();
      this.openReel(next.id);
    });
  }

  loadReelDetail(id: string): void {
    this.api.getReel(id).subscribe(detail => {
      this.activeReel.set(detail);
      this.editableSlots.set(detail.slots.map(s => ({ ...s })));
      this.isDirty.set(false);
      this.api.getClips({ materialKitId: detail.materialKitId, limit: 200 }).subscribe(res => {
        this.kitClips.set(res.items);
      });
      if (detail.status === 'Ready') {
        this.api.getReelCueSheet(id).subscribe(cs => this.cueSheet.set(cs));
      } else {
        this.cueSheet.set(null);
      }
    });
  }

  candidateClipsForSlot(slot: ReelSlotDto): OutputClip[] {
    const matching = this.kitClips().filter(c => c.shotArchetype === slot.shotArchetype);
    const list = matching.length > 0 ? matching : this.kitClips();
    if (slot.clip && !list.some(c => c.id === slot.outputClipId)) {
      return [
        {
          id: slot.clip.id,
          jobId: '',
          jobRunId: '',
          projectId: '',
          status: 'Inbox',
          statusChangedAt: '',
          sizeBytes: 0,
          durationMs: slot.clip.durationMs,
          width: slot.clip.width,
          height: slot.clip.height,
          fps: 24,
          videoCodec: 'h264',
          hasAudio: false,
          prompt: slot.clip.prompt,
          templateKey: '',
          templateVersion: 1,
          ingestedAt: '',
          videoUrl: slot.clip.videoUrl,
          posterUrl: slot.clip.posterUrl,
          tags: [],
        },
        ...list,
      ];
    }
    return list;
  }

  toggleSlotPreview(idx: number): void {
    this.previewSlotIndex.update(cur => (cur === idx ? null : idx));
  }

  captureInOut(idx: number, which: 'start' | 'end'): void {
    const vid = this.slotPreviewVideoEl?.nativeElement;
    if (!vid) return;
    const t = Math.round(vid.currentTime * 10) / 10;
    this.updateTrim(idx, which, t);
  }

  openClipPicker(idx: number): void {
    this.pickerSlotIndex.set(idx);
  }

  onPickerClipSelected(clip: OutputClip): void {
    const idx = this.pickerSlotIndex();
    if (idx === null) return;
    this.pickerSlotIndex.set(null);
    this.isDirty.set(true);
    this.editableSlots.update(arr =>
      arr.map((s, i) =>
        i !== idx
          ? s
          : {
              ...s,
              outputClipId: clip.id,
              trimStartSec: 0,
              trimEndSec: Math.min(Math.max(0.5, s.trimEndSec - s.trimStartSec), clip.durationMs / 1000),
              clip: {
                id: clip.id,
                prompt: clip.prompt,
                durationMs: clip.durationMs,
                width: clip.width,
                height: clip.height,
                status: clip.status,
                upscaleStatus: clip.upscaleStatus,
                upscaledWidth: clip.upscaledWidth,
                upscaledHeight: clip.upscaledHeight,
                videoUrl: clip.videoUrl,
                posterUrl: clip.posterUrl,
              },
            }
      )
    );
  }

  moveSlot(idx: number, delta: -1 | 1): void {
    const next = idx + delta;
    const arr = [...this.editableSlots()];
    if (next < 0 || next >= arr.length) return;
    [arr[idx], arr[next]] = [arr[next], arr[idx]];
    this.editableSlots.set(arr);
    this.isDirty.set(true);
  }

  swapClip(idx: number, clipId: string): void {
    const clip = this.kitClips().find(c => c.id === clipId);
    this.isDirty.set(true);
    this.editableSlots.update(arr =>
      arr.map((s, i) =>
        i !== idx
          ? s
          : {
              ...s,
              outputClipId: clipId,
              trimStartSec: 0,
              trimEndSec: clip ? Math.min(s.trimEndSec - s.trimStartSec, clip.durationMs / 1000) : s.trimEndSec,
              clip: clip
                ? {
                    id: clip.id,
                    prompt: clip.prompt,
                    durationMs: clip.durationMs,
                    width: clip.width,
                    height: clip.height,
                    status: clip.status,
                    videoUrl: clip.videoUrl,
                    posterUrl: clip.posterUrl,
                  }
                : s.clip,
            }
      )
    );
  }

  updateTrim(idx: number, which: 'start' | 'end', val: number): void {
    if (!Number.isFinite(val)) return;
    this.isDirty.set(true);
    this.editableSlots.update(arr =>
      arr.map((s, i) => {
        if (i !== idx) return s;
        const maxSec = s.clip?.durationMs ? s.clip.durationMs / 1000 : 60;
        if (which === 'start') {
          const clampedStart = Math.max(0, Math.min(val, Math.max(0, s.trimEndSec - 0.1)));
          return { ...s, trimStartSec: Math.round(clampedStart * 100) / 100 };
        }
        const clampedEnd = Math.min(maxSec, Math.max(s.trimStartSec + 0.1, val));
        return { ...s, trimEndSec: Math.round(clampedEnd * 100) / 100 };
      })
    );
  }

  updateCue(idx: number, val: string): void {
    this.isDirty.set(true);
    this.editableSlots.update(arr =>
      arr.map((s, i) => (i !== idx ? s : { ...s, visualCueOverride: val }))
    );
  }

  saveSlots(after?: () => void): void {
    const reel = this.activeReel();
    if (!reel) return;
    this.err.set('');
    this.msg.set('');
    this.api.updateReelSlots(reel.id, {
      slots: this.editableSlots().map(s => ({
        outputClipId: s.outputClipId,
        shotArchetype: s.shotArchetype,
        trimStartSec: s.trimStartSec,
        trimEndSec: s.trimEndSec,
        visualCueOverride: s.visualCueOverride ?? null,
        sellingPointIndex: s.sellingPointIndex ?? null,
      })),
    }).subscribe({
      next: updated => {
        this.activeReel.set(updated);
        this.editableSlots.set(updated.slots.map(s => ({ ...s })));
        this.isDirty.set(false);
        if (after) after();
        else this.msg.set('Storyboard slots saved.');
      },
      error: e => {
        this.busy.set(false);
        this.err.set(e?.error?.error ?? 'Failed to save slots');
      },
    });
  }

  upscaleLabel(slot: ReelSlotDto): string {
    const status = slot.clip?.upscaleStatus ?? 'None';
    if (status === 'Ready') return 'HD Upscaled';
    if (status === 'Queued' || status === 'Running') return 'Upscaling…';
    if (status === 'Failed') return 'Failed';
    return 'Raw';
  }

  upscaleClips(): void {
    const reel = this.activeReel();
    const tplId = this.selectedUpscaleTemplateId();
    if (!reel || !tplId) return;
    this.err.set('');
    this.msg.set('');
    this.api.upscaleReelClips(reel.id, tplId).subscribe({
      next: res => {
        this.msg.set(`Queued ${res.queuedCount} upscale job(s) (${res.skippedCount} skipped).`);
        if (res.queuedCount > 0) {
          this.editableSlots.update(slots =>
            slots.map(s =>
              s.clip && s.clip.upscaleStatus !== 'Ready' && s.clip.upscaleStatus !== 'Running'
                ? { ...s, clip: { ...s.clip, upscaleStatus: 'Queued' } }
                : s
            )
          );
        }
      },
      error: e => this.err.set(e?.error?.error ?? 'Failed to queue upscale jobs'),
    });
  }

  assemble(): void {
    const reel = this.activeReel();
    if (!reel) return;
    this.busy.set(true);
    this.err.set('');
    this.msg.set('');

    this.saveSlots(() => {
      this.api.assembleReel(reel.id, this.preferUpscaled()).subscribe({
        next: assembled => {
          this.busy.set(false);
          this.activeReel.set(assembled);
          this.msg.set('Silent 1080×1920 MP4 + ElevenLabs Cue Sheet ready.');
          this.api.getReelCueSheet(reel.id).subscribe(cs => this.cueSheet.set(cs));
          this.loadReels();
        },
        error: e => {
          this.busy.set(false);
          this.err.set(e?.error?.detail ?? e?.error?.error ?? 'Assembly failed');
        },
      });
    });
  }

  async deleteActiveReel(): Promise<void> {
    const reel = this.activeReel();
    if (!reel) return;
    const ok = await this.fb.confirm({
      title: 'Delete Reel Draft?',
      message: `Permanently delete "${reel.title}"? This cannot be undone.`,
      confirmLabel: 'Delete',
      danger: true,
    });
    if (!ok) return;
    this.api.deleteReel(reel.id).subscribe({
      next: () => {
        this.fb.ok('Reel draft deleted');
        this.isDirty.set(false);
        this.activeReel.set(null);
        this.editableSlots.set([]);
        this.cueSheet.set(null);
        this.loadReels();
        this.router.navigate(['/reels']);
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to delete reel')),
    });
  }

  copyElevenLabsPrompt(): void {
    const md = this.cueSheet()?.elevenLabsPromptMarkdown;
    if (!md) return;
    navigator.clipboard?.writeText(md);
    this.msg.set('Copied ElevenLabs Farsi prompt to clipboard.');
  }
}
