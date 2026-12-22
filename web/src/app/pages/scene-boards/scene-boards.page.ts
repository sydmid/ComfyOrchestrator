import { ChangeDetectionStrategy, Component, HostListener, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Subscription } from 'rxjs';
import {
  Asset,
  FilmSequenceSummary,
  LookbookSubject,
  MaterialKit,
  OutputClip,
  PromptPreset,
  QueueJob,
  SceneBoard,
  WorkflowTemplate,
} from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';
import { StudioRealtimeService } from '../../core/studio-realtime.service';
import { ClipAbCompareComponent } from '../../shared/clip-ab-compare.component';
import { ClipTheatreComponent } from '../../shared/clip-theatre.component';
import { SceneBeatComposerComponent } from './scene-beat-composer.component';
import { SceneCutSequenceDrawerComponent } from './scene-cut-sequence-drawer.component';
import { SceneImportTakeModalComponent } from './scene-import-take-modal.component';
import { SceneLookbookStripComponent } from './scene-lookbook-strip.component';
import { SceneTakeBoardComponent } from './scene-take-board.component';

const IN_FLIGHT_STATES = new Set(['Pending', 'PreparingAssets', 'Submitted', 'Running', 'Ingesting']);

@Component({
  selector: 'app-scene-boards-page',
  standalone: true,
  imports: [
    FormsModule,
    RouterLink,
    ClipAbCompareComponent,
    ClipTheatreComponent,
    SceneBeatComposerComponent,
    SceneCutSequenceDrawerComponent,
    SceneImportTakeModalComponent,
    SceneLookbookStripComponent,
    SceneTakeBoardComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="sb-layout">
      <!-- Left: Scene Board List -->
      <aside class="sb-sidebar">
        <section class="card list-panel">
          <div class="head-row">
            <h3>Scenes ({{ boards().length }})</h3>
            <button type="button" class="btn sm primary" data-testid="new-scene-btn" (click)="openCreateDrawer()">+ New Scene</button>
          </div>
          @if (boards().length === 0) {
            <p class="muted">No scene boards yet. Create your first scene to organize lookbooks and shot explorations.</p>
          } @else {
            <div class="board-list">
              @for (b of boards(); track b.id) {
                <button
                  type="button"
                  class="board-item"
                  [class.active]="activeBoard()?.id === b.id"
                  [attr.data-testid]="'sb-nav-' + b.id"
                  (click)="openBoard(b.id)">
                  <div class="b-top">
                    <strong>{{ b.sceneNumber }} · {{ b.title }}</strong>
                    <span class="badge">{{ b.defaultOutputProfile }}</span>
                  </div>
                  <div class="b-sub">
                    <span>{{ b.lookbookCount }} lookbooks</span>
                    <span>{{ b.totalClips }} takes ({{ b.imageCount }} stills)</span>
                  </div>
                </button>
              }
            </div>
          }
        </section>
      </aside>

      <!-- Right: Active Scene Workbench -->
      <main class="sb-main">
        @if (msg()) {
          <div class="feedback-bar">
            <span class="badge ok" data-testid="sb-msg">{{ msg() }}</span>
            @if (lastQueuedCount() > 0) {
              <a routerLink="/queue" class="btn sm" data-testid="sb-view-queue-link">View in Queue ↗</a>
            }
          </div>
        }
        @if (err()) { <div class="badge err" data-testid="sb-err">{{ err() }}</div> }

        @if (!activeBoard()) {
          <div class="card empty">
            <h3>Film Studio — Scene Boards</h3>
            <p class="muted">Create or select a Scene Board to lock lookbook references, explore shots, and cut animatic sequences.</p>
          </div>
        } @else {
          @let board = activeBoard()!;

          <!-- 1. Rich Scene Header Bar -->
          <section class="card board-head">
            <div class="board-head-info">
              <div class="title-row">
                <h2>{{ board.sceneNumber }} — {{ board.title }}</h2>
                <span class="badge accent">{{ board.defaultOutputProfile }} · {{ board.targetFps }}fps</span>
                @if (board.timeOfDay) { <span class="badge">{{ board.timeOfDay }}</span> }
                @if (board.locationNotes) { <span class="badge">{{ board.locationNotes }}</span> }
                @if (board.moodPaletteNotes) { <span class="badge">{{ board.moodPaletteNotes }}</span> }
                <span class="badge">{{ board.totalClips }} takes</span>
              </div>
              @if (board.synopsis) {
                <p class="synopsis">{{ board.synopsis }}</p>
              }
              @if (sceneSequences().length > 0) {
                <div class="linked-seqs" data-testid="sb-linked-sequences">
                  <span class="muted">Sequences:</span>
                  @for (seq of sceneSequences(); track seq.id) {
                    <a [routerLink]="['/sequences', seq.id]" class="badge accent seq-pill">
                      {{ seq.title }} ({{ seq.shotCount }} shots · {{ seq.status }}) ↗
                    </a>
                  }
                </div>
              }
            </div>

            <div class="board-head-actions">
              <a
                class="btn sm"
                data-testid="sb-open-pipeline-btn"
                [routerLink]="['/node-editor']"
                [queryParams]="{ scope: 'film', sceneBoardId: board.id }">
                ◆ Open Pipeline
              </a>
              <button
                type="button"
                class="btn sm"
                data-testid="sb-import-take-btn"
                (click)="importTakeModalOpen.set(true)">
                ⬆ Import External Take
              </button>
              <button
                type="button"
                class="btn sm primary"
                data-testid="sb-cut-sequence-btn"
                (click)="cutSequenceFromScene(board.id)">
                Cut Sequence from Scene ↗
              </button>
              <button type="button" class="btn sm" data-testid="sb-edit-btn" (click)="openEditDrawer(board)">Edit Scene</button>
              <button type="button" class="btn danger sm" (click)="deleteBoard(board.id)">Delete Scene</button>
            </div>
          </section>

          <!-- 2. Visual Lookbook Strip -->
          <app-scene-lookbook-strip
            [sceneBoardId]="board.id"
            [lookbooks]="lookbooks()"
            [sceneAssets]="sceneAssets()"
            (changed)="onBoardDataChanged()"
            (useInPrompt)="onUseLookbookInPrompt($event)"
            (statusMessage)="msg.set($event)" />

          <!-- 3. Shot-First Collapsible Beat Bar & Full Beat Sheet -->
          <app-scene-beat-composer
            [board]="board"
            [lookbooks]="lookbooks()"
            [templates]="templates()"
            [presets]="presets()"
            [nextShotNumberHint]="nextShotNumberHint()"
            [(expanded)]="composerExpanded"
            [(selectedLookbookId)]="expLookbookId"
            [(expTplId)]="expTplId"
            [(expI2vTplId)]="expI2vTplId"
            (presetsChanged)="presets.set($event)"
            (queued)="onExplorationQueued($event)"
            (queueError)="err.set($event)" />

          <!-- 4. Visual Shot & Take Board (Ascending Story Lanes + Live Rendering Placeholders + Bulk Triage) -->
          <app-scene-take-board
            [sceneNumber]="board.sceneNumber"
            [aspectProfile]="board.defaultOutputProfile"
            [clips]="clips()"
            [activeJobs]="activeSceneJobs()"
            [progressByJob]="rt.progressByJob()"
            [sceneAssets]="sceneAssets()"
            [sequences]="sequences()"
            (openTheatre)="openTheatre($event)"
            (clipUpdated)="onTheatreClipUpdated($event)"
            (batchChanged)="onBoardDataChanged()"
            (compareTakes)="openAbCompare($event)"
            (cutSequenceWithIds)="openCutSequenceDrawer($event)"
            (animateStill)="animateStillClip($event)"
            (sequenceUpdated)="loadSequences()" />
        }
      </main>
    </div>

    @if (cutSeqDrawerOpen() && activeBoard(); as board) {
      <app-scene-cut-sequence-drawer
        [board]="board"
        [clips]="clips()"
        [preselectedClipIds]="cutSeqPreselectedIds()"
        (created)="onSequenceCreatedFromScene($event.id)"
        (closed)="cutSeqDrawerOpen.set(false)" />
    }

    @if (abCompareCandidates().length >= 2 && activeBoard(); as board) {
      <app-clip-ab-compare
        [candidates]="abCompareCandidates()"
        [aspectProfile]="board.defaultOutputProfile"
        (clipsUpdated)="onAbCompareUpdated($event)"
        (closed)="abCompareCandidates.set([])" />
    }

    @if (importTakeModalOpen() && activeBoard(); as board) {
      <app-scene-import-take-modal
        [sceneBoardId]="board.id"
        [defaultShotCode]="nextDefaultShotCode()"
        [lookbooks]="lookbooks()"
        (imported)="onExternalTakeImported($event)"
        (closed)="importTakeModalOpen.set(false)" />
    }

    @if (drawerOpen()) {
      <div class="drawer-backdrop" (click)="closeDrawer()">
        <aside class="card drawer-panel" role="dialog" aria-modal="true" aria-labelledby="sb-drawer-title" data-testid="sb-form-drawer" (click)="$event.stopPropagation()">
          <div class="head-row">
            <h2 id="sb-drawer-title">{{ editingBoardId() ? 'Edit Scene Board' : 'New Scene Board' }}</h2>
            <button type="button" class="btn sm" aria-label="Close drawer" (click)="closeDrawer()">✕</button>
          </div>
          <div class="two-col">
            <div class="field">
              <label for="sb-number">Scene #</label>
              <input id="sb-number" class="input" data-testid="sb-number-input" [ngModel]="sceneNumber()" (ngModelChange)="sceneNumber.set($event)" placeholder="SC01" />
            </div>
            <div class="field">
              <label for="sb-aspect">Aspect Profile</label>
              <select id="sb-aspect" class="input" data-testid="sb-aspect-select" [ngModel]="defaultAspect()" (ngModelChange)="defaultAspect.set($event)">
                <option value="16:9">16:9 HD (24fps)</option>
                <option value="2.39:1">2.39:1 Scope (24fps)</option>
                <option value="1.85:1">1.85:1 Flat (24fps)</option>
                <option value="9:16">9:16 Vertical (30fps)</option>
              </select>
            </div>
          </div>
          <div class="field">
            <label for="sb-title">Scene Title</label>
            <input id="sb-title" class="input" data-testid="sb-title-input" [ngModel]="title()" (ngModelChange)="title.set($event)" placeholder="Neon Diner Rain Exterior" />
          </div>
          <div class="two-col">
            <div class="field">
              <label for="sb-tod">Time of Day</label>
              <input id="sb-tod" class="input" [ngModel]="timeOfDay()" (ngModelChange)="timeOfDay.set($event)" placeholder="Night Exterior" />
            </div>
            <div class="field">
              <label for="sb-fps">Target FPS</label>
              <input id="sb-fps" type="number" step="0.5" min="12" max="60" class="input" [ngModel]="targetFps()" (ngModelChange)="targetFps.set(+$event)" />
            </div>
          </div>
          <div class="field">
            <label for="sb-synopsis">Synopsis / Visual Notes</label>
            <textarea id="sb-synopsis" class="input" rows="3" data-testid="sb-synopsis-input" [ngModel]="synopsis()" (ngModelChange)="synopsis.set($event)" placeholder="Detective waits beneath flickering sodium streetlight..."></textarea>
          </div>
          <details class="adv-details">
            <summary>Location, Palette & Slug (optional)</summary>
            <div class="adv-body">
              <div class="field">
                <label for="sb-location">Location Notes</label>
                <input id="sb-location" class="input" [ngModel]="locationNotes()" (ngModelChange)="locationNotes.set($event)" placeholder="Wet asphalt alley behind diner" />
              </div>
              <div class="field">
                <label for="sb-mood">Mood & Palette Notes</label>
                <input id="sb-mood" class="input" [ngModel]="moodPaletteNotes()" (ngModelChange)="moodPaletteNotes.set($event)" placeholder="Amber sodium + cyan neon reflections" />
              </div>
              <div class="field">
                <label for="sb-slug">Custom Slug</label>
                <input id="sb-slug" class="input" [ngModel]="slug()" (ngModelChange)="slug.set($event)" placeholder="auto-generated if blank" />
              </div>
            </div>
          </details>
          <div class="drawer-actions">
            <button type="button" class="btn primary" data-testid="sb-create-btn" (click)="saveBoardDrawer()">
              {{ editingBoardId() ? 'Save Scene Changes' : 'Create Scene Board' }}
            </button>
            <button type="button" class="btn" (click)="closeDrawer()">Cancel</button>
          </div>
        </aside>
      </div>
    }

    <app-clip-theatre
      domainContext="film"
      [clips]="clips()"
      [activeClipId]="theatreClipId()"
      [materialKits]="materialKits()"
      [sceneBoards]="boards()"
      [sequences]="sequences()"
      (closed)="theatreClipId.set(null)"
      (clipIdChange)="theatreClipId.set($event)"
      (clipUpdated)="onTheatreClipUpdated($event)" />
  `,
  styles: [`
    .sb-layout { display: grid; grid-template-columns: 300px 1fr; gap: 16px; align-items: start; }
    @media (max-width: 980px) { .sb-layout { grid-template-columns: 1fr; } }
    .sb-sidebar, .sb-main { display: flex; flex-direction: column; gap: 12px; min-width: 0; }
    h2, h3 { margin: 0; font-size: 16px; }
    .two-col { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
    .field { display: flex; flex-direction: column; gap: 4px; margin-bottom: 8px; label { font-size: 11px; color: var(--muted); font-weight: 600; } }
    .head-row { display: flex; justify-content: space-between; align-items: center; margin-bottom: 8px; gap: 8px; }
    .feedback-bar { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .board-list { display: flex; flex-direction: column; gap: 6px; }
    .board-item {
      text-align: left; padding: 10px; border-radius: 8px; border: 1px solid var(--border);
      background: var(--bg); color: var(--text); cursor: pointer; display: flex; flex-direction: column; gap: 4px;
      &.active { border-color: var(--accent); background: rgba(99, 102, 241, 0.14); }
    }
    .b-top { display: flex; justify-content: space-between; align-items: center; gap: 6px; }
    .b-sub { display: flex; justify-content: space-between; font-size: 11px; color: var(--muted); }
    .board-head { display: flex; justify-content: space-between; align-items: flex-start; gap: 12px; flex-wrap: wrap; }
    .board-head-info { flex: 1; min-width: 240px; }
    .board-head-actions { display: flex; gap: 6px; flex-wrap: wrap; }
    .title-row { display: flex; gap: 8px; flex-wrap: wrap; align-items: center; }
    .synopsis { margin: 8px 0 0; font-size: 13px; color: var(--muted); }
    .linked-seqs { display: flex; gap: 6px; flex-wrap: wrap; align-items: center; margin-top: 8px; }
    .seq-pill { text-decoration: none; }
    .adv-details { border: 1px solid var(--border); border-radius: 8px; padding: 8px 10px; background: var(--bg); summary { cursor: pointer; font-size: 12px; font-weight: 600; color: var(--muted); } }
    .adv-body { margin-top: 8px; }
    .muted { color: var(--muted); font-size: 12px; }
    .empty { text-align: center; padding: 36px; color: var(--muted); }
    .drawer-backdrop { position: fixed; inset: 0; background: rgba(0, 0, 0, 0.65); z-index: 85; display: flex; justify-content: flex-end; }
    .drawer-panel {
      width: min(440px, 100vw); height: 100%; border-radius: 0; border-right: 0;
      overflow-y: auto; display: flex; flex-direction: column; gap: 10px; padding: 18px;
    }
    .drawer-actions { display: flex; gap: 8px; margin-top: 6px; }
  `],
})
export class SceneBoardsPage implements OnInit, OnDestroy {
  private readonly api = inject(StudioApiService);
  readonly rt = inject(StudioRealtimeService);
  private readonly fb = inject(StudioFeedbackService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly subs: Subscription[] = [];

  readonly boards = signal<SceneBoard[]>([]);
  readonly activeBoard = signal<SceneBoard | null>(null);
  readonly lookbooks = signal<LookbookSubject[]>([]);
  readonly sceneAssets = signal<Asset[]>([]);
  readonly clips = signal<OutputClip[]>([]);
  readonly queueJobs = signal<QueueJob[]>([]);
  readonly templates = signal<WorkflowTemplate[]>([]);
  readonly presets = signal<PromptPreset[]>([]);
  readonly materialKits = signal<MaterialKit[]>([]);
  readonly sequences = signal<FilmSequenceSummary[]>([]);
  readonly theatreClipId = signal<string | null>(null);
  readonly importTakeModalOpen = signal(false);
  readonly cutSeqDrawerOpen = signal(false);
  readonly cutSeqPreselectedIds = signal<string[]>([]);
  readonly abCompareCandidates = signal<OutputClip[]>([]);

  // Create / Edit board drawer
  readonly drawerOpen = signal(false);
  readonly editingBoardId = signal<string | null>(null);
  readonly sceneNumber = signal('SC01');
  readonly defaultAspect = signal('16:9');
  readonly title = signal('');
  readonly timeOfDay = signal('');
  readonly targetFps = signal(24);
  readonly synopsis = signal('');
  readonly locationNotes = signal('');
  readonly moodPaletteNotes = signal('');
  readonly slug = signal('');

  // Shared exploration bindings
  readonly composerExpanded = signal(true);
  readonly expTplId = signal('');
  readonly expI2vTplId = signal('');
  readonly expLookbookId = signal('');
  readonly lastQueuedCount = signal(0);

  readonly msg = signal('');
  readonly err = signal('');

  readonly sceneSequences = computed(() => {
    const id = this.activeBoard()?.id;
    return id ? this.sequences().filter(s => s.sceneBoardId === id) : [];
  });

  readonly activeSceneJobs = computed(() => {
    const id = this.activeBoard()?.id;
    if (!id) return [];
    return this.queueJobs().filter(j => j.sceneBoardId === id && IN_FLIGHT_STATES.has(j.state));
  });

  readonly nextShotNumberHint = computed(() => {
    let maxNum = 0;
    for (const c of this.clips()) {
      const m = /_(\d+)[A-Za-z]?$/.exec(c.shotCode ?? '');
      if (m) maxNum = Math.max(maxNum, parseInt(m[1], 10));
    }
    for (const j of this.activeSceneJobs()) {
      const m = /_(\d+)[A-Za-z]?$/.exec(j.shotCode ?? '');
      if (m) maxNum = Math.max(maxNum, parseInt(m[1], 10));
    }
    return maxNum === 0 ? 10 : Math.ceil((maxNum + 1) / 10) * 10;
  });

  readonly nextDefaultShotCode = computed(() => {
    const sn = this.activeBoard()?.sceneNumber ?? 'SC01';
    return `${sn}_${String(this.nextShotNumberHint()).padStart(3, '0')}`;
  });

  openCreateDrawer(): void {
    this.editingBoardId.set(null);
    this.sceneNumber.set('SC01');
    this.defaultAspect.set('16:9');
    this.title.set('');
    this.timeOfDay.set('');
    this.targetFps.set(24);
    this.synopsis.set('');
    this.locationNotes.set('');
    this.moodPaletteNotes.set('');
    this.slug.set('');
    this.drawerOpen.set(true);
  }

  openEditDrawer(board: SceneBoard): void {
    this.editingBoardId.set(board.id);
    this.sceneNumber.set(board.sceneNumber);
    this.defaultAspect.set(board.defaultOutputProfile);
    this.title.set(board.title);
    this.timeOfDay.set(board.timeOfDay ?? '');
    this.targetFps.set(board.targetFps);
    this.synopsis.set(board.synopsis ?? '');
    this.locationNotes.set(board.locationNotes ?? '');
    this.moodPaletteNotes.set(board.moodPaletteNotes ?? '');
    this.slug.set(board.slug);
    this.drawerOpen.set(true);
  }

  closeDrawer(): void {
    this.drawerOpen.set(false);
  }

  @HostListener('window:keydown.escape')
  onEscape(): void {
    if (this.drawerOpen()) this.closeDrawer();
  }

  ngOnInit(): void {
    this.loadBoards();
    this.loadQueueJobs();
    this.api.getTemplates(true).subscribe(list => {
      const visible = list.filter(t => t.key !== '__external-import');
      this.templates.set(visible);
      if (visible.length > 0 && !this.expTplId()) this.expTplId.set(visible[0].id);
    });
    this.api.getPresets().subscribe(list => this.presets.set(list));
    this.api.getMaterialKits().subscribe(list => this.materialKits.set(list));
    this.loadSequences();
    this.subs.push(
      this.route.paramMap.subscribe(pm => {
        const id = pm.get('id');
        if (id) this.loadBoardDetail(id);
      }),
      this.rt.queueDirty$.subscribe(() => {
        this.loadQueueJobs();
      }),
      this.rt.clipReady$.subscribe(() => {
        const active = this.activeBoard();
        if (active) this.loadBoardDetail(active.id, true);
        this.loadBoards();
        this.loadQueueJobs();
      })
    );
  }

  ngOnDestroy(): void {
    for (const s of this.subs) s.unsubscribe();
  }

  loadQueueJobs(): void {
    this.api.getQueue().subscribe({
      next: res => this.queueJobs.set(res.items),
      error: () => { /* queue banner handles errors */ },
    });
  }

  loadBoards(): void {
    this.api.getSceneBoards().subscribe(list => {
      this.boards.set(list);
      if (!this.activeBoard() && !this.route.snapshot.paramMap.get('id') && list.length > 0) {
        this.openBoard(list[0].id);
      }
    });
  }

  loadSequences(): void {
    this.api.getFilmSequences().subscribe(list => this.sequences.set(list));
  }

  openBoard(id: string): void {
    this.router.navigate(['/scene-boards', id]);
  }

  loadBoardDetail(id: string, preserveComposerOpen = false): void {
    const prevId = this.activeBoard()?.id;
    this.api.getSceneBoard(id).subscribe(res => {
      this.activeBoard.set(res.board);
      this.lookbooks.set(res.lookbooks);
      this.sceneAssets.set(res.assets);
      this.clips.set(res.clips);
      if (!preserveComposerOpen && prevId !== res.board.id) {
        // Auto-expand when empty (takes === 0) so first-take flow & E2E selectors are immediate; auto-collapse when dailies exist
        this.composerExpanded.set(res.clips.length === 0);
      }
    });
  }

  onBoardDataChanged(): void {
    const active = this.activeBoard();
    if (active) this.loadBoardDetail(active.id, true);
    this.loadBoards();
  }

  onUseLookbookInPrompt(lbId: string): void {
    this.expLookbookId.set(lbId);
    this.composerExpanded.set(true);
  }

  onExplorationQueued(res: { enqueuedCount: number; i2vCount: number; t2vCount: number; jobIds: string[] }): void {
    this.err.set('');
    this.lastQueuedCount.set(res.enqueuedCount);
    this.msg.set(`Queued ${res.enqueuedCount} exploration job(s) [${res.i2vCount} I2V, ${res.t2vCount} base]`);
    this.loadQueueJobs();
  }

  onExternalTakeImported(clip: OutputClip): void {
    this.importTakeModalOpen.set(false);
    this.msg.set(`Imported external take ${clip.shotCode || ''} (${clip.width}×${clip.height})`);
    const active = this.activeBoard();
    if (active) this.loadBoardDetail(active.id, true);
    this.loadBoards();
  }

  saveBoardDrawer(): void {
    const t = this.title().trim();
    if (!t) return;
    this.err.set('');
    this.msg.set('');
    const editId = this.editingBoardId();
    const payload = {
      title: t,
      sceneNumber: this.sceneNumber().trim() || 'SC01',
      slug: this.slug().trim() || undefined,
      timeOfDay: this.timeOfDay().trim() || undefined,
      synopsis: this.synopsis().trim() || undefined,
      locationNotes: this.locationNotes().trim() || undefined,
      moodPaletteNotes: this.moodPaletteNotes().trim() || undefined,
      defaultOutputProfile: this.defaultAspect(),
      targetFps: this.targetFps() > 0 ? this.targetFps() : 24,
    };

    if (editId) {
      this.api.updateSceneBoard(editId, payload).subscribe({
        next: updated => {
          this.drawerOpen.set(false);
          this.msg.set(`Updated scene ${updated.sceneNumber} — ${updated.title}`);
          this.loadBoards();
          this.loadBoardDetail(updated.id, true);
        },
        error: e => this.err.set(e?.error?.error ?? 'Failed to update scene board'),
      });
    } else {
      this.api.createSceneBoard(payload).subscribe({
        next: created => {
          this.title.set('');
          this.synopsis.set('');
          this.drawerOpen.set(false);
          this.msg.set(`Created scene ${created.sceneNumber} — ${created.title}`);
          this.loadBoards();
          this.openBoard(created.id);
        },
        error: e => this.err.set(e?.error?.error ?? 'Failed to create scene board'),
      });
    }
  }

  async deleteBoard(id: string): Promise<void> {
    const board = this.activeBoard();
    const ok = await this.fb.confirm({
      title: 'Delete Scene Board?',
      message: `Delete "${board?.sceneNumber ?? ''} ${board?.title ?? 'this scene board'}"? Existing takes will remain in Gallery.`,
      confirmLabel: 'Delete Scene',
      danger: true,
    });
    if (!ok) return;
    this.api.deleteSceneBoard(id).subscribe({
      next: () => {
        this.fb.ok('Scene board deleted');
        this.activeBoard.set(null);
        this.lookbooks.set([]);
        this.sceneAssets.set([]);
        this.clips.set([]);
        this.loadBoards();
        this.router.navigate(['/scene-boards']);
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to delete scene board')),
    });
  }

  animateStillClip(clip: OutputClip): void {
    const board = this.activeBoard();
    this.api.promoteClipToAsset(clip.id).subscribe({
      next: asset => {
        this.fb.ok(`Promoted still to asset — opening Compose`);
        this.router.navigate(['/compose'], {
          queryParams: {
            startAssetId: asset.id,
            templateId: this.expI2vTplId() || undefined,
            sceneBoardId: board?.id || clip.sceneBoardId || undefined,
            shotCode: clip.shotCode || undefined,
            lookbookSubjectId: clip.lookbookSubjectId || this.expLookbookId() || undefined,
          },
        });
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to promote still for I2V')),
    });
  }

  cutSequenceFromScene(boardId: string): void {
    if (this.clips().length === 0) {
      this.router.navigate(['/sequences'], { queryParams: { createForSceneBoard: boardId } });
      return;
    }
    this.cutSeqPreselectedIds.set([]);
    this.cutSeqDrawerOpen.set(true);
  }

  openCutSequenceDrawer(ids: string[]): void {
    this.cutSeqPreselectedIds.set(ids);
    this.cutSeqDrawerOpen.set(true);
  }

  onSequenceCreatedFromScene(seqId: string): void {
    this.cutSeqDrawerOpen.set(false);
    this.loadSequences();
    this.router.navigate(['/sequences', seqId]);
  }

  openAbCompare(candidates: OutputClip[]): void {
    this.abCompareCandidates.set(candidates);
  }

  onAbCompareUpdated(updatedList: OutputClip[]): void {
    for (const u of updatedList) {
      this.onTheatreClipUpdated(u);
    }
    this.onBoardDataChanged();
  }

  openTheatre(clipId: string): void {
    this.theatreClipId.set(clipId);
  }

  onTheatreClipUpdated(updated: OutputClip): void {
    this.clips.update(list => list.map(c => c.id === updated.id ? updated : c));
  }
}
