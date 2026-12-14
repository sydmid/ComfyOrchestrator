import { JsonPipe } from '@angular/common';
import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  HostListener,
  OnDestroy,
  OnInit,
  QueryList,
  ViewChildren,
  computed,
  inject,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { Subscription } from 'rxjs';
import { HasDirtyState } from '../../core/dirty-guard';
import { MaterialKit, OutputClip, SceneBoard, SHOT_ARCHETYPES } from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';
import { StudioRealtimeService } from '../../core/studio-realtime.service';

@Component({
  selector: 'app-gallery-page',
  standalone: true,
  imports: [FormsModule, JsonPipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="gallery-page">
      <!-- Status Tabs -->
      <div class="tabs card">
        @for (tab of statusTabs; track tab.value) {
          <button
            type="button"
            class="btn sm"
            [class.primary]="statusFilter() === tab.value"
            [attr.data-testid]="'tab-' + (tab.value || 'All')"
            (click)="setStatus(tab.value)">
            {{ tab.label }}
            <span class="count">{{ tabCount(tab.value) }}</span>
          </button>
        }
      </div>

      <!-- Filter & Bulk Bar -->
      <div class="toolbar card">
        <div class="filters">
          <input class="input sm-w" type="search" placeholder="Search prompts/notes..." [ngModel]="search()" (ngModelChange)="onSearch($event)" data-testid="gallery-search" />
          <div class="seg-toggle" role="group" aria-label="Filter by media type">
            <button type="button" class="btn sm" [class.primary]="mediaTypeFilter() === ''" data-testid="gallery-media-all" (click)="setMediaType('')">All</button>
            <button type="button" class="btn sm" [class.primary]="mediaTypeFilter() === 'Video'" data-testid="gallery-media-Video" (click)="setMediaType('Video')">Video</button>
            <button type="button" class="btn sm" [class.primary]="mediaTypeFilter() === 'Image'" data-testid="gallery-media-Image" (click)="setMediaType('Image')">Still</button>
          </div>

          <div class="popover-anchor">
            <button
              type="button"
              class="btn sm"
              [class.primary]="showFiltersPopover() || activePopoverFilterCount() > 0"
              data-testid="gallery-filters-btn"
              (click)="showFiltersPopover.set(!showFiltersPopover())">
              Filters@if (activePopoverFilterCount() > 0) { ({{ activePopoverFilterCount() }}) }
            </button>

            @if (showFiltersPopover()) {
              <div class="card filters-popover" data-testid="gallery-filters-popover">
                <div class="popover-grid">
                  <div class="field">
                    <label for="gal-tag">Tag</label>
                    <select id="gal-tag" class="input" aria-label="Filter by tag" [ngModel]="tagFilter()" (ngModelChange)="setTag($event)">
                      <option value="">All Tags</option>
                      @for (t of tags(); track t.id) {
                        <option [value]="t.name">{{ t.name }}</option>
                      }
                    </select>
                  </div>
                  <div class="field">
                    <label for="gal-col">Collection</label>
                    <select id="gal-col" class="input" aria-label="Filter by collection" [ngModel]="collectionFilter()" (ngModelChange)="setCollection($event)">
                      <option value="">All Collections</option>
                      @for (c of collections(); track c.id) {
                        <option [value]="c.id">{{ c.name }}</option>
                      }
                    </select>
                  </div>
                  <div class="field">
                    <label for="gal-kit">Material Kit</label>
                    <select id="gal-kit" class="input" aria-label="Filter by material kit" [ngModel]="kitFilter()" (ngModelChange)="setKitFilter($event)">
                      <option value="">All Material Kits</option>
                      @for (k of materialKits(); track k.id) {
                        <option [value]="k.id">{{ k.nameEn }}</option>
                      }
                    </select>
                  </div>
                  <div class="field">
                    <label for="gal-scene">Scene Board</label>
                    <select id="gal-scene" class="input" aria-label="Filter by scene board" data-testid="gallery-scene-filter" [ngModel]="sceneBoardFilter()" (ngModelChange)="setSceneBoardFilter($event)">
                      <option value="">All Scene Boards</option>
                      @for (sb of sceneBoards(); track sb.id) {
                        <option [value]="sb.id">{{ sb.sceneNumber }} · {{ sb.title }}</option>
                      }
                    </select>
                  </div>
                  <div class="field">
                    <label for="gal-arch">Shot Archetype</label>
                    <select id="gal-arch" class="input" aria-label="Filter by shot archetype" [ngModel]="archetypeFilter()" (ngModelChange)="setArchetypeFilter($event)">
                      <option value="">All Archetypes</option>
                      @for (a of archetypes; track a.value) {
                        <option [value]="a.value">{{ a.label }}</option>
                      }
                    </select>
                  </div>
                  <div class="field">
                    <label for="gal-aspect">Card Aspect</label>
                    <select id="gal-aspect" class="input" aria-label="Gallery card aspect" data-testid="gallery-aspect-select" [ngModel]="aspectMode()" (ngModelChange)="aspectMode.set($event)">
                      <option value="9:16">9:16 Vertical</option>
                      <option value="auto">Auto Aspect</option>
                      <option value="16:9">16:9 Widescreen</option>
                    </select>
                  </div>
                </div>
                <div class="popover-foot">
                  @if (showCollectionForm()) {
                    <div class="inline-collection-form" data-testid="collection-popover">
                      <input
                        class="input sm-w"
                        aria-label="New collection name"
                        data-testid="new-collection-input"
                        [ngModel]="newCollectionName()"
                        (ngModelChange)="newCollectionName.set($event)"
                        (keydown.enter)="submitCollection()"
                        placeholder="Collection name..." />
                      <button type="button" class="btn sm primary" data-testid="save-collection-btn" (click)="submitCollection()">Create</button>
                      <button type="button" class="btn sm" (click)="cancelCollection()">Cancel</button>
                    </div>
                  } @else {
                    <button type="button" class="btn sm" data-testid="new-collection-btn" (click)="openCollectionForm()">+ Collection</button>
                  }
                  <button type="button" class="btn sm" (click)="showFiltersPopover.set(false)">Done</button>
                </div>
              </div>
            }
          </div>
        </div>

        @if (selectedIds().length > 0) {
          <div class="bulk-bar">
            <span class="badge accent">{{ selectedIds().length }} selected</span>
            <button type="button" class="btn sm" (click)="bulkStatus('Starred')">Star</button>
            <button type="button" class="btn sm" (click)="bulkStatus('Approved')">Approve</button>
            <button type="button" class="btn sm" (click)="bulkStatus('Archived')">Archive</button>
            <button type="button" class="btn sm" (click)="clearSelection()">Clear</button>
          </div>
        }

        @if (activeFilterChips().length > 0) {
          <div class="active-chips" data-testid="active-filter-chips">
            @for (chip of activeFilterChips(); track chip.key) {
              <button type="button" class="badge accent chip-btn" (click)="clearFilterChip(chip.key)">
                {{ chip.label }} ×
              </button>
            }
            <button type="button" class="btn sm" data-testid="clear-all-filters-btn" (click)="clearAllFilters()">Clear all</button>
          </div>
        }
      </div>

      <!-- Clip Grid -->
      @if (clips().length === 0) {
        <div class="card empty">No clips match your current filters.</div>
      } @else {
        <div class="clip-grid" data-testid="clip-grid">
          @for (c of clips(); track c.id; let idx = $index) {
            <article class="clip-card card" [attr.data-testid]="'clip-card-' + c.id">
              <div class="video-wrap" [style.aspect-ratio]="cardAspectRatio(c)" (click)="openTheatre(idx)">
                @if (c.mediaType === 'Image') {
                  <img
                    class="clip-image"
                    [attr.data-clip-id]="c.id"
                    [src]="c.mediaUrl || c.videoUrl"
                    [alt]="c.prompt || 'Generated concept image'"
                    loading="lazy" />
                } @else {
                  <video
                    #clipVideo
                    [attr.data-clip-id]="c.id"
                    [poster]="c.posterUrl"
                    [src]="c.videoUrl"
                    muted
                    loop
                    playsinline
                    preload="metadata">
                  </video>
                }
                <span class="status-pill badge">{{ c.status }}</span>
                <label class="select-box" (click)="$event.stopPropagation()">
                  <input type="checkbox" aria-label="Select clip" [checked]="isSelected(c.id)" (change)="toggleSelect(c.id, $event)" />
                </label>
              </div>
              <div class="clip-meta">
                <div class="prompt" [title]="c.prompt">{{ c.prompt || '(no prompt)' }}</div>
                <div class="sub">
                  <span>{{ c.mediaType === 'Image' ? 'Still' : ((c.durationMs / 1000).toFixed(1) + 's') }} · {{ c.width }}×{{ c.height }}</span>
                  <span>Seed {{ c.seed }}</span>
                </div>
                @if (c.tags.length > 0) {
                  <div class="tags">
                    @for (tg of c.tags; track tg) {
                      <span class="badge">{{ tg }}</span>
                    }
                  </div>
                }
              </div>
            </article>
          }
        </div>

        @if (nextCursor()) {
          <div class="load-more">
            <button type="button" class="btn" (click)="loadMore()">Load More</button>
          </div>
        }
      }

      <!-- Full-screen Theatre & Triage Modal -->
      @if (theatreClip(); as clip) {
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
                <button type="button" class="btn sm" (click)="stepTheatre(-1)" [disabled]="theatreIndex() <= 0">← Prev (k)</button>
                <span class="muted">{{ theatreIndex() + 1 }} / {{ clips().length }}</span>
                <button type="button" class="btn sm" (click)="stepTheatre(1)" [disabled]="theatreIndex() >= clips().length - 1">Next (j) →</button>
              </div>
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
                  <div><kbd>j</kbd>/<kbd>k</kbd> or <kbd>←</kbd>/<kbd>→</kbd> Navigate</div>
                  <div><kbd>Space</kbd> Play/Pause · <kbd>z</kbd> Undo status</div>
                  <div><kbd>s</kbd> Star · <kbd>a</kbd> Approve · <kbd>p</kbd> Publish · <kbd>x</kbd> Archive · <kbd>i</kbd> Inbox</div>
                  <div><kbd>r</kbd> Re-run new seed · <kbd>f</kbd> Extract frame</div>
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
                  <button type="button" class="btn sm" (click)="useFrameInCompose(aid)">Use in Compose →</button>
                }
              </div>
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
                  @for (a of archetypes; track a.value) {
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

              <div class="sticky-save-bar">
                @if (theatreDirty()) {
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
      }
    </div>
  `,
  styles: [`
    .gallery-page { display: flex; flex-direction: column; gap: 12px; }
    .tabs { display: flex; gap: 8px; flex-wrap: wrap; align-items: center; }
    .count { opacity: 0.75; font-size: 11px; }
    .toolbar { display: flex; flex-direction: column; gap: 10px; align-items: stretch; }
    .filters, .bulk-bar { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .seg-toggle { display: inline-flex; gap: 4px; }
    .popover-anchor { position: relative; }
    .filters-popover {
      position: absolute; top: calc(100% + 6px); left: 0; z-index: 60;
      width: min(560px, 90vw); display: flex; flex-direction: column; gap: 10px;
      box-shadow: 0 12px 32px rgba(0, 0, 0, 0.55);
    }
    .popover-grid { display: grid; grid-template-columns: repeat(2, 1fr); gap: 8px; }
    @media (max-width: 600px) { .popover-grid { grid-template-columns: 1fr; } }
    .popover-foot { display: flex; justify-content: space-between; align-items: center; gap: 8px; flex-wrap: wrap; }
    .active-chips { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; }
    .chip-btn { cursor: pointer; }
    .inline-collection-form { display: inline-flex; align-items: center; gap: 6px; }
    .sticky-save-bar {
      position: sticky; bottom: 0; background: var(--surface); padding: 8px 0;
      border-top: 1px solid var(--border); display: flex; justify-content: space-between; align-items: center; gap: 8px;
    }
    .sm-w { width: 180px; }
    .clip-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(230px, 1fr)); gap: 12px; }
    .clip-card { padding: 8px; display: flex; flex-direction: column; gap: 8px; }
    .video-wrap {
      position: relative; aspect-ratio: 9 / 16; max-height: 360px; width: 100%;
      background: #000; border-radius: 8px; overflow: hidden; cursor: pointer;
      video, img.clip-image { width: 100%; height: 100%; object-fit: cover; display: block; }
    }
    .status-pill { position: absolute; top: 8px; left: 8px; backdrop-filter: blur(4px); }
    .select-box { position: absolute; top: 8px; right: 8px; background: rgba(0,0,0,0.55); padding: 4px; border-radius: 6px; }
    .clip-meta { display: flex; flex-direction: column; gap: 4px; }
    .prompt { font-size: 12px; font-weight: 600; display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
    .sub { display: flex; justify-content: space-between; font-size: 11px; color: var(--muted); }
    .tags { display: flex; flex-wrap: wrap; gap: 4px; }
    .load-more { display: flex; justify-content: center; padding: 10px; }
    .empty { color: var(--muted); text-align: center; padding: 32px; }

    .theatre-backdrop {
      position: fixed; inset: 0; background: rgba(0, 0, 0, 0.82); z-index: 100;
      display: grid; place-items: center; padding: 20px;
    }
    .theatre-dialog {
      background: var(--surface); border: 1px solid var(--border); border-radius: 12px;
      width: min(1180px, 100%); max-height: 92vh; display: grid; grid-template-columns: 1fr 380px; overflow: hidden;
    }
    @media (max-width: 900px) { .theatre-dialog { grid-template-columns: 1fr; overflow-y: auto; } }
    .theatre-media { background: #000; display: flex; flex-direction: column; justify-content: space-between; padding: 12px; }
    .theatre-media video, .theatre-media img.theatre-img { max-height: 76vh; width: 100%; object-fit: contain; }
    .theatre-nav { display: flex; justify-content: space-between; align-items: center; padding-top: 8px; }
    .theatre-side { padding: 16px; display: flex; flex-direction: column; gap: 12px; overflow-y: auto; border-left: 1px solid var(--border); }
    .side-head { display: flex; justify-content: space-between; align-items: center; }
    .head-actions { display: flex; gap: 6px; }
    .triage-btns, .loop-btns { display: flex; flex-wrap: wrap; gap: 6px; }
    .inline-row { display: flex; gap: 6px; }
    .field { display: flex; flex-direction: column; gap: 4px; label { font-size: 11px; color: var(--muted); font-weight: 600; } }
    .help-box { background: var(--bg); padding: 8px 10px; border-radius: 8px; font-size: 12px; border: 1px solid var(--border); }
    kbd { background: var(--surface-2); border: 1px solid var(--border); border-radius: 4px; padding: 1px 5px; font-size: 11px; }
    .prov-box { background: var(--bg); padding: 10px; border-radius: 8px; border: 1px solid var(--border); font-size: 12px; }
    .prov-box h4 { margin: 0 0 6px; }
    .prov-row { margin-bottom: 4px; word-break: break-word; }
    .prov-box pre { max-height: 200px; overflow: auto; font-size: 11px; }
    .muted { color: var(--muted); font-size: 12px; }
  `],
})
export class GalleryPage implements OnInit, AfterViewInit, OnDestroy, HasDirtyState {
  private readonly api = inject(StudioApiService);
  private readonly rt = inject(StudioRealtimeService);
  private readonly fb = inject(StudioFeedbackService);
  private readonly router = inject(Router);

  @ViewChildren('clipVideo') videoEls!: QueryList<ElementRef<HTMLVideoElement>>;
  @ViewChildren('theatreVideo') theatreVideoEls!: QueryList<ElementRef<HTMLVideoElement>>;

  private observer?: IntersectionObserver;
  private subs = new Subscription();
  private lastSelectedIndex: number | null = null;
  private searchTimer?: ReturnType<typeof setTimeout>;

  readonly statusTabs = [
    { label: 'All', value: '' },
    { label: 'Inbox', value: 'Inbox' },
    { label: 'Starred', value: 'Starred' },
    { label: 'Approved', value: 'Approved' },
    { label: 'Published', value: 'Published' },
    { label: 'Archived', value: 'Archived' },
  ];

  readonly clips = signal<OutputClip[]>([]);
  readonly statusCounts = signal<Record<string, number>>({});
  readonly nextCursor = signal<string | undefined>(undefined);
  readonly statusFilter = signal('');
  readonly mediaTypeFilter = signal('');
  readonly aspectMode = signal<'9:16' | 'auto' | '16:9'>('9:16');
  readonly search = signal('');
  readonly tagFilter = signal('');
  readonly collectionFilter = signal('');
  readonly kitFilter = signal('');
  readonly sceneBoardFilter = signal('');
  readonly archetypeFilter = signal('');
  readonly tags = signal<{ id: string; name: string }[]>([]);
  readonly collections = signal<{ id: string; name: string }[]>([]);
  readonly materialKits = signal<MaterialKit[]>([]);
  readonly sceneBoards = signal<SceneBoard[]>([]);
  readonly archetypes = SHOT_ARCHETYPES;
  readonly selectedIds = signal<string[]>([]);

  readonly theatreClipId = signal<string | null>(null);
  readonly theatreIndex = computed(() => {
    const id = this.theatreClipId();
    return id ? this.clips().findIndex(c => c.id === id) : -1;
  });
  readonly theatreClip = computed(() => {
    const id = this.theatreClipId();
    return id ? (this.clips().find(c => c.id === id) ?? null) : null;
  });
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
  readonly showFiltersPopover = signal(false);
  readonly showCollectionForm = signal(false);
  readonly newCollectionName = signal('');
  readonly undoStack = signal<{ clipId: string; prevStatus: OutputClip['status'] }[]>([]);

  readonly activePopoverFilterCount = computed(() =>
    [this.tagFilter(), this.collectionFilter(), this.kitFilter(), this.sceneBoardFilter(), this.archetypeFilter()]
      .filter(Boolean).length
  );

  readonly activeFilterChips = computed(() => {
    const chips: { key: string; label: string }[] = [];
    if (this.tagFilter()) chips.push({ key: 'tag', label: `Tag: ${this.tagFilter()}` });
    if (this.collectionFilter()) {
      const col = this.collections().find(c => c.id === this.collectionFilter());
      chips.push({ key: 'collection', label: `Collection: ${col?.name ?? this.collectionFilter()}` });
    }
    if (this.kitFilter()) {
      const kit = this.materialKits().find(k => k.id === this.kitFilter());
      chips.push({ key: 'kit', label: `Kit: ${kit?.nameEn ?? this.kitFilter()}` });
    }
    if (this.sceneBoardFilter()) {
      const sb = this.sceneBoards().find(s => s.id === this.sceneBoardFilter());
      chips.push({ key: 'scene', label: `Scene: ${sb ? `${sb.sceneNumber} ${sb.title}` : this.sceneBoardFilter()}` });
    }
    if (this.archetypeFilter()) {
      chips.push({ key: 'archetype', label: `Archetype: ${this.archetypeFilter()}` });
    }
    return chips;
  });

  readonly theatreDirty = computed(() => {
    const clip = this.theatreClip();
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

  isDirty(): boolean {
    return this.theatreDirty();
  }

  ngOnInit(): void {
    this.loadClips();
    this.loadMeta();
    this.subs.add(this.rt.clipReady$.subscribe(() => this.loadClips()));
  }

  ngAfterViewInit(): void {
    this.setupObserver();
    this.subs.add(this.videoEls.changes.subscribe(() => this.observeVideos()));
  }

  ngOnDestroy(): void {
    this.observer?.disconnect();
    this.subs.unsubscribe();
  }

  private setupObserver(): void {
    if (typeof IntersectionObserver === 'undefined') return;
    this.observer = new IntersectionObserver(
      entries => {
        let playingCount = 0;
        this.videoEls?.forEach(ref => {
          if (!ref.nativeElement.paused) playingCount++;
        });
        for (const entry of entries) {
          const vid = entry.target as HTMLVideoElement;
          if (entry.isIntersecting && playingCount < 6) {
            vid.play().catch(() => { /* autoplay policy */ });
            playingCount++;
          } else {
            vid.pause();
          }
        }
      },
      { threshold: 0.25 }
    );
    this.observeVideos();
  }

  private observeVideos(): void {
    if (!this.observer) return;
    this.observer.disconnect();
    this.videoEls?.forEach(ref => this.observer!.observe(ref.nativeElement));
  }

  loadMeta(): void {
    this.api.getTags().subscribe(t => this.tags.set(t));
    this.api.getCollections().subscribe(c => this.collections.set(c));
    this.api.getMaterialKits().subscribe(k => this.materialKits.set(k));
    this.api.getSceneBoards().subscribe(s => this.sceneBoards.set(s));
  }

  loadClips(cursor?: string): void {
    this.api.getClips({
      status: this.statusFilter() || undefined,
      mediaType: this.mediaTypeFilter() || undefined,
      tag: this.tagFilter() || undefined,
      collection: this.collectionFilter() || undefined,
      materialKitId: this.kitFilter() || undefined,
      sceneBoardId: this.sceneBoardFilter() || undefined,
      shotArchetype: this.archetypeFilter() || undefined,
      q: this.search() || undefined,
      cursor,
    }).subscribe(res => {
      if (cursor) this.clips.update(prev => [...prev, ...res.items]);
      else this.clips.set(res.items);
      this.nextCursor.set(res.nextCursor);
      this.statusCounts.set(res.statusCounts ?? {});
    });
  }

  loadMore(): void {
    const c = this.nextCursor();
    if (c) this.loadClips(c);
  }

  tabCount(status: string): number {
    const counts = this.statusCounts();
    if (!status) return Object.values(counts).reduce((a, b) => a + b, 0);
    return counts[status] ?? 0;
  }

  setStatus(s: string): void {
    this.statusFilter.set(s);
    this.loadClips();
  }

  onSearch(q: string): void {
    this.search.set(q);
    if (this.searchTimer) clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => this.loadClips(), 250);
  }

  setTag(t: string): void {
    this.tagFilter.set(t);
    this.loadClips();
  }

  setCollection(c: string): void {
    this.collectionFilter.set(c);
    this.loadClips();
  }

  setKitFilter(k: string): void {
    this.kitFilter.set(k);
    this.loadClips();
  }

  setSceneBoardFilter(sb: string): void {
    this.sceneBoardFilter.set(sb);
    this.loadClips();
  }

  setArchetypeFilter(a: string): void {
    this.archetypeFilter.set(a);
    this.loadClips();
  }

  setMediaType(mt: string): void {
    this.mediaTypeFilter.set(mt);
    this.loadClips();
  }

  clearFilterChip(key: string): void {
    switch (key) {
      case 'tag': this.tagFilter.set(''); break;
      case 'collection': this.collectionFilter.set(''); break;
      case 'kit': this.kitFilter.set(''); break;
      case 'scene': this.sceneBoardFilter.set(''); break;
      case 'archetype': this.archetypeFilter.set(''); break;
    }
    this.loadClips();
  }

  clearAllFilters(): void {
    this.tagFilter.set('');
    this.collectionFilter.set('');
    this.kitFilter.set('');
    this.sceneBoardFilter.set('');
    this.archetypeFilter.set('');
    this.loadClips();
  }

  cardAspectRatio(clip: OutputClip): string {
    const mode = this.aspectMode();
    if (mode === '16:9') return '16 / 9';
    if (mode === 'auto' && clip.width > 0 && clip.height > 0) return `${clip.width} / ${clip.height}`;
    return '9 / 16';
  }

  openCollectionForm(): void {
    this.newCollectionName.set('');
    this.showCollectionForm.set(true);
  }

  cancelCollection(): void {
    this.showCollectionForm.set(false);
    this.newCollectionName.set('');
  }

  submitCollection(): void {
    const name = this.newCollectionName().trim();
    if (!name) return;
    this.api.createCollection(name).subscribe({
      next: () => {
        this.fb.ok(`Created collection "${name}"`);
        this.cancelCollection();
        this.loadMeta();
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to create collection')),
    });
  }

  isSelected(id: string): boolean {
    return this.selectedIds().includes(id);
  }

  toggleSelect(id: string, ev: Event): void {
    const idx = this.clips().findIndex(c => c.id === id);
    const mouseEv = ev as MouseEvent;
    if (mouseEv.shiftKey && this.lastSelectedIndex !== null && idx >= 0) {
      const [lo, hi] = [Math.min(this.lastSelectedIndex, idx), Math.max(this.lastSelectedIndex, idx)];
      const rangeIds = this.clips().slice(lo, hi + 1).map(c => c.id);
      this.selectedIds.update(cur => Array.from(new Set([...cur, ...rangeIds])));
    } else {
      this.selectedIds.update(cur => cur.includes(id) ? cur.filter(x => x !== id) : [...cur, id]);
    }
    this.lastSelectedIndex = idx;
  }

  clearSelection(): void {
    this.selectedIds.set([]);
  }

  bulkStatus(status: OutputClip['status']): void {
    this.api.bulkClips({ ids: this.selectedIds(), status }).subscribe({
      next: () => {
        this.clearSelection();
        this.loadClips();
      },
      error: e => this.fb.error(this.fb.extractError(e, 'Failed to update selected clips')),
    });
  }

  openTheatre(index: number): void {
    const clip = this.clips()[index];
    if (!clip) return;
    this.theatreClipId.set(clip.id);
    this.actionMsg.set('');
    this.promotedAssetId.set(null);
    this.loadTheatreDetails();
  }

  async closeTheatre(): Promise<void> {
    if (this.theatreDirty()) {
      const ok = await this.fb.confirm({
        title: 'Unsaved Metadata',
        message: 'Discard unsaved metadata changes on this clip?',
        confirmLabel: 'Discard',
        danger: true,
      });
      if (!ok) return;
    }
    this.theatreClipId.set(null);
    this.provenance.set(null);
    this.promotedAssetId.set(null);
  }

  async stepTheatre(delta: number): Promise<void> {
    const cur = this.theatreIndex();
    if (cur < 0) return;
    const next = cur + delta;
    if (next < 0 || next >= this.clips().length) return;
    if (this.theatreDirty()) {
      const ok = await this.fb.confirm({
        title: 'Unsaved Metadata',
        message: 'Discard unsaved metadata changes before switching clips?',
        confirmLabel: 'Discard',
        danger: true,
      });
      if (!ok) return;
    }
    this.theatreClipId.set(this.clips()[next].id);
    this.actionMsg.set('');
    this.promotedAssetId.set(null);
    this.loadTheatreDetails();
  }

  private loadTheatreDetails(): void {
    const clip = this.theatreClip();
    if (!clip) return;
    this.tagsDraft.set(clip.tags.join(', '));
    this.noteDraft.set(clip.note ?? '');
    this.kitDraft.set(clip.materialKitId ?? '');
    this.archetypeDraft.set(clip.shotArchetype ?? '');
    this.cueDraft.set(clip.visualCueSummary ?? '');
    this.sceneBoardDraft.set(clip.sceneBoardId ?? '');
    this.shotCodeDraft.set(clip.shotCode ?? '');
    this.api.getClipProvenance(clip.id).subscribe(p => this.provenance.set(p));
  }

  setClipStatus(clip: OutputClip, status: OutputClip['status']): void {
    const prevStatus = clip.status;
    this.undoStack.update(s => [...s, { clipId: clip.id, prevStatus }]);
    this.api.patchClip(clip.id, { status }).subscribe({
      next: updated => {
        this.clips.update(list => list.map(c => c.id === updated.id ? updated : c));
        this.api.getClips({ status: this.statusFilter() || undefined }).subscribe(res => this.statusCounts.set(res.statusCounts ?? {}));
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
        this.clips.update(list => list.map(c => c.id === updated.id ? updated : c));
        this.loadClips();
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
        this.clips.update(list => list.map(c => c.id === updated.id ? updated : c));
        this.loadMeta();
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

  useFrameInCompose(assetId: string): void {
    this.router.navigate(['/compose'], { queryParams: { startAssetId: assetId } });
  }

  @HostListener('window:keydown', ['$event'])
  onKeyDown(ev: KeyboardEvent): void {
    const clip = this.theatreClip();
    if (!clip) return;
    if ((ev.ctrlKey || ev.metaKey) && ev.key.toLowerCase() === 's') {
      ev.preventDefault();
      this.saveAllMetadata(clip);
      return;
    }
    const tag = (ev.target as HTMLElement)?.tagName;
    if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT') return;

    const key = ev.key.length === 1 ? ev.key.toLowerCase() : ev.key;
    switch (key) {
      case 'Escape': this.closeTheatre(); break;
      case 'ArrowRight':
      case 'j': this.stepTheatre(1); break;
      case 'ArrowLeft':
      case 'k': this.stepTheatre(-1); break;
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
