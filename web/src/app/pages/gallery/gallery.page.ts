import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  OnDestroy,
  OnInit,
  QueryList,
  ViewChildren,
  computed,
  inject,
  signal,
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Subscription } from 'rxjs';
import { HasDirtyState } from '../../core/dirty-guard';
import { FilmSequenceSummary, MaterialKit, OutputClip, SceneBoard } from '../../core/models';
import { StudioApiService } from '../../core/studio-api.service';
import { StudioFeedbackService } from '../../core/studio-feedback.service';
import { StudioRealtimeService } from '../../core/studio-realtime.service';
import { TaxonomyStoreService } from '../../core/taxonomy-store.service';
import { ClipTheatreComponent } from '../../shared/clip-theatre.component';
import { aspectCssRatio, shouldContainInFrame } from '../../shared/aspect-frame.utils';

@Component({
  selector: 'app-gallery-page',
  standalone: true,
  imports: [FormsModule, ClipTheatreComponent],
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
                      @for (a of archetypes(); track a.value) {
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
                      <option value="2.39:1">2.39:1 CinemaScope</option>
                      <option value="1.85:1">1.85:1 Flat</option>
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
              <div class="video-wrap" [class.contain-media]="shouldContainCard(c)" [style.aspect-ratio]="cardAspectRatio(c)" (click)="openTheatre(idx)">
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
      <app-clip-theatre
        [clips]="clips()"
        [activeClipId]="theatreClipId()"
        [materialKits]="materialKits()"
        [sceneBoards]="sceneBoards()"
        [sequences]="sequences()"
        (closed)="closeTheatre()"
        (clipIdChange)="theatreClipId.set($event)"
        (clipUpdated)="onTheatreClipUpdated($event)"
        (statusChanged)="refreshStatusCounts()"
        (metadataSaved)="loadMeta()"
        (dirtyChange)="theatreDirty.set($event)" />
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
  `],
})
export class GalleryPage implements OnInit, AfterViewInit, OnDestroy, HasDirtyState {
  private readonly api = inject(StudioApiService);
  private readonly rt = inject(StudioRealtimeService);
  private readonly fb = inject(StudioFeedbackService);
  private readonly taxonomies = inject(TaxonomyStoreService);

  @ViewChildren('clipVideo') videoEls!: QueryList<ElementRef<HTMLVideoElement>>;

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
  readonly sequences = signal<FilmSequenceSummary[]>([]);
  readonly archetypes = this.taxonomies.shotArchetypes;
  readonly selectedIds = signal<string[]>([]);

  readonly theatreClipId = signal<string | null>(null);
  readonly theatreDirty = signal(false);
  readonly showFiltersPopover = signal(false);
  readonly showCollectionForm = signal(false);
  readonly newCollectionName = signal('');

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
    this.api.getFilmSequences().subscribe(seq => this.sequences.set(seq));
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
    if (mode === 'auto' && clip.width > 0 && clip.height > 0) return `${clip.width} / ${clip.height}`;
    if (mode === 'auto') return '9 / 16';
    return aspectCssRatio(mode);
  }

  shouldContainCard(clip: OutputClip): boolean {
    const mode = this.aspectMode();
    if (mode === 'auto') return false;
    return shouldContainInFrame(clip.width, clip.height, mode);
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
  }

  closeTheatre(): void {
    this.theatreClipId.set(null);
    this.theatreDirty.set(false);
  }

  onTheatreClipUpdated(updated: OutputClip): void {
    this.clips.update(list => list.map(c => c.id === updated.id ? updated : c));
  }

  refreshStatusCounts(): void {
    this.api.getClips({ status: this.statusFilter() || undefined }).subscribe(res => this.statusCounts.set(res.statusCounts ?? {}));
  }
}
