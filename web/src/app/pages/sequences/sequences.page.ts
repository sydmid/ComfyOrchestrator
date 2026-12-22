import { DecimalPipe } from '@angular/common';
import { moveItemInArray } from '@angular/cdk/drag-drop';
import {
  ChangeDetectionStrategy,
  Component,
  HostListener,
  OnDestroy,
  OnInit,
  ViewChild,
  computed,
  inject,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import { HasDirtyState } from '../../core/dirty-guard';
import {
  FilmSequenceDetail,
  FilmSequenceProfile,
  FilmSequenceShotDto,
  FilmSequenceSummary,
  OutputClip,
  SceneBoard,
  WorkflowTemplate,
} from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';
import { StudioRealtimeService } from '../../core/studio-realtime.service';
import { gridMinColumnPx, normalizeAspectProfile } from '../../shared/aspect-frame.utils';
import { ClipPickerModalComponent } from '../../shared/clip-picker-modal.component';
import { SequenceClipInspectorComponent } from './sequence-clip-inspector.component';
import { SequenceMagneticTimelineComponent } from './sequence-magnetic-timeline.component';
import { SequenceProgramMonitorComponent } from './sequence-program-monitor.component';

const DEFAULT_PROFILES: FilmSequenceProfile[] = [
  { id: '16:9', displayName: 'HD Widescreen (16:9)', width: 1920, height: 1080, fps: 24 },
  { id: '2.39:1', displayName: 'CinemaScope (2.39:1)', width: 1920, height: 804, fps: 24 },
  { id: '1.85:1', displayName: 'Theatrical Flat (1.85:1)', width: 1920, height: 1038, fps: 24 },
  { id: '9:16', displayName: 'Vertical Reel (9:16)', width: 1080, height: 1920, fps: 30 },
];

@Component({
  selector: 'app-sequences-page',
  standalone: true,
  imports: [
    FormsModule,
    DecimalPipe,
    RouterLink,
    ClipPickerModalComponent,
    SequenceProgramMonitorComponent,
    SequenceMagneticTimelineComponent,
    SequenceClipInspectorComponent,
  ],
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
          @if (sceneBoards().length > 0) {
            <select
              class="input sidebar-filter"
              aria-label="Filter sequences by scene"
              data-testid="seq-sidebar-board-filter"
              [ngModel]="sidebarBoardFilter()"
              (ngModelChange)="onSidebarBoardFilter($event)">
              <option value="">All Scenes</option>
              @for (sb of sceneBoards(); track sb.id) {
                <option [value]="sb.id">{{ sb.sceneNumber }} · {{ sb.title }}</option>
              }
            </select>
          }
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

      <!-- Main: NLE Rough-Cut Workstation -->
      <main class="seq-main">
        @if (msg()) { <div class="badge ok" data-testid="seq-msg">{{ msg() }}</div> }
        @if (err()) { <div class="badge err" data-testid="seq-err">{{ err() }}</div> }

        @if (!activeSeq()) {
          <div class="card empty">Create or select a Film Sequence to cut animatics and export to Resolve / Premiere (.otio / .edl).</div>
        } @else {
          @let seq = activeSeq()!;
          @if (seq.status === 'Failed' && seq.errorMessage) {
            <div class="error-banner" data-testid="seq-persistent-err">
              <strong>Assembly Failed:</strong> {{ seq.errorMessage }}
            </div>
          }

          <!-- 1. Sequence Header & Master Actions -->
          <section class="card seq-header">
            <div class="title-block">
              <div class="title-line">
                <h2>{{ editTitle() || seq.title }}</h2>
                @if (seq.sceneBoard; as sb) {
                  <a [routerLink]="['/scene-boards', sb.id]" class="badge accent scene-link" data-testid="seq-scene-link">
                    ← Scene {{ sb.sceneNumber }}
                  </a>
                }
              </div>
              <div class="meta-row">
                <span class="badge accent">{{ editProfile() }} · {{ editScaleMode() }} · {{ editTargetFps() }}fps</span>
                <span class="badge" data-testid="seq-status-badge" [class.ok]="seq.status === 'Ready'" [class.warn]="seq.status === 'Assembling'" [class.err]="seq.status === 'Failed'">{{ seq.status }}</span>
                <span class="badge">{{ totalDuration() | number:'1.1-1' }}s total ({{ editableShots().length }} shots)</span>
              </div>
            </div>

            <div class="header-actions">
              @if (isDirty()) {
                <span class="badge warn" data-testid="dirty-badge">Unsaved changes</span>
              }
              <a
                class="btn sm"
                data-testid="seq-open-pipeline-btn"
                [routerLink]="['/node-editor']"
                [queryParams]="{ scope: 'film', sceneBoardId: seq.sceneBoardId || undefined, sequenceId: seq.id }">
                ◆ Open Pipeline
              </a>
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
                <input
                  class="input sm-sel"
                  aria-label="Sequence title"
                  data-testid="seq-edit-title"
                  [ngModel]="editTitle()"
                  (ngModelChange)="editTitle.set($event); markDirty()"
                  placeholder="Sequence title" />
                <select
                  class="input sm-sel"
                  aria-label="Linked scene board"
                  data-testid="seq-edit-board"
                  [ngModel]="editSceneBoardId()"
                  (ngModelChange)="editSceneBoardId.set($event); markDirty()">
                  <option value="">(No linked scene)</option>
                  @for (sb of sceneBoards(); track sb.id) {
                    <option [value]="sb.id">{{ sb.sceneNumber }} · {{ sb.title }}</option>
                  }
                </select>
                <select class="input sm-sel" aria-label="Output profile" data-testid="seq-edit-profile" [ngModel]="editProfile()" (ngModelChange)="editProfile.set($event); markDirty()">
                  @for (p of profiles(); track p.id) {
                    <option [value]="p.id">{{ p.id }} ({{ p.width }}×{{ p.height }})</option>
                  }
                </select>
                <input
                  type="number"
                  step="0.5"
                  min="12"
                  max="60"
                  class="input sm-fps"
                  aria-label="Target FPS"
                  data-testid="seq-edit-fps"
                  [ngModel]="editTargetFps()"
                  (ngModelChange)="editTargetFps.set(+$event); markDirty()" />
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

          <!-- 2. Upper Workstation: Program Monitor + Contextual Clip Inspector -->
          <div class="nle-upper-grid">
            <app-sequence-program-monitor
              #programMonitor
              [shots]="editableShots()"
              [outputProfile]="editProfile()"
              [targetFps]="editTargetFps()"
              [assembledVideoUrl]="seq.videoUrl ?? null"
              [assembledCacheKey]="seq.updatedAt || String(seq.actualDurationSec || '')"
              [sequenceReady]="seq.status === 'Ready'"
              [isDirty]="isDirty()"
              [selectedShotIndex]="selectedShotIndex()"
              [activePreviewIndex]="activePreviewIndex()"
              (playheadChanged)="playheadSec.set($event)"
              (shotSelected)="selectedShotIndex.set($event)"
              (markIn)="onMonitorMark($event.shotIndex, 'start', $event.localTimeSec)"
              (markOut)="onMonitorMark($event.shotIndex, 'end', $event.localTimeSec)" />

            <app-sequence-clip-inspector
              [shots]="editableShots()"
              [selectedIndex]="selectedShotIndex()"
              [sceneClips]="sceneContextClips()"
              (fieldChanged)="updateShotField(selectedShotIndex(), $event.field, $event.value)"
              (numberChanged)="updateShotNumber(selectedShotIndex(), $event.field, $event.value)"
              (siblingTakeChosen)="swapWithSiblingTake(selectedShotIndex(), $event)"
              (swapRequested)="openSwapPicker(selectedShotIndex())"
              (duplicateRequested)="duplicateShot(selectedShotIndex())"
              (removeRequested)="removeShot(selectedShotIndex())" />
          </div>

          <!-- 3. Lower Workstation: Magnetic Timeline / Storyboard Grid -->
          <section class="card timeline-card">
            <div class="head-row">
              <div class="tl-left">
                <h3>Timeline ({{ editableShots().length }} shots · {{ totalDuration() | number:'1.1-2' }}s)</h3>
                <div class="view-pills" role="group" aria-label="Timeline view mode">
                  <button
                    type="button"
                    class="btn sm"
                    [class.primary]="viewMode() === 'timeline'"
                    data-testid="seq-view-timeline"
                    (click)="viewMode.set('timeline')">
                    Magnetic Timeline
                  </button>
                    <button
                      type="button"
                      class="btn sm"
                      [class.primary]="viewMode() === 'storyboard'"
                      data-testid="seq-view-storyboard"
                      (click)="activePreviewIndex.set(null); viewMode.set('storyboard')">
                      Storyboard Grid
                    </button>
                </div>
              </div>

              <div class="tl-right">
                <span class="muted">Keys: <kbd>Space</kbd> Play · <kbd>I</kbd>/<kbd>O</kbd> Trim · <kbd>L</kbd> Speed · <kbd>Ctrl+S</kbd> Save</span>
                <button type="button" class="btn sm primary" data-testid="seq-add-shot-btn" (click)="openAddPicker()">+ Add Shot</button>
              </div>
            </div>

            @if (editableShots().length === 0) {
              <p class="muted">No shots in timeline yet. Click <strong>+ Add Shot</strong> to drop clips or concept stills onto V1.</p>
            } @else if (viewMode() === 'timeline') {
              <app-sequence-magnetic-timeline
                [shots]="editableShots()"
                [sceneClips]="sceneContextClips()"
                [selectedIndex]="selectedShotIndex()"
                [playheadSec]="playheadSec()"
                (selectShot)="focusShot($event)"
                (previewShot)="openInlineShotPreview($event)"
                (reorder)="onTimelineReorder($event.previousIndex, $event.currentIndex)"
                (moveShot)="moveShot($event.index, $event.delta)"
                (swapShot)="openSwapPicker($event)"
                (duplicateShot)="duplicateShot($event)"
                (removeShot)="removeShot($event)"
                (trimChanged)="updateShotNumber($event.index, $event.field, $event.value)"
                (playheadScrubbed)="onTimelineScrub($event)" />
            } @else {
              <!-- Clean Aspect-Aware Storyboard Grid View -->
              <div
                class="storyboard-grid"
                data-testid="seq-storyboard-grid"
                [attr.data-aspect]="normalizedAspect()"
                [style.--grid-min.px]="storyboardMinCol()">
                @for (shot of editableShots(); track shot.id; let idx = $index) {
                  <article
                    class="sb-shot-card"
                    [class.selected]="selectedShotIndex() === idx"
                    [attr.data-testid]="'seq-shot-' + idx"
                    (click)="focusShot(idx)">
                    <div class="sb-shot-media">
                      @if (shot.clip?.posterUrl) {
                        <img [src]="shot.clip!.posterUrl" [alt]="shot.shotCode || 'shot'" />
                      }
                      <span class="badge top-left">#{{ idx + 1 }} {{ shot.shotCode }}</span>
                      <span class="badge top-right" [class.ok]="shot.clip?.upscaleStatus === 'Ready'" [class.accent]="shot.clip?.mediaType === 'Image'">
                        {{ shotBadge(shot) }}
                      </span>
                      <span class="badge bottom-right">{{ shotDuration(shot) | number:'1.1-1' }}s</span>
                    </div>
                    <div class="sb-shot-foot">
                      <span class="note-trunc" [title]="shot.directorNote || shot.clip?.prompt || ''">
                        {{ shot.directorNote || shot.clip?.prompt || 'No note' }}
                      </span>
                      <div class="move-btns" (click)="$event.stopPropagation()">
                        <button type="button" class="btn sm" (click)="openSwapPicker(idx)" [attr.data-testid]="'seq-swap-shot-' + idx">Swap</button>
                        <button type="button" class="btn sm" (click)="duplicateShot(idx)" [attr.data-testid]="'seq-dup-shot-' + idx">Dup</button>
                        <button type="button" class="btn sm" [disabled]="idx === 0" (click)="moveShot(idx, -1)" aria-label="Move shot left ◀">◀</button>
                        <button type="button" class="btn sm" [disabled]="idx === editableShots().length - 1" (click)="moveShot(idx, 1)" aria-label="Move shot right ▶">▶</button>
                        <button type="button" class="btn sm danger" (click)="removeShot(idx)" aria-label="Remove shot">×</button>
                      </div>
                    </div>
                  </article>
                }
              </div>
            }
          </section>

          <!-- 4. NLE Export & Animatic Delivery Bar -->
          <section class="card output-panel">
            <div class="head-row" style="margin-bottom: 0;">
              <div>
                <h3>NLE Handoff & Delivery</h3>
                <span class="muted">Export OpenTimelineIO / CMX 3600 EDL directly into DaVinci Resolve or Premiere Pro at {{ editTargetFps() }}fps.</span>
              </div>
              <div class="export-btns">
                <a class="btn sm" [href]="otioAbsoluteUrl(seq.id)" [download]="seq.id + '.otio'" data-testid="seq-export-otio">Export .OTIO (Absolute)</a>
                <a class="btn sm" [href]="otioRelativeUrl(seq.id)" [download]="seq.id + '_rel.otio'" data-testid="seq-export-otio-rel">Export .OTIO (Relative)</a>
                <a class="btn sm" [href]="seq.edlUrl" [download]="seq.id + '.edl'" data-testid="seq-export-edl">Export .EDL (CMX 3600)</a>
                <a class="btn sm" [href]="seq.shotListUrl" [download]="seq.id + '_shotlist.json'" data-testid="seq-export-json">Shot-List JSON</a>
                @if (seq.status === 'Ready' && seq.videoUrl) {
                  <a class="btn sm primary" [href]="seq.videoUrl" [download]="seq.id + '_animatic.mp4'" data-testid="seq-download-mp4">Download Animatic MP4</a>
                }
              </div>
            </div>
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
              @for (p of profiles(); track p.id) {
                <option [value]="p.id">{{ p.displayName }} ({{ p.width }}×{{ p.height }} · {{ p.fps }}fps)</option>
              }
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
      [sceneBoardId]="activeSeq()?.sceneBoardId ?? undefined"
      [targetAspect]="editProfile()"
      (selected)="onPickerSelected($event)"
      (closed)="closePicker()" />
  `,
  styles: [`
    .seq-layout { display: grid; grid-template-columns: 280px 1fr; gap: 14px; align-items: start; }
    @media (max-width: 1020px) { .seq-layout { grid-template-columns: 1fr; } }
    .seq-sidebar, .seq-main { display: flex; flex-direction: column; gap: 12px; min-width: 0; }
    h2, h3 { margin: 0; font-size: 16px; }
    .field { display: flex; flex-direction: column; gap: 4px; margin-bottom: 8px; label { font-size: 11px; color: var(--muted); font-weight: 600; } }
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
    .nle-upper-grid { display: grid; grid-template-columns: minmax(0, 1.55fr) minmax(300px, 360px); gap: 12px; align-items: stretch; }
    @media (max-width: 1100px) { .nle-upper-grid { grid-template-columns: 1fr; } }
    .tl-left, .tl-right, .view-pills { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    kbd { background: var(--surface-2); border: 1px solid var(--border); border-radius: 4px; padding: 1px 5px; font-size: 10px; }
    .storyboard-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(var(--grid-min, 220px), 1fr)); gap: 12px; }
    .sb-shot-card {
      border: 1.5px solid var(--border); border-radius: 8px; overflow: hidden; background: var(--bg);
      display: flex; flex-direction: column; cursor: pointer;
      &.selected { border-color: #f59e0b; box-shadow: 0 0 0 1px #f59e0b; }
    }
    .sb-shot-media {
      position: relative; aspect-ratio: var(--media-aspect, 16 / 9); background: #000;
      img { width: 100%; height: 100%; object-fit: cover; display: block; }
      .top-left { position: absolute; top: 6px; left: 6px; }
      .top-right { position: absolute; top: 6px; right: 6px; }
      .bottom-right { position: absolute; bottom: 6px; right: 6px; }
    }
    .sb-shot-foot { padding: 8px; display: flex; flex-direction: column; gap: 6px; }
    .note-trunc { font-size: 12px; color: var(--muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .move-btns { display: flex; gap: 4px; flex-wrap: wrap; }
    .drawer-backdrop { position: fixed; inset: 0; background: rgba(0, 0, 0, 0.65); z-index: 85; display: flex; justify-content: flex-end; }
    .drawer-panel {
      width: min(400px, 100vw); height: 100%; border-radius: 0; border-right: 0;
      overflow-y: auto; display: flex; flex-direction: column; gap: 10px; padding: 18px;
    }
    .drawer-actions { display: flex; gap: 8px; }
    .sm-sel { width: auto; min-width: 140px; }
    .sm-fps { width: 76px; }
    .sidebar-filter { margin-bottom: 8px; }
    .title-line { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .scene-link { text-decoration: none; }
    .error-banner {
      padding: 10px 12px; border-radius: 8px; border: 1px solid rgba(239, 68, 68, 0.5);
      background: rgba(239, 68, 68, 0.14); color: #fecaca; font-size: 13px;
    }
    .inline-check { display: inline-flex; align-items: center; gap: 5px; font-size: 12px; cursor: pointer; }
    .export-btns { display: flex; gap: 6px; flex-wrap: wrap; }
    .muted { color: var(--muted); font-size: 12px; }
    .empty { text-align: center; padding: 36px; color: var(--muted); }
  `],
})
export class SequencesPage implements OnInit, OnDestroy, HasDirtyState {
  protected readonly String = String;
  private readonly api = inject(StudioApiService);
  private readonly rt = inject(StudioRealtimeService);
  private readonly fb = inject(StudioFeedbackService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly subs: Subscription[] = [];

  @ViewChild('programMonitor') programMonitorRef?: SequenceProgramMonitorComponent;

  readonly sequences = signal<FilmSequenceSummary[]>([]);
  readonly sceneBoards = signal<SceneBoard[]>([]);
  readonly profiles = signal<FilmSequenceProfile[]>(DEFAULT_PROFILES);
  readonly templates = signal<WorkflowTemplate[]>([]);
  readonly availableClips = signal<OutputClip[]>([]);
  readonly activeSeq = signal<FilmSequenceDetail | null>(null);
  readonly editableShots = signal<FilmSequenceShotDto[]>([]);
  readonly sidebarBoardFilter = signal('');

  // NLE workstation state
  readonly viewMode = signal<'timeline' | 'storyboard'>('timeline');
  readonly selectedShotIndex = signal<number>(0);
  readonly activePreviewIndex = signal<number | null>(null);
  readonly playheadSec = signal<number>(0);

  // Create form
  readonly newTitle = signal('');
  readonly newSceneBoardId = signal('');
  readonly newProfile = signal('16:9');

  // Edit controls
  readonly editTitle = signal('');
  readonly editSceneBoardId = signal('');
  readonly editProfile = signal('16:9');
  readonly editTargetFps = signal(24);
  readonly editScaleMode = signal<'FitLetterbox' | 'FillCrop'>('FitLetterbox');
  readonly editBurnInSlate = signal(true);
  readonly editPreferUpscaled = signal(true);
  readonly selectedUpscaleTplId = signal('');

  readonly drawerOpen = signal(false);
  readonly showSettings = signal(false);
  readonly isDirty = signal(false);
  readonly pickerMode = signal<'add' | 'swap' | null>(null);
  readonly swapTargetIndex = signal<number | null>(null);
  readonly busy = signal(false);
  readonly msg = signal('');
  readonly err = signal('');

  readonly normalizedAspect = computed(() => normalizeAspectProfile(this.editProfile()));
  readonly storyboardMinCol = computed(() => gridMinColumnPx(this.normalizedAspect()));

  readonly sceneContextClips = computed(() => {
    const boardId = this.editSceneBoardId() || this.activeSeq()?.sceneBoardId;
    const all = this.availableClips();
    if (!boardId) return all;
    const sceneMatches = all.filter(c => c.sceneBoardId === boardId);
    return sceneMatches.length > 0 ? sceneMatches : all;
  });

  readonly totalDuration = computed(() =>
    this.editableShots().reduce((acc, s) => {
      if (s.clip?.mediaType === 'Image') return acc + Math.max(0.2, s.holdDurationSec);
      return acc + Math.max(0.1, s.trimEndSec - s.trimStartSec);
    }, 0)
  );

  openDrawer(): void {
    this.drawerOpen.set(true);
  }

  closeDrawer(): void {
    this.drawerOpen.set(false);
  }

  markDirty(): void {
    this.isDirty.set(true);
  }

  ngOnInit(): void {
    const createForBoard = this.route.snapshot.queryParamMap.get('createForSceneBoard');
    if (createForBoard) {
      this.newSceneBoardId.set(createForBoard);
      this.drawerOpen.set(true);
    }

    this.loadSequences();
    this.api.getFilmSequenceProfiles().subscribe(p => {
      if (p.length > 0) this.profiles.set(p);
    });
    this.api.getSceneBoards().subscribe(b => {
      this.sceneBoards.set(b);
      if (createForBoard) {
        const match = b.find(x => x.id === createForBoard);
        if (match) {
          this.newProfile.set(match.defaultOutputProfile);
          if (!this.newTitle()) this.newTitle.set(`${match.sceneNumber} Rough Cut`);
        }
      }
    });
    this.api.getTemplates(true).subscribe(t =>
      this.templates.set(t.filter(x => x.key !== '__external-import'))
    );
    this.refreshAvailableClips();

    this.subs.push(
      this.route.paramMap.subscribe(pm => {
        const id = pm.get('id');
        if (id) this.loadSequenceDetail(id);
      }),
      this.rt.clipReady$.subscribe(() => this.refreshAvailableClips()),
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

  private refreshAvailableClips(): void {
    this.api.getClips({ limit: 200 }).subscribe(res => this.availableClips.set(res.items));
  }

  loadSequences(): void {
    const boardId = this.sidebarBoardFilter() || undefined;
    this.api.getFilmSequences(boardId).subscribe(list => {
      this.sequences.set(list);
      if (!this.activeSeq() && !this.route.snapshot.paramMap.get('id') && !this.drawerOpen() && list.length > 0) {
        this.openSequence(list[0].id);
      }
    });
  }

  onSidebarBoardFilter(boardId: string): void {
    this.sidebarBoardFilter.set(boardId);
    this.loadSequences();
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
      this.editTitle.set(detail.title);
      this.editSceneBoardId.set(detail.sceneBoardId ?? '');
      this.editProfile.set(detail.outputProfile);
      this.editTargetFps.set(detail.targetFps);
      this.editScaleMode.set(detail.scaleMode);
      this.editBurnInSlate.set(detail.burnInSlate);
      this.editPreferUpscaled.set(detail.preferUpscaled);
      this.isDirty.set(false);
      if (this.selectedShotIndex() >= detail.shots.length) {
        this.selectedShotIndex.set(Math.max(0, detail.shots.length - 1));
      }
    });
  }

  otioAbsoluteUrl(id: string): string {
    return this.api.getOtioExportUrl(id, 'absolute');
  }

  otioRelativeUrl(id: string): string {
    return this.api.getOtioExportUrl(id, 'relative');
  }

  focusShot(idx: number): void {
    if (idx < 0 || idx >= this.editableShots().length) return;
    this.activePreviewIndex.set(null);
    this.selectedShotIndex.set(idx);
    this.programMonitorRef?.setMode('rough');
    this.programMonitorRef?.jumpToShot(idx);
  }

  openInlineShotPreview(idx: number): void {
    if (idx < 0 || idx >= this.editableShots().length) return;
    this.selectedShotIndex.set(idx);
    this.activePreviewIndex.set(idx);
    this.programMonitorRef?.setMode('rough');
    this.programMonitorRef?.jumpToShot(idx);
  }

  onTimelineScrub(globalSec: number): void {
    this.programMonitorRef?.scrubToGlobalSec(globalSec);
  }

  onMonitorMark(shotIdx: number, field: 'start' | 'end', localSec: number): void {
    this.updateShotNumber(shotIdx, field, localSec);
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

  openAddPicker(): void {
    this.swapTargetIndex.set(null);
    this.pickerMode.set('add');
  }

  openSwapPicker(idx: number): void {
    if (idx < 0 || idx >= this.editableShots().length) return;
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
      this.swapWithSiblingTake(swapIdx, clip);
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
        clip: this.toShotClipSummary(clip),
      },
    ]);
    this.selectedShotIndex.set(nextIdx);
    this.isDirty.set(true);
  }

  swapWithSiblingTake(idx: number, clip: OutputClip): void {
    const isStill = clip.mediaType === 'Image';
    const maxDur = isStill ? 2.0 : Math.max(0.2, Math.round((clip.durationMs / 1000) * 1000) / 1000);
    this.editableShots.update(arr =>
      arr.map((s, i) => {
        if (i !== idx) return s;
        if (isStill) {
          return {
            ...s,
            outputClipId: clip.id,
            trimStartSec: 0,
            trimEndSec: 0,
            holdDurationSec: s.holdDurationSec > 0 ? s.holdDurationSec : 2.0,
            clip: this.toShotClipSummary(clip),
          };
        }
        // Auto-clamp TrimOut & TrimIn when swapping in a shorter alternate take
        const prevEnd = s.trimEndSec > 0 ? s.trimEndSec : maxDur;
        const clampedEnd = Math.min(prevEnd, maxDur);
        const clampedStart = Math.min(s.trimStartSec, Math.max(0, clampedEnd - 0.1));
        const finalEnd = Math.max(clampedStart + 0.1, clampedEnd);
        return {
          ...s,
          outputClipId: clip.id,
          trimStartSec: Math.round(clampedStart * 100) / 100,
          trimEndSec: Math.round(finalEnd * 100) / 100,
          holdDurationSec: Math.round((finalEnd - clampedStart) * 100) / 100,
          clip: this.toShotClipSummary(clip),
        };
      })
    );
    this.isDirty.set(true);
  }

  private toShotClipSummary(clip: OutputClip): NonNullable<FilmSequenceShotDto['clip']> {
    return {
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
    };
  }

  onTimelineReorder(previousIndex: number, currentIndex: number): void {
    const arr = [...this.editableShots()];
    moveItemInArray(arr, previousIndex, currentIndex);
    this.editableShots.set(arr);
    this.selectedShotIndex.set(currentIndex);
    this.isDirty.set(true);
  }

  moveShot(idx: number, delta: -1 | 1): void {
    const next = idx + delta;
    const arr = [...this.editableShots()];
    if (next < 0 || next >= arr.length) return;
    [arr[idx], arr[next]] = [arr[next], arr[idx]];
    this.editableShots.set(arr);
    this.selectedShotIndex.set(next);
    this.isDirty.set(true);
  }

  duplicateShot(idx: number): void {
    const arr = [...this.editableShots()];
    const src = arr[idx];
    if (!src) return;
    const copy: FilmSequenceShotDto = {
      ...src,
      id: `tmp-dup-${Date.now()}-${idx}`,
      orderIndex: idx + 1,
      clip: src.clip ? { ...src.clip } : null,
    };
    arr.splice(idx + 1, 0, copy);
    this.editableShots.set(arr);
    this.isDirty.set(true);
    this.focusShot(idx + 1);
  }

  removeShot(idx: number): void {
    const current = this.editableShots();
    const removed = current[idx];
    if (!removed) return;
    this.editableShots.update(arr => arr.filter((_, i) => i !== idx));
    this.selectedShotIndex.set(Math.max(0, Math.min(idx, current.length - 2)));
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
    const nextBoardId = this.editSceneBoardId();
    const hadBoard = !!seq.sceneBoardId;
    this.api.updateFilmSequence(seq.id, {
      title: this.editTitle().trim() || seq.title,
      sceneBoardId: nextBoardId || undefined,
      clearSceneBoard: hadBoard && !nextBoardId,
      outputProfile: this.editProfile(),
      scaleMode: this.editScaleMode(),
      targetFps: this.editTargetFps() > 0 ? this.editTargetFps() : seq.targetFps,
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
        this.editTitle.set(updated.title);
        this.editSceneBoardId.set(updated.sceneBoardId ?? '');
        this.editTargetFps.set(updated.targetFps);
        this.activePreviewIndex.set(null);
        this.isDirty.set(false);
        this.loadSequences();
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

  @HostListener('window:keydown', ['$event'])
  onKeyDown(ev: KeyboardEvent): void {
    if (ev.key === 'Escape' && this.drawerOpen()) {
      this.closeDrawer();
      return;
    }
    if (this.drawerOpen() || this.pickerMode() !== null || !this.activeSeq()) return;

    if ((ev.ctrlKey || ev.metaKey) && ev.key.toLowerCase() === 's') {
      ev.preventDefault();
      this.saveTimeline();
      return;
    }

    const tag = (ev.target as HTMLElement)?.tagName;
    if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT') return;

    const key = ev.key.length === 1 ? ev.key.toLowerCase() : ev.key;
    switch (key) {
      case ' ':
        ev.preventDefault();
        this.programMonitorRef?.togglePlay();
        break;
      case 'k':
        this.programMonitorRef?.pause();
        break;
      case 'l':
        this.programMonitorRef?.cycleRate();
        break;
      case 'i':
        this.programMonitorRef?.emitMarkIn();
        break;
      case 'o':
        this.programMonitorRef?.emitMarkOut();
        break;
      case 'ArrowLeft':
        if (this.selectedShotIndex() > 0) this.focusShot(this.selectedShotIndex() - 1);
        break;
      case 'ArrowRight':
        if (this.selectedShotIndex() < this.editableShots().length - 1) this.focusShot(this.selectedShotIndex() + 1);
        break;
    }
  }
}
