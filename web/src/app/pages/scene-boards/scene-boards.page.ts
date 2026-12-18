import { ChangeDetectionStrategy, Component, HostListener, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { Subscription } from 'rxjs';
import {
  FilmSequenceSummary,
  LookbookKind,
  LookbookSubject,
  MaterialKit,
  OutputClip,
  PromptPreset,
  SceneBoard,
  WorkflowTemplate,
} from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';
import { TaxonomyStoreService } from '../../core/taxonomy-store.service';
import { StudioRealtimeService } from '../../core/studio-realtime.service';
import { ClipTheatreComponent } from '../../shared/clip-theatre.component';

@Component({
  selector: 'app-scene-boards-page',
  standalone: true,
  imports: [FormsModule, ClipTheatreComponent],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="sb-layout">
      <!-- Left: Scene Board List -->
      <aside class="sb-sidebar">
        <section class="card list-panel">
          <div class="head-row">
            <h3>Scenes ({{ boards().length }})</h3>
            <button type="button" class="btn sm primary" data-testid="new-scene-btn" (click)="openDrawer()">+ New Scene</button>
          </div>
          @if (boards().length === 0) {
            <p class="muted">No scene boards yet.</p>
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

      <!-- Right: Active Scene Workspace -->
      <main class="sb-main">
        @if (msg()) { <div class="badge ok" data-testid="sb-msg">{{ msg() }}</div> }
        @if (err()) { <div class="badge err">{{ err() }}</div> }

        @if (!activeBoard()) {
          <div class="card empty">Create or select a Scene Board to manage lookbooks, mood boards, and shot explorations.</div>
        } @else {
          @let board = activeBoard()!;
          <section class="card board-head">
            <div>
              <h2>{{ board.sceneNumber }} — {{ board.title }}</h2>
              <div class="meta-row">
                <span class="badge accent">{{ board.defaultOutputProfile }} · {{ board.targetFps }}fps</span>
                @if (board.timeOfDay) { <span class="badge">{{ board.timeOfDay }}</span> }
                <span class="badge">{{ board.totalClips }} takes</span>
              </div>
              @if (board.synopsis) {
                <p class="synopsis">{{ board.synopsis }}</p>
              }
            </div>
            <button type="button" class="btn danger sm" (click)="deleteBoard(board.id)">Delete Scene</button>
          </section>

          <!-- Lookbook Subjects Tray -->
          <section class="card">
            <div class="head-row">
              <h3>Lookbook Subjects (Characters / Locations / Props / Lighting)</h3>
            </div>
            <div class="lookbook-form">
              <select class="input" aria-label="Lookbook kind" data-testid="lb-kind-select" [ngModel]="lbKind()" (ngModelChange)="lbKind.set($event)">
                @for (k of lookbookKinds(); track k.value) {
                  <option [value]="k.value">{{ k.label }}</option>
                }
              </select>
              <input class="input" data-testid="lb-name-input" [ngModel]="lbName()" (ngModelChange)="lbName.set($event)" placeholder="Name (e.g. Detective Mara)" />
              <input class="input" data-testid="lb-anchor-input" [ngModel]="lbAnchor()" (ngModelChange)="lbAnchor.set($event)" placeholder="Prompt anchor (e.g. woman in trenchcoat, silver bob)" />
              <label class="btn sm">
                {{ lbRefFile() ? lbRefFile()!.name : '+ Ref Image' }}
                <input type="file" hidden accept="image/*" data-testid="lb-ref-input" (change)="onLookbookFile($event)" />
              </label>
              <button type="button" class="btn primary sm" data-testid="lb-add-btn" (click)="addLookbook()">Add Lookbook</button>
            </div>

            @if (lookbooks().length > 0) {
              <div class="lookbook-grid" data-testid="lookbook-grid">
                @for (lb of lookbooks(); track lb.id) {
                  <div class="lb-card" [attr.data-testid]="'lb-card-' + lb.id">
                    @if (lb.primaryReferenceThumbUrl) {
                      <img [src]="lb.primaryReferenceThumbUrl" [alt]="lb.name" />
                    }
                    <div class="lb-body">
                      <div class="b-top">
                        <span class="badge accent">{{ lb.kind }}</span>
                        <button type="button" class="btn sm danger" aria-label="Remove lookbook subject" (click)="removeLookbook(lb.id)">×</button>
                      </div>
                      <strong>{{ lb.name }}</strong>
                      <div class="muted">{{ lb.promptAnchorText }}</div>
                    </div>
                  </div>
                }
              </div>
            }
          </section>

          <!-- Exploration Queue Launcher -->
          <section class="card">
            <h3>Shot & Mood-Board Exploration</h3>
            <div class="explore-grid">
              <div class="field">
                <label for="exp-tpl">Base Workflow (T2I / T2V)</label>
                <select id="exp-tpl" class="input" data-testid="exp-tpl-select" [ngModel]="expTplId()" (ngModelChange)="expTplId.set($event)">
                  @for (t of templates(); track t.id) {
                    <option [value]="t.id">{{ t.displayName }} ({{ t.kind }})</option>
                  }
                </select>
              </div>
              <div class="field">
                <label for="exp-i2v">Optional I2V / Ref Template</label>
                <select id="exp-i2v" class="input" data-testid="exp-i2v-select" [ngModel]="expI2vTplId()" (ngModelChange)="expI2vTplId.set($event)">
                  <option value="">(None — use base template)</option>
                  @for (t of templates(); track t.id) {
                    <option [value]="t.id">{{ t.displayName }} ({{ t.kind }})</option>
                  }
                </select>
              </div>
              <div class="field">
                <label for="exp-lb">Lookbook Subject</label>
                <select id="exp-lb" class="input" data-testid="exp-lb-select" [ngModel]="expLookbookId()" (ngModelChange)="expLookbookId.set($event)">
                  <option value="">(None)</option>
                  @for (lb of lookbooks(); track lb.id) {
                    <option [value]="lb.id">{{ lb.kind }}: {{ lb.name }}</option>
                  }
                </select>
              </div>
              <div class="field">
                <label for="exp-shotcode">Shot Code</label>
                <input id="exp-shotcode" class="input" data-testid="exp-shotcode-input" [ngModel]="expShotCode()" (ngModelChange)="expShotCode.set($event)" placeholder="SC01_010A" />
              </div>
            </div>

            <div class="field" style="margin-top: 8px;">
              <label for="exp-prompts">Shot / Beat Prompts (one per line)</label>
              <textarea id="exp-prompts" class="input" rows="3" data-testid="exp-prompts-input" [ngModel]="expPromptsText()" (ngModelChange)="expPromptsText.set($event)" placeholder="wide wet alley entrance&#10;medium close-up under neon diner sign"></textarea>
            </div>

            <div class="preset-row">
              @for (p of displayedPresets(); track p.id) {
                <button
                  type="button"
                  class="btn sm"
                  [class.primary]="expPresetKeys().includes(p.key)"
                  (click)="toggleExpPreset(p.key)">
                  {{ p.label }}
                </button>
              }
              @if (presets().length > 12) {
                <button
                  type="button"
                  class="btn sm"
                  data-testid="sb-toggle-presets-btn"
                  (click)="showAllPresets.set(!showAllPresets())">
                  {{ showAllPresets() ? 'Show fewer' : 'Show all (' + presets().length + ')' }}
                </button>
              }
            </div>

            <div class="explore-actions">
              <label class="inline-check">
                <input type="checkbox" [ngModel]="expUseRef()" (ngModelChange)="expUseRef.set($event)" />
                Auto-bind Lookbook Ref Image
              </label>
              <label class="inline-check">
                Seeds/prompt:
                <input type="number" class="input sm-num" min="1" max="10" [ngModel]="expSeeds()" (ngModelChange)="expSeeds.set(+$event)" />
              </label>
              <button type="button" class="btn primary" data-testid="exp-enqueue-btn" [disabled]="!expTplId()" (click)="enqueueExploration()">
                Queue Scene Exploration
              </button>
            </div>
          </section>

          <!-- Mood Board Grid -->
          <section class="card">
            <div class="head-row">
              <h3>Mood Board & Takes ({{ clips().length }})</h3>
            </div>
            @if (clips().length === 0) {
              <p class="muted">No takes for this scene yet. Queue an exploration batch above.</p>
            } @else {
              <div class="mood-grid" data-testid="sb-mood-grid">
                @for (c of clips(); track c.id) {
                  <article class="mood-card" [attr.data-testid]="'sb-clip-' + c.id">
                    <div class="mood-media clickable" (click)="openTheatre(c.id)">
                      @if (c.mediaType === 'Image') {
                        <img [src]="c.mediaUrl || c.videoUrl" [alt]="c.prompt" />
                      } @else {
                        <video [src]="c.videoUrl" [poster]="c.posterUrl" muted loop playsinline preload="metadata"></video>
                      }
                      <span class="badge status-tag">{{ c.status }}</span>
                    </div>
                    <div class="mood-meta">
                      <div class="b-top">
                        @if (c.shotCode) { <span class="badge accent">{{ c.shotCode }}</span> }
                        <span class="muted">{{ c.width }}×{{ c.height }}</span>
                      </div>
                      <div class="clip-prompt">{{ c.prompt }}</div>
                      <div class="mood-btns">
                        <button type="button" class="btn sm" (click)="setStatus(c, 'Starred')">★</button>
                        <button type="button" class="btn sm primary" (click)="setStatus(c, 'Approved')">✓ Approve</button>
                      </div>
                    </div>
                  </article>
                }
              </div>
            }
          </section>
        }
      </main>
    </div>

    @if (drawerOpen()) {
      <div class="drawer-backdrop" (click)="closeDrawer()">
        <aside class="card drawer-panel" role="dialog" aria-modal="true" aria-labelledby="sb-drawer-title" data-testid="sb-form-drawer" (click)="$event.stopPropagation()">
          <div class="head-row">
            <h2 id="sb-drawer-title">New Scene Board</h2>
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
          <div class="field">
            <label for="sb-tod">Time of Day / Location</label>
            <input id="sb-tod" class="input" [ngModel]="timeOfDay()" (ngModelChange)="timeOfDay.set($event)" placeholder="Night · Wet Asphalt Alley" />
          </div>
          <div class="field">
            <label for="sb-synopsis">Synopsis / Visual Notes</label>
            <textarea id="sb-synopsis" class="input" rows="3" data-testid="sb-synopsis-input" [ngModel]="synopsis()" (ngModelChange)="synopsis.set($event)" placeholder="Detective waits beneath flickering sodium streetlight..."></textarea>
          </div>
          <div class="drawer-actions">
            <button type="button" class="btn primary" data-testid="sb-create-btn" (click)="createBoard()">Create Scene Board</button>
            <button type="button" class="btn" (click)="closeDrawer()">Cancel</button>
          </div>
        </aside>
      </div>
    }
    <app-clip-theatre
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
    .sb-layout { display: grid; grid-template-columns: 320px 1fr; gap: 16px; align-items: start; }
    @media (max-width: 980px) { .sb-layout { grid-template-columns: 1fr; } }
    .sb-sidebar, .sb-main { display: flex; flex-direction: column; gap: 12px; min-width: 0; }
    h2, h3 { margin: 0; font-size: 16px; }
    .two-col { display: grid; grid-template-columns: 1fr 1fr; gap: 8px; }
    .field { display: flex; flex-direction: column; gap: 4px; margin-bottom: 8px; label { font-size: 11px; color: var(--muted); font-weight: 600; } }
    .head-row { display: flex; justify-content: space-between; align-items: center; margin-bottom: 8px; }
    .board-list { display: flex; flex-direction: column; gap: 6px; }
    .board-item {
      text-align: left; padding: 10px; border-radius: 8px; border: 1px solid var(--border);
      background: var(--bg); color: var(--text); cursor: pointer; display: flex; flex-direction: column; gap: 4px;
      &.active { border-color: var(--accent); background: rgba(99, 102, 241, 0.14); }
    }
    .b-top { display: flex; justify-content: space-between; align-items: center; gap: 6px; }
    .b-sub { display: flex; justify-content: space-between; font-size: 11px; color: var(--muted); }
    .board-head { display: flex; justify-content: space-between; align-items: flex-start; gap: 12px; }
    .meta-row { display: flex; gap: 6px; flex-wrap: wrap; margin-top: 6px; }
    .synopsis { margin: 8px 0 0; font-size: 13px; color: var(--muted); }
    .lookbook-form { display: grid; grid-template-columns: 130px 1fr 1.5fr auto auto; gap: 8px; align-items: center; }
    @media (max-width: 900px) { .lookbook-form { grid-template-columns: 1fr; } }
    .lookbook-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 10px; margin-top: 10px; }
    .lb-card {
      border: 1px solid var(--border); border-radius: 8px; padding: 8px; background: var(--bg);
      display: flex; gap: 8px; align-items: center;
      img { width: 52px; height: 52px; object-fit: cover; border-radius: 6px; flex-shrink: 0; }
    }
    .lb-body { flex: 1; min-width: 0; display: flex; flex-direction: column; gap: 3px; font-size: 12px; }
    .explore-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(180px, 1fr)); gap: 8px; }
    .preset-row { display: flex; flex-wrap: wrap; gap: 5px; margin: 6px 0 10px; }
    .explore-actions { display: flex; align-items: center; gap: 12px; flex-wrap: wrap; }
    .inline-check { display: inline-flex; align-items: center; gap: 6px; font-size: 12px; }
    .sm-num { width: 64px; }
    .mood-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(240px, 1fr)); gap: 12px; }
    .mood-card { border: 1px solid var(--border); border-radius: 8px; overflow: hidden; background: var(--bg); display: flex; flex-direction: column; }
    .mood-media {
      position: relative; aspect-ratio: 16 / 9; background: #000;
      &.clickable { cursor: pointer; }
      img, video { width: 100%; height: 100%; object-fit: cover; display: block; }
    }
    .status-tag { position: absolute; top: 6px; left: 6px; }
    .mood-meta { padding: 8px; display: flex; flex-direction: column; gap: 6px; }
    .clip-prompt { font-size: 12px; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
    .mood-btns { display: flex; gap: 6px; }
    .muted { color: var(--muted); font-size: 12px; }
    .empty { text-align: center; padding: 36px; color: var(--muted); }
    .drawer-backdrop {
      position: fixed; inset: 0; background: rgba(0, 0, 0, 0.65); z-index: 85;
      display: flex; justify-content: flex-end;
    }
    .drawer-panel {
      width: min(420px, 100vw); height: 100%; border-radius: 0; border-right: 0;
      overflow-y: auto; display: flex; flex-direction: column; gap: 10px; padding: 18px;
    }
    .drawer-actions { display: flex; gap: 8px; }
  `],
})
export class SceneBoardsPage implements OnInit, OnDestroy {
  private readonly api = inject(StudioApiService);
  private readonly rt = inject(StudioRealtimeService);
  private readonly fb = inject(StudioFeedbackService);
  private readonly taxonomies = inject(TaxonomyStoreService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly subs: Subscription[] = [];

  readonly boards = signal<SceneBoard[]>([]);
  readonly activeBoard = signal<SceneBoard | null>(null);
  readonly lookbooks = signal<LookbookSubject[]>([]);
  readonly clips = signal<OutputClip[]>([]);
  readonly templates = signal<WorkflowTemplate[]>([]);
  readonly presets = signal<PromptPreset[]>([]);
  readonly materialKits = signal<MaterialKit[]>([]);
  readonly sequences = signal<FilmSequenceSummary[]>([]);
  readonly showAllPresets = signal(false);
  readonly theatreClipId = signal<string | null>(null);
  readonly displayedPresets = computed(() =>
    this.showAllPresets() ? this.presets() : this.presets().slice(0, 12)
  );

  // New board form
  readonly sceneNumber = signal('SC01');
  readonly defaultAspect = signal('16:9');
  readonly title = signal('');
  readonly timeOfDay = signal('');
  readonly synopsis = signal('');

  // Lookbook form
  readonly lookbookKinds = this.taxonomies.activeLookbookKinds;
  readonly lbKind = signal<LookbookKind>('Character');
  readonly lbName = signal('');
  readonly lbAnchor = signal('');
  readonly lbRefFile = signal<File | null>(null);

  // Exploration form
  readonly expTplId = signal('');
  readonly expI2vTplId = signal('');
  readonly expLookbookId = signal('');
  readonly expShotCode = signal('');
  readonly expPromptsText = signal('');
  readonly expPresetKeys = signal<string[]>([]);
  readonly expUseRef = signal(true);
  readonly expSeeds = signal(1);

  readonly drawerOpen = signal(false);
  readonly msg = signal('');
  readonly err = signal('');

  openDrawer(): void {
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
    this.api.getTemplates(true).subscribe(list => {
      this.templates.set(list);
      if (list.length > 0 && !this.expTplId()) this.expTplId.set(list[0].id);
    });
    this.api.getPresets().subscribe(list => this.presets.set(list));
    this.api.getMaterialKits().subscribe(list => this.materialKits.set(list));
    this.api.getFilmSequences().subscribe(list => this.sequences.set(list));
    this.subs.push(
      this.route.paramMap.subscribe(pm => {
        const id = pm.get('id');
        if (id) this.loadBoardDetail(id);
      }),
      this.rt.clipReady$.subscribe(() => {
        const active = this.activeBoard();
        if (active) this.loadBoardDetail(active.id);
        this.loadBoards();
      })
    );
  }

  ngOnDestroy(): void {
    for (const s of this.subs) s.unsubscribe();
  }

  loadBoards(): void {
    this.api.getSceneBoards().subscribe(list => {
      this.boards.set(list);
      if (!this.activeBoard() && !this.route.snapshot.paramMap.get('id') && list.length > 0) {
        this.openBoard(list[0].id);
      }
    });
  }

  openBoard(id: string): void {
    this.router.navigate(['/scene-boards', id]);
  }

  loadBoardDetail(id: string): void {
    this.api.getSceneBoard(id).subscribe(res => {
      this.activeBoard.set(res.board);
      this.lookbooks.set(res.lookbooks);
      this.clips.set(res.clips);
      if (!this.expShotCode()) this.expShotCode.set(`${res.board.sceneNumber}_010`);
    });
  }

  createBoard(): void {
    const t = this.title().trim();
    if (!t) return;
    this.err.set('');
    this.msg.set('');
    this.api.createSceneBoard({
      title: t,
      sceneNumber: this.sceneNumber().trim() || 'SC01',
      timeOfDay: this.timeOfDay().trim() || undefined,
      synopsis: this.synopsis().trim() || undefined,
      defaultOutputProfile: this.defaultAspect(),
    }).subscribe({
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
        this.clips.set([]);
        this.loadBoards();
        this.router.navigate(['/scene-boards']);
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to delete scene board')),
    });
  }

  onLookbookFile(ev: Event): void {
    const input = ev.target as HTMLInputElement;
    const f = input.files?.[0] ?? null;
    this.lbRefFile.set(f);
  }

  addLookbook(): void {
    const board = this.activeBoard();
    const name = this.lbName().trim();
    if (!board || !name) return;
    this.err.set('');
    this.msg.set('');

    const file = this.lbRefFile();
    const submitSubject = (refAssetId?: string) => {
      this.api.createLookbookSubject(board.id, {
        kind: this.lbKind(),
        name,
        promptAnchorText: this.lbAnchor().trim(),
        primaryReferenceAssetId: refAssetId,
      }).subscribe({
        next: created => {
          this.lbName.set('');
          this.lbAnchor.set('');
          this.lbRefFile.set(null);
          this.msg.set(`Added lookbook ${created.kind}: ${created.name}`);
          this.loadBoardDetail(board.id);
        },
        error: e => this.err.set(e?.error?.error ?? 'Failed to add lookbook'),
      });
    };

    if (file) {
      this.api.uploadAsset(file, { sceneBoardId: board.id }).subscribe({
        next: asset => submitSubject(asset.id),
        error: e => this.err.set(e?.error?.error ?? 'Reference upload failed'),
      });
    } else {
      submitSubject();
    }
  }

  removeLookbook(subjectId: string): void {
    const board = this.activeBoard();
    const lb = this.lookbooks().find(x => x.id === subjectId);
    this.api.deleteLookbookSubject(subjectId).subscribe({
      next: () => {
        this.fb.ok(`Removed lookbook "${lb?.name ?? 'subject'}"`);
        if (board) this.loadBoardDetail(board.id);
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to remove lookbook subject')),
    });
  }

  toggleExpPreset(key: string): void {
    this.expPresetKeys.update(cur => cur.includes(key) ? cur.filter(k => k !== key) : [...cur, key]);
  }

  enqueueExploration(): void {
    const board = this.activeBoard();
    if (!board || !this.expTplId()) return;
    this.err.set('');
    this.msg.set('');

    const prompts = this.expPromptsText()
      .split(/\r?\n/)
      .map(s => s.trim())
      .filter(Boolean);

    this.api.enqueueSceneExploration(board.id, {
      workflowTemplateId: this.expTplId(),
      i2vTemplateId: this.expI2vTplId() || undefined,
      lookbookSubjectId: this.expLookbookId() || undefined,
      shotCode: this.expShotCode().trim() || undefined,
      prompts,
      presetKeys: this.expPresetKeys(),
      seedsPerPrompt: Math.max(1, this.expSeeds()),
      aspectRatio: board.defaultOutputProfile,
      useLookbookReference: this.expUseRef(),
    }).subscribe({
      next: res => {
        this.msg.set(`Queued ${res.enqueuedCount} exploration job(s) [${res.i2vCount} I2V, ${res.t2vCount} base]`);
      },
      error: e => this.err.set(e?.error?.error ?? 'Failed to queue exploration'),
    });
  }

  openTheatre(clipId: string): void {
    this.theatreClipId.set(clipId);
  }

  onTheatreClipUpdated(updated: OutputClip): void {
    this.clips.update(list => list.map(c => c.id === updated.id ? updated : c));
  }

  setStatus(clip: OutputClip, status: OutputClip['status']): void {
    this.api.patchClip(clip.id, { status }).subscribe({
      next: updated => {
        this.clips.update(list => list.map(c => c.id === updated.id ? updated : c));
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to update clip status')),
    });
  }
}
